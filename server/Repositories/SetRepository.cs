using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuattroLingo.Data;
using QuattroLingo.Entities;
using QuattroLingo.Interfaces.Repositories;

namespace QuattroLingo.Repositories
{
    public class SetRepository(AppDbContext db) : ISetRepository
    {
        public Task<List<SetListItem>> GetByUserAsync(string userId) =>
            db.Sets
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .Select(s => new SetListItem(s.Id, s.Name, s.Cards.Count, s.CreatedAt, s.FolderId))
                .ToListAsync();

        public Task<VocabularySet?> GetOwnedWithCardsAsync(string userId, int setId) =>
            db.Sets
                .AsNoTracking()
                .Include(s => s.Cards)
                .FirstOrDefaultAsync(s => s.UserId == userId && s.Id == setId);

        public Task<bool> ExistsForUserAsync(string userId, int setId) =>
            db.Sets.AnyAsync(s => s.UserId == userId && s.Id == setId);

        public Task<List<VocabularyCard>> GetCardsAsync(int setId) =>
            db.Cards
                .AsNoTracking()
                .Where(c => c.SetId == setId)
                .ToListAsync();

        public async Task<VocabularySet> AddAsync(VocabularySet set)
        {
            db.Sets.Add(set);
            await db.SaveChangesAsync();
            return set;
        }

        public async Task<VocabularyCard> AddCardAsync(VocabularyCard card)
        {
            db.Cards.Add(card);
            await db.SaveChangesAsync();
            return card;
        }

        public async Task DeleteSetAsync(int setId)
        {
            var set = await db.Sets.FindAsync(setId);
            if (set is not null)
            {
                db.Sets.Remove(set);
                await db.SaveChangesAsync();
            }
        }

        public async Task DeleteCardAsync(int cardId)
        {
            var card = await db.Cards.FindAsync(cardId);
            if (card is not null)
            {
                db.Cards.Remove(card);
                await db.SaveChangesAsync();
            }
        }

        public async Task<VocabularyCard?> GetCardAsync(int setId, int cardId) =>
            await db.Cards.FirstOrDefaultAsync(c => c.SetId == setId && c.Id == cardId);

        public async Task SetCardMetadataAsync(int cardId, string key, JsonElement value)
        {
            if (db.Database.IsRelational())
            {
                // Writes only this key, so a stat that CardStats records at the same moment is not overwritten.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE "Cards" SET "Meta" = "Meta" || jsonb_build_object({key}::text, {value.GetRawText()}::jsonb)
                    WHERE "Id" = {cardId}
                    """);
                return;
            }

            var card = await db.Cards.FindAsync(cardId);
            if (card is null) return;

            card.Meta.Set(key, value);
            db.Entry(card).Property(c => c.Meta).IsModified = true;
            await db.SaveChangesAsync();
        }
    }
}
