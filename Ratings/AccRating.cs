using RatingAPI.Curves;
using RatingAPI.Pp;

namespace RatingAPI.Ratings;

// The acc rating: how hard a map is to acc, from the Acc AI's predicted acc:
//   Scale / base curve(predicted acc - miss cost + Offset)
// Map data only. Settable for experiments (portaBLe reacc); change the defaults here.
public static class AccRating
{
    // Scale is only the rating's unit. portaBLe's balance tuner suggests Offset.
    public const double Scale = 14.746;
    public const double Offset = 0.0019;

    // ---- The rating -------------------------------------------------------------------------------------------------------------

    // The pass and tech are only for maps without a predicted acc
    // noteCount: for the low note nerf (0 = unknown, none)
    public static double Rate(double predictedAcc, double passRating, double techRating, double offset = Offset, int noteCount = 0)
    {
        if (predictedAcc <= 0) return Finite(WithoutPrediction(passRating, techRating));
        return Finite(Scale / CurveValue(predictedAcc - MissCostAt(predictedAcc, passRating, techRating, offset) + offset) * NoteNerfOf(noteCount));
    }

    // ---- Low notes ------------------------------------------------------------------------------------------------------------

    // Maps of 60-150 notes paid 4-13% more than the 2026-12-19 dump at every error ratio, and their best scores sit at the
    // predicted acc, under the reach of the few notes stretch and grind cut (AccCurve). The acc rating is multiplied by
    // 1 - NoteNerf from NoteNerfFull to NoteNerfOut notes, eased in from NoteNerfIn (tiny maps have their own curve) and out
    // to NoteNerfEnd. 0.12: ranks 1-1000 at 98.5-99% predicted under 150 notes 1.10 -> 0.97 of the dump, changes Hard's top
    // play 776 -> 724, ranks 1000-20000 with a #1 under 4 stars 76 -> 66 (with the easy lift). 0.15: 711, 0.94. 0 = off.
    public static double NoteNerf { get; set; } = 0.12;
    public static double NoteNerfIn { get; set; } = 30;
    public static double NoteNerfFull { get; set; } = 60;
    public static double NoteNerfOut { get; set; } = 150;
    public static double NoteNerfEnd { get; set; } = 250;

    public static double NoteNerfOf(int noteCount)
    {
        if (NoteNerf <= 0 || noteCount <= NoteNerfIn || noteCount >= NoteNerfEnd) return 1;
        double share = noteCount < NoteNerfFull ? AccCurve.SmoothStep((noteCount - NoteNerfIn) / (NoteNerfFull - NoteNerfIn))
            : AccCurve.SmoothStep((NoteNerfEnd - noteCount) / (NoteNerfEnd - NoteNerfOut));
        return 1 - NoteNerf * share;
    }

    private static double Finite(double rating) => double.IsFinite(rating) ? rating : 0;

    // ---- OneSaber -------------------------------------------------------------------------------------------------------------

    // The Acc AI, though trained on them, predicts OneSaber maps too hard: the same players lose 11% more acc on a OneSaber map
    // than on its Standard version (median of 51 maps), the Acc AI predicts 23%, and OneSaber plays paid more than Standard ones
    // against the player's own 10th best (ranks 1-20000, median / 99th percentile 0.870 / 1.145, Standard 0.836 / 1.067). A
    // OneSaber map's predicted lost acc is multiplied by this (MapRater.Finish, every speed modifier): 0.807 / 1.078, as the
    // 2026-12-19 dump (0.809 / 1.079). Eased to 0.95 from 8 to 12 stars, the median got closer to Standard but the top went
    // over it (10-12 stars' 99th percentile 1.118, Standard 1.074). 1 = off.
    public static double OneSaberError { get; set; } = 0.85;

    // And with SS, on top of it: with one saber at a slower speed players step to the side to hit the outer lanes, which the
    // Acc AI doesn't see (Wheels on the Bus OneSaber Easy: the top 5 SS lose 37% less acc than the top 5 nomod, predicted 3%).
    // OneSaber SS against the player's own 10th best 0.879 -> 0.799 median, as OneSaber nomod (Standard SS: 3% over nomod).
    // FS and SF need nothing more: against nomod they pay as on Standard. 1 = off.
    public static double OneSaberSlowerError { get; set; } = 0.85;

    // speed: the modifier's song speed (under 1: SS)
    public static double OneSaberAcc(double predictedAcc, double speed = 1) =>
        predictedAcc > 0 && predictedAcc < 1 ? 1 - (1 - predictedAcc) * OneSaberError * (speed < 1 ? OneSaberSlowerError : 1) : predictedAcc;

    // ---- Misses -----------------------------------------------------------------------------------------------------------------

    // The Acc AI predicts the acc of full combos. On the hardest maps even the best players rarely full combo: the top 100's 5
    // best plays are 96-99% full combos up to 11 stars, 49% at 12-13 and 22% at 13+, and the better half of their scores on each
    // map lose 0.01 / 0.02 / 0.05 / 0.16 / 0.52 points to misses at 9-10 / 10-11 / 11-12 / 12-13 / 13+ stars. The acc rating reads
    // the predicted acc less that cost: MissCost points at MissCostStars stars (without it), x e^MissCostGrowth per star, at most
    // MissCostMax. 0 = off. 0.4: the top 100's best-5 pp 673 / 661 / 640 -> 677 / 676 / 683 at 11 / 12 / 13+ stars, top 100
    // progression 0.500 -> 0.607.
    // 0.15 (2026-12-30): weaker, as the miss fade (the cost taken back from scores far under the predicted acc) and a length
    // factor were dropped. 13+ star maps (the dump's stars) in the top 20 of ranks 101-500 / 501-2000 / 2001-5000 9.5 / 5.4 / 2.7%
    // at 0.25 -> 8.1 / 4.7 / 2.4% (dump 8.7 / 4.4 / 2.6%), of the top 100 9.9 -> 8.1% (dump 15.8%); top 100 progression 0.573 ->
    // 0.523. G4M3-0V3R ExpertPlus 15.07 -> 14.64 stars, top play 799 -> 785. 0.1: 6.8% for the top 100, progression 0.507.
    public static double MissCost { get; set; } = 0.15;
    public static double MissCostStars { get; set; } = 12.5;
    public static double MissCostGrowth { get; set; } = 1.18;
    public static double MissCostMax { get; set; } = 1.5;

    // In acc (points / 100), from the predicted acc (0 without one)
    public static double MissCostAt(double predictedAcc, double passRating, double techRating, double offset = Offset) =>
        predictedAcc > 0 ? MissCostOf(Scale / CurveValue(predictedAcc + offset), passRating, techRating) : 0;

    // In acc (points / 100), from the rating without it
    public static double MissCostOf(double rating, double passRating, double techRating)
    {
        if (MissCost <= 0) return 0;
        double stars = StarsOf(rating, passRating, techRating);
        return Math.Min(MissCostMax, MissCost * Math.Exp(MissCostGrowth * (stars - MissCostStars))) / 100;
    }

    // A map's stars from an acc rating, on the base curve
    private static double StarsOf(double rating, double passRating, double techRating)
    {
        var formula = PpFormula.Current;
        return formula.StarsFromPp(formula.AccPp((float)AccCurve.BaseValue(PpCalculator.StarAccuracy), (float)rating)
            + formula.PassPp((float)passRating) + formula.TechPp((float)techRating));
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
