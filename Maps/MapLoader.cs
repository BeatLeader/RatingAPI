using beatleader_parser;
using Parser.Map;
using Parser.Map.Difficulty.V3.Base;
using Parser.Utils;

namespace RatingAPI.Maps;

// A difficulty ready to be rated. Njs: the base one, from Info.dat
public record LoadedDifficulty(DifficultyV3 Data, string Mode, string Difficulty, float Bpm, float Njs);

public static class MapLoader
{
    // A difficulty from a map folder, null when it isn't there. rank: 1, 3, 5, 7 or 9 (DifficultyRank)
    public static LoadedDifficulty? FromFolder(string folder, string mode, int rank)
    {
        // Only this difficulty is parsed (a map can have 5+ of them); all of them when its name in Info.dat isn't the usual one
        var parser = new Parse();
        return Find(parser.TryLoadPath(folder, BaseMode(mode), DifficultyRank.NameOf(rank)), mode, rank)
            ?? Find(parser.TryLoadPath(folder), mode, rank);
    }

    // The same from a zip's download link
    public static LoadedDifficulty? FromLink(string link, string mode, int rank) => Find(new Parse().TryDownloadLink(link), mode, rank);

    private static LoadedDifficulty? Find(BeatmapV3? map, string mode, int rank)
    {
        var difficulty = map?.Difficulties.FirstOrDefault(d => d.Characteristic == BaseMode(mode)
            && (d.BeatMap._difficultyRank == rank || d.BeatMap._difficulty == DifficultyRank.NameOf(rank)));
        if (difficulty == null) return null;
        return new LoadedDifficulty(Transform(difficulty.Data, mode), mode, DifficultyRank.NameOf(rank),
            map!.Info._beatsPerMinute, difficulty.BeatMap._noteJumpMovementSpeed);
    }

    // ---- BeatLeader's custom modes: a mirrored version of a difficulty ----------------------------------------------------------

    // The mode in the map's files
    private static string BaseMode(string mode) => mode == "InvertedStandard" ? "Standard" : mode;

    private static DifficultyV3 Transform(DifficultyV3 map, string mode)
    {
        const int lines = 4;
        return mode switch
        {
            "VerticalStandard" => ChiralitySupport.Mirror_Vertical(map, flip_rows: false, remove_walls: false, is_ME: false),
            "HorizontalStandard" => ChiralitySupport.Mirror_Horizontal(map, lines, flip_lines: false, remove_walls: false, is_ME: false),
            "InverseStandard" => ChiralitySupport.Mirror_Inverse(map, lines, flip_lines: true, flip_rows: true, remove_walls: false, is_ME: false),
            "InvertedStandard" => ChiralitySupport.Mirror_Inverse(map, lines, flip_lines: false, flip_rows: false, remove_walls: false, is_ME: false),
            _ => map,
        };
    }
}
