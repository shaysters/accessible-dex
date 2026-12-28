namespace AccessibleDex;

/// <summary>Turns PokéAPI's tables into the app's own data. Used when the app is made and when it looks for new Pokémon.</summary>
internal sealed class DexBuilder
{
    /// <summary>Goes up when the builder makes something better, so data an earlier version of the app fetched is not used instead.</summary>
    internal const int Format = 1;

    internal static readonly string[] Tables =
    [
        "pokemon", "pokemon_species", "pokemon_species_names", "pokemon_forms", "pokemon_form_names", "pokemon_types", "pokemon_stats", "pokemon_abilities", "pokemon_evolution",
        "pokemon_egg_groups", "egg_group_prose", "growth_rate_prose", "pokemon_color_names", "pokemon_shape_prose", "ability_names", "ability_prose", "type_names", "type_efficacy",
        "item_names", "move_names", "location_names", "region_names", "generations", "generation_names", "version_groups", "versions", "version_names"
    ];

    private readonly Func<string, Table> table;
    private Dictionary<int, string> items = [], moves = [], places = [], regions = [], types = [], speciesNames = [];

    private DexBuilder(Func<string, Table> table) => this.table = table;

    /// <exception cref="InvalidDataException">The tables do not fit together.</exception>
    internal static DexData Build(Func<string, Table> table, DateOnly built)
    {
        try { return new DexBuilder(table).Build(built); }
        catch (Exception error) when (error is KeyNotFoundException or ArgumentException or InvalidOperationException) { throw new InvalidDataException("The tables do not fit together", error); }
    }

    private Dictionary<int, string> English(string name, string id, string column = "name") =>
        table(name).Rows.Where(row => row.Int("local_language_id") == 9 && row[column] != "").ToDictionary(row => row.Int(id), row => row[column]);

