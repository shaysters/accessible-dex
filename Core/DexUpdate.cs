using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace AccessibleDex;

/// <summary>Builds the data again from PokéAPI, so new Pokémon arrive without a new version of the app.</summary>
internal static class DexUpdate
{
    private const string FileName = "Dex.json";

    internal static async Task<DexData> Fetch(Media media, DateOnly today, CancellationToken c)
    {
        var tables = new ConcurrentDictionary<string, Table>();
        await Parallel.ForEachAsync(DexBuilder.Tables, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = c }, async (name, c) =>
        {
            byte[] text = await media.Get($"{Media.Raw}pokeapi/master/data/v2/csv/{name}.csv", c).ConfigureAwait(false) ?? throw new HttpRequestException($"{name} is gone");
            tables[name] = new(Encoding.UTF8.GetString(text));
        }).ConfigureAwait(false);
        return DexBuilder.Build(name => tables[name], today);
    }

    /// <summary>The names of what is new, or null when the new data lacks something the app has now and must not be used.</summary>
    internal static string[]? Compare(DexData now, DexData next)
    {
        var after = next.Entries.Select(entry => entry.Id).ToHashSet();
        if (now.Entries.Any(entry => !after.Contains(entry.Id))) return null;
        var before = now.Entries.Select(entry => entry.Id).ToHashSet();
        return [.. next.Entries.Where(entry => !before.Contains(entry.Id)).Select(entry => entry.Name)];
    }

    internal static void Save(string folder, DexData data) => new JsonStore<DexData>(folder, FileName, data, disposable: true).Save(data);

    /// <summary>The fetched data when it is newer than what came with the app and still sound, otherwise what came with the app.</summary>
    internal static Dex Load(string folder)
    {
        var packed = Dex.Packed();
        var kept = new JsonStore<DexData>(folder, FileName, packed.Data, disposable: true).Value;
        if (kept.Format != packed.Data.Format || kept.Built <= packed.Data.Built || Compare(packed.Data, kept) == null) return packed;
        try { return new(kept); }
        catch (Exception error) when (error is ArgumentException or NullReferenceException) { return packed; }
    }
}
