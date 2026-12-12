namespace RatingAPI.Ratings;

// A modifier that changes the song speed. NjsMultiplier: on top of the speed (BFS and BSF raise the NJS half as much).
public record SpeedModifier(string Name, double Speed, double NjsMultiplier = 1)
{
    public static readonly SpeedModifier None = new("none", 1);

    public static readonly IReadOnlyList<SpeedModifier> All = new[]
    {
        new SpeedModifier("SS", 0.85),
        None,
        new SpeedModifier("FS", 1.2),
        new SpeedModifier("SFS", 1.5),
        HalfNjs("BFS", 1.2),
        HalfNjs("BSF", 1.5),
    };

    private static SpeedModifier HalfNjs(string name, double speed) => new(name, speed, ((speed - 1) / 2 + 1) / speed);
}
