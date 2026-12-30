namespace RatingAPI.Pp;

// The pp formula and its settings. PpCalculator uses Current; portaBLe's experiments swap it.
//   pass pp = PassScale x e^(PassInner x pass^(1 / PassExponent)) - PassOffset, at least 0
//   acc pp  = curve(acc) x AccWeight x acc rating
//   tech pp = TechWeight x tech
//   pp      = top knee((pass pp + acc pp + tech pp) x PpMultiplier)
//   stars   = pp of a 96% score / PpMultiplier / StarDivisor, so PpMultiplier doesn't move them
// Most values come from portaBLe's balance tuner and its worth measure (Balance/): how much a map pays its players compared
// with their other maps of the same stars. portaBLe's docs/history tells how each was chosen.
public class PpFormula
{
    public static PpFormula Current { get; set; } = new();

    public PpFormula Clone() => (PpFormula)MemberwiseClone();

    // Keeps the players' pp where it is when the formula changes it. Retune it then.
    public double PpMultiplier { get; set; } = 1.0985;

    // ---- Top knee -----------------------------------------------------------------------------------------------------------

    // A play's pp (after PpMultiplier) above TopKnee counts TopSlope of its rise, bending smoothly over TopKnee +- TopWidth
    // (no slope break). 0 = off. Keeps the very best plays down when PpMultiplier lifts the rest.
    // 680 / 0.5 with PpMultiplier 1.0985: players' pp as in the 2026-12-19 dump, 1 play above 800pp (top 804)
    public double TopKnee { get; set; } = 680;
    public double TopSlope { get; set; } = 0.5;
    public double TopWidth { get; set; } = 40;

    public float ApplyTopKnee(float pp)
    {
        if (TopKnee <= 0 || TopSlope >= 1) return pp;
        double from = TopKnee - TopWidth, to = TopKnee + TopWidth, x = pp;
        if (x <= from) return pp;
        if (x >= to) return (float)(to - (1 - TopSlope) * TopWidth + (x - to) * TopSlope);
        return (float)(x - (1 - TopSlope) * (x - from) * (x - from) / (4 * TopWidth));
    }

    // ---- Pass ---------------------------------------------------------------------------------------------------------------

    public double PassScale { get; set; } = 12.3;
    public double PassInner { get; set; } = 0.85966;
    public double PassExponent { get; set; } = 2.62;
    public double PassOffset { get; set; } = 30;

    public float PassPp(float passRating)
    {
        float pp = (float)PassScale * MathF.Exp((float)PassInner * MathF.Pow(passRating, 1 / (float)PassExponent)) - (float)PassOffset;
        return float.IsFinite(pp) && pp > 0 ? pp : 0;
    }

    // ---- Acc ----------------------------------------------------------------------------------------------------------------

    public double AccWeight { get; set; } = 34.519;

    public float AccPp(float curveValue, float accRating) => accRating > 0 ? curveValue * (float)AccWeight * accRating : 0;

    // ---- Tech ---------------------------------------------------------------------------------------------------------------

    // Tech pp is proportional to the tech rating
    // 5.325 with the Analyzer's Tech.Scale 13.92 (was 4.0961 with 18.1): the same tech pp, the top tech map at prod's level
    // (SONG REQUEST ExpertPlus 16.8, prod's top stasis 17.36)
    public double TechWeight { get; set; } = 5.325;

    public float TechPp(float techRating) => techRating > 0 ? (float)TechWeight * techRating : 0;

    // ---- Stars --------------------------------------------------------------------------------------------------------------

    // Changing it moves every star threshold here, in RatingAPI's SpeedBlend and in portaBLe's Balance
    // 48.53: stars on the 2026-12-19 dump's scale (median map x1.00) after the corrections were removed
    public double StarDivisor { get; set; } = 48.53;

    // Stars from the pp of a 96% score before PpMultiplier
    public float StarsFromPp(float ppAt96) => (float)(ppAt96 / StarDivisor);

    // Every setting with its value, for logs
    public override string ToString() => string.Join(", ", typeof(PpFormula).GetProperties()
        .Where(p => p.PropertyType == typeof(double))
        .Select(p => FormattableString.Invariant($"{p.Name} {p.GetValue(this)}")));
}
