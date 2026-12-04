namespace attempt_service.Features.Helpers
{
    public static class PlacementLevelMapper
    {
        public record PlacementScore(
            decimal? ReadingBand,
            decimal? ListeningBand,
            decimal? WritingBand,
            decimal? SpeakingBand
        );

        public record PlacementMapped(
            string Level,
            decimal Band
        );

        public static PlacementMapped Map(PlacementScore score)
        {
            var bands = new List<decimal>();

            if (score.ReadingBand is { } rb) bands.Add(rb);
            if (score.ListeningBand is { } lb) bands.Add(lb);
            if (score.WritingBand is { } wb) bands.Add(wb);
            if (score.SpeakingBand is { } sb) bands.Add(sb);

            if (bands.Count == 0)
                return new PlacementMapped("A0", 0m);

            var raw = bands.Average();
            var overall = IeltsBandConverter.RoundHalfBand(raw);
            var level = MapIeltsToCefr(overall);

            return new PlacementMapped(level, overall);
        }

        private static string MapIeltsToCefr(decimal band) => band switch
        {
            >= 8.5m => "C2",
            >= 7.0m => "C1",
            >= 5.5m => "B2",
            >= 4.0m => "B1",
            >= 3.0m => "A2",
            _ => "A1"
        };
    }
}