using Analyzer.BeatmapScanner.Data;
using RatingAPI.Curves;
using RatingAPI.Pp;
using System.Text.Json.Serialization;

namespace RatingAPI.Ratings;

// A map's ratings with one speed modifier
public class RatingResult
{
    [JsonPropertyName("predicted_acc")]
    public double PredictedAcc { get; set; }
    [JsonPropertyName("acc_rating")]
    public double AccRating { get; set; }
    [JsonPropertyName("lack_map_calculation")]
    public LackMapCalculation LackMapCalculation { get; set; } = new();
    // The map's acc curve
    [JsonPropertyName("pointlist")]
    public List<Point> PointList { get; set; } = new();
    // What a 96% score is worth
    [JsonPropertyName("stars")]
    public double Stars { get; set; }
    // Seconds from the first to the last object, at normal speed
    [JsonPropertyName("song_length")]
    public float Length { get; set; }
    // The difficulty's, from Info.dat: the speed modifier isn't applied
    [JsonPropertyName("njs")]
    public float Njs { get; set; }
    [JsonPropertyName("breakdown")]
    public RatingBreakdown? Breakdown { get; set; }
    // The modifier's song speed (SpeedModifier): the high ebpm correction of the acc rating is for nomod only
    [JsonIgnore]
    public double Speed { get; set; } = 1;

    // The acc rating, curve and stars follow from the predicted acc and the Analyzer's values: call after changing those
    public void Recalculate()
    {
        var map = LackMapCalculation;
        AccRating = Ratings.AccRating.Rate(PredictedAcc, map.PassRating, map.TechRating, map.HitDistance, map.HardSwingRatio, Speed == 1 ? map.PeakEbpm : 0,
            Speed == 1 ? map.TechRating : 0, map.OneSaber);
        PointList = AccCurve.Build(new CurveInputs(PredictedAcc, map.SliderPercentage, map.NoteCount, map.NoteSpan));
        RecalculateStars();
    }

    public void RecalculateStars() =>
        Stars = PpCalculator.ToStars(new MapRatings((float)AccRating, (float)LackMapCalculation.PassRating,
            (float)LackMapCalculation.TechRating, AccCurve.ToVectors(PointList), (float)PredictedAcc));
}

// The Analyzer's part of the ratings
public class LackMapCalculation
{
    [JsonPropertyName("balanced_pass_diff")]
    public double PassRating { get; set; }
    [JsonPropertyName("balanced_tech")]
    public double TechRating { get; set; }
    [JsonPropertyName("multi_percentage")]
    public double MultiPercentage { get; set; }
    [JsonPropertyName("linear_percentage")]
    public double LinearPercentage { get; set; }
    // Sliders and curved sliders per swing (0-1)
    [JsonPropertyName("slider_percentage")]
    public double SliderPercentage { get; set; }
    // Inputs of the acc rating (Analyzer Ratings)
    public double HitDistance { get; set; }
    public double HardSwingRatio { get; set; }
    // Color notes, and the real seconds from the first to the last
    [JsonPropertyName("note_count")]
    public int NoteCount { get; set; }
    [JsonPropertyName("note_span")]
    public double NoteSpan { get; set; }
    // The fastest 4 swings in a row of a hand, on average, in effective BPM
    [JsonPropertyName("peak_ebpm")]
    public double PeakEbpm { get; set; }
    // A OneSaber map (AccRating.OneSaberAcc)
    [JsonPropertyName("one_saber")]
    public bool OneSaber { get; set; }
    [JsonPropertyName("statistics")]
    public Statistics Statistics { get; set; } = new();
}
