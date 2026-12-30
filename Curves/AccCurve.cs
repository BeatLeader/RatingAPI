using System.Numerics;

namespace RatingAPI.Curves;

// What a map's acc curve depends on. SliderShare: sliders and curved sliders per swing. NoteCount: color notes (0 = unknown).
public readonly record struct CurveInputs(double PredictedAcc, double SliderShare, int NoteCount = 0);

public record Point(double x, double y);

// Acc curves: acc pp = curve(acc) x PpFormula.AccWeight x acc rating. Each map has its own: the base curve, tilted by its slider
// share around its predicted acc, and on maps with few notes read at a stretched error around it (CurveSettings).
public static class AccCurve
{
    public static readonly (double x, double y)[] BaseTable =
    {
        (1.0, 7.2),
        (0.999, 6.241),
        (0.9975, 5.158),
        (0.995, 4.010),
        (0.9925, 3.241),
        (0.99, 2.700),
        (0.9875, 2.303),
        (0.985, 2.007),
        (0.9825, 1.786),
        (0.98, 1.618),
        (0.9775, 1.490),
        (0.975, 1.392),
        (0.9725, 1.315),
        (0.97, 1.256),
        (0.965, 1.167),
        (0.96, 1.094),
        (0.955, 1.039),
        (0.95, 1.000),
        (0.94, 0.926),
        (0.93, 0.861),
        (0.92, 0.804),
        (0.91, 0.760),
        (0.9, 0.727),
        (0.875, 0.675),
        (0.85, 0.627),
        (0.825, 0.584),
        (0.8, 0.549),
        (0.75, 0.469),
        (0.7, 0.400),
        (0.65, 0.343),
        (0.6, 0.297),
        (0.0, 0.000),
    };

    // ---- A map's curve, as points ---------------------------------------------------------------------------------------------

    // The points of a map's curve, from 100% down
    public static List<Point> Build(CurveInputs map)
    {
        var settings = CurveSettings.Current;
        bool shaped = settings.Enabled && map.PredictedAcc is > 0.6 and < 0.9995;
        double tilt = shaped ? settings.SliderTilt * map.SliderShare : 0;
        double stretch = shaped ? FewNotesStretch(map.NoteCount) : 0;
        double lift = shaped ? EasyLift(map.PredictedAcc, map.NoteCount) : 0;
        if (tilt == 0 && stretch == 0 && lift == 0 && (!shaped || GrindKeep(map.NoteCount) >= 1)) return settings.TopScale == 1 ? BaseTable.Select(p => new Point(p.x, p.y)).ToList() : SampledAccs().Select(acc => new Point(acc, BaseValue(acc))).ToList();

        double keep = shaped ? GrindKeep(map.NoteCount) : 1;
        double dip = keep < 1 ? GrindDip(map.PredictedAcc, keep) : 0;
        double ValueAt(double acc)
        {
            double distance = settings.SliderTiltRange * Math.Tanh((acc - map.PredictedAcc + settings.SliderTiltAnchor) / settings.SliderTiltRange);
            double value = BaseValue(Stretched(acc, map.PredictedAcc, stretch));
            if (dip > 0) value *= 1 - dip * DipShare(acc, map.PredictedAcc);
            if (lift > 0) value *= LiftOf(acc, map.PredictedAcc, lift);
            return value * Math.Exp(tilt * distance * 100);
        }
        return SampledAccs().Select(acc => new Point(acc, ValueAt(acc))).ToList();
    }

    // On maps with few notes, players' errors are closer together: ranks 5001-20000's best plays lose 2.4x the predicted error
    // on maps of 450+ notes, 1.6x on maps of 20-30 notes, where the top 1000 lose about 1x on both. Under the predicted acc,
    // the curve is read at an acc whose error ratio r = (1 - acc) / (1 - predicted acc) is stretched in log:
    // ln r x (1 + stretch x (1 - e^(-(ln r / 0.2)^2)) x e^(-(ln r / FewNotesRange)^2)), so those plays pay less. It starts flat at
    // the predicted acc (no slope break) and fades far under it (96%, the stars, don't change). Above the predicted acc: GrindKeep.
    public static double FewNotesStretch(int noteCount)
    {
        var s = CurveSettings.Current;
        if (s.FewNotesStretch <= 0 || noteCount <= 0 || noteCount >= s.FewNotesEnd) return 0;
        return s.FewNotesStretch * Math.Clamp((s.FewNotesEnd - noteCount) / (s.FewNotesEnd - s.FewNotesFull), 0, 1);
    }

    public static double Stretched(double acc, double predictedAcc, double stretch)
    {
        if (stretch <= 0 || acc >= predictedAcc || predictedAcc >= 1) return acc;
        double x = Math.Log((1 - acc) / (1 - predictedAcc)), range = CurveSettings.Current.FewNotesRange;
        double ramp = CurveSettings.Current.FewNotesRamp;
        double start = 1 - Math.Exp(-(x / ramp) * (x / ramp));
        return 1 - (1 - predictedAcc) * Math.Exp(x * (1 + stretch * start * Math.Exp(-(x / range) * (x / range))));
    }

