using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace RatingAPI.AccAi;

// The map type ("acc", "tech", "midspeed", "speed" or "extreme") from a map's ratings. Trained by
// Training/train_tagging_model.py.
public static class MapTagger
{
    private static readonly Lazy<InferenceSession> Session = new(() => EmbeddedModel.Load("tagging_model.onnx"));

    public static string Tag(float acc, float tech, float pass)
    {
        var input = new DenseTensor<float>(new[] { acc, tech, pass }, new[] { 1, 3 });
        using var results = Session.Value.Run(new[] { NamedOnnxValue.CreateFromTensor("float_input", input) });
        return results.First().AsTensor<string>().First();
    }
}
