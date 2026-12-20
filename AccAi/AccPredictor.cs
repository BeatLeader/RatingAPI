using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Parser.Map.Difficulty.V3.Base;

namespace RatingAPI.AccAi;

// What the Acc AI expects of a map. MapAcc: the accuracy (0-1) of a good player's best run. NoteAccs: the share of the 15
// accuracy points expected on each note, at NoteTimes (song seconds).
public record AccPrediction(double MapAcc, IReadOnlyList<float> NoteAccs, IReadOnlyList<double> NoteTimes);

// The Acc AI (model_sleep_bl.onnx, trained on replays): predicts the accuracy of every note from the notes around it
public static class AccPredictor
{
    // Windows per ONNX call. Each call has a fixed cost, so a whole map in a few calls is much faster than small batches.
    private const int BatchSize = 512;

    // ACCAI_MODEL: the path of another .onnx to use instead of the embedded one, to compare models without building again
    private static readonly string? ModelPath = Environment.GetEnvironmentVariable("ACCAI_MODEL") is { Length: > 0 } path ? path : null;
    private static string ModelFile => ModelPath ?? "model_sleep_bl.onnx";
    private const string InputName = "input_1";
    private const string OutputName = "time_distributed_2";

    // One session per thread, each running on that thread only: maps are rated in parallel
    private static readonly ThreadLocal<InferenceSession> Session = new(() =>
    {
        var options = new Microsoft.ML.OnnxRuntime.SessionOptions
        {
            IntraOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
        };
        var session = ModelPath != null ? new InferenceSession(ModelPath, options) : EmbeddedModel.Load(ModelFile, options);
        int noteSize = session.InputMetadata[InputName].Dimensions[^1];
        if (noteSize != NoteInputs.NoteSize)
        {
            throw new InvalidOperationException($"{ModelFile} expects {noteSize} values per note, NoteInputs makes {NoteInputs.NoteSize}.");
        }
        return session;
    });

    // The model's window, from its shapes: input (batch, Size, NoteSize), output (batch, Predicted, 1)
    private static readonly Lazy<WindowShape> Window = new(() =>
    {
        var session = Session.Value!;
        int size = session.InputMetadata[InputName].Dimensions[1];
        int predicted = session.OutputMetadata[OutputName].Dimensions[1];
        if (predicted <= 0 || size < predicted || (size - predicted) % 2 != 0)
        {
            throw new InvalidOperationException($"{ModelFile} has windows of {size} notes predicting {predicted}: not context + predicted + context.");
        }
        return new WindowShape((size - predicted) / 2, predicted);
    });

    // speed: the speed modifier's multiplier of the song speed. njsMultiplier: the extra NJS multiplier of the modifiers
    // that don't raise the NJS as much as the speed (BFS, BSF)
    public static AccPrediction Predict(DifficultyV3 map, double speed = 1, double njsMultiplier = 1)
    {
        var notes = NoteInputs.NotesOf(map);
        if (notes.Count == 0) return new AccPrediction(0, [], []);

        var noteAccs = PredictNotes(NoteInputs.Encode(notes, speed, njsMultiplier));
        var noteTimes = notes.Select(n => n.Time).ToList();
        double runAcc = RunAccuracy(noteAccs, NoteInputs.ChainLinkScore(map));
        double mapSeconds = (noteTimes[^1] - noteTimes[0] + 4) / speed + 2;
        double mapAcc = Farmability.Enabled ? Farmability.BestRun(runAcc, noteAccs.Count, mapSeconds) : runAcc;
        return new AccPrediction(mapAcc, noteAccs, noteTimes);
    }

    private static List<float> PredictNotes(List<float[]> notes)
    {
        var window = Window.Value;
        var accs = new List<float>(notes.Count);
        // At least one window: a map shorter than a window is padded with empty notes on both sides
        int windows = (notes.Count + window.Predicted - 1) / window.Predicted;
        for (int first = 0; first < windows; first += BatchSize)
        {
            int count = Math.Min(BatchSize, windows - first);
            var input = NamedOnnxValue.CreateFromTensor(InputName,
                new DenseTensor<float>(NoteInputs.Windows(notes, window, first, count), new[] { count, window.Size, NoteInputs.NoteSize }));
            using var output = Session.Value!.Run(new[] { input }, new[] { OutputName });
            accs.AddRange(output.First().AsEnumerable<float>().Select(acc => Math.Max(0, acc)));
        }
        // The last window is padded with empty notes: only the map's notes are kept
        accs.RemoveRange(notes.Count, accs.Count - notes.Count);
        return accs;
    }

    // The accuracy of a full combo: 100 points for a full swing and up to 15 for the accuracy, times the combo multiplier
    private static double RunAccuracy(List<float> noteAccs, int chainLinkScore)
    {
        float score = 0, maxScore = 0;
        for (int i = 0; i < noteAccs.Count; i++)
        {
            float multiplier = ComboMultiplier(i + 1);
            score += (noteAccs[i] * 15 + 100) * multiplier;
            maxScore += 115 * multiplier;
        }
        score += chainLinkScore;
        maxScore += chainLinkScore;
        return score / maxScore;
    }

    private static int ComboMultiplier(int combo) => combo switch { <= 1 => 1, <= 5 => 2, <= 13 => 4, _ => 8 };
}
