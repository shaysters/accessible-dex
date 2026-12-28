using System.Globalization;
using System.Text;

namespace AccessibleDex;

/// <summary>Something the page of a Pokémon can lead to.</summary>
internal sealed record PageLink(int Id, string Text) { public override string ToString() => Text; }

/// <summary>The words on the page of a Pokémon and in the list.</summary>
internal static class PageText
{
    internal static string Row(Dex dex, Collection collection, Entry entry)
    {
        string row = $"{entry.Name}, {entry.SpeciesId}, {dex.TypeNames(entry)}";
        if (collection.Has(Mark.Caught, entry.Id)) row += ", caught";
        else if (collection.Has(Mark.Seen, entry.Id)) row += ", seen";
        return collection.Has(Mark.Favourite, entry.Id) ? row + ", favourite" : row;
    }

    internal static string About(Dex dex, Entry entry, Description? picture)
    {
        var species = dex.SpeciesOf(entry);
        var text = new StringBuilder();
        void Line(string line) => text.Append(line).Append("\r\n");
        void Part(string title) { Line(""); Line(title); }

        Line($"{entry.Name}, number {entry.SpeciesId}{(species.Genus == "" ? "" : ", " + species.Genus)}");
        Line($"Type: {dex.TypeNames(entry)}");
        string rank = species.Mythical ? "Mythical Pokémon" : species.Legendary ? "Legendary Pokémon" : species.Baby ? "Baby Pokémon" : "";
        if (rank != "") Line(rank);

        Part("What it looks like");
        if (picture == null) Line(Descriptions.NoPicture.Contains(entry.Id) ? "There is no picture of this form." : "This picture has not been described yet.");
        else { Line(picture.Short); Line(picture.Full); }

        Part("Evolutions");
        var evolutions = Evolutions(dex, entry);
        if (evolutions.Length == 0) Line("It does not evolve.");
        foreach (var one in evolutions) Line(one.Text);

        Part("In battle");
        foreach (var (title, wanted) in new (string, double)[] { ("Very weak to (4 times damage)", 4), ("Weak to (double damage)", 2), ("Resists (half damage)", .5), ("Strongly resists (quarter damage)", .25), ("Not affected by", 0) })
        {
            var hits = dex.Data.Types.Where(type => dex.Damage(type.Id, entry.Types) == wanted).Select(type => type.Name).ToArray();
            if (hits.Length > 0) Line($"{title}: {string.Join(", ", hits)}");
        }
        foreach (int type in entry.Types)
        {
            var strong = dex.Data.Types.Where(target => dex.Damage(type, [target.Id]) == 2).Select(target => target.Name).ToArray();
            Line(strong.Length > 0 ? $"Its {dex.TypeName(type)} moves are strong against: {string.Join(", ", strong)}" : $"Its {dex.TypeName(type)} moves are not strong against any type");
        }

        Part("Facts");
        var generation = dex.Data.Generations.FirstOrDefault(one => one.Id == entry.Generation);
        Line($"First seen in: {generation?.Name ?? $"Generation {entry.Generation}"}{(!entry.IsDefault || string.IsNullOrEmpty(generation?.Region) ? "" : ", " + generation.Region)}");
        Line($"Height: {Height(entry.Height)}");
        Line($"Weight: {Weight(entry.Weight)}");
        if (species.Color != "" && entry.IsDefault) Line($"Colour: {species.Color}");
        if (species.Shape != "" && entry.IsDefault) Line($"Body shape: {species.Shape}");
        Line($"Gender: {Gender(species.FemaleEighths)}");
        if (species.EggGroups.Length > 0) Line($"Egg groups: {string.Join(", ", species.EggGroups)}");
        Line($"Catch rate: {species.CatchRate} out of 255{(species.CatchRate >= 150 ? ", easy" : species.CatchRate <= 45 ? ", hard" : "")}");

        Part("Abilities");
        if (entry.Abilities.Length == 0) Line("Not known yet.");
        foreach (var own in entry.Abilities)
            if (dex.Ability(own.Id) is { } ability) Line($"{ability.Name}{(own.Hidden ? " (hidden ability)" : "")}{(ability.Effect == "" ? "" : ": " + ability.Effect)}");

        Part("Stats");
        for (int i = 0; i < entry.Stats.Length; i++) Line($"{Dex.StatNames[i]}: {entry.Stats[i]}");
        Line($"Total: {entry.Stats.Sum()}");
        return text.ToString();
    }

    internal static string Entries(IReadOnlyList<DexEntry> entries)
    {
        var text = new StringBuilder("\r\nPokédex entries\r\n");
        if (entries.Count == 0) text.Append("There are none yet.\r\n");
        foreach (var entry in entries) text.Append($"{string.Join(", ", entry.Games)}: {entry.Text}\r\n");
        return text.ToString();
    }

    /// <summary>Everything it came from, nearest first, then everything it can become, each branch to its end.</summary>
    internal static PageLink[] Evolutions(Dex dex, Entry entry)
    {
        var own = dex.Evolving(entry);
        var lines = new List<PageLink>();
        var met = new HashSet<int> { own.Id };
        string Name(int id) => dex.Find(id)!.Name;
        void Before(int id)
        {
            foreach (var one in dex.OutOf(id).Where(one => met.Add(one.From)))
            {
                lines.Add(new(one.From, $"{(id == entry.Id ? "Evolves" : $"{Name(id)} evolves")} from {Name(one.From)}, {one.How}"));
                Before(one.From);
            }
        }
        void After(int id)
        {
            foreach (var one in dex.Into(id).Where(one => met.Add(one.To)))
            {
                lines.Add(new(one.To, $"{(id == entry.Id ? "Evolves" : id == own.Id ? $"{Name(id)} evolves" : $"Then {Name(id)} evolves")} into {Name(one.To)}, {one.How}"));
                After(one.To);
            }
        }
        Before(own.Id);
        After(own.Id);
        return [.. lines];
    }

    internal static PageLink[] Links(Dex dex, Entry entry) =>
    [
        .. Evolutions(dex, entry),
        .. dex.Forms(entry.SpeciesId).Where(form => form.Id != entry.Id).Select(form => new PageLink(form.Id, $"{(form.IsDefault ? "Usual form" : "Other form")}: {form.Name}, {dex.TypeNames(form)}"))
    ];

    internal static string Height(int tenths)
    {
        if (tenths == 0) return "not known";
        int inches = (int)Math.Round(tenths / 0.254);
        return $"{Number(tenths / 10.0)} metres ({Count(inches / 12, "foot", "feet")} {Count(inches % 12, "inch", "inches")})";
    }

    internal static string Weight(int tenths) => tenths == 0 ? "not known" : $"{Number(tenths / 10.0)} kilograms ({Number(Math.Round(tenths / 4.5359237, 1))} pounds)";

    internal static string Gender(int femaleEighths) => femaleEighths switch
    {
        < 0 => "none", 0 => "always male", 8 => "always female",
        _ => $"{Number(100 - femaleEighths * 12.5)}% male, {Number(femaleEighths * 12.5)}% female"
    };

    private static string Count(int number, string one, string more) => $"{number} {(number == 1 ? one : more)}";
    private static string Number(double value) => value.ToString("#,0.#", CultureInfo.InvariantCulture);
}
