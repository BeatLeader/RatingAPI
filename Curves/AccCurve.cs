using System.Numerics;

namespace RatingAPI.Curves;

// What a map's acc curve depends on. SliderShare: sliders and curved sliders per swing. NoteCount: color notes. NoteSpan: real
// seconds from the first to the last of them. 0 = unknown.
public readonly record struct CurveInputs(double PredictedAcc, double SliderShare, int NoteCount, double NoteSpan);

public record Point(double x, double y);

// Acc curves: acc pp = curve(acc) x PpFormula.AccWeight x acc rating. Each map has its own, the base curve reshaped for its
// predicted acc (CurveSettings).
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
        var shape = ShapeOf(map.PredictedAcc);
        double tilt = settings.Enabled && InTableRange(map.PredictedAcc) ? settings.SliderTilt * map.SliderShare : 0;
        double nerf = settings.LowNoteMultiplier(map.NoteCount, map.NoteSpan);
        if (shape == null && tilt == 0) return BaseTable.Select(p => new Point(p.x, p.y * nerf)).ToList();

        double ValueAt(double acc)
        {
            double value = shape == null ? BaseValue(acc) : ShapedValue(shape, acc) * settings.EasyTopMultiplier(map.PredictedAcc, acc, map.NoteCount);
            if (tilt == 0) return value;
            double distance = Math.Clamp(acc - map.PredictedAcc, -settings.SliderTiltRange, settings.SliderTiltRange);
            return value * Math.Exp(tilt * distance * 100);
        }
        return SampledAccs(shape?.A ?? 1.0).Select(acc => new Point(acc, ValueAt(acc) * nerf)).ToList();
    }

    // The base table's accs, steps of 0.5% from 60% to 95% and 0.05% above, and the start of the curve's top
    private static IEnumerable<double> SampledAccs(double top) =>
        BaseTable.Select(p => p.x)
            .Concat(Enumerable.Range(0, 71).Select(i => 0.6 + i * 0.005))
            .Concat(Enumerable.Range(0, 101).Select(i => 0.95 + i * 0.0005))
            .Append(top)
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

    // The base curve: the table, with straight lines between its points
    public static double BaseValue(double acc)
    {
        int i = 0;
        while (i < BaseTable.Length && BaseTable[i].x > acc) i++;
        i = Math.Clamp(i, 1, BaseTable.Length - 1);
        var (above, below) = (BaseTable[i - 1], BaseTable[i]);
        double t = (acc - above.x) / (below.x - above.x);
        return above.y + t * (below.y - above.y);
    }

    // The curve of the maps with this predicted acc at acc, without the slider tilt, the easy top and the low note nerf. What the acc
    // rating reads, with the rows' RatingC.
    public static double RatingValue(double predictedAcc, double acc)
    {
        var shape = ShapeOf(predictedAcc, forRating: true);
        return shape == null ? BaseValue(acc) : ShapedValue(shape, acc);
    }

    // Null: the base curve
    private static ModifiableCurve? ShapeOf(double predictedAcc, bool forRating = false)
    {
        var settings = CurveSettings.Current;
        if (!settings.Enabled || !InTableRange(predictedAcc)) return null;
        var row = settings.ParamsAt(predictedAcc);
        if (row.IsDefault) return null;
        return new ModifiableCurve
        {
            A = Math.Min(Math.Max(row.A, 0.951), 1.0),
            C = forRating ? row.RatingC ?? row.C : row.C,
            K = row.K, W = row.W, K2 = row.K2, P2 = row.P2,
        };
    }

    private static bool InTableRange(double predictedAcc) => predictedAcc is > 0.6 and < 0.9995;

    private static readonly ModifiableCurve DefaultShape = new();

    // The base curve bent by a shape: base x shape / default shape, never above the base. The default shape gives exactly the
    // base curve.
    private static double ShapedValue(ModifiableCurve shape, double acc)
    {
        double baseValue = SmoothBaseValue(acc);
        double ratio = shape.A < 0.9995 && acc > shape.A ? TopBaseRatio(shape.A, acc) : BaseRatio(acc);
        double value = ratio > 0 ? shape.ValueAt(acc) * ratio : baseValue;
        return Math.Min(baseValue, value);
    }

    // The base curve over the default shape
    private static double BaseRatio(double acc)
    {
        double reference = DefaultShape.ValueAt(acc);
        return reference > 0 ? SmoothBaseValue(acc) / reference : 0;
    }

    // BaseRatio above the start of the top, continued from there as a straight line: the real ratio sags up to 99.75% and climbs
    // back to 100%, which would bend every top
    private static double TopBaseRatio(double top, double acc)
    {
        const double h = 1e-5;
        double atTop = BaseRatio(top);
        double slope = (atTop - BaseRatio(top - h)) / h;
        return atTop + slope * (acc - top);
    }

    // The base table with monotone cubic interpolation (Fritsch-Carlson): the same at its points, with a continuous slope, so
    // the shaped curves aren't bumpy
    private static double SmoothBaseValue(double acc)
    {
        var (xs, ys, slopes) = Smooth;
        if (acc <= xs[0]) return ys[0];
        if (acc >= xs[^1]) return ys[^1];
        int i = 0;
        while (xs[i + 1] < acc) i++;
        double h = xs[i + 1] - xs[i];
        double t = (acc - xs[i]) / h;
        double t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h * slopes[i]
            + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h * slopes[i + 1];
    }

    // The table's points ascending and the slope at each (weighted harmonic mean of the segments around it)
    private static readonly (double[] Xs, double[] Ys, double[] Slopes) Smooth = SmoothTable();

    private static (double[], double[], double[]) SmoothTable()
    {
        var points = BaseTable.OrderBy(p => p.x).ToArray();
        int n = points.Length;
        double[] xs = points.Select(p => p.x).ToArray(), ys = points.Select(p => p.y).ToArray();
        double[] widths = new double[n - 1], segments = new double[n - 1], slopes = new double[n];
        for (int i = 0; i < n - 1; i++)
        {
            widths[i] = xs[i + 1] - xs[i];
            segments[i] = (ys[i + 1] - ys[i]) / widths[i];
        }
        slopes[0] = segments[0];
        slopes[n - 1] = segments[n - 2];
        for (int i = 1; i < n - 1; i++)
        {
            if (segments[i - 1] * segments[i] <= 0) continue;
            double w1 = 2 * widths[i] + widths[i - 1], w2 = widths[i] + 2 * widths[i - 1];
            slopes[i] = (w1 + w2) / (w1 / segments[i - 1] + w2 / segments[i]);
        }
        return (xs, ys, slopes);
    }
}
