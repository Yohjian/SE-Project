using Microsoft.EntityFrameworkCore;
using QuattroLingo.Data;
using QuattroLingo.Entities;
using QuattroLingo.Helpers;
using QuattroLingo.Models;

namespace QuattroLingo.Tests.Helpers
{
    public class CardStatsTests : IDisposable
    {
        private static readonly DateTimeOffset At = new(2026, 3, 14, 23, 30, 0, TimeSpan.FromHours(-5));

        private readonly AppDbContext _db = TestDb.Create();

        public void Dispose() => _db.Dispose();

        private async Task<int> AddCardAsync(Action<Metadata>? meta = null)
        {
            var card = new VocabularyCard { Term = "labas", Definition = "hello", SetId = 1 };
            meta?.Invoke(card.Meta);
            _db.Cards.Add(card);
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
            return card.Id;
        }

        private async Task<Metadata> ReadMetaAsync(int cardId) =>
            (await _db.Cards.AsNoTracking().SingleAsync(c => c.Id == cardId)).Meta;

        [Fact]
        public async Task RecordAnswer_CorrectOnFreshCard_StartsTheCounters()
        {
            var cardId = await AddCardAsync();

            await CardStats.RecordAnswerAsync(_db, cardId, isCorrect: true, At);

            var meta = await ReadMetaAsync(cardId);
            Assert.Equal(1, meta.Get<int>("times_played"));
            Assert.Equal(1, meta.Get<int>("times_correct"));
            Assert.False(meta.ContainsKey("times_wrong"));
            Assert.Equal("2026-03-15", meta.Get<string>("last_played"));
        }

        [Fact]
        public async Task RecordAnswer_Wrong_AddsToExistingCountersAndKeepsOtherKeys()
        {
            var cardId = await AddCardAsync(m =>
            {
                m.Set("times_played", 4);
                m.Set("times_correct", 3);
                m.Set("times_wrong", 1);
                m.Set("note", "tricky");
            });

            await CardStats.RecordAnswerAsync(_db, cardId, isCorrect: false, At);

            var meta = await ReadMetaAsync(cardId);
            Assert.Equal(5, meta.Get<int>("times_played"));
            Assert.Equal(3, meta.Get<int>("times_correct"));
            Assert.Equal(2, meta.Get<int>("times_wrong"));
            Assert.Equal("tricky", meta.Get<string>("note"));
        }

        [Fact]
        public async Task RecordAnswer_UnknownCard_DoesNothing()
        {
            await CardStats.RecordAnswerAsync(_db, 999, isCorrect: true, At);

            Assert.Empty(_db.Cards);
        }
    }
}
