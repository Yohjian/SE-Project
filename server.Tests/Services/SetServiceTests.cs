using System.Text.Json;
using QuattroLingo.Entities;
using QuattroLingo.Enums;
using QuattroLingo.Exceptions;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Repositories;
using QuattroLingo.Services;


namespace QuattroLingo.Tests.Services
{
    public class SetServiceTests
    {
        private class FakeSetRepository : ISetRepository
        {
            public readonly List<VocabularySet> Sets = [];
            public readonly List<VocabularyCard> Cards = [];
            public readonly List<SetFolder> Folders = [];
            private int _nextSetId = 1;
            private int _nextCardId = 1;

            public Task<List<SetListItem>> GetByUserAsync(string userId) =>
                Task.FromResult(Sets
                    .Where(s => s.UserId == userId)
                    .Select(s => new SetListItem(s.Id, s.Name, Cards.Count(c => c.SetId == s.Id), s.CreatedAt))
                    .ToList());

            public Task<int> CountByUserAsync(string userId) =>
                Task.FromResult(Sets.Count(s => s.UserId == userId));

            public Task<VocabularySet?> GetOwnedWithCardsAsync(string userId, int setId)
            {
                var set = Sets.FirstOrDefault(s => s.UserId == userId && s.Id == setId);
                if (set is not null)
                    set.Cards = Cards.Where(c => c.SetId == setId).ToList();
                return Task.FromResult(set);
            }

            public Task<bool> ExistsForUserAsync(string userId, int setId) =>
                Task.FromResult(Sets.Any(s => s.UserId == userId && s.Id == setId));

            public Task<List<VocabularyCard>> GetCardsAsync(int setId) =>
                Task.FromResult(Cards.Where(c => c.SetId == setId).ToList());

            private static void AssignId(object entity, int id) =>
                entity.GetType().GetProperty("Id")!.GetSetMethod(nonPublic: true)!.Invoke(entity, [id]);

            public Task<VocabularySet> AddAsync(VocabularySet set)
            {
                AssignId(set, _nextSetId++);
                Sets.Add(set);
                return Task.FromResult(set);
            }

            public Task<VocabularyCard> AddCardAsync(VocabularyCard card)
            {
                AssignId(card, _nextCardId++);
                Cards.Add(card);
                return Task.FromResult(card);
            }

            public Task DeleteSetAsync(int setId)
            {
                Sets.RemoveAll(s => s.Id == setId);
                Cards.RemoveAll(c => c.SetId == setId);
                return Task.CompletedTask;
            }

            public Task DeleteCardAsync(int cardId)
            {
                Cards.RemoveAll(c => c.Id == cardId);
                return Task.CompletedTask;
            }

            public Task<VocabularyCard?> GetCardAsync(int setId, int cardId) =>
                Task.FromResult(Cards.FirstOrDefault(c => c.SetId == setId && c.Id == cardId));

            public Task SetCardMetadataAsync(int cardId, string key, JsonElement value)
            {
                Cards.Single(c => c.Id == cardId).Meta.Set(key, value);
                return Task.CompletedTask;
            }

            public Task<List<SetFolder>> GetFoldersAsync(string userId) =>
                Task.FromResult(Folders.Where(f => f.UserId == userId).OrderBy(f => f.Name).ToList());

            public Task<bool> FolderExistsForUserAsync(string userId, int folderId) =>
                Task.FromResult(Folders.Any(f => f.Id == folderId && f.UserId == userId));

            public Task<bool> FolderNameTakenAsync(string userId, string name, int? excludeFolderId = null) =>
                Task.FromResult(Folders.Any(f =>
                    f.UserId == userId && f.Id != excludeFolderId &&
                    string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)));

            public Task<SetFolder> AddFolderAsync(SetFolder folder)
            {
                folder.Id = Folders.Count == 0 ? 1 : Folders.Max(f => f.Id) + 1;
                Folders.Add(folder);
                return Task.FromResult(folder);
            }

            public Task RenameFolderAsync(int folderId, string name)
            {
                Folders.Single(f => f.Id == folderId).Name = name;
                return Task.CompletedTask;
            }

