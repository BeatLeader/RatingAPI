using Parser.Map.Difficulty.V3.Base;
using Parser.Map.Difficulty.V3.Grid;

namespace RatingAPI.AccAi;

// How a note is scored, matching the scoring types BeatLeader records in replays
public enum NoteKind
{
    Normal = 0,
    ArcHead = 1,
    ArcTail = 2,
    ChainHead = 3,
    Combined = -1, // Several of them (arc head + arc tail): no one-hot slot
}

public record MapNote(double Time, int X, int Y, int Direction, int Color, double Njs, NoteKind Kind);

// The Acc AI's window: each one predicts Predicted notes, from them and the Context notes on each side. Read from the model
// (AccPredictor): 12 / 8 / 12 (32 notes in) or 32 / 32 / 32 (96 notes in).
public record WindowShape(int Context, int Predicted)
{
    public int Size => Context + Predicted + Context;
}

// The Acc AI's inputs. They must stay the same as in its training (beatsaber-replays-ai-2/data.py).
public static class NoteInputs
{
    // A note: for each color, its cell and direction (one-hot, zeros for the other color's note); 4 time gaps; the NJS; its
    // kind (one-hot)
    private const int Cells = 4 * 3;
    private const int Directions = 10;
    private const int Gaps = 2 * (Cells + Directions);
    private const int Njs = Gaps + 4;
    private const int Kind = Njs + 1;
    public const int NoteSize = Kind + 4;

    // The share of a speed modifier's NJS change the model sees (SF x1.375 instead of x1.5). The full change predicted SF too
    // low and none at all too high; with 75% speed modifier scores are in line with nomod ones (Research/modifier_check.py).
    private const double NjsSpeedShare = 0.75;

    // The map's color notes, in the order the model was trained on
    public static List<MapNote> NotesOf(DifficultyV3 map)
    {
        bool hasSliders = map.Arcs.Any() || map.Chains.Count > 0;
        return map.Notes
            .Where(n => n.x is >= 0 and < 1000 && n.y is >= 0 and < 1000 && n.Color is 0 or 1)
            .Select(n => new MapNote(n.Seconds, n.x, n.y, RotatedDirection(n.CutDirection, n.AngleOffset), n.Color, n.njs,
                hasSliders ? KindOf(n, map) : NoteKind.Normal))
            .OrderBy(n => n.Time).ThenBy(n => n.X).ThenBy(n => n.Y).ThenBy(n => n.Direction).ThenBy(n => n.Color)
            .ToList();
    }

    public static List<float[]> Encode(List<MapNote> notes, double speed, double njsMultiplier)
    {
        var encoded = new List<float[]>(notes.Count);
        Span<double> previous = [0, 0];
        foreach (var note in notes)
        {
            double sameGap = (note.Time - previous[note.Color]) / speed;
            double otherGap = (note.Time - previous[1 - note.Color]) / speed;
            previous[note.Color] = note.Time;

            var values = new float[NoteSize];
            int hand = note.Color * (Cells + Directions);
            values[hand + Math.Clamp(note.X, 0, 3) * 3 + Math.Clamp(note.Y, 0, 2)] = 1;
            values[hand + Cells + Math.Clamp(note.Direction, 0, Directions - 1)] = 1;
            WriteGap(values, Gaps + note.Color * 2, sameGap);
            WriteGap(values, Gaps + (1 - note.Color) * 2, otherGap);
            values[Njs] = (float)(note.Njs * (1 + NjsSpeedShare * (njsMultiplier * speed - 1)) / 30);
            if (note.Kind != NoteKind.Combined) values[Kind + (int)note.Kind] = 1;
            encoded.Add(values);
        }
        return encoded;
    }

    // A time gap as closeness: under half a second, then under 2 seconds
    private static void WriteGap(float[] values, int index, double gap)
    {
        values[index] = (float)(Math.Max(0, 0.5 - gap) * 2);
        values[index + 1] = (float)(Math.Max(0, 2 - gap) / 2);
    }

    // Windows first to first + count - 1, one after the other. Window i predicts the notes from i x window.Predicted; what's
    // before the map's first note and after its last is left empty (zero padding).
    public static float[] Windows(List<float[]> notes, WindowShape window, int first, int count)
    {
        var values = new float[count * window.Size * NoteSize];
        for (int slot = 0; slot < count * window.Size; slot++)
        {
            int note = (first + slot / window.Size) * window.Predicted - window.Context + slot % window.Size;
            if (note >= 0 && note < notes.Count) notes[note].CopyTo(values, slot * NoteSize);
        }
        return values;
    }

    // Chain links are worth a fixed 20 points (at the full combo multiplier). SliceCount includes the head, a regular note.
    public static int ChainLinkScore(DifficultyV3 map) => map.Chains.Sum(c => Math.Max(0, c.SliceCount - 1)) * 20 * 8;

    // As in the game: a note is an arc head or tail when an arc of its color starts or ends on it, and a chain head when a
    // chain of its color starts on it
    private static NoteKind KindOf(Note note, DifficultyV3 map)
    {
        bool arcHead = map.Arcs.Any(a => a.Color == note.Color && a.BpmTime == note.BpmTime && a.x == note.x && a.y == note.y);
        bool arcTail = map.Arcs.Any(a => a.Color == note.Color && a.TailBpmTime == note.BpmTime && a.tx == note.x && a.ty == note.y);
        bool chainHead = map.Chains.Any(c => c.Color == note.Color && c.BpmTime == note.BpmTime && c.x == note.x && c.y == note.y);

        return (arcHead, arcTail, chainHead) switch
        {
            (false, false, false) => NoteKind.Normal,
            (true, false, false) => NoteKind.ArcHead,
            (false, true, false) => NoteKind.ArcTail,
            (false, false, true) => NoteKind.ChainHead,
            _ => NoteKind.Combined,
        };
    }

    // The angle of each cut direction (up, down, left, right, up left, up right, down left, down right)
    private static readonly int[] DirectionAngles = { 180, 0, 90, 270, 135, 225, 45, 315 };

    // A cut direction turned by the note's angle offset, to the nearest direction. 8 = any direction.
    private static int RotatedDirection(int direction, double angleOffset)
    {
        if (direction == 8) return 8;
        int angle = (DirectionAngles[direction] - (int)Math.Round(angleOffset / 45) * 45) % 360;
        return Array.IndexOf(DirectionAngles, angle < 0 ? angle + 360 : angle);
    }
}
