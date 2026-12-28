using System.Net;
using System.Text.Json;

namespace AccessibleDex;

internal sealed record DexEntry(string[] Games, string Text);
internal sealed record DownloadProgress(int Done, int All, int Failed);

/// <summary>Fetches pictures, cries and Pokédex entries from PokéAPI when they are first needed and keeps them.</summary>
internal sealed class Media
{
    internal const string Raw = "https://raw.githubusercontent.com/PokeAPI/";
    private const string Art = Raw + "sprites/master/sprites/pokemon/other/official-artwork/", Cries = Raw + "cries/main/cries/pokemon/";
    private readonly HttpClient client;
    private readonly string folder;
    private readonly Dex dex;

    internal Media(string folder, Dex dex, HttpMessageHandler? handler = null)
    {
        this.folder = folder;
        this.dex = dex;
        client = new(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(15) })
        { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 64 * 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"AccessibleDex/{AppInfo.Version}");
    }

    /// <returns>The picture file, or null when there is no picture.</returns>
    /// <exception cref="HttpRequestException">It could not be fetched.</exception>
    internal async Task<string?> Picture(int id, CancellationToken c)
    {
        string path = Path.Combine(folder, "Pictures", id + ".png");
        if (File.Exists(path)) return path;
        if (await Get($"{Art}{id}.png", c).ConfigureAwait(false) is not { } picture) return null;
        if (!picture.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47])) throw new HttpRequestException("That was not a picture");
        await Keep(path, picture, c).ConfigureAwait(false);
        return path;
    }

    private static readonly string[] Endings = [".ogg", ".mp3", ".wav"];

    /// <returns>The sound file, or null when there is no cry. Its ending says what is really in it, because the names online do not.</returns>
    internal async Task<string?> Cry(int id, bool classic, CancellationToken c)
    {
        foreach (string kind in classic ? ["legacy", "latest"] : new[] { "latest" })
        {
            string start = Path.Combine(folder, "Cries", $"{id}{(kind == "legacy" ? "-classic" : "")}");
            foreach (string ending in Endings) if (File.Exists(start + ending)) return start + ending;
            byte[]? sound;
            try { sound = await Get($"{Cries}{kind}/{id}.ogg", c).ConfigureAwait(false); }
            // Without the internet, the newer cry is better than none, if it was kept.
            catch (HttpRequestException) when (kind == "legacy" && Endings.Any(ending => File.Exists(Path.Combine(folder, "Cries", id + ending)))) { continue; }
            if (sound == null) continue;
            string path = start + (Sound.Ending(sound) ?? throw new HttpRequestException("That was not a sound"));
            await Keep(path, sound, c).ConfigureAwait(false);
            return path;
        }
        return null;
    }

    internal async Task<IReadOnlyList<DexEntry>> Entries(int speciesId, CancellationToken c)
    {
        if (KeptEntries(speciesId) is { } kept) return kept;
        if (await Get($"https://pokeapi.co/api/v2/pokemon-species/{speciesId}/", c).ConfigureAwait(false) is not { } answer) return [];
        List<(string, string)> found = [];
        try
        {
            using var json = JsonDocument.Parse(answer);
            foreach (var row in json.RootElement.GetProperty("flavor_text_entries").EnumerateArray())
                if (row.GetProperty("language").GetProperty("name").GetString() == "en")
                    found.Add((row.GetProperty("version").GetProperty("name").GetString()!, row.GetProperty("flavor_text").GetString()!));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { throw new HttpRequestException("The entries could not be read", error); }
        var entries = Tidy(found);
        await KeepEntries(speciesId, entries, c).ConfigureAwait(false);
        return entries;
    }

    /// <summary>Fetches everything not kept yet. Stopping keeps what is already there.</summary>
    internal async Task<DownloadProgress> Everything(IProgress<DownloadProgress>? progress, CancellationToken c)
    {
        int done = 0, failed = 0;
        var entries = dex.Data.Entries;
        int all = entries.Length + 1;
        progress?.Report(new(0, all, 0));
        try { await AllEntries(c).ConfigureAwait(false); }
        catch (Exception error) when (error is HttpRequestException or InvalidDataException) { failed++; }
        done++;
        progress?.Report(new(done, all, failed));
        await Parallel.ForEachAsync(entries, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = c }, async (entry, c) =>
        {
            try { await Picture(entry.Id, c).ConfigureAwait(false); await Cry(entry.Id, false, c).ConfigureAwait(false); if (entry.IsDefault && entry.Generation <= 5) await Cry(entry.Id, true, c).ConfigureAwait(false); }
            catch (HttpRequestException) { Interlocked.Increment(ref failed); }
            int now = Interlocked.Increment(ref done);
            progress?.Report(new(now, all, Volatile.Read(ref failed)));
        }).ConfigureAwait(false);
        return new(done, all, failed);
    }

    private async Task AllEntries(CancellationToken c)
    {
        if (dex.Data.Species.All(one => File.Exists(EntriesPath(one.Id)))) return;
        byte[] text = await Get(Raw + "pokeapi/master/data/v2/csv/pokemon_species_flavor_text.csv", c).ConfigureAwait(false) ?? throw new HttpRequestException("There are no entries");
        var slugs = dex.Data.Versions.ToDictionary(one => one.Id, one => one.Slug);
        var rows = new Table(System.Text.Encoding.UTF8.GetString(text)).Rows.Where(row => row.Int("language_id") == 9)
            .ToLookup(row => row.Int("species_id"), row => (slugs.GetValueOrDefault(row.Int("version_id"), ""), row["flavor_text"]));
        foreach (var species in dex.Data.Species.Where(one => rows.Contains(one.Id) && !File.Exists(EntriesPath(one.Id)))) await KeepEntries(species.Id, Tidy(rows[species.Id]), c).ConfigureAwait(false);
    }

    /// <summary>Joins games that say the same thing and mends words split over two lines.</summary>
    internal IReadOnlyList<DexEntry> Tidy(IEnumerable<(string Game, string Text)> rows)
    {
        var names = dex.Data.Versions.ToDictionary(one => one.Slug, one => one.Name);
        return [.. rows.Select(row => (Game: names.GetValueOrDefault(row.Game, row.Game), Text: Clean(row.Text)))
            .GroupBy(row => row.Text, StringComparer.OrdinalIgnoreCase).Select(same => new DexEntry([.. same.Select(row => row.Game).Distinct()], same.Last().Text))];
    }

    internal static string Clean(string text) =>
        string.Join(' ', text.Replace("\u00AD\n", "").Replace("\u00AD\f", "").Replace("\u00AD", "").Replace("-\n", "-").Replace("-\f", "-").Replace("POKéMON", "Pokémon").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private string EntriesPath(int speciesId) => Path.Combine(folder, "Entries", speciesId + ".json");

    private DexEntry[]? KeptEntries(int speciesId)
    {
        try { return File.Exists(EntriesPath(speciesId)) ? JsonSerializer.Deserialize<DexEntry[]>(File.ReadAllBytes(EntriesPath(speciesId))) : null; }
        catch (JsonException) { return null; }
    }

    private Task KeepEntries(int speciesId, IReadOnlyList<DexEntry> entries, CancellationToken c) =>
        // A brand new Pokémon may get its entries later, so having none is not remembered.
        entries.Count == 0 ? Task.CompletedTask : Keep(EntriesPath(speciesId), JsonSerializer.SerializeToUtf8Bytes(entries), c);

    /// <returns>Null when the address holds nothing.</returns>
    internal async Task<byte[]?> Get(string address, CancellationToken c)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await client.GetAsync(address, c).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsByteArrayAsync(c).ConfigureAwait(false);
            }
            catch (Exception error) when (error is HttpRequestException or IOException || error is OperationCanceledException && !c.IsCancellationRequested)
            {
                if (attempt == 3) throw new HttpRequestException("The download did not work", error);
                await Task.Delay(300 * attempt, c).ConfigureAwait(false);
            }
        }
    }

    private static async Task Keep(string path, byte[] content, CancellationToken c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string stage = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            await File.WriteAllBytesAsync(stage, content, c).ConfigureAwait(false);
            File.Move(stage, path, overwrite: true);
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
}
