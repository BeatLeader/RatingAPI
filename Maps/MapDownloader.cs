using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;

namespace RatingAPI.Maps;

// The maps folder: one folder per map, named after its hash, downloaded from BeatSaver when it's missing
public class MapDownloader
{
    private static readonly TimeSpan RequestInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan[] RetryDelays = { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15) };
    // What the ratings need of a map (the audio is deleted)
    private static readonly string[] KeptExtensions = { ".dat", ".json", ".data" };

    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Downloads = new(4, 4);
    private static readonly SemaphoreSlim Throttle = new(1, 1);
    private static DateTime lastRequest = DateTime.MinValue;
    // One download at a time per map
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> MapLocks = new(StringComparer.OrdinalIgnoreCase);

    private readonly string mapsFolder;

    public MapDownloader(string mapsFolder) => this.mapsFolder = mapsFolder;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (compatible; BeatSaverDownloader/1.0)");
        return client;
    }

    // The map's folder when it's already there
    public string? Find(string hash) =>
        new[] { hash.ToLowerInvariant(), hash.ToUpperInvariant() }
            .Select(name => Path.Combine(mapsFolder, name))
            .FirstOrDefault(Directory.Exists);

    // The map's folder, downloaded when it's missing. Null: not on BeatSaver, or the download failed.
    public async Task<string?> GetAsync(string hash)
    {
        if (Find(hash) is string existing) return existing;

        var mapLock = MapLocks.GetOrAdd(hash, _ => new SemaphoreSlim(1, 1));
        await mapLock.WaitAsync();
        try
        {
            if (Find(hash) is string downloaded) return downloaded;
            await Downloads.WaitAsync();
            try
            {
                return await DownloadAsync(hash);
            }
            finally
            {
                Downloads.Release();
            }
        }
        finally
        {
            mapLock.Release();
        }
    }

    public string? Get(string hash) => GetAsync(hash).GetAwaiter().GetResult();

    private async Task<string?> DownloadAsync(string hash)
    {
        var map = await RequestAsync($"map {hash}", () => Http.GetStringAsync($"https://beatsaver.com/api/maps/hash/{hash}"));
        if (map == null || DownloadUrlOf(map, hash) is not string url) return null;

        var zip = await RequestAsync($"the zip of map {hash}", () => Http.GetByteArrayAsync(url));
        if (zip == null) return null;

        string folder = Path.Combine(mapsFolder, hash.ToUpperInvariant());
        using var archive = new ZipArchive(new MemoryStream(zip));
        Directory.CreateDirectory(folder);
        archive.ExtractToDirectory(folder, overwriteFiles: true);
        foreach (var file in Directory.GetFiles(folder).Where(f => !KeptExtensions.Any(f.EndsWith)))
        {
            try { File.Delete(file); }
            catch (IOException) { } // Left there: it only takes space
        }
        return folder;
    }

    private static string? DownloadUrlOf(string mapJson, string hash)
    {
        using var map = JsonDocument.Parse(mapJson);
        foreach (var version in map.RootElement.GetProperty("versions").EnumerateArray())
        {
            if (string.Equals(version.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase))
            {
                return version.GetProperty("downloadURL").GetString();
            }
        }
        return null;
    }

    // Requests are spaced by RequestInterval and retried on HTTP errors. Null when all the tries failed.
    private static async Task<T?> RequestAsync<T>(string what, Func<Task<T>> request) where T : class
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await WaitForTurnAsync();
                return await request();
            }
            catch (HttpRequestException e) when (attempt < RetryDelays.Length)
            {
                Console.WriteLine($"Getting {what} failed ({e.Message}), trying again in {RetryDelays[attempt].TotalSeconds}s...");
                await Task.Delay(RetryDelays[attempt]);
            }
            catch (Exception e)
            {
                Console.WriteLine($"Getting {what} failed: {e.Message}");
                return null;
            }
        }
    }

    private static async Task WaitForTurnAsync()
    {
        await Throttle.WaitAsync();
        try
        {
            var wait = lastRequest + RequestInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            lastRequest = DateTime.UtcNow;
        }
        finally
        {
            Throttle.Release();
        }
    }
}
