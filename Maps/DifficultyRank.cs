namespace RatingAPI.Maps;

// Difficulties are numbers in Info.dat and the API's routes, and names elsewhere
public static class DifficultyRank
{
    private static readonly (int Rank, string Name)[] Difficulties =
    {
        (1, "Easy"), (3, "Normal"), (5, "Hard"), (7, "Expert"), (9, "ExpertPlus"),
    };

    public static string NameOf(int rank) =>
        Difficulties.FirstOrDefault(d => d.Rank == rank).Name ?? rank.ToString();

    // Unknown names: ExpertPlus
    public static int Of(string name)
    {
        int rank = Difficulties.FirstOrDefault(d => d.Name == name).Rank;
        return rank > 0 ? rank : 9;
    }
}
