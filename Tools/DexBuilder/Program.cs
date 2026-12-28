using System.Text.Json;
using DexForAll;
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args[0] == "show") { Show.Print(args[1..]); return; }

// Writes Core/dex.json from PokéAPI's tables: dotnet run --project Tools/DexBuilder -- Core/dex.json
var none = new DexData(default, [], [], [], [], [], [], [], []);
var data = await DexUpdate.Fetch(new Media(Path.GetTempPath(), new Dex(none)), DateOnly.FromDateTime(DateTime.UtcNow), CancellationToken.None);
File.WriteAllBytes(args[0], JsonSerializer.SerializeToUtf8Bytes(data));
Console.WriteLine($"{data.Species.Length} Pokémon, {data.Entries.Length} with forms, {data.Evolutions.Length} evolutions, {data.Abilities.Length} abilities, {data.Types.Length} types");
