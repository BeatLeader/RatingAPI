using RatingAPI.Curves;
using System.Numerics;

namespace RatingAPI.Pp;

// A map's ratings with no speed modifier, or with one. Curve: its acc curve (AccCurve; null: the base curve). PredictedAcc 0 =
// unknown.
public readonly record struct MapRatings(float AccRating, float PassRating, float TechRating, IReadOnlyList<Vector2>? Curve = null, float PredictedAcc = 0);

// A map's ratings with what the pp of all its scores share, so it's only computed once (PpCalculator.Prepare)
public readonly record struct PreparedRatings(MapRatings Ratings, float Stars);

// The pp of a score. Pass, Acc and Tech: its parts. Bonus: what its modifiers add.
public readonly record struct ScorePp(float Pp, float Bonus, float Pass, float Acc, float Tech);

// The pp of scores and the stars of maps, with PpFormula.Current
public static class PpCalculator
{
    // A map's stars are what a score at this accuracy is worth
    public const float StarAccuracy = 0.96f;

    public static PreparedRatings Prepare(MapRatings ratings) => new(ratings, ToStars(ratings));

    // A speed modifier's ratings give that modifier's stars
    public static float ToStars(MapRatings ratings) => PpFormula.Current.StarsFromPp(AtStarAccuracy(ratings));

    // The pp of a StarAccuracy score, before PpFormula.PpMultiplier
    private static float AtStarAccuracy(MapRatings ratings)
    {
        var (pass, acc, tech) = Parts(StarAccuracy, ratings, 1);
        return pass + acc + tech;
    }

    // nomod: the map's ratings without modifiers. speed: those of the score's speed modifier, null when it has none.
    public static ScorePp PpOf(float accuracy, string modifiers, MapRatings nomod, MapRatings? speed = null) =>
        PpOf(accuracy, modifiers, Prepare(nomod), speed is MapRatings ratings ? Prepare(ratings) : null);

    public static ScorePp PpOf(float accuracy, string modifiers, PreparedRatings nomod, PreparedRatings? speed)
    {
        if (accuracy <= 0 || accuracy > 1 || modifiers.Contains("NF")) return default;

        var played = speed ?? nomod;
        var (pass, acc, tech) = Parts(accuracy, played.Ratings, ModifierMultipliers.Total(modifiers));
        float pp = Total(pass + acc + tech);
        float sum = pass + acc + tech;
        float share = sum > 0 ? pp / sum : 0;

        var (nomodPass, nomodAcc, nomodTech) = Parts(accuracy, nomod.Ratings, 1);
        float nomodPp = Total(nomodPass + nomodAcc + nomodTech);
        return new ScorePp(pp, pp - nomodPp, pass * share, acc * share, tech * share);
    }

    // The pass, acc and tech pp before PpFormula.PpMultiplier. multiplier: the modifiers', on the ratings.
    private static (float Pass, float Acc, float Tech) Parts(float accuracy, MapRatings ratings, float multiplier)
    {
        var formula = PpFormula.Current;
        return (
            formula.PassPp(ratings.PassRating * multiplier),
            formula.AccPp(AccCurve.ValueAt(accuracy, ratings.Curve), ratings.AccRating * multiplier),
            formula.TechPp(ratings.TechRating * multiplier));
    }

    private static float Total(float pp)
    {
        float total = PpFormula.Current.ApplyTopKnee((float)PpFormula.Current.PpMultiplier * pp);
        return float.IsFinite(total) ? total : 0;
    }
}