    private DexData Build(DateOnly built)
    {
        items = English("item_names", "item_id");
        moves = English("move_names", "move_id");
        places = English("location_names", "location_id");
        regions = English("region_names", "region_id");
        types = English("type_names", "type_id");
        speciesNames = English("pokemon_species_names", "pokemon_species_id");
        var genera = English("pokemon_species_names", "pokemon_species_id", "genus");
        var colors = English("pokemon_color_names", "pokemon_color_id");
        var shapes = English("pokemon_shape_prose", "pokemon_shape_id");
        var growth = English("growth_rate_prose", "growth_rate_id");
        var eggs = English("egg_group_prose", "egg_group_id");
        var eggsOf = table("pokemon_egg_groups").Rows.ToLookup(row => row.Int("species_id"), row => eggs[row.Int("egg_group_id")]);

        var species = table("pokemon_species").Rows.Select(row =>
        {
            int id = row.Int("id");
            return new Species(id, speciesNames.GetValueOrDefault(id) ?? Tidy(row["identifier"]), genera.GetValueOrDefault(id, ""), row.Int("generation_id"),
                colors.GetValueOrDefault(row.Int("color_id"), ""), shapes.GetValueOrDefault(row.Int("shape_id"), ""), row.Yes("is_legendary"), row.Yes("is_mythical"), row.Yes("is_baby"),
                row["gender_rate"] == "" ? -1 : row.Int("gender_rate"), row.Int("capture_rate"), growth.GetValueOrDefault(row.Int("growth_rate_id"), ""), [.. eggsOf[id]]);
        }).OrderBy(one => one.Id).ToArray();
        var byId = species.ToDictionary(one => one.Id);

        var groupGeneration = table("version_groups").Rows.ToDictionary(row => row.Int("id"), row => row.Int("generation_id"));
        var allForms = table("pokemon_forms").Rows;
        var mainForm = allForms.GroupBy(row => row.Int("pokemon_id")).ToDictionary(rows => rows.Key, rows => rows.OrderBy(row => row.Yes("is_default") ? 0 : 1).First());
        var pokemonOfForm = allForms.ToDictionary(row => row.Int("id"), row => row.Int("pokemon_id"));
        var formTitles = English("pokemon_form_names", "pokemon_form_id", "pokemon_name");
        var formNames = English("pokemon_form_names", "pokemon_form_id", "form_name");
        var typesOf = table("pokemon_types").Rows.OrderBy(row => row.Int("slot")).ToLookup(row => row.Int("pokemon_id"), row => row.Int("type_id"));
        var statsOf = table("pokemon_stats").Rows.Where(row => row.Int("stat_id") <= 6).OrderBy(row => row.Int("stat_id")).ToLookup(row => row.Int("pokemon_id"), row => row.Int("base_stat"));
        var abilitiesOf = table("pokemon_abilities").Rows.OrderBy(row => row.Int("slot")).ToLookup(row => row.Int("pokemon_id"), row => new EntryAbility(row.Int("ability_id"), row.Yes("is_hidden")));

        var entries = table("pokemon").Rows.Select(row =>
        {
            int id = row.Int("id");
            var own = byId[row.Int("species_id")];
            bool isDefault = row.Yes("is_default");
            var form = mainForm[id];
            int formId = form.Int("id");
            string slug = row["identifier"];
            string tail = form["form_identifier"];
            string name = isDefault ? own.Name : formTitles.GetValueOrDefault(formId) ?? $"{own.Name}, {Tidy(tail).ToLowerInvariant()}";
            return new Entry(id, own.Id, name, formNames.GetValueOrDefault(formId, ""), isDefault ? FormKind.Default : KindOf(slug, form.Yes("is_mega")),
                isDefault ? own.Generation : groupGeneration.GetValueOrDefault(form.Int("introduced_in_version_group_id"), own.Generation),
                [.. typesOf[id]], row.Int("height"), row.Int("weight"), [.. statsOf[id]], [.. abilitiesOf[id]]);
        }).OrderBy(entry => entry.SpeciesId).ThenBy(entry => entry.IsDefault ? 0 : 1).ThenBy(entry => entry.Id).ToArray();
        // Two forms may share a name, such as the male and female Mega Meowstic.
        foreach (var same in entries.GroupBy(entry => entry.Name).Where(rows => rows.Count() > 1).ToArray())
            foreach (var entry in same.Where(entry => !entry.IsDefault))
                entries[Array.IndexOf(entries, entry)] = entry with { Name = $"{entry.Name} ({Tidy(mainForm[entry.Id]["form_identifier"])})" };

        var defaults = entries.Where(entry => entry.IsDefault).ToDictionary(entry => entry.SpeciesId, entry => entry.Id);
        var parents = table("pokemon_species").Rows.ToDictionary(row => row.Int("id"), row => row.Int("evolves_from_species_id"));
        var evolutions = table("pokemon_evolution").Rows.Where(row => row.Yes("is_default") && parents[row.Int("evolved_species_id")] > 0).Select(row =>
        {
            int to = row.Int("evolved_species_id"), from = parents[to];
            return (From: pokemonOfForm.GetValueOrDefault(row.Int("required_pokemon_form_id"), defaults[from]), To: pokemonOfForm.GetValueOrDefault(row.Int("evolved_pokemon_form_id"), defaults[to]), How: How(row));
        }).GroupBy(one => (one.From, one.To)).Select(same => new Evolution(same.Key.From, same.Key.To, Told.GetValueOrDefault((same.Key.From, same.Key.To)) ?? string.Join(", or ", same.Select(one => one.How).Distinct()))).ToList();
        // The tables only know the one in the chest.
        if (evolutions.Find(one => one is { From: 999, To: 1000 }) is { } coins && entries.Any(entry => entry.Id == 10263) && !evolutions.Any(one => one.From == 10263)) evolutions.Add(coins with { From = 10263 });

        var usedAbilities = entries.SelectMany(entry => entry.Abilities).Select(one => one.Id).ToHashSet();
        var effects = table("ability_prose").Rows.Where(row => row.Int("local_language_id") == 9).ToDictionary(row => row.Int("ability_id"), row => PlainText(row["short_effect"]));
        var abilities = English("ability_names", "ability_id").Where(one => usedAbilities.Contains(one.Key)).Select(one => new Ability(one.Key, one.Value, effects.GetValueOrDefault(one.Key, ""))).ToArray();

        var efficacy = table("type_efficacy").Rows.Select(row => new TypeEffect(row.Int("damage_type_id"), row.Int("target_type_id"), row.Int("damage_factor"))).ToArray();
        var realTypes = entries.SelectMany(entry => entry.Types).Distinct().Select(id => new PokemonType(id, types[id])).OrderBy(type => type.Name, StringComparer.Ordinal).ToArray();
        var mainRegion = table("generations").Rows.ToDictionary(row => row.Int("id"), row => regions.GetValueOrDefault(row.Int("main_region_id"), ""));
        var generations = English("generation_names", "generation_id").Where(one => species.Any(own => own.Generation == one.Key)).OrderBy(one => one.Key).Select(one => new Generation(one.Key, $"Generation {one.Key}", mainRegion[one.Key])).ToArray();
        var versionNames = English("version_names", "version_id");
        var versions = table("versions").Rows.Select(row => new GameVersion(row.Int("id"), row["identifier"], versionNames.GetValueOrDefault(row.Int("id")) ?? Tidy(row["identifier"]))).ToArray();

        var data = new DexData(Format, built, generations, realTypes, [.. efficacy.Where(one => realTypes.Any(type => type.Id == one.Attack) && realTypes.Any(type => type.Id == one.Target) && one.Percent != 100)],
            abilities, versions, species, entries, [.. evolutions]);
        Check(data);
        return data;
    }

