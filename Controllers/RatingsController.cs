using Microsoft.AspNetCore.Mvc;
using RatingAPI.AccAi;
using RatingAPI.Maps;
using RatingAPI.Ratings;

namespace RatingAPI.Controllers;

// The HTTP API: maps by hash or by download link. diff: the difficulty's rank (1, 3, 5, 7 or 9)
public class RatingsController : Controller
{
    private readonly MapDownloader maps;

    public RatingsController(IConfiguration configuration) => maps = new MapDownloader(configuration.GetValue<string>("MapsPath") ?? "");

    // A map's ratings by speed modifier. Empty when it has no such difficulty.
    [HttpGet("~/ppai2/{hash}/{mode}/{diff}")]
    public ActionResult<Dictionary<string, RatingResult>> Get(string hash, string mode, int diff)
    {
        if (maps.Get(hash) is not string folder) return NotFound();
        return Rate(MapLoader.FromFolder(folder, mode, diff));
    }

    [HttpGet("~/ppai2/link/{mode}/{diff}")]
    public ActionResult<Dictionary<string, RatingResult>> GetByLink(string mode, int diff, [FromQuery] string link) =>
        Rate(MapLoader.FromLink(link, mode, diff), only: new[] { "SS", "none", "FS", "SFS" });

    private static Dictionary<string, RatingResult> Rate(LoadedDifficulty? map, string[]? only = null) =>
        map == null ? new() : MapRater.Rate(map, only);

    // The map type from a map's ratings
    [HttpGet("~/ppai2/tag")]
    public ActionResult<string> Tag([FromQuery] float acc, [FromQuery] float pass, [FromQuery] float tech) => MapTagger.Tag(acc, tech, pass);

    // The Acc AI's prediction of every note. scale: the speed multiplier
    [HttpGet("~/json/{hash}/{mode}/{diff}/full/time-scale/{scale}")]
    public ActionResult<Dictionary<string, object>?> GetNotes(string hash, string mode, int diff, double scale)
    {
        if (maps.Get(hash) is not string folder) return NotFound();
        return PredictNotes(MapLoader.FromFolder(folder, mode, diff), scale);
    }

    [HttpGet("~/json/link/{mode}/{diff}/full/time-scale/{scale}")]
    public ActionResult<Dictionary<string, object>?> GetNotesByLink(string mode, int diff, double scale, [FromQuery] string link) =>
        PredictNotes(MapLoader.FromLink(link, mode, diff), scale);

    private static Dictionary<string, object>? PredictNotes(LoadedDifficulty? map, double speed)
    {
        if (map == null) return null;
        var prediction = AccPredictor.Predict(map.Data, speed);
        return new Dictionary<string, object>
        {
            ["notes"] = new Dictionary<string, object>
            {
                ["columns"] = new[] { "acc", "note_time" },
                ["rows"] = prediction.NoteAccs.Select((acc, i) => new[] { acc, prediction.NoteTimes[i] }),
                ["AIacc"] = prediction.MapAcc,
            },
        };
    }
}
