using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using QuattroLingo.Data;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using QuattroLingo.DTOs.Response.Game;
using QuattroLingo.Entities;
using QuattroLingo.Enums;
using QuattroLingo.Exceptions;
using QuattroLingo.Helpers;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Interfaces.Services;
using QuattroLingo.Models;
using QuattroLingo.Services;
using RoomEntity = QuattroLingo.Entities.Room;
using QuattroLingo.Tests.Helpers;

namespace QuattroLingo.Tests.Services
{
    public class GameServiceTests
    {
        private sealed class RecordingNotifier : IGameNotifier
        {
            private readonly object _gate = new();
            private readonly List<string> _events = [];

            public QuestionInfo? LastQuestion { get; private set; }
            public QuestionResult? LastResult { get; private set; }
            public IReadOnlyList<LeaderboardEntry> LastScores { get; private set; } = [];
            public IReadOnlyList<LeaderboardEntry> FinalScores { get; private set; } = [];

            public List<string> Events
            {
                get { lock (_gate) { return [.. _events]; } }
            }

            private Task Record(string name)
            {
                lock (_gate) { _events.Add(name); }
                return Task.CompletedTask;
            }

            public async Task WaitForAsync(string name, int times = 1)
            {
                for (var i = 0; i < 500; i++)
                {
                    lock (_gate)
                    {
                        if (_events.Count(e => e == name) >= times) return;
                    }
                    await Task.Delay(10);
                }

                throw new TimeoutException($"Event '{name}' did not arrive. Seen: {string.Join(", ", Events)}");
            }

            public Task AddToRoomAsync(string connectionId, string joinCode) => Record($"AddToRoom:{connectionId}");
            public Task RemoveFromRoomAsync(string connectionId, string joinCode) => Record($"RemoveFromRoom:{connectionId}");
            public Task PlayerJoinedAsync(string joinCode, PlayerInfo player) => Record($"PlayerJoined:{player.Name}");
            public Task PlayerLeftAsync(string joinCode, int participantId) => Record($"PlayerLeft:{participantId}");
            public Task PlayerRemovedAsync(string connectionId) => Record($"PlayerRemoved:{connectionId}");
            public Task GameStartedAsync(string joinCode, int totalQuestions, int startsInMs) => Record("GameStarted");

            public Task QuestionStartedAsync(string joinCode, QuestionInfo question)
            {
                LastQuestion = question;
                return Record($"QuestionStarted:{question.Index}");
            }

            public Task QuestionEndedAsync(string joinCode, QuestionResult result)
            {
                LastResult = result;
                return Record($"QuestionEnded:{result.QuestionIndex}");
            }

            public Task ScoreUpdatedAsync(string joinCode, IReadOnlyList<LeaderboardEntry> leaderboard)
            {
                LastScores = leaderboard;
                return Record("ScoreUpdated");
            }

            public Task GameFinishedAsync(string joinCode, IReadOnlyList<LeaderboardEntry> leaderboard)
            {
                FinalScores = leaderboard;
                return Record("GameFinished");
            }

            public Task GameCancelledAsync(string joinCode) => Record("GameCancelled");
        }

        private sealed class Harness
        {
            public const string Code = "123456";

            public FakeTimeProvider Time { get; } = new();
            public RecordingNotifier Notifier { get; } = new();
            public IRoomRepository Rooms { get; } = Substitute.For<IRoomRepository>();
            public GameOptions Options { get; } = new();
            public GameService Service { get; }
            public string[] Players { get; }
            public RoomEntity Room { get; }
            private Dictionary<string, string> Tokens { get; } = [];

            public string DbName { get; } = Guid.NewGuid().ToString();

            private DbContextOptions<AppDbContext> DbOptions =>
                new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(DbName).Options;

            public Metadata ReadCardMeta()
            {
                using var db = new AppDbContext(DbOptions);
                return db.Cards.AsNoTracking().Single(c => c.Id == CardId).Meta;
            }

            public int? CardId { get; }

