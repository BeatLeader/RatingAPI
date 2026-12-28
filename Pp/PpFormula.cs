namespace RatingAPI.Pp;

// The pp formula and its settings. PpCalculator uses Current; portaBLe's experiments swap it.
//   pass pp = PassScale x e^(PassInner x pass^(1 / PassExponent)) - PassOffset, at least 0, x PassAccMultiplier
//   acc pp  = curve(acc) x AccWeight x acc rating, x MidStarTopMultiplier and TopMultiplier in scores (not in stars)
//   tech pp = TechWeight x tech
//   pp      = (pass pp + acc pp + tech pp) x PpMultiplier x LowStarMultiplier
//   stars   = pp of a 96% score / PpMultiplier / StarDivisor, so PpMultiplier doesn't move them
// Most values come from portaBLe's balance tuner and its worth measure (Balance/): how much a map pays its players compared
// with their other maps of the same stars. portaBLe's docs/history tells how each was chosen.
public class PpFormula
{
    public static PpFormula Current { get; set; } = new();

    public PpFormula Clone() => (PpFormula)MemberwiseClone();

    // Keeps the players' pp where it is when the formula changes it. Retune it then.
    public double PpMultiplier { get; set; } = 1.0219;

    // ---- Pass ---------------------------------------------------------------------------------------------------------------

    public double PassScale { get; set; } = 12.3;
    public double PassInner { get; set; } = 0.85966;
    public double PassExponent { get; set; } = 2.62;
    public double PassOffset { get; set; } = 30;

    // Above PassTopKnee pass, each point counts PassTopSlope (1 = off): trims the few maps with extreme pass pp
    public double PassTopKnee { get; set; } = 13;
    public double PassTopSlope { get; set; } = 0.5;

    public float PassPp(float passRating)
    {
        float pass = passRating;
        if (PassTopSlope != 1 && pass > PassTopKnee) pass = (float)(PassTopKnee + (pass - PassTopKnee) * PassTopSlope);
        float pp = (float)PassScale * MathF.Exp((float)PassInner * MathF.Pow(pass, 1 / (float)PassExponent)) - (float)PassOffset;
        return float.IsFinite(pp) && pp > 0 ? pp : 0;
    }

    // Pass pp follows the accuracy: x e^(PassAccExponent x (acc - reference)), between the min and max multipliers. 0 = off.
    // The reference is the predicted acc lowered by PassAccErrorOffset x its error, since top players fall short of the
    // prediction more on the maps that are harder to acc.
    public double PassAccExponent { get; set; } = 6;
    public double PassAccErrorOffset { get; set; } = 1;
    public double PassAccMinMultiplier { get; set; } = 0.8;
    public double PassAccMaxMultiplier { get; set; } = 3;

    // Without a predicted acc: 1
    public float PassAccMultiplier(float accuracy, float predictedAcc)
    {
        if (PassAccExponent == 0 || !(predictedAcc > 0)) return 1;
        double reference = predictedAcc - PassAccErrorOffset * (1 - predictedAcc);
        double multiplier = Math.Exp(PassAccExponent * (accuracy - reference));
        return (float)Math.Clamp(multiplier, PassAccMinMultiplier, PassAccMaxMultiplier);
    }

    // ---- Acc ----------------------------------------------------------------------------------------------------------------

    public double AccWeight { get; set; } = 34.519;

    public float AccPp(float curveValue, float accRating) => accRating > 0 ? curveValue * (float)AccWeight * accRating : 0;

    // How steeply acc pp follows the curve around 96%: curve(acc) becomes curve(96%) x (curve(acc) / curve(96%))^power. 1 =
    // the curve as it is. It doesn't move stars, which are read at 96%. By stars, with a straight line between the steps:
    //   LowStarCurvePower up to LowStarCurveStart, AccCurvePower from LowStarCurveEnd.
    // Under 1 evens pass-heavy maps with others of their stars; top players score far above 96% on the easier maps, whose best
    // plays it would cut.
    public double LowStarCurvePower { get; set; } = 1.0;
    public double LowStarCurveStart { get; set; } = 7.1529;
    public double LowStarCurveEnd { get; set; } = 9.6894;
    public double AccCurvePower { get; set; } = 0.9;

