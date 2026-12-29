using RatingAPI.Curves;
using RatingAPI.Pp;

namespace RatingAPI.Ratings;

// The acc rating: how hard a map is to acc, from the Acc AI's predicted acc:
//   Scale / base curve(predicted acc - miss cost + Offset)
// Map data only. Settable for experiments (portaBLe reacc); change the defaults here.
public static class AccRating
{
    // Scale is only the rating's unit. portaBLe's balance tuner suggests Offset.
    public const double Scale = 14.746;
    public const double Offset = 0.0019;

    // ---- The rating -------------------------------------------------------------------------------------------------------------

    // The pass and tech are only for maps without a predicted acc
    public static double Rate(double predictedAcc, double passRating, double techRating, double offset = Offset)
    {
        if (predictedAcc <= 0) return Finite(WithoutPrediction(passRating, techRating));
        return Finite(Scale / CurveValue(predictedAcc - MissCostAt(predictedAcc, passRating, techRating, offset) + offset));
    }

    private static double Finite(double rating) => double.IsFinite(rating) ? rating : 0;

    // ---- Misses -----------------------------------------------------------------------------------------------------------------

    // The Acc AI predicts the acc of full combos. On the hardest maps even the best players rarely full combo: the top 100's 5
    // best plays are 96-99% full combos up to 11 stars, 49% at 12-13 and 22% at 13+, and the better half of their scores on each
    // map lose 0.01 / 0.02 / 0.05 / 0.16 / 0.52 points to misses at 9-10 / 10-11 / 11-12 / 12-13 / 13+ stars. The acc rating reads
    // the predicted acc less that cost: MissCost points at MissCostStars stars (without it), x e^MissCostGrowth per star, at most
    // MissCostMax. 0 = off. 0.4: the top 100's best-5 pp 673 / 661 / 640 -> 677 / 676 / 683 at 11 / 12 / 13+ stars, top 100
    // progression 0.500 -> 0.607.
    public static double MissCost { get; set; } = 0.4;
    public static double MissCostStars { get; set; } = 12.5;
    public static double MissCostGrowth { get; set; } = 1.18;
    public static double MissCostMax { get; set; } = 1.5;

    // In acc (points / 100), from the predicted acc (0 without one)
    public static double MissCostAt(double predictedAcc, double passRating, double techRating, double offset = Offset) =>
        predictedAcc > 0 ? MissCostOf(Scale / CurveValue(predictedAcc + offset), passRating, techRating) : 0;

    // In acc (points / 100), from the rating without it
    public static double MissCostOf(double rating, double passRating, double techRating)
    {
        if (MissCost <= 0) return 0;
        var formula = PpFormula.Current;
        double stars = formula.StarsFromPp(formula.AccPp((float)AccCurve.BaseValue(PpCalculator.StarAccuracy), (float)rating)
            + formula.PassPp((float)passRating) + formula.TechPp((float)techRating));
        return Math.Min(MissCostMax, MissCost * Math.Exp(MissCostGrowth * (stars - MissCostStars))) / 100;
    }

    // The curve at acc, as the rating reads it
    public static float CurveValue(double acc) => (float)AccCurve.BaseValue(acc);

    // A rough rating from the pass and tech alone (BeatLeader's formula from before the Acc AI, on this rating's scale)
    private static double WithoutPrediction(double passRating, double techRating)
    {
        double tinyTech = 0.0208f * techRating + 1.1284f;
        double old = (-Math.Pow(tinyTech, -passRating) + 1) * 8 + 2 + 0.01f * techRating * passRating;
        return old > 0 ? Scale * Math.Pow(old / 13.5382, 1 / 0.8222) : old;
    }
}
