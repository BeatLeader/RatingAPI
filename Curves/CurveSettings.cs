namespace RatingAPI.Curves;

// The ModifiableCurve parameters of the maps with this predicted acc
public class CurveRow
{
    public double PredictedAcc { get; set; }
    public double A { get; set; } = 1.0;
    public double C { get; set; } = 0;
    public double K { get; set; } = 4.86;
    public double W { get; set; } = 0.6;
    public double K2 { get; set; } = 2.88;
    public double P2 { get; set; } = 2.46;
    // The C the acc rating reads (AccRating, at the predicted acc). Null: C. Lets a row flatten its curve above A for scores
    // without raising the acc rating of maps predicted above A.
    public double? RatingC { get; set; }

    // The base curve
    public bool IsDefault => A >= 0.9995 && K == 4.86 && W == 0.6 && K2 == 2.88 && P2 == 2.46;
}

// How each map's acc curve differs from the base curve (AccCurve.Build)
public class CurveSettings
{
    public static CurveSettings Current { get; set; } = new();

    // Off: every map gets the base curve
    public bool Enabled { get; set; } = true;

    // Interpolated between the rows; the first and last apply below and above them.
    // - 96-97.5% (9-12 star maps): scores 1% above the predicted acc were worth too much, so the curve is reshaped around 96%.
    //   Back to the default shape by 98.5%.
    // - 97.5-98%: a straight top from 98.3%. A steeper one put the 98.7%+ scores of 7-8 star maps past 800pp.
    // - 98.5-99.5%: less steep around 99%, where easy maps gave too much for tiny improvements. The 99.5% row keeps the 99% one
    //   from cutting the curve at the easiest maps' own predicted acc. Their RatingC is the top the acc rating was tuned with.
    public List<CurveRow> Table { get; set; } = new()
    {
        new CurveRow { PredictedAcc = 0.955, A = 1.0,     C = -5.30, K = 4.86, W = 0.60, K2 = 2.88, P2 = 2.46 },
        new CurveRow { PredictedAcc = 0.960, A = 0.99,    C = -3.00, K = 4.30, W = 0.66, K2 = 4.80, P2 = 1.85 },
        new CurveRow { PredictedAcc = 0.965, A = 0.988,   C = -2.40, K = 4.50, W = 0.64, K2 = 4.50, P2 = 1.95 },
        new CurveRow { PredictedAcc = 0.970, A = 0.986,   C = -2.20, K = 4.70, W = 0.62, K2 = 4.20, P2 = 2.05 },
        new CurveRow { PredictedAcc = 0.975, A = 0.983,   C = 0.00,  K = 4.86, W = 0.60, K2 = 3.80, P2 = 2.15 },
        new CurveRow { PredictedAcc = 0.980, A = 0.983,   C = 0.00,  K = 4.86, W = 0.60, K2 = 3.35, P2 = 2.30 },
        new CurveRow { PredictedAcc = 0.985, A = 0.985,   C = -0.60, K = 4.86, W = 0.60, K2 = 2.88, P2 = 2.46 },
        new CurveRow { PredictedAcc = 0.990, A = 0.99,    C = 0.00,  K = 4.86, W = 0.60, K2 = 2.88, P2 = 2.46, RatingC = -1.20 },
        new CurveRow { PredictedAcc = 0.995, A = 0.99,    C = 0.00,  K = 4.86, W = 0.60, K2 = 2.88, P2 = 2.46, RatingC = -1.20 },
    };

    // Above 1 the curve would go down
    public double MaxC { get; set; } = 1;

    // ---- Slider tilt. Maps with many sliders were worth more than others of their stars, while their top scores sit as close
    // to the predicted acc. Their curve is multiplied by e^(SliderTilt x slider share x (acc - predicted acc) in %), up to
    // SliderTiltRange from the predicted acc: higher above it, lower under it. 0 = off.
    public double SliderTilt { get; set; } = 0.2;
    public double SliderTiltRange { get; set; } = 0.015;

    // ---- Low note and length nerf. Maps with few notes and short maps are worth too much for how easily they're grinded to
    // 100%. The whole curve is multiplied by both factors, so it stays smooth; each is 1 at most. Pass and tech pp aren't
    // nerfed.