    public double CurvePowerAt(float stars)
    {
        if (stars <= LowStarCurveStart) return LowStarCurvePower;
        return stars < LowStarCurveEnd ? Between(LowStarCurvePower, AccCurvePower, stars, LowStarCurveStart, LowStarCurveEnd) : AccCurvePower;
    }

    private static double Between(double from, double to, float stars, double start, double end) =>
        from + (to - from) * (stars - start) / (end - start);

    // The curve value acc pp uses, from the curve's at the score's accuracy and at 96%
    public float AccCurve(float curveValue, float curveAt96, double power)
    {
        if (power == 1 || !(curveValue > 0) || !(curveAt96 > 0)) return curveValue;
        return curveAt96 * MathF.Pow(curveValue / curveAt96, (float)power);
    }

    // Mid star top bonus: the best plays on 6-9 star maps paid too little to count among top players' best. Acc pp x (1 +
    // MidStarTopBonus), fading out with the stars (from MidStarTopFull down to MidStarTopStart, and from MidStarTopFullEnd up to
    // MidStarTopEnd) and with the accuracy (full from the predicted acc, none MidStarTopAccBelow under it).
    // 0 = off.
    public double MidStarTopBonus { get; set; } = 0.05;
    public double MidStarTopStart { get; set; } = 4.2508;
    public double MidStarTopFull { get; set; } = 6.3762;
    public double MidStarTopFullEnd { get; set; } = 8.0;
    public double MidStarTopEnd { get; set; } = 10.5;
    public double MidStarTopAccBelow { get; set; } = 0.03;

    public float MidStarTopMultiplier(float stars, float accuracy, float predictedAcc)
    {
        if (MidStarTopBonus == 0 || !(predictedAcc > 0)) return 1;
        double start = predictedAcc - MidStarTopAccBelow;
        if (!(accuracy > start) || !(stars > MidStarTopStart && stars < MidStarTopEnd)) return 1;
        double starShare = stars < MidStarTopFull ? Ease((stars - MidStarTopStart) / (MidStarTopFull - MidStarTopStart))
            : stars > MidStarTopFullEnd ? Ease((MidStarTopEnd - stars) / (MidStarTopEnd - MidStarTopFullEnd))
            : 1;
        double accShare = Ease((accuracy - start) / MidStarTopAccBelow);
        return 1 + (float)(MidStarTopBonus * starShare * accShare);
    }

    // Top multiplier: the best plays' pp above 96% grew slower on high tech maps and on maps whose pass pays little of their pp
    // (acc maps), against maps of the same stars: the predicted acc is too optimistic there for the best players, who alone get
    // near it. Acc pp x (1 + TopTechBonus x tech points above TopTechKnee, at most TopTechCap points, - TopPassShareSlope x
    // (pass share - TopPassShareCenter), within -TopPassShareRange and +TopPassShareRangeAbove, x the star fade), fading with the
    // accuracy as MidStarTopMultiplier does (full from the predicted acc, none TopAccBelow under it), so the pp of scores further
    // from it barely move. Pass share: of the pp of a 96% score (PreparedRatings.PassShare). 0 = off.
    // The acc part (slope 2, at most +8% for a pass share of 5% or less, from 6 to 7.5 nomod stars, pass maps unchanged) brought
    // the acc-heavy maps' ceiling (Balance Goals) from -4.0% to -1.8% against maps of the same stars. Without the cap and the star
    // fade, single plays rose up to 80pp (easy maps and speed modifiers have a low pass share too); two-sided, it took pp from the
    // high star maps and the top 100's progression fell from 0.59 to 0.38. The tech part is off: speed weighted tech did it.
    public double TopTechBonus { get; set; } = 0;
    public double TopTechKnee { get; set; } = 5;
    public double TopTechCap { get; set; } = 2.5;
    public double TopPassShareSlope { get; set; } = 2;
    public double TopPassShareCenter { get; set; } = 0.09;
    public double TopPassShareRange { get; set; } = 0.04;
    // Above the center (pass maps, which take pp off), instead of TopPassShareRange. 0: acc maps gain, the others keep their pp.
    public double TopPassShareRangeAbove { get; set; } = 0;
    public double TopAccBelow { get; set; } = 0.03;
    // The pass share part fades in with the stars: none under TopStarStart, full from TopStarFull. Easy maps have a low pass
    // share too, and the top players' best plays went to them. TopStarFull 0 = no fade.
    public double TopStarStart { get; set; } = 6;
    public double TopStarFull { get; set; } = 7.5;

