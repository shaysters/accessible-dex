namespace AccessibleDex;

internal enum Mark { Seen, Caught, Favourite }

internal sealed record Marks(int[] Seen, int[] Caught, int[] Favourite);

/// <summary>The Pokémon the user has seen, caught or likes best. Caught always means seen too.</summary>
internal sealed class Collection
{
    private readonly JsonStore<Marks> store;
    private Dictionary<Mark, HashSet<int>> sets;

    internal Collection(string folder)
    {
        store = new(folder, "Collection.json", new([], [], []));
        sets = Sets(store.Value);
    }

    internal bool Damaged => store.Damaged;
    internal bool Has(Mark mark, int id) => sets[mark].Contains(id);

    /// <summary>Changes a mark and saves. Nothing changes when it cannot be saved.</summary>
    internal void Set(Mark mark, int id, bool on)
    {
        var next = Sets(store.Value);
        if (on) next[mark].Add(id); else next[mark].Remove(id);
        if (mark == Mark.Caught && on) next[Mark.Seen].Add(id);
        if (mark == Mark.Seen && !on) next[Mark.Caught].Remove(id);
        store.Save(new([.. next[Mark.Seen].Order()], [.. next[Mark.Caught].Order()], [.. next[Mark.Favourite].Order()]));
        sets = next;
    }

    /// <summary>How many Pokémon have this mark on any of their forms, out of how many there are.</summary>
    internal (int Marked, int All) Count(Dex dex, Mark mark, int? generation = null)
    {
        var species = dex.Data.Species.Where(one => generation == null || one.Generation == generation).ToArray();
        return (species.Count(one => dex.Forms(one.Id).Any(entry => Has(mark, entry.Id))), species.Length);
    }

    private static Dictionary<Mark, HashSet<int>> Sets(Marks marks) => new() { [Mark.Seen] = [.. marks.Seen, .. marks.Caught], [Mark.Caught] = [.. marks.Caught], [Mark.Favourite] = [.. marks.Favourite] };
}
