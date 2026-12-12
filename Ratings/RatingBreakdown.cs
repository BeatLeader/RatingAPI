using Analyzer.BeatmapScanner.Data;
using RatingAPI.AccAi;
using System.Text.Json.Serialization;

namespace RatingAPI.Ratings;

// How hard a map is over time, one value per second of real time from Start, each the average over Window seconds. Raw
// values, each in its own unit.
public class RatingBreakdown
{
    public const double Window = 4;

    [JsonPropertyName("start")]
    public double Start { get; set; }
    // The Analyzer's SwingDiff and SwingTech
    [JsonPropertyName("speed")]
    public double[] Speed { get; set; } = [];
    [JsonPropertyName("tech")]
    public double[] Tech { get; set; } = [];
    // The share of the accuracy points the Acc AI expects to be lost
    [JsonPropertyName("acc")]
    public double[] Acc { get; set; } = [];

    // speed: the speed modifier's multiplier. Null without swings.
    public static RatingBreakdown? Compute(List<SwingData> swings, AccPrediction prediction, double speed)
    {
        if (swings.Count == 0) return null;
        var byTime = swings.Select(s => (Time: s.Cubes[0].Seconds / speed, s.SwingDiff, s.SwingTech)).OrderBy(s => s.Time).ToArray();
        var swingTimes = byTime.Select(s => s.Time).ToArray();
        var notes = prediction.NoteAccs.Select((acc, i) => (Time: prediction.NoteTimes[i] / speed, Lost: 1 - (double)acc))
            .OrderBy(n => n.Time).ToArray();

        double start = Math.Floor(swingTimes[0]);
        int seconds = (int)(Math.Ceiling(swingTimes[^1]) - start) + 1;
        double[] Series(double[] times, double[] values) => WindowAverages(times, values, start, seconds);
        return new RatingBreakdown
        {
            Start = start,
            Speed = Series(swingTimes, byTime.Select(s => (double)s.SwingDiff).ToArray()),
            Tech = Series(swingTimes, byTime.Select(s => (double)s.SwingTech).ToArray()),
            Acc = Series(notes.Select(n => n.Time).ToArray(), notes.Select(n => n.Lost).ToArray()),
        };
    }

    // The average of the values within Window seconds around each second. A window with fewer values than the typical one (the
    // median of those that have any) counts in proportion, so a lone swing in a sparse part isn't a peak.
    private static double[] WindowAverages(double[] times, double[] values, double start, int seconds)
    {
        var averages = new double[seconds];
        var counts = new int[seconds];
        int first = 0, end = 0;
        for (int i = 0; i < seconds; i++)
        {
            double center = start + i;
            while (first < times.Length && times[first] < center - Window / 2) first++;
            while (end < times.Length && times[end] <= center + Window / 2) end++;
            counts[i] = end - first;
            if (end <= first) continue;
            for (int j = first; j < end; j++) averages[i] += values[j];
            averages[i] /= end - first;
        }

        var filled = counts.Where(c => c > 0).Order().ToArray();
        double typical = filled.Length > 0 ? filled[filled.Length / 2] : 1;
        for (int i = 0; i < seconds; i++) averages[i] *= Math.Min(1, counts[i] / typical);
        return averages;
    }
}
