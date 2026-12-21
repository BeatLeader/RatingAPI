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

    // ---- Slider tilt. Maps with many sliders were worth more than others of their stars, while their top scores sit as close
    // to the predicted acc. Their curve is multiplied by e^(SliderTilt x slider share x (acc - predicted acc) in %), up to
    // SliderTiltRange from the predicted acc: higher above it, lower under it. 0 = off.
    public double SliderTilt { get; set; } = 0.2;
    public double SliderTiltRange { get; set; } = 0.015;

    // ---- Easy top. Two bonuses to the top of the easiest maps' curves, which paid top players little for scores the players far
    // below them don't reach. Only in scores: the stars (read at 96%) and the acc rating don't move.

    // Above EasyTopStart, which few players past rank 2500 reach: x (1 + EasyTopBonus x ((acc - EasyTopStart) /
    // (1 - EasyTopStart))^EasyTopPower). Full from EasyTopFullAcc predicted acc, none under EasyTopMinAcc. It makes up for the
    // low note nerfs of the tiniest and easiest maps (Quiet Water Easy), the others get EasyTopOtherShare of it: full on 90-185
    // note maps, their 99.8%+ scores stood out (700pp at 2.9 stars). Full up to EasyTopFullNotes color notes, falling (with
    // their logarithm) until EasyTopOtherNotes, and from EasyTopTinyFullAcc predicted acc, falling until EasyTopTinyMinAcc: the
    // tiny maps that are a bit harder stood out too (640pp at 2.5 stars). SF, predicted a bit lower, gets less of it than nomod on
    // Quiet Water Easy: intended, it's a shorter grind. 0 = off.
    public double EasyTopBonus { get; set; } = 0.282;
    public double EasyTopStart { get; set; } = 0.993;
    public double EasyTopPower { get; set; } = 1.5;
    public double EasyTopMinAcc { get; set; } = 0.99;
    public double EasyTopFullAcc { get; set; } = 0.995;
    public double EasyTopFullNotes { get; set; } = 25;
    public double EasyTopOtherNotes { get; set; } = 60;
    public double EasyTopTinyMinAcc { get; set; } = 0.9948;
    public double EasyTopTinyFullAcc { get; set; } = 0.9965;
    public double EasyTopOtherShare { get; set; } = 0.3;

    // Around 3-4.5 stars, whose best plays paid less than those of the maps on either side: x (1 + EasyLift), from none at the
    // predicted acc to full EasyLiftRange above it. It stops growing there, so a map whose best score is far above its
    // predicted acc doesn't stand out. By predicted acc: none up to EasyLiftStart, full from EasyLiftFull to EasyLiftFullEnd, none
    // from EasyLiftEnd. 0 = off.
    public double EasyLift { get; set; } = 0.06;
    public double EasyLiftRange { get; set; } = 0.0025;
    public double EasyLiftStart { get; set; } = 0.987;
    public double EasyLiftFull { get; set; } = 0.991;
    public double EasyLiftFullEnd { get; set; } = 0.994;
    public double EasyLiftEnd { get; set; } = 0.9965;

    // The curve's multiplier at acc. notes: color notes, 0 = unknown.
    public double EasyTopMultiplier(double predictedAcc, double acc, int notes) =>
        TinyMapTop(predictedAcc, acc, notes) * EasyMapLift(predictedAcc, acc);

    private double TinyMapTop(double predictedAcc, double acc, int notes)
    {
        if (EasyTopBonus == 0 || acc <= EasyTopStart || predictedAcc <= EasyTopMinAcc) return 1;
        double mapShare = Share(predictedAcc, EasyTopMinAcc, EasyTopFullAcc);
        double fewNotes = notes > 0 ? 1 - Share(Math.Log(notes), Math.Log(EasyTopFullNotes), Math.Log(EasyTopOtherNotes)) : 0;
        double tiny = fewNotes * Share(predictedAcc, EasyTopTinyMinAcc, EasyTopTinyFullAcc);
        mapShare *= EasyTopOtherShare + (1 - EasyTopOtherShare) * tiny;
        return 1 + EasyTopBonus * mapShare * Math.Pow((acc - EasyTopStart) / (1 - EasyTopStart), EasyTopPower);
    }

    private double EasyMapLift(double predictedAcc, double acc)
    {
        if (EasyLift == 0 || acc <= predictedAcc) return 1;
        double mapShare = Math.Min(Share(predictedAcc, EasyLiftStart, EasyLiftFull), 1 - Share(predictedAcc, EasyLiftFullEnd, EasyLiftEnd));
        double t = Share(acc, predictedAcc, predictedAcc + EasyLiftRange);
        return 1 + EasyLift * mapShare * t * t * (3 - 2 * t);
    }

    // 0 at start to 1 at end
    private static double Share(double value, double start, double end) => Math.Clamp((value - start) / (end - start), 0, 1);

    // ---- Low note and length nerf. Maps with few notes and short maps are worth too much for how easily they're grinded to
    // 100%. The whole curve is multiplied by both factors, so it stays smooth; each is 1 at most. Pass and tech pp aren't
    // nerfed.

    // 1 - (1 - LowNoteRefMultiplier) x ln(LowNoteStart / notes) / ln(LowNoteStart / LowNoteRefNotes), at least
    // LowNoteMinMultiplier, under LowNoteStart color notes (0 = off).
    // Fitted on the worth by note count and length with the Acc AI's own predicted acc, which leaves grinding to these nerfs.
    public double LowNoteStart { get; set; } = 450;
    public double LowNoteRefNotes { get; set; } = 20;
    public double LowNoteRefMultiplier { get; set; } = 0.93;
    public double LowNoteMinMultiplier { get; set; } = 0.93;

    // A second, steeper nerf of the same form under VeryLowNoteStart color notes (0 = off), on top of the low note one. The
    // tiniest maps are grinded to 100% by players far below the top: their best plays stood out of mid-rank players' top
    // scores. Starts low so it leaves the maps of a few hundred notes alone, which LowNoteStart already balances on the worth.
    // x0.85 at 20 notes (x0.79 with the low note nerf).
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
                C = Mix(a.C, b.C),
                K = Mix(a.K, b.K),
                W = Mix(a.W, b.W),
                K2 = Mix(a.K2, b.K2),
                P2 = Mix(a.P2, b.P2),
                RatingC = Mix(a.RatingC ?? a.C, b.RatingC ?? b.C),
            };
        }
    }
}