    // On short maps, the best of many tries lands far above a player's usual acc: the top 5 scores keep 0.40 of the predicted
    // error on maps under 25 notes, 0.54 at 25-35, 0.77-0.86 at 35-150, 0.94 on 450+ (maps under 6 stars), while typical players
    // lose at least what's predicted. At 100% the curve keeps a share of its rise over the predicted acc: sqrt(notes / GrindNotes),
    // 1 from GrindNotes on (GrindDip).
    // The grind cut as a smooth dip: the curve x (1 - dip x a logistic in the log of the error ratio), all of it at 100%, none far
    // under the predicted acc. It used to keep the value at the predicted acc and cut the rise above it over 0.1 points, which
    // with the few notes stretch under it made an S: on ANOTHER HIM Easy (24 notes) the slope went 3.1 -> 6.6 per point just
    // under the predicted acc, then 1.5 above. The dip gives 100% the same value: 1 - (1 - keep)(curve(100%) - curve(predicted))
    // / curve(100%).
    public static double GrindDip(double predictedAcc, double keep)
    {
        double top = BaseValue(1), atPredicted = BaseValue(predictedAcc);
        return top > 0 && top > atPredicted ? (1 - keep) * (top - atPredicted) / top : 0;
    }

    // The share of the dip at acc: 1 at 100%, a logistic in the log of the error ratio, half at e^GrindDipCentre x the predicted
    // error, about none far under it
    private static double DipShare(double acc, double predictedAcc)
    {
        if (acc >= 1) return 1;
        var s = CurveSettings.Current;
        double x = Math.Log((1 - acc) / (1 - predictedAcc)) - s.GrindDipCentre;
        return 1 / (1 + Math.Exp(x / s.GrindDipWidth));
    }

    public static double GrindKeep(int noteCount)
    {
        var s = CurveSettings.Current;
        if (s.GrindNotes <= 0 || noteCount <= 0 || noteCount >= s.GrindNotes) return 1;
        return Math.Sqrt(noteCount / s.GrindNotes);
    }

    // The easy lift at acc (CurveSettings.EasyLift*), as Build multiplies the curve by it
    public static double LiftOf(double acc, CurveInputs map) =>
        CurveSettings.Current.Enabled && map.PredictedAcc is > 0.6 and < 0.9995
            ? LiftOf(acc, map.PredictedAcc, EasyLift(map.PredictedAcc, map.NoteCount)) : 1;

    private static double LiftOf(double acc, double predictedAcc, double lift) =>
        lift > 0 ? 1 + lift * Under(acc, predictedAcc, CurveSettings.Current.EasyLiftRatio, CurveSettings.Current.EasyLiftWidth) : 1;

    // The easy lift's amount (CurveSettings.EasyLift*): by predicted acc, faded in by note count
    public static double EasyLift(double predictedAcc, int noteCount)
    {
        var s = CurveSettings.Current;
        if (s.EasyLiftSlope <= 0 || predictedAcc <= s.EasyLiftFrom || noteCount <= s.EasyLiftNotesFrom) return 0;
        double amount = Math.Min(s.EasyLiftMax, s.EasyLiftSlope * (predictedAcc - s.EasyLiftFrom) * 100);
        return amount * SmoothStep((noteCount - s.EasyLiftNotesFrom) / (s.EasyLiftNotesFull - s.EasyLiftNotesFrom));
    }

    // How far under the predicted acc a score is, from 0 (well above ratio x the predicted error) to 1 (well under it): a
    // logistic in the log of the error ratio, so the curve has no slope break
    public static double Under(double acc, double predictedAcc, double ratio, double width)
    {
        if (acc >= 1) return 0;
        double x = Math.Log((1 - acc) / (1 - predictedAcc)) - Math.Log(ratio);
        return 1 / (1 + Math.Exp(-x / width));
    }

    public static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // The base table's accs, steps of 0.1% from 60% to 95% and 0.05% above. The curve is read with straight lines between
    // them: steps of 0.5% bent it by up to x1.5 its slope at every step.
    private static IEnumerable<double> SampledAccs() =>
        BaseTable.Select(p => p.x)
            .Concat(Enumerable.Range(0, 351).Select(i => 0.6 + i * 0.001))
            .Concat(Enumerable.Range(0, 101).Select(i => 0.95 + i * 0.0005))
            .Select(acc => Math.Round(acc, 6))
            .Where(acc => acc is >= 0 and <= 1)
            .Distinct()
            .OrderByDescending(acc => acc);

    // The points as they're stored and read (ValueAt)
    public static List<Vector2> ToVectors(IEnumerable<Point>? points) =>
        points?.Select(p => new Vector2((float)p.x, (float)p.y)).ToList() ?? new List<Vector2>();

    // A curve's value at acc, between its points. Null or fewer than 2 points: the base curve.
    public static float ValueAt(float acc, IReadOnlyList<Vector2>? curve)
    {
        if (curve == null || curve.Count < 2) return (float)BaseValue(acc);

        // The first point at or below acc (the points go down from 100%)
        int low = 0, high = curve.Count;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            if (curve[middle].X <= acc) high = middle;
            else low = middle + 1;
        }
        int i = Math.Clamp(low, 1, curve.Count - 1);
        var (above, below) = (curve[i - 1], curve[i]);
        double t = (acc - above.X) / (double)(below.X - above.X);
        return (float)(above.Y + t * (below.Y - above.Y));
    }

    // ---- The formula ------------------------------------------------------------------------------------------------------------

    // The base curve: the table, with straight lines between its points, its top scaled (CurveSettings.TopScale)
    public static double BaseValue(double acc)
    {
        var settings = CurveSettings.Current;
        double value = TableValue(acc);
        if (settings.TopScale == 1 || acc <= settings.TopFrom) return value;
        double from = TableValue(settings.TopFrom);
        return from + settings.TopScale * (value - from);
    }

    private static double TableValue(double acc)
    {
        int i = 0;
        while (i < BaseTable.Length && BaseTable[i].x > acc) i++;
        i = Math.Clamp(i, 1, BaseTable.Length - 1);
        var (above, below) = (BaseTable[i - 1], BaseTable[i]);
        double t = (acc - above.x) / (below.x - above.x);
        return above.y + t * (below.y - above.y);
    }
}
