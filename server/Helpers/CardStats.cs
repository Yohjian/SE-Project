using Microsoft.EntityFrameworkCore;
using QuattroLingo.Data;

namespace QuattroLingo.Helpers
{
    public static class CardStats
    {
        public static readonly IReadOnlySet<string> CounterKeys =
            new HashSet<string> { "times_played", "times_correct", "times_wrong" };

        public static async Task RecordAnswerAsync(AppDbContext db, int cardId, bool isCorrect, DateTimeOffset at)
        {
            var counter = isCorrect ? "times_correct" : "times_wrong";
            var day = at.UtcDateTime.ToString("yyyy-MM-dd");

            if (db.Database.IsRelational())
            {
                // One UPDATE, so Postgres's row lock keeps concurrent answers from losing increments.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE "Cards" SET "Meta" = "Meta" || jsonb_build_object(
                        'times_played', COALESCE(("Meta"->>'times_played')::int, 0) + 1,
                        {counter}::text, COALESCE(("Meta"->>{counter}::text)::int, 0) + 1,
                        'last_played', {day}::text)
                    WHERE "Id" = {cardId}
                    """);
                return;
            }

            var card = await db.Cards.FindAsync(cardId);
            if (card is null) return;

            card.Meta.Set(counter, card.Meta.GetOrDefault(counter, 0) + 1);
            card.Meta.Set("times_played", card.Meta.GetOrDefault("times_played", 0) + 1);
            card.Meta.Set("last_played", day);

            // Meta is changed in place, which EF change tracking cannot see.
            db.Entry(card).Property(c => c.Meta).IsModified = true;
            await db.SaveChangesAsync();
        }
    }
}