            // Participant ids are 1, 2, ... in the order of `players`.
            public Harness(string[] players, int questionCount, bool withCard = false)
            {
                Players = players;

                if (withCard)
                {
                    using var db = new AppDbContext(DbOptions);
                    var card = new VocabularyCard { Term = "hund", Definition = "dog", SetId = 1 };
                    card.Meta.Set("times_played", 2);
                    card.Meta.Set("times_correct", 1);
                    card.Meta.Set("times_wrong", 1);
                    db.Cards.Add(card);
                    db.SaveChanges();
                    CardId = card.Id;
                }

                var room = Room = new RoomEntity
                {
                    Id = 1,
                    QuizId = 1,
                    HostId = "host-1",
                    JoinCode = Code,
                    Status = RoomStatus.Waiting,
                    CreatedAt = Time.GetUtcNow().UtcDateTime
                };

                var id = 1;
                foreach (var name in players)
                {
                    var (token, hash) = PlayerTokens.Generate();
                    Tokens[name] = token;
                    room.Participants.Add(new Participant
                    {
                        Id = id++,
                        RoomId = 1,
                        DisplayName = name,
                        PlayerTokenHash = hash
                    });
                }

                var quiz = new Quiz { Id = 1, OwnerId = "host-1", Title = "Test quiz" };
                for (var i = 0; i < questionCount; i++)
                {
                    var question = new Question
                    {
                        Id = i + 1,
                        QuizId = 1,
                        Text = $"Question {i}",
                        TimeLimitSeconds = 10,
                        Points = 100,
                        OrderIndex = i,
                        CardId = CardId
                    };
                    for (var k = 1; k <= 3; k++)
                    {
                        question.AnswerOptions.Add(new AnswerOption
                        {
                            Id = (i + 1) * 10 + k,
                            QuestionId = i + 1,
                            Text = $"Option {k}",
                            IsCorrect = k == 1
                        });
                    }
                    quiz.Questions.Add(question);
                }

                Rooms.GetByJoinCodeAsync(Code).Returns(room);
                var quizzes = Substitute.For<IQuizRepository>();
                quizzes.GetByIdAsync(1).Returns(quiz);

                var services = new ServiceCollection();
                services.AddSingleton(Rooms);
                services.AddSingleton(quizzes);
                services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(DbName));

                Service = new GameService(
                    services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                    Notifier, Time, Options, NullLogger<GameService>.Instance);
            }

            public static int Correct(int question) => (question + 1) * 10 + 1;
            public static int Wrong(int question) => (question + 1) * 10 + 2;

            public Task<RoomSnapshot> JoinHost(string connectionId = "c-host") =>
                Service.JoinAsync(connectionId, Code, null, "host-1");

            public Task<RoomSnapshot> JoinPlayer(string name, string? connectionId = null) =>
                Service.JoinAsync(connectionId ?? $"c-{name}", Code, Tokens[name], null);

            public async Task StartAndOpenFirstQuestionAsync()
            {
                await JoinHost();
                foreach (var name in Players) await JoinPlayer(name);
                await Service.StartAsync("c-host");
                Time.Advance(Options.CountdownDelay);
                await Notifier.WaitForAsync("QuestionStarted:0");
            }

            public async Task PlayOneQuestionGameToTheEndAsync()
            {
                await StartAndOpenFirstQuestionAsync();
                foreach (var name in Players) await Service.SubmitAnswerAsync($"c-{name}", 0, Correct(0));
                await Notifier.WaitForAsync("ScoreUpdated");
                Time.Advance(Options.ReviewDelay);
                await Notifier.WaitForAsync("GameFinished");
                Room.Status = RoomStatus.Finished;
            }

            public int TimesRemovedFromRoom(string connectionId) =>
                Notifier.Events.Count(e => e == $"RemoveFromRoom:{connectionId}");
        }



