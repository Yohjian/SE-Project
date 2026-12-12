using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuattroLingo.Data;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Entities;
using QuattroLingo.Enums;
using QuattroLingo.Exceptions;
using QuattroLingo.Helpers;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Services
{
    public class SetService(ISetRepository sets, AppDbContext db) : ISetService
    {
        private const string SetNotFound = "Set not found.";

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
            var folderExists = await db.SetFolders.AnyAsync(f =>
                f.Id == folderId && f.UserId == userId);

            if (!folderExists)
                throw new NotFoundException("Folder not found.");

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
            card.Meta.Set(key, value);
            await sets.UpdateCardAsync(card);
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

        private async Task EnsureOwnedAsync(string userId, int setId)
        {
            if (!await sets.ExistsForUserAsync(userId, setId))
                throw new NotFoundException(SetNotFound);
        }
    }
}
