namespace RatingAPI.Pp;

// What the modifiers add to a score's ratings on ranked maps. The others, speed modifiers included, add nothing: the speed
// modifiers have their own ratings.
public static class ModifierMultipliers
{
    private static readonly (string Modifier, float Bonus)[] Bonuses =
    {
        ("NA", -0.3f), ("NB", -0.2f), ("NF", -1.0f), ("NO", -0.2f), ("SC", -0.5f), ("OP", -0.5f),
    };

    // modifiers: "FS,NB"
    public static float Total(string modifiers)
    {
        float multiplier = 1;
        if (modifiers.Length == 0) return multiplier;
        foreach (var (modifier, bonus) in Bonuses)
        {
            if (modifiers.Contains(modifier, StringComparison.Ordinal)) multiplier += bonus;
        }
        return multiplier;
    }
}
