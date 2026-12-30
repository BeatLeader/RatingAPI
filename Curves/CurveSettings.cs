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
    // Where the tilt pivots: this far under the predicted acc (0 = at it). On slider-heavy maps the top players finish just under
    // the predicted acc, where a tilt pivoting at it lowered their pay: pivoting 1 point under raises it there. Slider share
    // 0.2-0.3, top 100 / ranks 5001-20000 worth -3.8% / +0.3% -> -2.5% / 0.0% (goal 5 shape -2.7% -> -1.2%). Tilt 0.4 or
    // tilting above the predicted acc only paid ranks 1001-20000 less instead.
    public double SliderTiltAnchor { get; set; } = 0.01;

    // ---- The top of the base curve. Above TopFrom, the base table's rise over its value at TopFrom is multiplied by TopScale:
    // near-perfect scores, which mostly happen on very short maps (20-70 notes). 1 = the table as it is; 0.6 with the grind cut
    // (GrindNotes 150): Quiet Water 100% 548pp, PpMultiplier 1.0985.
    public double TopScale { get; set; } = 0.6;
    public double TopFrom { get; set; } = 0.9975;

    // ---- Few notes (AccCurve.Stretched): under the predicted acc, the error stretched by FewNotesStretch at FewNotesFull notes
    // and under, fading to none at FewNotesEnd; FewNotesRange (in ln of the error ratio) is how far under it it reaches. 0 = off.
    public double FewNotesStretch { get; set; } = 1;
    public double FewNotesFull { get; set; } = 20;
    public double FewNotesEnd { get; set; } = 60;
    public double FewNotesRange { get; set; } = 0.98;

    // ---- Grind (AccCurve.GrindKeep): above the predicted acc, maps under GrindNotes notes keep sqrt(notes / GrindNotes) of
    // the curve's rise, reached over GrindSoften points. 0 = off.
    public double GrindNotes { get; set; } = 150;
    public double GrindSoften { get; set; } = 0.1;
}
