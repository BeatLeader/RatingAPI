using RatingAPI.Curves;
using System.Numerics;

namespace RatingAPI.Pp;

// A map's ratings with no speed modifier, or with one. Curve: its acc curve (AccCurve; null: the base curve). PredictedAcc 0 =
// unknown: what depends on it is off.
public readonly record struct MapRatings(float AccRating, float PassRating, float TechRating, IReadOnlyList<Vector2>? Curve = null, float PredictedAcc = 0);

// A map's ratings with what the pp of all its scores share, so it's only computed once (PpCalculator.Prepare). PassShare: of
// the pp of a StarAccuracy score, what pass pays (PpFormula.TopMultiplier)
public readonly record struct PreparedRatings(MapRatings Ratings, float Stars, float StarCurveValue, float PassShare = 0);

// The pp of a score. Pass, Acc and Tech: its parts. Bonus: what its modifiers add.
public readonly record struct ScorePp(float Pp, float Bonus, float Pass, float Acc, float Tech);

// The pp of scores and the stars of maps, with PpFormula.Current
public static class PpCalculator
{
    // A map's stars are what a score at this accuracy is worth
    public const float StarAccuracy = 0.96f;

    public static PreparedRatings Prepare(MapRatings ratings)
    {
        var (pass, pp) = AtStarAccuracy(ratings);
        return new(ratings, PpFormula.Current.StarsFromPp(pp), AccCurve.ValueAt(StarAccuracy, ratings.Curve), pp > 0 ? pass / pp : 0);
    }

    // A speed modifier's ratings give that modifier's stars
    public static float ToStars(MapRatings ratings) => PpFormula.Current.StarsFromPp(AtStarAccuracy(ratings).Pp);

    // The pass pp and the pp of a StarAccuracy score, before PpFormula.PpMultiplier
    private static (float Pass, float Pp) AtStarAccuracy(MapRatings ratings)
    {
        var formula = PpFormula.Current;
        // The acc curve power leaves the curve as it is at StarAccuracy
        float pass = formula.PassPp(ratings.PassRating) * formula.PassAccMultiplier(StarAccuracy, ratings.PredictedAcc);
        return (pass, pass + formula.AccPp(AccCurve.ValueAt(StarAccuracy, ratings.Curve), ratings.AccRating)
            + formula.TechPp(ratings.TechRating));
    }

    // nomod: the map's ratings without modifiers. speed: those of the score's speed modifier, null when it has none.
    public static ScorePp PpOf(float accuracy, string modifiers, MapRatings nomod, MapRatings? speed = null) =>
        PpOf(accuracy, modifiers, Prepare(nomod), speed is MapRatings ratings ? Prepare(ratings) : null);

    public static ScorePp PpOf(float accuracy, string modifiers, PreparedRatings nomod, PreparedRatings? speed)
    {
        if (accuracy <= 0 || accuracy > 1 || modifiers.Contains("NF")) return default;

        var played = speed ?? nomod;
        var (pass, acc, tech) = Parts(accuracy, played, ModifierMultipliers.Total(modifiers), nomod.Stars);
        float pp = Total(pass + acc + tech, played.Stars);
        float sum = pass + acc + tech;
        float share = sum > 0 ? pp / sum : 0;

        var (nomodPass, nomodAcc, nomodTech) = Parts(accuracy, nomod, 1, nomod.Stars);
        float nomodPp = Total(nomodPass + nomodAcc + nomodTech, nomod.Stars);
        return new ScorePp(pp, pp - nomodPp, pass * share, acc * share, tech * share);
    }

    // The pass, acc and tech pp before PpFormula.PpMultiplier. multiplier: the modifiers', on the ratings. nomodStars: the
    // map's stars without modifiers, for TopMultiplier's star fade (a speed modifier on a 6 star map isn't a harder acc map)
    private static (float Pass, float Acc, float Tech) Parts(float accuracy, PreparedRatings map, float multiplier, float nomodStars)
    {
        var formula = PpFormula.Current;
        var ratings = map.Ratings;
        float curve = formula.AccCurve(AccCurve.ValueAt(accuracy, ratings.Curve), map.StarCurveValue, formula.CurvePowerAt(map.Stars));
        return (
            formula.PassPp(ratings.PassRating * multiplier) * formula.PassAccMultiplier(accuracy, ratings.PredictedAcc),
            formula.AccPp(curve, ratings.AccRating * multiplier) * formula.MidStarTopMultiplier(map.Stars, accuracy, ratings.PredictedAcc)
                * formula.TopMultiplier(nomodStars, accuracy, ratings.PredictedAcc, ratings.TechRating, map.PassShare),
            formula.TechPp(ratings.TechRating * multiplier));
    }

    private static float Total(float pp, float stars)
    {
        var formula = PpFormula.Current;
        float total = (float)formula.PpMultiplier * pp * formula.LowStarMultiplier(stars);
        return float.IsFinite(total) ? total : 0;
    }
}
