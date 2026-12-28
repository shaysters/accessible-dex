namespace AccessibleDex;

public sealed class QueryTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Collection collection;
    public QueryTests() => collection = new(folder.Path);
    public void Dispose() => folder.Dispose();
    private string[] Run(DexQuery query) => [.. query.Run(Known.Dex, collection).Select(entry => entry.Name)];
    private static int Type(string name) => Known.Dex.Data.Types.Single(type => type.Name == name).Id;

    [Fact]
    public void Everything_is_listed_once_by_number_or_name()
    {
        string[] all = Run(new());
        Assert.Equal(Known.Dex.Data.Species.Length, all.Length);
        Assert.Equal(["Bulbasaur", "Ivysaur", "Venusaur"], all[..3]);
        Assert.Equal("Abomasnow", Run(new(Sort: SortBy.Name))[0]);
        Assert.Equal(Known.Dex.Data.Entries.Length, Run(new(Forms: true)).Length);
    }

    [Theory]
    [InlineData("pikachu", "Pikachu"), InlineData("25", "Pikachu"), InlineData("#025", "Pikachu"), InlineData("flabebe", "Flabébé"), InlineData("mr mime", "Mr. Mime"), InlineData("farfetchd", "Farfetch’d"),
     InlineData("mew", "Mew"), InlineData("nidoran female", "Nidoran♀"), InlineData("  Ho Oh ", "Ho-Oh"), InlineData("mega char", "Mega Charizard X")]
    [InlineData("raichu alola", "Alolan Raichu")]
    [InlineData("charizard mega y", "Mega Charizard Y")]
    public void Search_finds_what_people_type(string typed, string first) => Assert.Equal(first, Run(new(typed))[0]);

    [Fact]
    public void Search_that_finds_nothing_lists_nothing()
    {
        Assert.Empty(Run(new("zzzz")));
        Assert.Empty(Run(new("???")));
        Assert.Empty(Run(new("99999")));
    }

    [Fact]
    public void Choices_narrow_the_list_together()
    {
        Assert.Equal(["Moltres"], Run(new(Generation: 1, Type: Type("Flying"), SecondType: Type("Fire"), Group: Group.Legendary)));
        Assert.Contains("Alolan Ninetales", Run(new(Type: Type("Ice"), SecondType: Type("Fairy"), Forms: true)));
        Assert.DoesNotContain("Alolan Ninetales", Run(new(Type: Type("Ice"))));
        Assert.Contains("Mew", Run(new(Group: Group.Mythical)));
        Assert.Contains("Mega Mewtwo X", Run(new(Group: Group.Mega)));
        Assert.Contains("Alolan Raichu", Run(new(Generation: 7, Group: Group.Regional)));
        Assert.DoesNotContain("Alola Cap Pikachu", Run(new(Group: Group.Regional)));
        Assert.Contains("Pichu", Run(new(Group: Group.Baby)));
        Assert.All(new DexQuery(Color: "Pink", Shape: "Blob").Run(Known.Dex, collection), entry => Assert.Equal(("Pink", "Blob"), (Known.Dex.SpeciesOf(entry).Color, Known.Dex.SpeciesOf(entry).Shape)));
    }

    [Fact]
    public void Marks_follow_the_games_and_survive_a_restart()
    {
        collection.Set(Mark.Caught, 25, true);
        Assert.True(collection.Has(Mark.Seen, 25));
        collection.Set(Mark.Favourite, 10100, true);
        var again = new Collection(folder.Path);
        Assert.True(again.Has(Mark.Caught, 25));
        Assert.Equal(["Alolan Raichu"], new DexQuery(Marks: MarkFilter.Favourite).Run(Known.Dex, again).Select(entry => entry.Name));
        Assert.DoesNotContain("Pikachu", new DexQuery(Marks: MarkFilter.NotCaught).Run(Known.Dex, again).Select(entry => entry.Name));
        Assert.Equal((1, 151), again.Count(Known.Dex, Mark.Caught, 1));
        Assert.Equal("Pikachu, 25, Electric, caught", PageText.Row(Known.Dex, again, Known.Dex.Find(25)!));
        again.Set(Mark.Seen, 25, false);
        Assert.False(again.Has(Mark.Caught, 25));
        Assert.True(again.Has(Mark.Favourite, 10100));
    }

    [Fact]
    public void Two_forms_of_one_Pokemon_count_once()
    {
        collection.Set(Mark.Caught, 26, true);
        collection.Set(Mark.Caught, 10100, true);
        Assert.Equal(1, collection.Count(Known.Dex, Mark.Caught).Marked);
    }

    [Fact]
    public void A_damaged_collection_is_left_alone()
    {
        string path = Path.Combine(folder.Path, "Collection.json");
        File.WriteAllText(path, "{ broken");
        var damaged = new Collection(folder.Path);
        Assert.True(damaged.Damaged);
        Assert.Throws<InvalidDataException>(() => damaged.Set(Mark.Caught, 1, true));
        Assert.False(damaged.Has(Mark.Caught, 1));
        Assert.Equal("{ broken", File.ReadAllText(path));
    }
}
