
using System.Diagnostics.Metrics;
using QuattroLingo.Helpers;

namespace QuattroLingo.Tests.Helpers
{
    public class GameMetricsTests
    {
        [Theory]
        [InlineData("quattrolingo.games.started")]
        [InlineData("quattrolingo.games.completed")]
        [InlineData("quattrolingo.games.answers")]
        [InlineData("quattrolingo.practice.answers")]
        public void Add_ValidCounter_RecordsMeasurement(string metricName)
        {
            long recorded = 0;
            var threadId = Environment.CurrentManagedThreadId;

            using var listener = new MeterListener();

            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == GameMetrics.MeterName &&
                    instrument.Name == metricName)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            };

            listener.SetMeasurementEventCallback<long>(
                (instrument, measurement, tags, state) =>
                {
                    if (Environment.CurrentManagedThreadId == threadId)
                    {
                        recorded += measurement;
                    }
                });

            listener.Start();

            var counter = metricName switch
            {
                "quattrolingo.games.started" => GameMetrics.GamesStarted,
                "quattrolingo.games.completed" => GameMetrics.GamesCompleted,
                "quattrolingo.games.answers" => GameMetrics.GameAnswers,
                "quattrolingo.practice.answers" => GameMetrics.PracticeAnswers,
                _ => throw new ArgumentException("Unknown metric.")
            };

            counter.Add(1);

            Assert.Equal(1L, recorded);
        }
    }
}
