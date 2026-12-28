using System.Text.Json;
using AccessibleDex;
Console.OutputEncoding = System.Text.Encoding.UTF8;
// Tries the real download of everything into a folder.
if (args[0] == "download")
{
    var dex = Dex.Packed();
    var media = new Media(args[1], dex);
    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(8));
    Console.WriteLine(await media.Everything(null, limit.Token));
    foreach (var one in dex.Data.Species) if (!File.Exists(Path.Combine(args[1], "Entries", one.Id + ".json"))) { Console.WriteLine("No entries: " + one.Name); }
    foreach (var entry in dex.Data.Entries)
    {
        if (!File.Exists(Path.Combine(args[1], "Pictures", entry.Id + ".png"))) Console.WriteLine("No picture: " + entry.Name);
        if (!Directory.EnumerateFiles(Path.Combine(args[1], "Cries"), entry.Id + ".*").Any()) Console.WriteLine("No cry: " + entry.Name);
    }
    return;
}
if (args[0] == "show") { Show.Print(args[1..]); return; }

// Writes Core/dex.json from PokéAPI's tables: dotnet run --project Tools/DexBuilder -- Core/dex.json
var none = new DexData(DexBuilder.Format, default, [], [], [], [], [], [], [], []);
var data = await DexUpdate.Fetch(new Media(Path.GetTempPath(), new Dex(none)), DateOnly.FromDateTime(DateTime.UtcNow), CancellationToken.None);
File.WriteAllBytes(args[0], JsonSerializer.SerializeToUtf8Bytes(data));
Console.WriteLine($"{data.Species.Length} Pokémon, {data.Entries.Length} with forms, {data.Evolutions.Length} evolutions, {data.Abilities.Length} abilities, {data.Types.Length} types");
