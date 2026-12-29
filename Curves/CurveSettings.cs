namespace RatingAPI.Curves;

// How each map's acc curve differs from the base curve (AccCurve.Build)
public class CurveSettings
{
    public static CurveSettings Current { get; set; } = new();

    // Off: every map gets the base curve
    public bool Enabled { get; set; } = true;

    // ---- Slider tilt. Maps with many sliders were worth more than others of their stars, while their top scores sit as close
    // to the predicted acc. Their curve is multiplied by e^(SliderTilt x slider share x distance in %), distance = SliderTiltRange
    // x tanh((acc - predicted acc) / SliderTiltRange): higher above the predicted acc, lower under it, levelling off towards
    // SliderTiltRange. A hard limit there bent the curve: up to x1.8 its slope on slider-heavy maps. 0 = off.
    public double SliderTilt { get; set; } = 0.2;
    public double SliderTiltRange { get; set; } = 0.015;

    // ---- The top of the base curve. Above TopFrom, the base table's rise over its value at TopFrom is multiplied by TopScale:
    // near-perfect scores, which mostly happen on very short maps (20-70 notes). 1 = the table as it is; 0.5 brings Quiet Water 100% from
    // 687 to 606pp.
    public double TopScale { get; set; } = 0.5;
    public double TopFrom { get; set; } = 0.9975;
}
