using beatleader_analyzer;
using Parser.Map.Difficulty.V3.Base;
using RatingAPI.AccAi;
using RatingAPI.Maps;

namespace RatingAPI.Ratings;

// Rates a map's difficulty: the Analyzer's pass and tech, the Acc AI's predicted acc, and the acc rating, curve and stars
// that follow from them
public static class MapRater
{
    // The ratings by modifier name (SpeedModifier). only: the modifiers to rate, with "none" (null = all of them); each one runs
    // the Analyzer and the Acc AI again.
    public static Dictionary<string, RatingResult> Rate(LoadedDifficulty map, IReadOnlyCollection<string>? only = null) =>
        Finish(RateRaw(map, only));

    // The Analyzer's and the Acc AI's part alone (the slow part, which a cache can keep): the predicted acc, the Analyzer's
    // values, length, NJS, speed and breakdown, before Finish
    public static Dictionary<string, RatingResult> RateRaw(LoadedDifficulty map, IReadOnlyCollection<string>? only = null)
    {
        var results = new Dictionary<string, RatingResult>();
        foreach (var modifier in SpeedModifier.All)
        {
            if (only == null || only.Contains(modifier.Name)) results[modifier.Name] = Rate(map, modifier);
        }
        return results;
    }

    // What follows from RateRaw's results: the acc rating, curve and stars of each, then the speed blend. Changes the results.
    public static Dictionary<string, RatingResult> Finish(Dictionary<string, RatingResult> results)
    {
        foreach (var result in results.Values)
        {
            if (result.LackMapCalculation.OneSaber) result.PredictedAcc = AccRating.OneSaberAcc(result.PredictedAcc, result.Speed);
            if (result.LackMapCalculation.NoteCount > 0) result.Recalculate();   // 0: the Analyzer couldn't rate it
        }
        SpeedBlend.Apply(results);
        return results;
    }

    private static RatingResult Rate(LoadedDifficulty map, SpeedModifier modifier)
    {
        var data = map.Data;
        var ratings = new Analyze().GetRating(data, map.Mode, map.Difficulty, map.Bpm, (float)modifier.Speed, (float)modifier.NjsMultiplier);
        if (ratings == null) return new RatingResult();

        var prediction = AccPredictor.Predict(data, modifier.Speed, modifier.NjsMultiplier);
        var result = new RatingResult
        {
            PredictedAcc = prediction.MapAcc,
            LackMapCalculation = new LackMapCalculation
            {
                PassRating = ratings.PassRating,
                TechRating = ratings.TechRating,
                MultiPercentage = ratings.MultiPercentage,
                LinearPercentage = ratings.LinearPercentage,
                SliderPercentage = SliderShare(ratings),
                HitDistance = ratings.HitDistance,
                HardSwingRatio = ratings.HardSwingRatio,
                NoteCount = data.Notes.Count,
                NoteSpan = NoteSpan(data, modifier.Speed),
                PeakEbpm = ratings.PeakSustainedEBPM,
                OneSaber = string.Equals(map.Mode, "OneSaber", StringComparison.OrdinalIgnoreCase),
                Statistics = ratings.Statistics,
            },
            Length = Length(data),
            Njs = map.Njs,
            Speed = modifier.Speed,
            Breakdown = RatingBreakdown.Compute(ratings.SwingData, prediction, modifier.Speed),
        };
        return result;
    }

    // Sliders and curved sliders per swing
    public static double SliderShare(beatleader_analyzer.BeatmapScanner.Data.Ratings ratings) =>
        ratings.SwingData.Count > 0 ? (ratings.Statistics.Sliders + ratings.Statistics.CurvedSliders) / (double)ratings.SwingData.Count : 0;

    // Real seconds from the first to the last color note
    public static double NoteSpan(DifficultyV3 map, double speed = 1) =>
        map.Notes.Count < 2 ? 0 : (map.Notes.Max(n => n.Seconds) - map.Notes.Min(n => n.Seconds)) / speed;

    // Song seconds from the first note or wall to the last
    private static float Length(DifficultyV3 map)
    {
        var times = map.Notes.Select(n => n.Seconds).Concat(map.Walls.Select(w => w.Seconds)).ToList();
        return times.Count > 0 ? times.Max() - times.Min() : 0;
    }
}
