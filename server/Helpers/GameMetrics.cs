using System.Diagnostics.Metrics;

namespace QuattroLingo.Helpers
{
    public static class GameMetrics
    {
        public const string MeterName = "QuattroLingo";

        private static readonly Meter Meter = new(MeterName);

        public static readonly Counter<long> GamesStarted =
            Meter.CreateCounter<long>(
                "quattrolingo.games.started",
                description: "Number of multiplayer games started.");

        public static readonly Counter<long> GamesCompleted =
            Meter.CreateCounter<long>(
                "quattrolingo.games.completed",
                description: "Number of multiplayer games completed.");

        public static readonly Counter<long> GameAnswers =
            Meter.CreateCounter<long>(
                "quattrolingo.games.answers",
                description: "Number of accepted multiplayer answers.");

        public static readonly Counter<long> PracticeAnswers =
            Meter.CreateCounter<long>(
                "quattrolingo.practice.answers",
                description: "Number of validated practice answers.");
    }
}