            public Task DeleteFolderAsync(int folderId)
            {
                Folders.RemoveAll(f => f.Id == folderId);
                var setIds = Sets.Where(s => s.FolderId == folderId).Select(s => s.Id).ToHashSet();
                Sets.RemoveAll(s => setIds.Contains(s.Id));
                Cards.RemoveAll(c => setIds.Contains(c.SetId));
                return Task.CompletedTask;
            }

            public Task MoveSetAsync(int setId, int folderId)
            {
                Sets.Single(s => s.Id == setId).FolderId = folderId;
                return Task.CompletedTask;
            }

        }

        private readonly FakeSetRepository _repo = new();
        private readonly SetService _service;

        public SetServiceTests()
        {
            _repo.Folders.Add(new SetFolder { Id = 1, UserId = "user-1", Name = "Folder" });
            _repo.Folders.Add(new SetFolder { Id = 2, UserId = "user-2", Name = "Folder" });

            _service = new SetService(_repo);
        }

        [Fact]
        public async Task Create_SavesSetForUser_AndReturnsSummaryWithZeroCards()
        {
            var summary = await _service.CreateAsync("user-1", "Animals", 1);

            Assert.Equal("Animals", summary.Name);
            Assert.Equal(0, summary.CardCount);
            var saved = Assert.Single(_repo.Sets);
            Assert.Equal("user-1", saved.UserId);
        }

        [Fact]
        public async Task GetAll_ReturnsOnlyTheUsersOwnSets_WithCardCounts()
        {
            var mine = await _service.CreateAsync("user-1", "Mine", 1);
            await _service.CreateAsync("user-2", "Theirs", 2);
            await _service.AddCardAsync("user-1", mine.Id, "cat", "kat");
            await _service.AddCardAsync("user-1", mine.Id, "dog", "šuo");

            var result = await _service.GetAllAsync("user-1");

            var only = Assert.Single(result);
            Assert.Equal("Mine", only.Name);
            Assert.Equal(2, only.CardCount);
        }

        [Fact]
        public async Task GetCards_OwnSet_ReturnsItsCards()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            await _service.AddCardAsync("user-1", set.Id, "cat", "kat");

            var cards = await _service.GetCardsAsync("user-1", set.Id);