    private static void Check(DexData data)
    {
        if (data.Species.Length == 0) throw new InvalidDataException("No Pokémon");
        var ids = data.Entries.Select(entry => entry.Id).ToHashSet();
        foreach (var species in data.Species)
            if (data.Entries.Count(entry => entry.SpeciesId == species.Id && entry.IsDefault) != 1) throw new InvalidDataException($"{species.Name} has no page of its own");
        foreach (var entry in data.Entries)
            if (entry.Types.Length is < 1 or > 2 || entry.Stats.Length != 6) throw new InvalidDataException($"{entry.Name} is not complete");
        if (data.Evolutions.Any(one => !ids.Contains(one.From) || !ids.Contains(one.To))) throw new InvalidDataException("An evolution leads nowhere");
    }

    private static FormKind KindOf(string slug, bool mega) =>
        mega || slug.Contains("-mega") ? FormKind.Mega : slug.EndsWith("-gmax") ? FormKind.Gigantamax
        : new[] { "-alola", "-galar", "-hisui", "-paldea" }.Any(slug.Contains) && !slug.EndsWith("-cap") ? FormKind.Regional : FormKind.Other;

    private static string Tidy(string slug) => string.Join(' ', slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    internal static string PlainText(string text) =>
        string.Join(' ', System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]*)\]\{[a-z-]+:([^}]*)\}", match => match.Groups[1].Value != "" ? match.Groups[1].Value : match.Groups[2].Value.Replace('-', ' '))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string A(string thing) => ("AEIOU".Contains(thing[0]) ? "an " : "a ") + thing;

    /// <summary>Evolutions the tables do not tell apart.</summary>
    private static readonly Dictionary<(int From, int To), string> Told = new()
    {
        [(790, 791)] = "at level 53 in Sun, Ultra Sun, Sword or Scarlet",
        [(790, 792)] = "at level 53 in Moon, Ultra Moon, Shield or Violet",
        [(412, 413)] = "at level 20 if it is female and wears a plant cloak",
        [(412, 10004)] = "at level 20 if it is female and wears a sandy cloak",
        [(412, 10005)] = "at level 20 if it is female and wears a trash cloak"
    };

    /// <summary>How a Pokémon evolves, worded to follow "Evolves into Raichu".</summary>
    private string How(Table.Row row)
    {
        int level = row.Int("minimum_level"), trigger = row.Int("evolution_trigger_id");
        string Move(string column) => moves[row.Int(column)];
        var text = new List<string>
        {
            trigger switch
            {
                1 when level > 0 => $"at level {level}",
                1 => "by levelling up",
                2 => row.Int("trade_species_id") is > 0 and var other ? $"by trading it for {A(speciesNames[other])}" : "by trading",
                3 => $"by using {A(items[row.Int("trigger_item_id")])}",
                4 => $"at level {(level > 0 ? level : 20)}, with an empty place in the party and a spare Poké Ball",
                5 => "by spinning around while it holds a Sweet",
                6 => "by training in the Tower of Darkness",
                7 => "by training in the Tower of Waters",
                8 => "by landing three critical hits in one battle",
                9 => $"by losing at least {row.Int("minimum_damage_taken")} HP and then passing under the stone arch in the Dusty Bowl",
                10 => $"at level {level} in a battle",
                11 or 12 or 14 => $"by using {Move("used_move_id")} {row.Int("minimum_move_count")} times" + (trigger == 11 ? " in agile style" : trigger == 12 ? " in strong style" : ""),
                13 => $"by losing at least {row.Int("minimum_damage_taken")} HP to recoil without fainting",
                15 => "by levelling up after defeating three Bisharp that hold a Leader’s Crest",
                16 => "by levelling up with 999 Gimmighoul Coins",
                17 => "by using 400 Meltan Candies in Pokémon GO",
                _ => "in a special way"
            }
        };
        if (row.Int("held_item_id") is > 0 and var held && trigger != 5) text.Add($"while it holds {A(items[held])}");
        if (row.Int("minimum_happiness") > 0) text.Add("with high friendship");
        if (row.Int("minimum_affection") > 0) text.Add("with high affection");
        if (row.Int("minimum_beauty") > 0) text.Add("with high beauty");
        if (row.Int("known_move_id") > 0) text.Add($"while it knows {Move("known_move_id")}");
        if (row.Int("known_move_type_id") is > 0 and var moveType) text.Add($"while it knows {A(types[moveType])}-type move");
        if (trigger != 5 && row["time_of_day"] is { Length: > 0 } time) text.Add(time switch { "day" => "during the day", "night" => "at night", "dusk" => "at dusk", "full-moon" => "under a full moon", _ => $"at {time}" });
        if (trigger != 9 && row.Int("location_id") is > 0 and var place && places.TryGetValue(place, out var placeName)) text.Add($"at {placeName}");
        if (row.Int("region_id") is > 0 and var region) text.Add($"in {regions[region]}");
        if (row.Int("gender_id") is > 0 and var gender) text.Add(gender == 1 ? "if it is female" : "if it is male");
        if (row["relative_physical_stats"] is { Length: > 0 } stats) text.Add(stats switch { "1" => "with Attack higher than Defense", "-1" => "with Defense higher than Attack", _ => "with Attack equal to Defense" });
        if (row.Int("party_species_id") is > 0 and var friend) text.Add($"with {A(speciesNames[friend])} in the party");
        if (row.Int("party_type_id") is > 0 and var friendType) text.Add($"with {A(types[friendType])}-type Pokémon in the party");
        if (row.Yes("needs_overworld_rain")) text.Add("while it is raining");
        if (row.Yes("turn_upside_down")) text.Add("with the console held upside down");
        if (row.Yes("needs_multiplayer")) text.Add("while playing together with others");
        if (row.Int("minimum_steps") is > 0 and var steps) text.Add($"after walking {steps} steps with it outside its ball");
        if (row["nature_bitmask"] != "") text.Add("depending on its nature");
        return string.Join(' ', text) + (row.Int("percentage_chance") is > 0 and var chance ? $", {chance}% of the time" : "");
    }
}
