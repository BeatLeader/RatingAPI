using System.Numerics;

namespace RatingAPI.Curves;

// What a map's acc curve depends on. SliderShare: sliders and curved sliders per swing.
public readonly record struct CurveInputs(double PredictedAcc, double SliderShare);

public record Point(double x, double y);

// Acc curves: acc pp = curve(acc) x PpFormula.AccWeight x acc rating. Each map has its own: the base curve, tilted by its slider
// share around its predicted acc (CurveSettings).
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
        double tilt = settings.Enabled && map.PredictedAcc is > 0.6 and < 0.9995 ? settings.SliderTilt * map.SliderShare : 0;
        if (tilt == 0) return settings.TopScale == 1 ? BaseTable.Select(p => new Point(p.x, p.y)).ToList() : SampledAccs().Select(acc => new Point(acc, BaseValue(acc))).ToList();

        double ValueAt(double acc)
        {
            double distance = settings.SliderTiltRange * Math.Tanh((acc - map.PredictedAcc) / settings.SliderTiltRange);
            return BaseValue(acc) * Math.Exp(tilt * distance * 100);
        }
        return SampledAccs().Select(acc => new Point(acc, ValueAt(acc))).ToList();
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
