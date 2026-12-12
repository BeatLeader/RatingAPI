using RatingAPI.Curves;

namespace RatingAPI.Ratings;

// Speed modifiers (SS / FS / SF...) make some maps faster to grind rather than harder, so they shouldn't raise those maps'
// ratings as much as the faster swings suggest. Both blends move a speed modifier's ratings toward the nomod ones.
public static class SpeedBlend
{
    // ---- Maps with few notes: the rest of the nerf (CurveSettings.ShortFactor) then gives the faster modifiers less ------------

    // Under CurveSettings.LowNoteStart color notes, (notes / LowNoteStart)^2 of the difference to the nomod rating is kept.
    // Squared, so SF doesn't still pay more than nomod. notes 0 = unknown: unchanged.
    public static double FewNotes(double nomod, double modifier, int notes)
    {
        double start = CurveSettings.Current.LowNoteStart;
        if (notes <= 0 || notes >= start) return modifier;
        double kept = notes / start;
        return nomod + (modifier - nomod) * kept * kept;
    }

    private static void BlendFewNotes(RatingResult nomod, IEnumerable<RatingResult> modifiers)
    {
        int notes = nomod.LackMapCalculation.NoteCount;
        if (notes <= 0 || notes >= CurveSettings.Current.LowNoteStart) return;
        foreach (var result in modifiers)
        {
            var map = result.LackMapCalculation;
            map.PassRating = FewNotes(nomod.LackMapCalculation.PassRating, map.PassRating, notes);
            map.TechRating = FewNotes(nomod.LackMapCalculation.TechRating, map.TechRating, notes);
            result.AccRating = FewNotes(nomod.AccRating, result.AccRating, notes);
            result.RecalculateStars();
        }
    }

    // ---- Low star maps: top players beat nomod scores with FS and SF there ------------------------------------------------------

    // The share of a faster modifier's difference from nomod that's kept, by the map's nomod stars: a sigmoid from MinShare
    // (easiest maps) to MaxShare (hardest), halfway at MidStars. Width: stars per e-fold (smaller = sharper), under MidStars and
    // above it.
    public static double MidStars { get; set; } = 5.048;
    public static double WidthBelow { get; set; } = 1.1218;
    public static double WidthAbove { get; set; } = 0.5609;
    public static double MinShare { get; set; } = 0.15;
    public static double MaxShare { get; set; } = 1;

    public static double LowStarShare(double nomodStars)
    {
        double width = nomodStars < MidStars ? WidthBelow : WidthAbove;
        return MinShare + (MaxShare - MinShare) / (1 + Math.Exp(-(nomodStars - MidStars) / width));
    }

    // The predicted acc, pass and tech are blended; the acc rating, curve and stars are computed again from them, so the
    // modifier pays less at every accuracy
    private static void BlendLowStars(RatingResult nomod, IEnumerable<RatingResult> fasterModifiers)
    {
        if (!(nomod.PredictedAcc > 0)) return;
        double share = LowStarShare(nomod.Stars);
        if (share >= 1) return;
        double Blend(double from, double to) => from + share * (to - from);
        foreach (var result in fasterModifiers)
        {
            if (!(result.PredictedAcc > 0)) continue;
            var map = result.LackMapCalculation;
            result.PredictedAcc = Blend(nomod.PredictedAcc, result.PredictedAcc);
            map.PassRating = Blend(nomod.LackMapCalculation.PassRating, map.PassRating);
            map.TechRating = Blend(nomod.LackMapCalculation.TechRating, map.TechRating);
            result.Recalculate();
        }
    }

    // Both blends on a map's results (MapRater), by modifier. Needs the nomod ones.
    public static void Apply(Dictionary<string, RatingResult> results)
    {
        if (!results.TryGetValue(SpeedModifier.None.Name, out var nomod)) return;
        BlendFewNotes(nomod, results.Values.Where(r => r != nomod));
        BlendLowStars(nomod, SpeedModifier.All.Where(m => m.Speed > 1 && results.ContainsKey(m.Name)).Select(m => results[m.Name]));
    }
}