            var card = Assert.Single(cards);
            Assert.Equal("cat", card.Term);
        }

        [Fact]
        public async Task GetCards_MissingSet_ThrowsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _service.GetCardsAsync("user-1", 999));
        }

        [Fact]
        public async Task AddCard_ToOwnSet_SavesCardAndReturnsIt()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            var card = await _service.AddCardAsync("user-1", set.Id, "cat", "kat");

            Assert.Equal("cat", card.Term);
            Assert.Equal("kat", card.Definition);
            Assert.Single(_repo.Cards);
        }

        [Fact]
        public async Task AddCard_ToSomeoneElsesSet_ThrowsNotFound_AndSavesNothing()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.AddCardAsync("user-2", set.Id, "cat", "kat"));

            Assert.Empty(_repo.Cards);
        }

        [Fact]
        public async Task GetCards_SomeoneElsesSet_ThrowsNotFound()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<NotFoundException>(() => _service.GetCardsAsync("user-2", set.Id));
        }



        private static async Task<string> ReadAllAsync(Stream stream)
        {
            using var reader = new StreamReader(stream); // also strips the UTF-8 BOM
            return await reader.ReadToEndAsync();
        }

        [Fact]
        public async Task DownloadJson_OwnSet_ReturnsNameAndAllCards()
        {
            var set = await _service.CreateAsync("user-1", "Animals", 1);
            await _service.AddCardAsync("user-1", set.Id, "cat", "kat");
            await _service.AddCardAsync("user-1", set.Id, "dog", "šuo");

            var (stream, mime, filename) = await _service.DownloadSetAsync("user-1", set.Id, FileType.Json);

            Assert.Equal("application/json", mime);
            Assert.Equal("Animals.json", filename);

            using var doc = JsonDocument.Parse(await ReadAllAsync(stream));
            var root = doc.RootElement;
            Assert.Equal("Animals", root.GetProperty("name").GetString());

            var cards = root.GetProperty("cards").EnumerateArray().ToList();
            Assert.Equal(2, cards.Count);
            Assert.Equal("cat", cards[0].GetProperty("term").GetString());
            Assert.Equal("kat", cards[0].GetProperty("definition").GetString());
            Assert.Equal("šuo", cards[1].GetProperty("definition").GetString());
        }

        [Fact]
        public async Task DownloadCsv_OwnSet_WritesHeaderAndOneRowPerCard()
        {
            var set = await _service.CreateAsync("user-1", "Animals", 1);
            await _service.AddCardAsync("user-1", set.Id, "cat", "kat");
            await _service.AddCardAsync("user-1", set.Id, "dog", "šuo");

            var (stream, mime, filename) = await _service.DownloadSetAsync("user-1", set.Id, FileType.Csv);

            Assert.Equal("text/csv", mime);
            Assert.Equal("Animals.csv", filename);

            var lines = (await ReadAllAsync(stream))
                .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(["Term,Definition", "\"cat\",\"kat\"", "\"dog\",\"šuo\""], lines);
        }

        [Fact]
        public async Task DownloadCsv_EscapesQuotesCommasAndNewlines()
        {
            var set = await _service.CreateAsync("user-1", "Tricky", 1);
            await _service.AddCardAsync("user-1", set.Id, "say \"hi\", ok", "line one\nline two");

            var (stream, _, _) = await _service.DownloadSetAsync("user-1", set.Id, FileType.Csv);
            var csv = await ReadAllAsync(stream);

            // Quotes are doubled; the comma and newline stay inside the quoted field.
            Assert.Contains("\"say \"\"hi\"\", ok\",\"line one\nline two\"", csv);
        }

        [Fact]
        public async Task Download_SetOwnedBySomeoneElse_ThrowsNotFound()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.DownloadSetAsync("user-2", set.Id, FileType.Json));
        }

        [Fact]
        public async Task Download_MissingSet_ThrowsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.DownloadSetAsync("user-1", 999, FileType.Csv));
        }

        [Fact]
        public async Task Download_UnknownFileType_ThrowsUnsupportedFileType()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<UnsupportedFileTypeException>(
                () => _service.DownloadSetAsync("user-1", set.Id, (FileType)99));

        }



        [Fact]
        public async Task DeleteSet_OwnSet_RemovesSetAndItsCards()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            await _service.AddCardAsync("user-1", set.Id, "cat", "kat");

            await _service.DeleteSetAsync("user-1", set.Id);

            Assert.Empty(_repo.Sets);
            Assert.Empty(_repo.Cards);
        }

        [Fact]
        public async Task DeleteSet_SomeoneElsesSet_ThrowsNotFound_AndKeepsIt()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<NotFoundException>(() => _service.DeleteSetAsync("user-2", set.Id));

            Assert.Single(_repo.Sets);
        }

        [Fact]
        public async Task DeleteCard_OwnCard_RemovesOnlyThatCard()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            var cat = await _service.AddCardAsync("user-1", set.Id, "cat", "kat");
            await _service.AddCardAsync("user-1", set.Id, "dog", "šuo");

            await _service.DeleteCardAsync("user-1", set.Id, cat.Id);

            var left = Assert.Single(_repo.Cards);
            Assert.Equal("dog", left.Term);
        }

        [Fact]
        public async Task DeleteCard_InSomeoneElsesSet_ThrowsNotFound()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            var card = await _service.AddCardAsync("user-1", set.Id, "cat", "kat");

            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.DeleteCardAsync("user-2", set.Id, card.Id));

            Assert.Single(_repo.Cards);
        }

        [Fact]
        public async Task DeleteCard_FromADifferentSet_ThrowsNotFound()
        {
            var mine = await _service.CreateAsync("user-1", "Mine", 1);
            var other = await _service.CreateAsync("user-1", "Other", 1);
            var card = await _service.AddCardAsync("user-1", other.Id, "cat", "kat");

            // Card exists, but not in the set given in the URL
            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.DeleteCardAsync("user-1", mine.Id, card.Id));

            Assert.Single(_repo.Cards);
        }



        [Fact]
        public async Task AddCard_DuplicateTerm_IgnoringCase_ThrowsValidation()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            await _service.AddCardAsync("user-1", set.Id, "cat", "kat");

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.AddCardAsync("user-1", set.Id, "Cat", "katė"));

            Assert.Single(_repo.Cards);
        }

        [Fact]
        public async Task AddCard_SameTermInDifferentSets_IsAllowed()
        {
            var a = await _service.CreateAsync("user-1", "A", 1);
            var b = await _service.CreateAsync("user-1", "B", 1);

            await _service.AddCardAsync("user-1", a.Id, "cat", "kat");
            await _service.AddCardAsync("user-1", b.Id, "cat", "kat");

            Assert.Equal(2, _repo.Cards.Count);
        }

        private static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement.Clone();

        private async Task<(int SetId, int CardId)> CardAsync()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);
            var card = await _service.AddCardAsync("user-1", set.Id, "cat", "kat");
            return (set.Id, card.Id);
        }

        [Fact]
        public async Task AddCard_WithMetadata_StoresIt()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await _service.AddCardAsync("user-1", set.Id, "cat", "kat",
                new() { ["note"] = Json("\"tricky\""), ["times_played"] = Json("3") });

            var meta = Assert.Single(_repo.Cards).Meta;
            Assert.Equal("tricky", meta.Get<string>("note"));
            Assert.Equal(3, meta.Get<int>("times_played"));
        }

        [Theory]
        [InlineData("note", "\"abc\"")]
        [InlineData("level", "2.5")]
        [InlineData("difficult", "true")]
        [InlineData("last_played", "\"yesterday\"")]
        [InlineData("times_played", "0")]
        [InlineData("times_correct", "12")]
        [InlineData("times_wrong", "2147483647")]
        public async Task SetCardMetadata_AllowedValue_IsStored(string key, string json)
        {
            var (setId, cardId) = await CardAsync();

            await _service.SetCardMetadataAsync("user-1", setId, cardId, key, Json(json));

            Assert.Equal(json, _repo.Cards.Single().Meta.Get<JsonElement>(key).GetRawText());
        }

        [Theory]
        [InlineData("times_played", "\"abc\"")]
        [InlineData("times_played", "2.5")]
        [InlineData("times_correct", "-1")]
        [InlineData("times_correct", "true")]
        [InlineData("times_wrong", "null")]
        [InlineData("times_wrong", "\"5\"")]
        [InlineData("times_played", "2147483648")]
        public async Task SetCardMetadata_CounterThatIsNotANonNegativeWholeNumber_ThrowsValidation(string key, string json)
        {
            var (setId, cardId) = await CardAsync();
            await _service.SetCardMetadataAsync("user-1", setId, cardId, key, Json("4"));

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.SetCardMetadataAsync("user-1", setId, cardId, key, Json(json)));

            Assert.Equal(4, _repo.Cards.Single().Meta.Get<int>(key));
        }

        [Fact]
        public async Task SetCardMetadata_ChangingOneKey_KeepsTheOtherKeys()
        {
            var (setId, cardId) = await CardAsync();
            await _service.SetCardMetadataAsync("user-1", setId, cardId, "note", Json("\"tricky\""));
            await _service.SetCardMetadataAsync("user-1", setId, cardId, "times_played", Json("7"));

            await _service.SetCardMetadataAsync("user-1", setId, cardId, "note", Json("\"easy now\""));

            var meta = _repo.Cards.Single().Meta;
            Assert.Equal("easy now", meta.Get<string>("note"));
            Assert.Equal(7, meta.Get<int>("times_played"));
        }

        [Fact]
        public async Task SetCardMetadata_UnknownCard_ThrowsNotFound()
        {
            var (setId, _) = await CardAsync();

            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.SetCardMetadataAsync("user-1", setId, 999, "note", Json("\"x\"")));
        }

        [Fact]
        public async Task SetCardMetadata_SetOwnedBySomeoneElse_ThrowsNotFound()
        {
            var (setId, cardId) = await CardAsync();

            await Assert.ThrowsAsync<NotFoundException>(
                () => _service.SetCardMetadataAsync("user-2", setId, cardId, "note", Json("\"x\"")));
        }

        [Fact]
        public async Task AddCard_WithInvalidCounter_ThrowsValidationAndSavesNothing()
        {
            var set = await _service.CreateAsync("user-1", "Mine", 1);

            await Assert.ThrowsAsync<ValidationException>(() => _service.AddCardAsync("user-1", set.Id, "cat", "kat",
                new() { ["note"] = Json("\"ok\""), ["times_wrong"] = Json("\"abc\"") }));

            Assert.Empty(_repo.Cards);
        }
    }
}
