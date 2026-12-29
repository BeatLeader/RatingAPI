using RatingAPI.Curves;

namespace RatingAPI.Ratings;

// Speed modifiers (SS / FS / SF...) make some maps faster to grind rather than harder, so they shouldn't raise those maps'
// ratings as much as the faster swings suggest. The blend moves a faster modifier's ratings toward the nomod ones on maps with few
// notes. (A second one, for low star maps, was removed: the Acc AI already predicts little difference there.)
public static class SpeedBlend
{
    // ---- Maps with few notes: faster modifiers make them shorter grinds rather than harder --------------------------------------

    // Under FewNotesStart color notes, (notes / FewNotesStart)^2 of a faster modifier's difference to the nomod rating is kept. Squared, so SF
    // doesn't pay more than nomod. notes 0 = unknown: unchanged.
    public static double FewNotesStart { get; set; } = 450;

    public static double FewNotes(double nomod, double modifier, int notes)
    {
        double start = FewNotesStart;
        if (notes <= 0 || notes >= start) return modifier;
        double kept = notes / start;
        return nomod + (modifier - nomod) * kept * kept;
    }

    private static void BlendFewNotes(RatingResult nomod, IEnumerable<RatingResult> modifiers)
    {
        int notes = nomod.LackMapCalculation.NoteCount;
        if (notes <= 0 || notes >= FewNotesStart) return;
        foreach (var result in modifiers)
        {
            var map = result.LackMapCalculation;
            map.PassRating = FewNotes(nomod.LackMapCalculation.PassRating, map.PassRating, notes);
            map.TechRating = FewNotes(nomod.LackMapCalculation.TechRating, map.TechRating, notes);
            result.AccRating = FewNotes(nomod.AccRating, result.AccRating, notes);
            result.RecalculateStars();
        }
    }

    // The blend on a map's results (MapRater), by modifier. Needs the nomod ones.
    public static void Apply(Dictionary<string, RatingResult> results)
    {
        if (!results.TryGetValue(SpeedModifier.None.Name, out var nomod)) return;
        // Faster modifiers only: SS makes a map slower, and blending it toward nomod paid its easier plays as nomod ones
        var faster = SpeedModifier.All.Where(m => m.Speed > 1 && results.ContainsKey(m.Name)).Select(m => results[m.Name]).ToList();
        BlendFewNotes(nomod, faster);
    }
}