        [Fact]
        public async Task JoinPlayer_ReturnsSnapshotAndAnnouncesThem()
        {
            var h = new Harness(["Anna"], 1);

            var snapshot = await h.JoinPlayer("Anna");

            Assert.False(snapshot.IsHost);
            Assert.Equal("Anna", snapshot.Me!.Name);
            Assert.Equal(GamePhase.Waiting, snapshot.Phase);
            Assert.Contains("PlayerJoined:Anna", h.Notifier.Events);
            Assert.Contains("AddToRoom:c-Anna", h.Notifier.Events);
        }

        [Fact]
        public async Task JoinHost_ByHostUserId_ReturnsHostSnapshot()
        {
            var h = new Harness(["Anna"], 1);

            var snapshot = await h.JoinHost();

            Assert.True(snapshot.IsHost);
            Assert.Null(snapshot.Me);
            Assert.Single(snapshot.Players);
        }

        [Fact]
        public async Task Join_WrongToken_ThrowsUnauthorized()
        {
            var h = new Harness(["Anna"], 1);

            await Assert.ThrowsAsync<UnauthorizedException>(
                () => h.Service.JoinAsync("c-x", Harness.Code, "bogus-token", null));
        }

        [Fact]
        public async Task Join_NotTheHostAndNoToken_ThrowsUnauthorized()
        {
            var h = new Harness(["Anna"], 1);

            await Assert.ThrowsAsync<UnauthorizedException>(
                () => h.Service.JoinAsync("c-x", Harness.Code, null, "someone-else"));
        }

        [Fact]
        public async Task Join_UnknownRoom_ThrowsNotFound()
        {
            var h = new Harness(["Anna"], 1);

            await Assert.ThrowsAsync<NotFoundException>(
                () => h.Service.JoinAsync("c-x", "999999", null, "host-1"));
        }



        [Fact]
        public async Task CancelRoom_ByHost_CancelsLoadedGameAndNotifies()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");

            await h.Service.CancelRoomAsync(Harness.Code, "host-1");

            Assert.Contains("GameCancelled", h.Notifier.Events);
            await h.Rooms.Received(1).SetStatusAsync(
                1, RoomStatus.Cancelled, Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
        }

        [Fact]
        public async Task CancelRoom_ByNonHost_ThrowsForbidden()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();

            await Assert.ThrowsAsync<ForbiddenException>(
                () => h.Service.CancelRoomAsync(Harness.Code, "someone-else"));

