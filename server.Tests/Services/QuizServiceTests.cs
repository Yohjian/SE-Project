using QuattroLingo.DTOs.Request;
using QuattroLingo.Entities;
using QuattroLingo.Exceptions;
using QuattroLingo.Helpers;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Services;

namespace QuattroLingo.Tests.Services
{
    public class QuizServiceTests
    {
        private class FakeQuizRepository : IQuizRepository
        {
            public Task<List<Quiz>> GetPublicAsync() =>
                Task.FromResult(Quizzes.Where(q => q.IsPublic).ToList());

            public readonly List<Quiz> Quizzes = [];
            private int _nextQuizId = 1;

            public Task<List<Quiz>> GetByOwnerIdAsync(string ownerId) =>
                Task.FromResult(Quizzes
                    .Where(q => q.OwnerId == ownerId)
                    .ToList());

            public Task<Quiz?> GetByIdAsync(int id) =>
                Task.FromResult(Quizzes.FirstOrDefault(q => q.Id == id));

            public Task<List<Quiz>> GetCopiesBySourceAsync(string userId, int sourceQuizId) =>
                Task.FromResult(Quizzes
                    .Where(q => q.OwnerId == userId && q.SourceQuizId == sourceQuizId)
                    .OrderBy(q => q.Id)
                    .ToList());

            public Task<bool> HasActiveRoomAsync(int quizId) =>
                Task.FromResult(false);

            public Task<int> CountByOwnerAsync(string ownerId) =>
                Task.FromResult(Quizzes.Count(q => q.OwnerId == ownerId));

            public Task<bool> OwnsAllCardsAsync(string userId, IEnumerable<int> cardIds) =>
                Task.FromResult(true);

            private static void AssignId(object entity, int id) =>
                entity.GetType()
                    .GetProperty("Id")!
                    .GetSetMethod(nonPublic: true)!
                    .Invoke(entity, [id]);

            public Task AddAsync(Quiz quiz)
            {
                AssignId(quiz, _nextQuizId++);
                Quizzes.Add(quiz);
                return Task.CompletedTask;
            }

            public Task UpdateAsync(Quiz quiz) =>
                Task.CompletedTask;

            public Task DeleteAsync(Quiz quiz)
            {
                Quizzes.Remove(quiz);
                return Task.CompletedTask;
            }
        }

        private readonly FakeQuizRepository _repo = new();
        private readonly QuizService _service;

        public QuizServiceTests()
        {
            _service = new QuizService(_repo);
        }

        private static QuestionRequest ValidQuestion()
        {
            return new QuestionRequest(
                "What is apple?",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", true),
                    new AnswerOptionRequest("Šuo", false)
                ]
            );
        }

        [Fact]
        public async Task Update_QuizOwnedBySomeoneElse_ThrowsForbidden()
        {
            var created = await _service.CreateAsync(
                "user-1",
                new CreateQuizRequest(
                    "My Quiz",
                    null,
                    [ValidQuestion()]
                )
            );

            var request = new UpdateQuizRequest(
                "Changed Quiz",
                null,
                [ValidQuestion()]
            );

            await Assert.ThrowsAsync<ForbiddenException>(
                () => _service.UpdateAsync("user-2", created.Id, request)
            );
        }