    // 1 - (1 - LowNoteRefMultiplier) x ln(LowNoteStart / notes) / ln(LowNoteStart / LowNoteRefNotes), at least
    // LowNoteMinMultiplier, under LowNoteStart color notes (0 = off).
    // Fitted on the worth by note count and length with the Acc AI without Farmability, which left grinding to these nerfs.
    public double LowNoteStart { get; set; } = 450;
    public double LowNoteRefNotes { get; set; } = 20;
    public double LowNoteRefMultiplier { get; set; } = 0.93;
    public double LowNoteMinMultiplier { get; set; } = 0.93;

    // A second, steeper nerf of the same form under VeryLowNoteStart color notes (0 = off), on top of the low note one. The
    // tiniest maps are grinded to 100% by players far below the top: their best plays stood out of mid-rank players' top
    // scores. Starts low so it leaves the maps of a few hundred notes alone, which LowNoteStart already balances on the worth.
    // x0.85 at 20 notes (x0.79 with the low note nerf): their best plays back about where they were with Farmability.
    public double VeryLowNoteStart { get; set; } = 50;
    public double VeryLowNoteRefNotes { get; set; } = 20;
    public double VeryLowNoteRefMultiplier { get; set; } = 0.85;
    public double VeryLowNoteMinMultiplier { get; set; } = 0.8;

    // The same with the real seconds between the first and the last note, under ShortStart (0 = off). In real time, so FS and
    // SF, which are shorter grinds, are nerfed more and SS less.
    public double ShortStart { get; set; } = 300;
    public double ShortRefSpan { get; set; } = 12;
    public double ShortRefMultiplier { get; set; } = 0.9;
    public double ShortMinMultiplier { get; set; } = 0.93;

    // The whole curve's multiplier. notes: color notes. span: real seconds from the first to the last. 0 = unknown: no nerf.
    public double LowNoteMultiplier(int notes, double span) => LowNoteFactor(notes) * ShortFactor(span);

    public double LowNoteFactor(int notes) =>
        LogNerf(notes, LowNoteStart, LowNoteRefNotes, LowNoteRefMultiplier, LowNoteMinMultiplier)
        * LogNerf(notes, VeryLowNoteStart, VeryLowNoteRefNotes, VeryLowNoteRefMultiplier, VeryLowNoteMinMultiplier);

    public double ShortFactor(double span) =>
        LogNerf(span, ShortStart, ShortRefSpan, ShortRefMultiplier, ShortMinMultiplier);

    // 1 from start up, falling with the logarithm of value to refMultiplier at reference
    private static double LogNerf(double value, double start, double reference, double refMultiplier, double minMultiplier)
    {
        if (start <= 0 || value <= 0 || value >= start || reference >= start) return 1;
        double nerf = (1 - refMultiplier) * Math.Log(start / value) / Math.Log(start / reference);
        return Math.Clamp(1 - nerf, minMultiplier, 1);
    }

    // The table's row at a predicted acc, interpolated. RatingC is always set.
    public CurveRow ParamsAt(double predictedAcc)
    {
        var rows = Table.OrderBy(r => r.PredictedAcc).ToList();
        if (rows.Count == 0) return new CurveRow { PredictedAcc = predictedAcc };
        if (predictedAcc <= rows[0].PredictedAcc) return Between(rows[0], rows[0], 0);

        int next = rows.FindIndex(r => predictedAcc <= r.PredictedAcc);
        if (next < 0) return Between(rows[^1], rows[^1], 0);
        var (from, to) = (rows[next - 1], rows[next]);
        return Between(from, to, (predictedAcc - from.PredictedAcc) / (to.PredictedAcc - from.PredictedAcc));

        CurveRow Between(CurveRow a, CurveRow b, double t)
        {
            double Mix(double x, double y) => x + t * (y - x);
            return new CurveRow
            {
                PredictedAcc = predictedAcc,
                A = Mix(a.A, b.A),
                C = Math.Min(Mix(a.C, b.C), MaxC),
                K = Mix(a.K, b.K),
                W = Mix(a.W, b.W),
                K2 = Mix(a.K2, b.K2),
                P2 = Mix(a.P2, b.P2),
                RatingC = Math.Min(Mix(a.RatingC ?? a.C, b.RatingC ?? b.C), MaxC),
            };
        }
    }
}
