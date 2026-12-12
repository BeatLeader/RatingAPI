namespace RatingAPI.Curves;

// An acc curve with adjustable parts (https://www.desmos.com/calculator/hlhqzmtzon): a line up to 60%, then three parts
// meeting at 95% and A. AccCurve only uses it relative to its default shape, to bend the base curve.
public class ModifiableCurve
{
    // Value at 60%
    private const double Y0 = 0.256;
    // Value at 100% minus the value at 95%, with the default shape
    private const double UpperRise = 6.424;

    // Shape of 60-95%
    public double K { get; init; } = 4.86;
    public double W { get; init; } = 0.6;
    // Shape of 95% to A
    public double K2 { get; init; } = 2.88;
    public double P2 { get; init; } = 2.46;
    // Where the top starts
    public double A { get; init; } = 1.0;
    // The top leaves A with the curve's slope there. 0: it keeps that slope (a straight line). Toward 1: the slope fades out.
    // Under 0: it keeps growing.
    public double C { get; init; } = 1.0;

    public double ValueAt(double x)
    {
        if (x <= 0.60) return (Y0 / 0.60) * x;
        if (x <= 0.95) return Lower(x);
        return x <= A ? Upper(x) : Top(x);
    }

    private double Lower(double x)
    {
        double u = (x - 0.6) / 0.35;
        double blend = (1.0 - W) * u + W * (Math.Exp(K * u) - 1.0) / (Math.Exp(K) - 1.0);
        return Y0 + (1.0 - Y0) * blend;
    }

    private double Upper(double x)
    {
        double m = SlopeAt95();
        double u = (x - 0.95) / 0.05;
        double rise = (Math.Exp(K2 * Math.Pow(u, P2)) - 1.0) / (Math.Exp(K2) - 1.0);
        return 1.0 + m * (x - 0.95) + (UpperRise - 0.05 * m) * rise;
    }

    private double Top(double x)
    {
        double slope = SlopeAtA();
        double finalSlope = slope * (1.0 - C);
        double atA = Upper(A);
        if (Math.Abs(A - 1.0) < 1e-9) return atA + finalSlope * (x - A);

        double fade = 1.0 - Math.Exp(-(x - A) / (1.0 - A));
        return atA + finalSlope * (x - A) + (slope - finalSlope) * (1.0 - A) * fade;
    }

    private double SlopeAt95()
    {
        double average = (1.0 - Y0) / 0.35;
        double shape = (1.0 - W) + W * (K * Math.Exp(K)) / (Math.Exp(K) - 1.0);
        return average * shape;
    }

    private double SlopeAtA()
    {
        double m = SlopeAt95();
        double u = (A - 0.95) / 0.05;
        double power = u > 0 ? Math.Pow(u, P2) : 0;
        double powerBefore = u > 0 ? Math.Pow(u, P2 - 1.0) : 0;
        double growth = Math.Exp(K2 * power) / (Math.Exp(K2) - 1.0);
        double inner = (K2 * P2 / 0.05) * powerBefore;
        return m + (UpperRise - 0.05 * m) * growth * inner;
    }
}