        [Fact]
        public async Task Delete_QuizOwnedBySomeoneElse_ThrowsForbidden()
        {
            var created = await _service.CreateAsync(
                "user-1",
                new CreateQuizRequest(
                    "My Quiz",
                    null,
                    [ValidQuestion()]
                )
            );

            await Assert.ThrowsAsync<ForbiddenException>(
                () => _service.DeleteAsync("user-2", created.Id)
            );

            Assert.Single(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithNoCorrectAnswer_ThrowsValidation()
        {
            var question = new QuestionRequest(
                "What is apple?",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", false),
                    new AnswerOptionRequest("Šuo", false)
                ]
            );

            var request = new CreateQuizRequest(
                "My Quiz",
                null,
                [question]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithMultipleCorrectAnswers_ThrowsValidation()
        {
            var question = new QuestionRequest(
                "What is apple?",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", true),
                    new AnswerOptionRequest("Šuo", true)
                ]
            );

            var request = new CreateQuizRequest(
                "My Quiz",
                null,
                [question]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithLessThanTwoAnswers_ThrowsValidation()
        {
            var question = new QuestionRequest(
                "What is apple?",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", true)
                ]
            );

            var request = new CreateQuizRequest(
                "My Quiz",
                null,
                [question]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithEmptyText_ThrowsValidation()
        {
            var question = new QuestionRequest(
                "",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", true),
                    new AnswerOptionRequest("Šuo", false)
                ]
            );

            var request = new CreateQuizRequest(
                "My Quiz",
                null,
                [question]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithEmptyAnswer_ThrowsValidation()
        {
            var question = new QuestionRequest(
                "What is apple?",
                30,
                100,
                0,
                [
                    new AnswerOptionRequest("Obuolys", true),
                    new AnswerOptionRequest("", false)
                ]
            );

            var request = new CreateQuizRequest(
                "My Quiz",
                null,
                [question]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Create_QuestionWithExactlyOneCorrectAnswer_Succeeds()
        {
            var request = new CreateQuizRequest(
                "My Quiz",
                "Test quiz",
                [ValidQuestion()]
            );

            var result = await _service.CreateAsync("user-1", request);

            Assert.Equal("My Quiz", result.Title);

            var quiz = Assert.Single(_repo.Quizzes);
            var question = Assert.Single(quiz.Questions);

            Assert.Equal(2, question.AnswerOptions.Count);
            Assert.Single(question.AnswerOptions, a => a.IsCorrect);
        }

        [Fact]
        public async Task Create_QuizWithoutTitle_ThrowsValidation()
        {
            var request = new CreateQuizRequest(
                "",
                null,
                [ValidQuestion()]
            );

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.CreateAsync("user-1", request)
            );

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Update_ValidQuiz_SavesChanges()
        {
            var created = await _service.CreateAsync(
                "user-1",
                new CreateQuizRequest(
                    "Original Quiz",
                    null,
                    [ValidQuestion()]
                )
            );

            var request = new UpdateQuizRequest(
                "Updated Quiz",
                "Updated description",
                [ValidQuestion()]
            );

            var result = await _service.UpdateAsync(
                "user-1",
                created.Id,
                request
            );

            Assert.Equal("Updated Quiz", result.Title);
            Assert.Equal("Updated description", result.Description);

            var savedQuiz = Assert.Single(_repo.Quizzes);
            Assert.Equal("Updated Quiz", savedQuiz.Title);
            Assert.Single(savedQuiz.Questions);
        }

        [Fact]
        public async Task Delete_OwnQuiz_RemovesQuiz()
        {
            var created = await _service.CreateAsync(
                "user-1",
                new CreateQuizRequest(
                    "My Quiz",
                    null,
                    [ValidQuestion()]
                )
            );

            await _service.DeleteAsync("user-1", created.Id);

            Assert.Empty(_repo.Quizzes);
        }

        [Fact]
        public async Task Get_NonexistentQuiz_ThrowsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.GetByIdAsync("user-1", 999)
            );
        }

        [Fact]
        public async Task Create_QuizWithoutQuestions_Succeeds()
        {
            var request = new CreateQuizRequest(
                "Empty Quiz",
                null,
                []
            );

            var result = await _service.CreateAsync("user-1", request);

            Assert.Equal("Empty Quiz", result.Title);
            Assert.Empty(result.Questions);
            Assert.Single(_repo.Quizzes);
        }

        private async Task<int> PublicQuizAsync(string title)
        {
            var created = await _service.CreateAsync(
                "author", new CreateQuizRequest(title, null, [ValidQuestion()]));
            _repo.Quizzes.Single(q => q.Id == created.Id).IsPublic = true;
            return created.Id;
        }

        [Fact]
        public async Task CopyPublicQuiz_ThreeTimes_NumbersTheTitles()
        {
            var id = await PublicQuizAsync("Animals");

            var first = await _service.CopyPublicQuizAsync("user-1", id);
            var second = await _service.CopyPublicQuizAsync("user-1", id);
            var third = await _service.CopyPublicQuizAsync("user-1", id);

            Assert.Equal("Saved - Animals", first.Title);
            Assert.Equal("Saved(1) - Animals", second.Title);
            Assert.Equal("Saved(2) - Animals", third.Title);
        }

        [Fact]
        public async Task CopyPublicQuiz_FourthTime_ThrowsValidation()
        {
            var id = await PublicQuizAsync("Animals");
            for (var i = 0; i < 3; i++) await _service.CopyPublicQuizAsync("user-1", id);

            await Assert.ThrowsAsync<ValidationException>(() => _service.CopyPublicQuizAsync("user-1", id));
        }

        [Fact]
        public async Task CopyPublicQuiz_OfAPublicCopy_IsNamedAfterTheOriginal()
        {
            var id = await PublicQuizAsync("Animals");
            var copy = await _service.CopyPublicQuizAsync("user-2", id);
            _repo.Quizzes.Single(q => q.Id == copy.Id).IsPublic = true;

            var copyOfCopy = await _service.CopyPublicQuizAsync("user-1", copy.Id);

            Assert.Equal("Saved - Animals", copyOfCopy.Title);
        }

        [Fact]
        public async Task CopyPublicQuiz_TitleAtTheLimit_FitsTheLimitAndCanBeSavedUnchanged()
        {
            var id = await PublicQuizAsync(new string('a', Limits.QuizTitleMax));
            for (var i = 0; i < 2; i++) await _service.CopyPublicQuizAsync("user-1", id);

            var copy = await _service.CopyPublicQuizAsync("user-1", id);

            Assert.Equal(Limits.QuizTitleMax, copy.Title.Length);
            Assert.StartsWith("Saved(2) - aaa", copy.Title);
            await _service.UpdateAsync(
                "user-1", copy.Id, new UpdateQuizRequest(copy.Title, null, [ValidQuestion()]));
        }

        [Fact]
        public async Task CopyPublicQuiz_LongTitle_DoesNotSplitACharacterAtTheCut()
        {
            var cut = Limits.QuizTitleMax - "Saved - ".Length;
            var id = await PublicQuizAsync(new string('a', cut - 1) + "😀");

            var copy = await _service.CopyPublicQuizAsync("user-1", id);

            Assert.False(char.IsHighSurrogate(copy.Title[^1]));
            Assert.True(copy.Title.Length <= Limits.QuizTitleMax);
        }



        [Fact]
        public async Task GetMyQuizzes_UserWithQuizzes_ReturnsOnlyThatUsersQuizzes()
        {
            await _service.CreateAsync("user-1", new CreateQuizRequest("Quiz A", null, [ValidQuestion()]));
            await _service.CreateAsync("user-1", new CreateQuizRequest("Quiz B", null, [ValidQuestion()]));
            await _service.CreateAsync("user-2", new CreateQuizRequest("Other", null, [ValidQuestion()]));

            var result = await _service.GetMyQuizzesAsync("user-1");

            Assert.Equal(2, result.Count);
            Assert.DoesNotContain(result, q => q.Title == "Other");
        }

        [Fact]
        public async Task GetMyQuizzes_UserWithNoQuizzes_ReturnsEmptyList()
        {
            var result = await _service.GetMyQuizzesAsync("nobody");

            Assert.Empty(result);
        }



        [Fact]
        public async Task GetPublicQuizzes_ReturnsOnlyPublicQuizzes()
        {
            var publicId = await PublicQuizAsync("Public One");
            await _service.CreateAsync("user-1", new CreateQuizRequest("Private One", null, [ValidQuestion()]));

            var result = await _service.GetPublicQuizzesAsync();

            var quiz = Assert.Single(result);
            Assert.Equal(publicId, quiz.Id);
        }

        [Fact]
        public async Task GetPublicQuizzes_NonePublic_ReturnsEmptyList()
        {
            await _service.CreateAsync("user-1", new CreateQuizRequest("Private", null, [ValidQuestion()]));

            var result = await _service.GetPublicQuizzesAsync();

            Assert.Empty(result);
        }



        [Fact]
        public async Task GetPublicQuizById_PublicQuiz_ReturnsQuiz()
        {
            var id = await PublicQuizAsync("Public Quiz");

            var result = await _service.GetPublicQuizByIdAsync(id);

            Assert.Equal(id, result.Id);
            Assert.Equal("Public Quiz", result.Title);
        }

        [Fact]
        public async Task GetPublicQuizById_PrivateQuiz_ThrowsNotFound()
        {
            var created = await _service.CreateAsync(
                "user-1", new CreateQuizRequest("Private Quiz", null, [ValidQuestion()]));

            await Assert.ThrowsAsync<NotFoundException>(() =>
                _service.GetPublicQuizByIdAsync(created.Id));
        }

        [Fact]
        public async Task GetPublicQuizById_NonexistentQuiz_ThrowsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(() =>
                _service.GetPublicQuizByIdAsync(999));
        }



        [Fact]
        public async Task GetById_OwnQuiz_ReturnsQuiz()
        {
            var created = await _service.CreateAsync(
                "user-1", new CreateQuizRequest("My Quiz", null, [ValidQuestion()]));

            var result = await _service.GetByIdAsync("user-1", created.Id);

            Assert.Equal(created.Id, result.Id);
            Assert.Equal("My Quiz", result.Title);
        }

        [Fact]
        public async Task GetById_SomeoneElsesQuiz_ThrowsForbidden()
        {
            var created = await _service.CreateAsync(
                "user-1", new CreateQuizRequest("Not Mine", null, [ValidQuestion()]));

            await Assert.ThrowsAsync<ForbiddenException>(() =>
                _service.GetByIdAsync("user-2", created.Id));
        }



        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task UpdateVisibility_OwnQuiz_SetsToRequestedVisibility(bool isPublic)
        {
            var created = await _service.CreateAsync(
                "user-1", new CreateQuizRequest("Quiz", null, [ValidQuestion()]));

            var result = await _service.UpdateVisibilityAsync("user-1", created.Id, isPublic);

            Assert.Equal(isPublic, result.IsPublic);
        }

        [Fact]
        public async Task UpdateVisibility_SomeoneElsesQuiz_ThrowsForbidden()
        {
            var created = await _service.CreateAsync(
                "user-1", new CreateQuizRequest("Quiz", null, [ValidQuestion()]));

            await Assert.ThrowsAsync<ForbiddenException>(() =>
                _service.UpdateVisibilityAsync("user-2", created.Id, true));
        }

        [Fact]
        public async Task UpdateVisibility_NonexistentQuiz_ThrowsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(() =>
                _service.UpdateVisibilityAsync("user-1", 999, true));
        }
    }
}
