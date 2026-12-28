using System.Reflection;
using System.Text.Json;

namespace AccessibleDex;

internal static class AppInfo
{
    internal const string Name = "Accessible Dex";
    /// <summary>Where new versions are published on GitHub, as "owner/name". Empty until then, and nothing is asked while it is.</summary>
    internal const string Repository = "";
    internal static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version!.ToString(3);
}

internal enum FormKind { Default, Mega, Gigantamax, Regional, Other }

/// <summary>What every form of a Pokémon shares.</summary>
internal sealed record Species(int Id, string Name, string Genus, int Generation, string Color, string Shape, bool Legendary, bool Mythical, bool Baby,
    int FemaleEighths, int CatchRate, string Growth, string[] EggGroups);

internal sealed record EntryAbility(int Id, bool Hidden);

/// <summary>One Pokémon or one of its forms. Id is the number PokéAPI uses for its picture and cry.</summary>
/// <param name="Height">In tenths of a metre, 0 when unknown.</param>
/// <param name="Weight">In tenths of a kilogram, 0 when unknown.</param>
/// <param name="Stats">HP, Attack, Defense, Special Attack, Special Defense, Speed.</param>
internal sealed record Entry(int Id, int SpeciesId, string Name, string Form, FormKind Kind, int Generation, int[] Types, int Height, int Weight, int[] Stats, EntryAbility[] Abilities)
{
    internal bool IsDefault => Kind == FormKind.Default;
}

internal sealed record Evolution(int From, int To, string How);
internal sealed record PokemonType(int Id, string Name);
/// <param name="Percent">200 for double damage, 50 for half, 0 for none.</param>
internal sealed record TypeEffect(int Attack, int Target, int Percent);
internal sealed record Ability(int Id, string Name, string Effect);
internal sealed record Generation(int Id, string Name, string Region);
internal sealed record GameVersion(int Id, string Slug, string Name);

/// <summary>Everything the app knows without going online.</summary>
internal sealed record DexData(DateOnly Built, Generation[] Generations, PokemonType[] Types, TypeEffect[] Effects, Ability[] Abilities, GameVersion[] Versions,
    Species[] Species, Entry[] Entries, Evolution[] Evolutions);

/// <summary>The data with quick ways to look things up.</summary>
internal sealed class Dex
{
    internal static readonly string[] StatNames = ["HP", "Attack", "Defense", "Special Attack", "Special Defense", "Speed"];
    private readonly Dictionary<int, Entry> entries;
    private readonly Dictionary<int, Species> species;
    private readonly Dictionary<int, Ability> abilities;
    private readonly Dictionary<int, string> types;
    private readonly ILookup<int, Entry> forms;
    private readonly Dictionary<(int, int), int> effects;

    internal DexData Data { get; }

    internal Dex(DexData data)
    {
        Data = data;
        entries = data.Entries.ToDictionary(entry => entry.Id);
        species = data.Species.ToDictionary(one => one.Id);
        abilities = data.Abilities.ToDictionary(one => one.Id);
        types = data.Types.ToDictionary(one => one.Id, one => one.Name);
        forms = data.Entries.OrderBy(entry => entry.IsDefault ? 0 : 1).ThenBy(entry => entry.Id).ToLookup(entry => entry.SpeciesId);
        effects = data.Effects.ToDictionary(one => (one.Attack, one.Target), one => one.Percent);
    }

    internal static Dex Packed()
    {
        using var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("dex.json") ?? throw new InvalidOperationException("dex.json is missing");
        return new(JsonSerializer.Deserialize<DexData>(file)!);
    }

    internal Entry? Find(int id) => entries.GetValueOrDefault(id);
    internal Species SpeciesOf(Entry entry) => species[entry.SpeciesId];
    internal IEnumerable<Entry> Forms(int speciesId) => forms[speciesId];
    internal Ability? Ability(int id) => abilities.GetValueOrDefault(id);
    internal string TypeName(int id) => types[id];
    internal string TypeNames(Entry entry, string between = " and ") => string.Join(between, entry.Types.Select(TypeName));
    internal IEnumerable<Evolution> Into(int id) => Data.Evolutions.Where(one => one.From == id);
    internal IEnumerable<Evolution> OutOf(int id) => Data.Evolutions.Where(one => one.To == id);

    /// <summary>How much damage an attack of this type does, as a share of the normal damage.</summary>
    internal double Damage(int attack, IEnumerable<int> targets) =>
        targets.Aggregate(1.0, (total, target) => total * effects.GetValueOrDefault((attack, target), 100) / 100);
}
