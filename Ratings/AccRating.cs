using RatingAPI.Curves;

namespace RatingAPI.Ratings;

// The acc rating: how hard a map is to acc, from the Acc AI's predicted acc:
//   Scale / curve(effective acc + Offset) x hard swing multiplier
// with the map's own curve (AccCurve.RatingValue) and the predicted acc lowered where players are known to fall short of it
// (EffectiveAcc). Map data only: the constants were fitted offline on scores. The stored predicted acc doesn't move.
// Settable for experiments (portaBLe reacc); change the defaults here.
public static class AccRating
{
    // Scale is only the rating's unit. portaBLe's balance tuner suggests Offset.
    public const double Scale = 14.8727;
    public const double Offset = 0.0019;

    // ---- Effective acc ----------------------------------------------------------------------------------------------------------

    // Hard maps: under this predicted acc, top players fall further behind the prediction the harder the map gets. Slope x the
    // distance below the knee, down to the floor (the edge of the fitted data).
    public static double HardMapKnee { get; set; } = 0.9675;
    public static double HardMapSlope { get; set; } = 1.24;
    public static double HardMapFloor { get; set; } = 0.95;

    // Movement and high pass: the Acc AI predicts the accuracy of the notes that are cut, but players also lose acc to misses
    // and bad cuts where the hands travel far or the pass is very high.
    // Acc per meter of mean hit distance (Analyzer Ratings.HitDistance) above the knee, up to the cap. Full up to 97% predicted
    // acc and down to the easy share from 97.5%: the curve is much steeper on easy maps, which would be overpaid.
    public static double HitDistanceKnee { get; set; } = 0.62;
    public static double HitDistanceSlope { get; set; } = 0.030;
    public static double HitDistanceCap { get; set; } = 0.80;
    public static double HitDistanceFullBelow { get; set; } = 0.97;
    public static double HitDistanceEasyAbove { get; set; } = 0.975;
    public static double HitDistanceEasyShare { get; set; } = 0.2;
    // Acc per pass point above the knee
    public static double HighPassKnee { get; set; } = 14.52;
    public static double HighPassSlope { get; set; } = 0.00214;

    // The predicted acc the acc rating uses. A pass rating or hit distance of 0 leaves its correction out.
    public static double EffectiveAcc(double predictedAcc, double passRating, double hitDistance)
    {
        double hardMap = HardMapSlope * Math.Max(0, HardMapKnee - Math.Max(predictedAcc, HardMapFloor));
        double hitDistanceShare = Math.Max(HitDistanceEasyShare,
            Math.Clamp((HitDistanceEasyAbove - predictedAcc) / (HitDistanceEasyAbove - HitDistanceFullBelow), 0, 1));
        double movement = HitDistanceSlope * Math.Max(0, Math.Min(hitDistance, HitDistanceCap) - HitDistanceKnee) * hitDistanceShare;
        double highPass = HighPassSlope * Math.Max(0, passRating - HighPassKnee);
        return predictedAcc - hardMap - movement - highPass;
    }

    // ---- Hard swings ------------------------------------------------------------------------------------------------------------

    // Maps whose hardest swings are scattered (Analyzer Ratings.HardSwingRatio above 1) were worth less than others of their
    // stars: the pass rating averages the hardest windows and the Acc AI leaves misses out, so isolated hard swings count
    // little in both. 1 + slope x the excess of (ratio - 1) x pass over the knee, 1 + cap at most. A multiplier, so it's the same
    // acc pp change at any predicted acc.
    public static double HardSwingKnee { get; set; } = 1.0;
    public static double HardSwingSlope { get; set; } = 0.0243;
    public static double HardSwingCap { get; set; } = 0.148;

    // hardSwingRatio 0 (one hand maps): 1
    public static double HardSwingMultiplier(double passRating, double hardSwingRatio) =>
        hardSwingRatio > 0
            ? 1 + Math.Min(HardSwingSlope * Math.Max(0, (hardSwingRatio - 1) * passRating - HardSwingKnee), HardSwingCap)
            : 1;

    // ---- The rating -------------------------------------------------------------------------------------------------------------

    public static double Rate(double predictedAcc, double passRating, double techRating, double hitDistance, double hardSwingRatio)
    {
        double rating = predictedAcc > 0
            ? Scale / CurveValue(predictedAcc, EffectiveAcc(predictedAcc, passRating, hitDistance) + Offset) * HardSwingMultiplier(passRating, hardSwingRatio)
            : WithoutPrediction(passRating, techRating);
        return double.IsFinite(rating) ? rating : 0;
    }

    // The map's curve at acc, as the rating reads it
    public static float CurveValue(double predictedAcc, double acc) => (float)AccCurve.RatingValue(predictedAcc, acc);

    // A rough rating from the pass and tech alone (BeatLeader's formula from before the Acc AI, on this rating's scale)
    private static double WithoutPrediction(double passRating, double techRating)
    {
        double tinyTech = 0.0208f * techRating + 1.1284f;
        double old = (-Math.Pow(tinyTech, -passRating) + 1) * 8 + 2 + 0.01f * techRating * passRating;
        return old > 0 ? Scale * Math.Pow(old / 13.5382, 1 / 0.8222) : old;
    }
}
