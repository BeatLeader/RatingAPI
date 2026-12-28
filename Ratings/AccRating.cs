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
    public const double Scale = 14.746;
    public const double Offset = 0.0019;

    // ---- Effective acc ----------------------------------------------------------------------------------------------------------

    // Hard maps: under this predicted acc, top players fall further behind the prediction the harder the map gets. Slope x the
    // distance below the knee, down to the floor (the edge of the fitted data). The slope was 0.6 with the previous Acc AI. The
    // current one (model_sleep_bl_new) predicts these maps up to 0.4 points lower, so 0.6 gave 13-15 star BE plays of 800-858pp,
    // and 0.3 still 9 plays above 800pp.
    public static double HardMapKnee { get; set; } = 0.9675;
    public static double HardMapSlope { get; set; } = 0.15;
    public static double HardMapFloor { get; set; } = 0.95;
    // Easy maps: the effective acc is raised by the slope x the distance above EasyMapKnee up to EasyMapPeak, then less and less
    // until EasyMapEnd. The Acc AI from model_sleep_bl_new predicts 99-99.5% maps up to 0.3 points lower than the one the easy map
    // settings (CurveSettings.EasyTop*, EasyLift*) were fitted on: their stars rose 5-17% and the best plays of mid rank players
    // went back to 3 star Easy maps (RTX 20000, Thunder, Burn). The tiniest maps (Quiet Water, 99.6%) moved little, so it ends
    // before them. Ranks 1000-20000 whose best play is under 4 stars: 96 without it, 65 with it (68 with the previous Acc AI). 0 = off.
    public static double EasyMapKnee { get; set; } = 0.988;
    public static double EasyMapPeak { get; set; } = 0.9935;
    public static double EasyMapEnd { get; set; } = 0.9962;
    public static double EasyMapSlope { get; set; } = 0.3;

    public static double EasyMap(double predictedAcc)
    {
        if (EasyMapSlope == 0 || !(predictedAcc > EasyMapKnee) || !(predictedAcc < EasyMapEnd)) return 0;
        double peak = EasyMapSlope * (EasyMapPeak - EasyMapKnee);
        return predictedAcc <= EasyMapPeak ? EasyMapSlope * (predictedAcc - EasyMapKnee)
            : peak * (EasyMapEnd - predictedAcc) / (EasyMapEnd - EasyMapPeak);
    }

    // OneSaber maps: the effective acc raised by this. The Acc AI from model_sleep_bl_new predicts them 0.43 points lower than
    // the previous one (median), which fits the acc of their top 50, but those are weaker players than on Standard maps: their
    // plays paid well above the same players' Standard plays (OneSaber plays in the top 20,000's top 10s 1,648 -> 7,364). 0.007
    // brings them back to the previous Acc AI's: OneSaber pp over the player's own 10th best, median 0.874 -> 0.771 (0.775 before,
    // Standard 0.805), 99th percentile 1.185 -> 1.075 (1.064). 0.0043 matched the Standard median, but its top stayed high
    // (1.114). 0 = off.
    public static double OneSaberAcc { get; set; } = 0.007;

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
    // Speed maps: players fall short of the prediction on maps with very fast streams (portaBLe balancetune: the worth of
    // 400+ peak ebpm maps, and its acc shortfall check). Acc per 100 peak ebpm (Analyzer PeakSustainedEBPM) above the knee, up
    // to the cap. Nomod only: with FS and SF too, their plays on fast maps paid about 1% more than the same players' nomod plays
    // there (+22% of them in players' top 50s). 0 = off.
    public static double HighEbpmKnee { get; set; } = 350;
    public static double HighEbpmSlope { get; set; } = 0.00331;
    public static double HighEbpmCap { get; set; } = 0.01;

    // The high ebpm correction with this slope
    public static double HighEbpm(double peakEbpm, double slope) =>
        Math.Min(slope * Math.Max(0, peakEbpm - HighEbpmKnee) / 100, HighEbpmCap);

    // Tech maps: the top players fall short of the prediction on maps with a high tech rating, at every rank from 1 to 10,000
    // (portaBLe Balance Goals: their specialists' ceiling and worth by rank). Acc per tech point above the knee, up to the cap.
    // Nomod only, as the high ebpm one. 0 = off.
    public static double HighTechKnee { get; set; } = 5.5;
    public static double HighTechSlope { get; set; } = 0;
    public static double HighTechCap { get; set; } = 0.0075;

    // The high tech correction with this slope
    public static double HighTech(double techRating, double slope) =>
        Math.Min(slope * Math.Max(0, techRating - HighTechKnee), HighTechCap);

    // The predicted acc the acc rating uses. A pass rating, hit distance, peak ebpm or tech of 0 leaves its correction out.
    // ebpmSlope, techSlope: instead of HighEbpmSlope and HighTechSlope (portaBLe's balance tuner)
    public static double EffectiveAcc(double predictedAcc, double passRating, double hitDistance, double peakEbpm, double? ebpmSlope = null,
        double highTechRating = 0, double? techSlope = null, bool oneSaber = false)
    {
        double hardMap = HardMapSlope * Math.Max(0, HardMapKnee - Math.Max(predictedAcc, HardMapFloor));
        double hitDistanceShare = Math.Max(HitDistanceEasyShare,
            Math.Clamp((HitDistanceEasyAbove - predictedAcc) / (HitDistanceEasyAbove - HitDistanceFullBelow), 0, 1));
        double movement = HitDistanceSlope * Math.Max(0, Math.Min(hitDistance, HitDistanceCap) - HitDistanceKnee) * hitDistanceShare;
        double highPass = HighPassSlope * Math.Max(0, passRating - HighPassKnee);
        double speed = HighEbpm(peakEbpm, ebpmSlope ?? HighEbpmSlope);
        double tech = HighTech(highTechRating, techSlope ?? HighTechSlope);
        return predictedAcc + EasyMap(predictedAcc) + (oneSaber ? OneSaberAcc : 0) - hardMap - movement - highPass - speed - tech;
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

    // highTechRating: the tech of the high tech correction, 0 for none (speed modifiers). oneSaber: a OneSaber map (OneSaberAcc)
    public static double Rate(double predictedAcc, double passRating, double techRating, double hitDistance, double hardSwingRatio, double peakEbpm,
        double highTechRating = 0, bool oneSaber = false)
    {
        double rating = predictedAcc > 0
            ? Scale / CurveValue(predictedAcc, EffectiveAcc(predictedAcc, passRating, hitDistance, peakEbpm, null, highTechRating, null, oneSaber) + Offset) * HardSwingMultiplier(passRating, hardSwingRatio)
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