            Assert.DoesNotContain("GameCancelled", h.Notifier.Events);
        }

        [Fact]
        public async Task CancelRoom_AfterGameStarted_ThrowsConflict()
        {
            var h = new Harness(["Anna"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.CancelRoomAsync(Harness.Code, "host-1"));

            Assert.DoesNotContain("GameCancelled", h.Notifier.Events);
        }

        [Fact]
        public async Task CancelRoom_UnknownRoom_ThrowsNotFound()
        {
            var h = new Harness(["Anna"], 1);

            await Assert.ThrowsAsync<NotFoundException>(
                () => h.Service.CancelRoomAsync("999999", "host-1"));
        }

        [Fact]
        public async Task CancelRoom_NotLoadedInMemory_UpdatesOnlyTheDatabase()
        {
            var h = new Harness(["Anna"], 1);

            await h.Service.CancelRoomAsync(Harness.Code, "host-1");

            await h.Rooms.Received(1).SetStatusAsync(
                1, RoomStatus.Cancelled, Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
            Assert.Empty(h.Notifier.Events);
        }

        [Fact]
        public async Task CancelRoom_NotLoadedAndNotTheHost_ThrowsForbidden()
        {
            var h = new Harness(["Anna"], 1);

            await Assert.ThrowsAsync<ForbiddenException>(
                () => h.Service.CancelRoomAsync(Harness.Code, "someone-else"));

            await h.Rooms.DidNotReceive().SetStatusAsync(
                Arg.Any<int>(), Arg.Any<RoomStatus>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
        }

        [Fact]
        public async Task CancelRoom_NotLoadedAndNotWaiting_ThrowsConflict()
        {
            var h = new Harness(["Anna"], 1);
            var room = await h.Rooms.GetByJoinCodeAsync(Harness.Code);
            room!.Status = RoomStatus.Finished;

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.CancelRoomAsync(Harness.Code, "host-1"));
        }



        [Fact]
        public async Task Start_ByPlayer_ThrowsForbidden()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");

            await Assert.ThrowsAsync<ForbiddenException>(() => h.Service.StartAsync("c-Anna"));
        }

        [Fact]
        public async Task Start_WithoutPlayers_ThrowsConflict()
        {
            var h = new Harness([], 1);
            await h.JoinHost();

            await Assert.ThrowsAsync<ConflictException>(() => h.Service.StartAsync("c-host"));
        }

        [Fact]
        public async Task Start_QuizWithoutQuestions_ThrowsValidation()
        {
            var h = new Harness(["Anna"], 0);
            await h.JoinHost();

            await Assert.ThrowsAsync<ValidationException>(() => h.Service.StartAsync("c-host"));
        }

        [Fact]
        public async Task Start_Twice_ThrowsConflict()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");
            await h.Service.StartAsync("c-host");

            await Assert.ThrowsAsync<ConflictException>(() => h.Service.StartAsync("c-host"));
        }



        [Fact]
        public async Task FullGame_ScoresRanksAndPersistsResults()
        {
            var h = new Harness(["Anna", "Bob"], 2);
            await h.StartAndOpenFirstQuestionAsync();

            // The payload never contains the answer.
            Assert.Equal(3, h.Notifier.LastQuestion!.Options.Count);

            // Question 0: Anna right, Bob wrong -> everyone answered, ends without waiting for the timer.
            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));
            await h.Service.SubmitAnswerAsync("c-Bob", 0, Harness.Wrong(0));
            await h.Notifier.WaitForAsync("QuestionEnded:0");
            await h.Notifier.WaitForAsync("ScoreUpdated");

            Assert.Equal(Harness.Correct(0), h.Notifier.LastResult!.CorrectOptionId);
            Assert.Equal(1, h.Notifier.LastResult.OptionCounts[Harness.Correct(0)]);
            var anna = h.Notifier.LastScores.Single(e => e.Name == "Anna");
            var bob = h.Notifier.LastScores.Single(e => e.Name == "Bob");
            Assert.Equal(100, anna.Score);
            Assert.Equal(100, anna.PointsGained);
            Assert.Equal(1, anna.Rank);
            Assert.Equal(0, bob.Score);
            Assert.Equal(2, bob.Rank);

            // Question 1: both right.
            h.Time.Advance(h.Options.ReviewDelay);
            await h.Notifier.WaitForAsync("QuestionStarted:1");
            await h.Service.SubmitAnswerAsync("c-Bob", 1, Harness.Correct(1));
            await h.Service.SubmitAnswerAsync("c-Anna", 1, Harness.Correct(1));
            await h.Notifier.WaitForAsync("QuestionEnded:1");
            await h.Notifier.WaitForAsync("ScoreUpdated", 2);

            h.Time.Advance(h.Options.ReviewDelay);
            await h.Notifier.WaitForAsync("GameFinished");

            Assert.Equal(200, h.Notifier.FinalScores.Single(e => e.Name == "Anna").Score);
            Assert.Equal(100, h.Notifier.FinalScores.Single(e => e.Name == "Bob").Score);

            await h.Rooms.Received().SetStatusAsync(1, RoomStatus.InProgress, Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
            await h.Rooms.Received().SaveScoresAsync(1,
                Arg.Is<IReadOnlyDictionary<int, int>>(d => d[1] == 200 && d[2] == 100));
            await h.Rooms.Received().SetStatusAsync(1, RoomStatus.Finished, Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
        }

        [Fact]
        public async Task SlowerCorrectAnswer_ScoresFewerPoints()
        {
            var h = new Harness(["Anna"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            h.Time.Advance(TimeSpan.FromSeconds(5));   // half of the 10 s limit
            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));
            await h.Notifier.WaitForAsync("ScoreUpdated");

            var expected = Score.FromAnswerTime(TimeSpan.FromSeconds(5), 10, 100).Points;
            Assert.Equal(expected, h.Notifier.LastScores.Single().PointsGained);
            Assert.True(expected < 100);
        }

        [Fact]
        public async Task QuestionEndsWhenTimeRunsOut_AndLateAnswersAreRejected()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            h.Time.Advance(TimeSpan.FromSeconds(10));
            await h.Notifier.WaitForAsync("QuestionEnded:0");

            Assert.All(h.Notifier.LastResult!.OptionCounts.Values, count => Assert.Equal(0, count));
            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0)));
        }



        [Fact]
        public async Task SubmitAnswer_Twice_ThrowsConflict()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();
            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Wrong(0)));
        }

        [Fact]
        public async Task SubmitAnswer_CorrectOnCardQuestion_SavesCardStats()
        {
            var h = new Harness(["Anna", "Bob"], 1, withCard: true);
            await h.StartAndOpenFirstQuestionAsync();

            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));

            var meta = h.ReadCardMeta();
            Assert.Equal(3, meta.Get<int>("times_played"));
            Assert.Equal(2, meta.Get<int>("times_correct"));
            Assert.Equal(1, meta.Get<int>("times_wrong"));
            Assert.Equal(h.Time.GetUtcNow().ToString("yyyy-MM-dd"), meta.Get<string>("last_played"));
        }

        [Fact]
        public async Task SubmitAnswer_WrongOnCardQuestion_SavesCardStats()
        {
            var h = new Harness(["Anna", "Bob"], 1, withCard: true);
            await h.StartAndOpenFirstQuestionAsync();

            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Wrong(0));

            var meta = h.ReadCardMeta();
            Assert.Equal(3, meta.Get<int>("times_played"));
            Assert.Equal(1, meta.Get<int>("times_correct"));
            Assert.Equal(2, meta.Get<int>("times_wrong"));
        }

        [Fact]
        public async Task SubmitAnswer_CardDeletedDuringGame_StillAcceptsTheAnswer()
        {
            var h = new Harness(["Anna", "Bob"], 1, withCard: true);
            await h.StartAndOpenFirstQuestionAsync();
            using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(h.DbName).Options))
            {
                db.Cards.Remove(db.Cards.Single());
                db.SaveChanges();
            }

            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Wrong(0)));
        }

        [Fact]
        public async Task SubmitAnswer_InvalidOption_ThrowsValidation()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            await Assert.ThrowsAsync<ValidationException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 0, 9999));
        }

        [Fact]
        public async Task SubmitAnswer_WrongQuestionIndex_ThrowsConflict()
        {
            var h = new Harness(["Anna", "Bob"], 2);
            await h.StartAndOpenFirstQuestionAsync();

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 1, Harness.Correct(1)));
        }

        [Fact]
        public async Task SubmitAnswer_BeforeTheGameStarted_ThrowsConflict()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinPlayer("Anna");

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0)));
        }

        [Fact]
        public async Task SubmitAnswer_ByHost_ThrowsForbidden()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            await Assert.ThrowsAsync<ForbiddenException>(
                () => h.Service.SubmitAnswerAsync("c-host", 0, Harness.Correct(0)));
        }

        [Fact]
        public void LivePayloads_NeverExposeIsCorrect()
        {
            Assert.DoesNotContain(typeof(OptionInfo).GetProperties(), p => p.Name == "IsCorrect");
            Assert.DoesNotContain(typeof(QuestionInfo).GetProperties(), p => p.Name == "IsCorrect");
        }



        [Fact]
        public async Task Reconnect_MidQuestion_ReturnsSnapshotWithoutTheCorrectAnswer()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();
            await h.Service.SubmitAnswerAsync("c-Anna", 0, Harness.Correct(0));

            var snapshot = await h.JoinPlayer("Anna", "c-Anna-2");

            Assert.Equal(GamePhase.QuestionOpen, snapshot.Phase);
            Assert.Equal(0, snapshot.CurrentQuestion!.Index);
            Assert.Equal(Harness.Correct(0), snapshot.MyAnswerOptionId);
            Assert.Null(snapshot.CorrectOptionId);
            Assert.InRange(snapshot.RemainingMs!.Value, 1, 10_000);
        }

        [Fact]
        public async Task Disconnect_DuringGame_KeepsThePlayerAndAllowsReturning()
        {
            var h = new Harness(["Anna", "Bob"], 1);
            await h.StartAndOpenFirstQuestionAsync();

            await h.Service.DisconnectAsync("c-Anna");
            var snapshot = await h.JoinPlayer("Anna", "c-Anna-2");

            Assert.True(snapshot.Me!.Connected);
            await h.Rooms.DidNotReceive().RemoveParticipantAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task Leave_WhileWaiting_RemovesTheParticipant()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");

            await h.Service.LeaveAsync("c-Anna");

            await h.Rooms.Received().RemoveParticipantAsync(1);
            Assert.Contains("PlayerLeft:1", h.Notifier.Events);
        }



        [Fact]
        public async Task Cleanup_RemovesPlayersDisconnectedLongerThanTheGracePeriod()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");
            await h.Service.DisconnectAsync("c-Anna");

            h.Time.Advance(h.Options.DisconnectedPlayerGrace + TimeSpan.FromSeconds(1));
            await h.Service.CleanupAsync();

            await h.Rooms.Received().RemoveParticipantAsync(1);
            Assert.Contains("PlayerLeft:1", h.Notifier.Events);
        }

        [Fact]
        public async Task Cleanup_CancelsRoomEveryoneLeft()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.Service.DisconnectAsync("c-host");

            h.Time.Advance(h.Options.AbandonedGameTimeout + TimeSpan.FromSeconds(1));
            await h.Service.CleanupAsync();

            Assert.Contains("GameCancelled", h.Notifier.Events);
            await h.Rooms.Received().SetStatusAsync(1, RoomStatus.Cancelled, Arg.Any<DateTime?>(), Arg.Any<DateTime?>());
        }

        [Fact]
        public async Task Cleanup_CancelsWaitingRoomThatIsTooOld()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();   // host stays connected, so only the age rule can fire

            h.Time.Advance(h.Options.WaitingRoomMaxAge + TimeSpan.FromSeconds(1));
            await h.Service.CleanupAsync();

            Assert.Contains("GameCancelled", h.Notifier.Events);
        }

        [Fact]
        public async Task Cleanup_LeavesActiveRoomsAlone()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");

            h.Time.Advance(TimeSpan.FromMinutes(1));
            await h.Service.CleanupAsync();

            Assert.DoesNotContain("GameCancelled", h.Notifier.Events);
            await h.Rooms.DidNotReceive().RemoveParticipantAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task Restart_FinishedGame_ResetsTheRoomAndTakesConnectionsOutOfTheGroup()
        {
            var h = new Harness(["Anna"], 1);
            await h.PlayOneQuestionGameToTheEndAsync();

            await h.Service.RestartRoomAsync(Harness.Code, "host-1");

            await h.Rooms.Received(1).ResetRoomAsync(1);
            Assert.Equal(1, h.TimesRemovedFromRoom("c-host"));
            Assert.Equal(1, h.TimesRemovedFromRoom("c-Anna"));
        }

        [Fact]
        public async Task Restart_ByNonHost_ThrowsForbidden()
        {
            var h = new Harness(["Anna"], 1);
            await h.PlayOneQuestionGameToTheEndAsync();

            await Assert.ThrowsAsync<ForbiddenException>(
                () => h.Service.RestartRoomAsync(Harness.Code, "someone-else"));
        }

        [Fact]
        public async Task Restart_GameInProgress_ThrowsConflict()
        {
            var h = new Harness(["Anna"], 1);
            await h.StartAndOpenFirstQuestionAsync();
            h.Room.Status = RoomStatus.InProgress;

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.RestartRoomAsync(Harness.Code, "host-1"));
            await h.Rooms.DidNotReceive().ResetRoomAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task CancelRoom_TakesConnectionsOutOfTheGroup()
        {
            var h = new Harness(["Anna"], 1);
            await h.JoinHost();
            await h.JoinPlayer("Anna");

            await h.Service.CancelRoomAsync(Harness.Code, "host-1");

            Assert.Equal(1, h.TimesRemovedFromRoom("c-host"));
            Assert.Equal(1, h.TimesRemovedFromRoom("c-Anna"));
        }

        [Fact]
        public async Task Cleanup_DroppingAFinishedGame_TakesConnectionsOutOfTheGroup()
        {
            var h = new Harness(["Anna"], 1);
            await h.PlayOneQuestionGameToTheEndAsync();

            h.Time.Advance(h.Options.FinishedRetention + TimeSpan.FromSeconds(1));
            await h.Service.CleanupAsync();

            Assert.Equal(1, h.TimesRemovedFromRoom("c-host"));
            Assert.Equal(1, h.TimesRemovedFromRoom("c-Anna"));
        }

        [Fact]
        public async Task FullGame_RecordsGameMetrics()
        {
            using var metrics = new MetricRecorder();

            var h = new Harness(["Anna", "Bob"], 1);

            await h.PlayOneQuestionGameToTheEndAsync();

            Assert.Equal(
                1L,
                metrics.GetCount("quattrolingo.games.started"));

            Assert.Equal(
                1L,
                metrics.GetCount("quattrolingo.games.completed"));

            Assert.Equal(
                2L,
                metrics.GetCount("quattrolingo.games.answers"));
        }

        [Fact]
        public async Task RemovePlayer_ByHost_WhileWaiting_RemovesParticipant()
        {
            var h = new Harness(["Anna", "Bob"], 1);

            await h.JoinHost();
            await h.JoinPlayer("Anna");
            await h.JoinPlayer("Bob");

            await h.Service.RemovePlayerAsync("c-host", 1);

            await h.Rooms.Received(1).RemoveParticipantAsync(1);

            Assert.Contains("PlayerLeft:1", h.Notifier.Events);
            Assert.Contains("PlayerRemoved:c-Anna", h.Notifier.Events);
            Assert.Contains("RemoveFromRoom:c-Anna", h.Notifier.Events);

            Assert.DoesNotContain("PlayerRemoved:c-Bob", h.Notifier.Events);

            var snapshot = await h.JoinHost("c-host-2");

            Assert.Single(snapshot.Players);
            Assert.Equal("Bob", snapshot.Players.Single().Name);
        }

        [Fact]
        public async Task RemovePlayer_ByNonHost_ThrowsForbidden()
        {
            var h = new Harness(["Anna", "Bob"], 1);

            await h.JoinHost();
            await h.JoinPlayer("Anna");
            await h.JoinPlayer("Bob");

            await Assert.ThrowsAsync<ForbiddenException>(
                () => h.Service.RemovePlayerAsync("c-Anna", 2));

            await h.Rooms.DidNotReceive()
                .RemoveParticipantAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task RemovePlayer_AfterGameStarted_ThrowsConflict()
        {
            var h = new Harness(["Anna", "Bob"], 1);

            await h.StartAndOpenFirstQuestionAsync();

            await Assert.ThrowsAsync<ConflictException>(
                () => h.Service.RemovePlayerAsync("c-host", 1));

            await h.Rooms.DidNotReceive()
                .RemoveParticipantAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task RemovePlayer_UnknownParticipant_ThrowsNotFound()
        {
            var h = new Harness(["Anna"], 1);

            await h.JoinHost();
            await h.JoinPlayer("Anna");

            await Assert.ThrowsAsync<NotFoundException>(
                () => h.Service.RemovePlayerAsync("c-host", 999));

            await h.Rooms.DidNotReceive()
                .RemoveParticipantAsync(Arg.Any<int>());
        }
    }
}
