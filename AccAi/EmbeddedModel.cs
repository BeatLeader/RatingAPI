using Microsoft.ML.OnnxRuntime;

namespace RatingAPI.AccAi;

// The ONNX models are embedded in the DLL (RatingAPI.csproj)
internal static class EmbeddedModel
{
    public static InferenceSession Load(string fileName, Microsoft.ML.OnnxRuntime.SessionOptions? options = null)
    {
        var assembly = typeof(EmbeddedModel).Assembly;
        using var stream = assembly.GetManifestResourceStream($"RatingAPI.{fileName}")
            ?? throw new FileNotFoundException($"{fileName} isn't embedded in {assembly.GetName().Name}.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return options == null ? new InferenceSession(memory.ToArray()) : new InferenceSession(memory.ToArray(), options);
    }
}
