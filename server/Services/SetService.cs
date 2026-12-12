using System.Text.Json;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Entities;
using QuattroLingo.Enums;
using QuattroLingo.Exceptions;
using QuattroLingo.Helpers;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Services
{
    public class SetService(ISetRepository sets) : ISetService
    {
        private const string SetNotFound = "Set not found.";
        private const string FolderNotFound = "Folder not found.";
        private const int FolderNameMax = 100;

        public async Task<List<SetSummary>> GetAllAsync(string userId)
        {
            var items = await sets.GetByUserAsync(userId);
            return items
                .Select(i => new SetSummary(i.Id, i.Name, i.CardCount, i.CreatedAt, i.FolderId))
                .ToList();
        }

        public async Task<SetSummary> CreateAsync(
            string userId,
            string name,
            int folderId)
        {

            Limits.EnsureMaxLength(name, Limits.SetNameMax, "Set name");

            if ((await sets.GetByUserAsync(userId)).Count >= Limits.SetsPerUser)
                throw new ValidationException($"You can have at most {Limits.SetsPerUser} sets.");
            await EnsureFolderOwnedAsync(userId, folderId);

            var set = await sets.AddAsync(new VocabularySet
            {
                UserId = userId,
                Name = name,
                CreatedAt = DateTime.UtcNow,
                FolderId = folderId,
                Cards = []
            });

            return new SetSummary(
                set.Id,
                set.Name,
                0,
                set.CreatedAt,
                set.FolderId);
        }

        public async Task<CardResponse> AddCardAsync(string userId, int setId, string term, string definition, Dictionary<string, JsonElement>? metadata = null)
        {
            await EnsureOwnedAsync(userId, setId);

            var existing = await sets.GetCardsAsync(setId);

            Limits.EnsureMaxLength(term, Limits.CardTextMax, "Term");
            Limits.EnsureMaxLength(definition, Limits.CardTextMax, "Definition");

            if (existing.Count >= Limits.CardsPerSet)
                throw new ValidationException($"A set can have at most {Limits.CardsPerSet} cards.");

            if (existing.Any(c => string.Equals(c.Term, term, StringComparison.OrdinalIgnoreCase)))
                throw new ValidationException($"A card with the term \"{term}\" already exists in this set.");

            var card = new VocabularyCard { Term = term, Definition = definition, SetId = setId };

            if (metadata is not null)
                foreach (var (key, value) in metadata)
                {
                    EnsureValidMetadata(key, value);
                    card.Meta.Set(key, value);
                }

            var saved = await sets.AddCardAsync(card);
            return new CardResponse(saved.Id, saved.Term, saved.Definition, saved.Meta.ToSerializable());
        }

        public async Task<List<CardResponse>> GetCardsAsync(string userId, int setId)
        {
            await EnsureOwnedAsync(userId, setId);
            var cards = await sets.GetCardsAsync(setId);

            return cards.Select(c => new CardResponse(c.Id, c.Term, c.Definition, c.Meta.ToSerializable())).ToList();
        }

        public async Task SetCardMetadataAsync(string userId, int setId, int cardId, string key, JsonElement value)
        {
            await EnsureOwnedAsync(userId, setId);
            var card = await sets.GetCardAsync(setId, cardId)
                ?? throw new NotFoundException("Card not found.");
            EnsureValidMetadata(key, value);
            await sets.SetCardMetadataAsync(card.Id, key, value);
        }

        private static void EnsureValidMetadata(string key, JsonElement value)
        {
            if (CardStats.CounterKeys.Contains(key)
                && !(value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count) && count >= 0))
            {
                throw new ValidationException($"{key} must be a whole number of 0 or more.");
            }
        }

        public async Task<DownloadFile> DownloadSetAsync(string userId, int setId, FileType ft)
        {
            VocabularySet set = await sets.GetOwnedWithCardsAsync(userId, setId)
                ?? throw new NotFoundException(SetNotFound);

            return ft switch
            {
                FileType.Json => new DownloadFile(await ExportHelper.ToJsonStreamAsync(set), "application/json", $"{set.Name}.json"),
                FileType.Csv => new DownloadFile(await ExportHelper.ToCsvStreamAsync(set), "text/csv", $"{set.Name}.csv"),
                _ => throw new UnsupportedFileTypeException($"Download of filetype {ft} not supported.")
            };
        }

        public async Task DeleteSetAsync(string userId, int setId)
        {
            await EnsureOwnedAsync(userId, setId);
            await sets.DeleteSetAsync(setId);
        }

        public async Task DeleteCardAsync(string userId, int setId, int cardId)
        {
            await EnsureOwnedAsync(userId, setId);
            var cards = await sets.GetCardsAsync(setId);
            if (cards.All(c => c.Id != cardId))
                throw new NotFoundException("Card not found.");
            await sets.DeleteCardAsync(cardId);
        }

        public async Task<List<FolderResponse>> GetFoldersAsync(string userId) =>
            (await sets.GetFoldersAsync(userId))
                .Select(f => new FolderResponse(f.Id, f.Name))
                .ToList();

        public async Task<FolderResponse> CreateFolderAsync(string userId, string? name)
        {
            var validName = ValidateFolderName(name);
            await EnsureFolderNameFreeAsync(userId, validName);

            var folder = await sets.AddFolderAsync(new SetFolder { Name = validName, UserId = userId });
            return new FolderResponse(folder.Id, folder.Name);
        }

        public async Task<FolderResponse> RenameFolderAsync(string userId, int folderId, string? name)
        {
            await EnsureFolderOwnedAsync(userId, folderId);
            var validName = ValidateFolderName(name);
            await EnsureFolderNameFreeAsync(userId, validName, folderId);

            await sets.RenameFolderAsync(folderId, validName);
            return new FolderResponse(folderId, validName);
        }

        public async Task DeleteFolderAsync(string userId, int folderId)
        {
            await EnsureFolderOwnedAsync(userId, folderId);
            await sets.DeleteFolderAsync(folderId);
        }

        public async Task MoveSetAsync(string userId, int setId, int? folderId)
        {
            await EnsureOwnedAsync(userId, setId);
            if (folderId.HasValue)
                await EnsureFolderOwnedAsync(userId, folderId.Value);

            await sets.MoveSetAsync(setId, folderId);
        }

        private static string ValidateFolderName(string? value)
        {
            var name = value?.Trim() ?? "";

            if (name.Length == 0 || name.Length > FolderNameMax)
                throw new ValidationException($"Folder name must contain 1 to {FolderNameMax} characters.");

            if (string.Equals(name, "Basic", StringComparison.OrdinalIgnoreCase))
                throw new ValidationException("Basic is a reserved folder name.");

            return name;
        }

        private async Task EnsureFolderNameFreeAsync(string userId, string name, int? excludeFolderId = null)
        {
            if (await sets.FolderNameTakenAsync(userId, name, excludeFolderId))
                throw new ValidationException("A folder with this name already exists.");
        }

        private async Task EnsureOwnedAsync(string userId, int setId)
        {
            if (!await sets.ExistsForUserAsync(userId, setId))
                throw new NotFoundException(SetNotFound);
        }

        private async Task EnsureFolderOwnedAsync(string userId, int folderId)
        {
            if (!await sets.FolderExistsForUserAsync(userId, folderId))
                throw new NotFoundException(FolderNotFound);
        }
    }
}
