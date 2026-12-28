using System.Globalization;
using System.Text;

namespace AccessibleDex;

internal enum Group { All, Legendary, Mythical, LegendaryOrMythical, Baby, Mega, Gigantamax, Regional }
internal enum MarkFilter { All, Seen, Caught, Favourite, NotSeen, NotCaught }
internal enum SortBy { Number, Name }

/// <summary>What the user is browsing. Nothing chosen means every Pokémon.</summary>
internal sealed record DexQuery(string Search = "", int? Generation = null, int? Type = null, int? SecondType = null, string? Color = null, string? Shape = null,
    Group Group = Group.All, MarkFilter Marks = MarkFilter.All, bool Forms = false, SortBy Sort = SortBy.Number)
{
    internal Entry[] Run(Dex dex, Collection collection)
    {
        string word = Plain(Search);
        // Each word counts, in any order, so "raichu alola" finds Alolan Raichu.
        string[] words = [.. Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Plain)];
        int? number = int.TryParse(Search.Trim().TrimStart('#'), out int typed) ? typed : null;
        if (word == "" && Search.Trim() != "") return [];
        // A form cannot be found by name, by group or by its mark if it is left out, so those always look at forms.
        bool forms = Forms || word != "" && number == null || Group is Group.Mega or Group.Gigantamax or Group.Regional || Marks is MarkFilter.Seen or MarkFilter.Caught or MarkFilter.Favourite;
        var found = dex.Data.Entries.Where(entry => (forms || entry.IsDefault) && Fits(entry, dex.SpeciesOf(entry), collection) &&
            (word == "" || (number is { } n ? entry.SpeciesId == n : words.All(Plain(entry.Name).Contains))));
        var sorted = Sort == SortBy.Name
            ? found.OrderBy(entry => dex.SpeciesOf(entry).Name, StringComparer.InvariantCultureIgnoreCase).ThenBy(entry => entry.IsDefault ? 0 : 1).ThenBy(entry => entry.Id)
            : found.OrderBy(entry => entry.SpeciesId).ThenBy(entry => entry.IsDefault ? 0 : 1).ThenBy(entry => entry.Id);
        // What was typed is most likely the start of a name.
        return word == "" || number != null ? [.. sorted] : [.. sorted.OrderBy(entry => Plain(entry.Name) == word ? 0 : Plain(entry.Name).StartsWith(word) ? 1 : 2)];
    }

    private bool Fits(Entry entry, Species species, Collection collection) =>
        (Generation == null || entry.Generation == Generation) &&
        (Type == null || entry.Types.Contains(Type.Value)) &&
        (SecondType == null || entry.Types.Contains(SecondType.Value)) &&
        // Colour and shape are only known for the usual form.
        (Color == null || entry.IsDefault && species.Color == Color) &&
        (Shape == null || entry.IsDefault && species.Shape == Shape) &&
        Group switch
        {
            Group.Legendary => species.Legendary,
            Group.Mythical => species.Mythical,
            Group.LegendaryOrMythical => species.Legendary || species.Mythical,
            Group.Baby => species.Baby,
            Group.Mega => entry.Kind == FormKind.Mega,
            Group.Gigantamax => entry.Kind == FormKind.Gigantamax,
            Group.Regional => entry.Kind == FormKind.Regional,
            _ => true
        } &&
        Marks switch
        {
            MarkFilter.Seen => collection.Has(Mark.Seen, entry.Id),
            MarkFilter.Caught => collection.Has(Mark.Caught, entry.Id),
            MarkFilter.Favourite => collection.Has(Mark.Favourite, entry.Id),
            MarkFilter.NotSeen => !collection.Has(Mark.Seen, entry.Id),
            MarkFilter.NotCaught => !collection.Has(Mark.Caught, entry.Id),
            _ => true
        };

    /// <summary>Letters and digits only, without accents, so "flabebe" and "mr mime" are found.</summary>
    internal static string Plain(string text)
    {
        var plain = new StringBuilder();
        foreach (char c in text.Replace("♀", " female").Replace("♂", " male").Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(char.ToLowerInvariant(c));
        return plain.ToString();
    }
}
