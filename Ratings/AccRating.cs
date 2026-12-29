using RatingAPI.Curves;

namespace RatingAPI.Ratings;

// The acc rating: how hard a map is to acc, from the Acc AI's predicted acc:
//   Scale / base curve(predicted acc + Offset)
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
        double rating = predictedAcc > 0 ? Scale / CurveValue(predictedAcc + offset) : WithoutPrediction(passRating, techRating);
        return double.IsFinite(rating) ? rating : 0;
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