    public float TopMultiplier(float stars, float accuracy, float predictedAcc, float techRating, float passShare)
    {
        if ((TopTechBonus == 0 && TopPassShareSlope == 0) || !(predictedAcc > 0)) return 1;
        double start = predictedAcc - TopAccBelow;
        if (!(accuracy > start)) return 1;
        double tech = techRating > 0 ? Math.Clamp(techRating - TopTechKnee, 0, TopTechCap) : 0;
        double pass = Math.Clamp(passShare - TopPassShareCenter, -TopPassShareRange, TopPassShareRangeAbove);
        double starShare = TopStarFull <= 0 ? 1
            : stars <= TopStarStart ? 0
            : stars >= TopStarFull ? 1
            : Ease((stars - TopStarStart) / (TopStarFull - TopStarStart));
        double bonus = TopTechBonus * tech - TopPassShareSlope * pass * starShare;
        return 1 + (float)(bonus * Ease((accuracy - start) / TopAccBelow));
    }

    // 0 to 1 without a corner at either end
    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // ---- Tech ---------------------------------------------------------------------------------------------------------------

    public double TechWeight { get; set; } = 4.0961;

    // Above TechTopKnee tech (about the 89th percentile), each point counts TechTopSlope (1 = off). In the Analyzer's tech unit:
    // it follows its tech scaler.
    public double TechTopKnee { get; set; } = 6.2754;
    public double TechTopSlope { get; set; } = 0.7;

    public float TechPp(float techRating)
    {
        if (!(techRating > 0)) return 0;
        float tech = techRating > TechTopKnee ? (float)(TechTopKnee + (techRating - TechTopKnee) * TechTopSlope) : techRating;
        return (float)TechWeight * tech;
    }

    // ---- Stars --------------------------------------------------------------------------------------------------------------

    // Changing it moves every star threshold here, in RatingAPI's SpeedBlend and in portaBLe's Balance
    public double StarDivisor { get; set; } = 52;

    // Low star bonus: maps under LowStarBonusEnd stars pay 1 + LowStarBonus x (LowStarBonusEnd - stars)^LowStarBonusPower times
    // their pp. Top players reach 99%+ on the easiest maps while stars are measured at 96%, so pp fell off steeply there.
    // 0 = off.
    public double LowStarBonus { get; set; } = 0.007593;
    public double LowStarBonusEnd { get; set; } = 8.8584;
    public double LowStarBonusPower { get; set; } = 1.98;

    public float LowStarMultiplier(float stars)
    {
        if (LowStarBonus <= 0 || float.IsNaN(stars) || stars >= LowStarBonusEnd) return 1;
        return 1 + (float)(LowStarBonus * Math.Pow(LowStarBonusEnd - Math.Max(stars, 0), LowStarBonusPower));
    }

    // Stars from the pp of a 96% score before PpMultiplier and the low star bonus. The stars include the bonus, and the bonus
    // depends on the stars: it falls as they rise, so there's exactly one value that gives itself back.
    public float StarsFromPp(float ppAt96)
    {
        float withoutBonus = (float)(ppAt96 / StarDivisor);
        if (!(ppAt96 > 0) || LowStarBonus <= 0 || withoutBonus >= LowStarBonusEnd) return withoutBonus;

        double low = withoutBonus, high = LowStarBonusEnd;
        while (high - low > 1e-6)
        {
            double middle = (low + high) / 2;
            if (middle < (float)(ppAt96 * LowStarMultiplier((float)middle) / StarDivisor)) low = middle;
            else high = middle;
        }
        return (float)((low + high) / 2);
    }

    // Every setting with its value, for logs
    public override string ToString() => string.Join(", ", typeof(PpFormula).GetProperties()
        .Where(p => p.PropertyType == typeof(double))
        .Select(p => FormattableString.Invariant($"{p.Name} {p.GetValue(this)}")));
}
