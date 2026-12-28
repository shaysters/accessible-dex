namespace AccessibleDex;

public class DexTests
{
    private static Dex Dex => Known.Dex;
    private static string[] From(string name) => [.. PageText.Links(Dex, Known.Named(name)).Select(link => link.Text)];

    [Fact]
    public void Every_Pokemon_from_every_generation_is_there()
    {
        Assert.True(Dex.Data.Species.Length >= 1025);
        Assert.Equal(Enumerable.Range(1, Dex.Data.Species.Length), Dex.Data.Species.Select(one => one.Id));
        Assert.Equal([151, 100, 135, 107, 156, 72, 88, 96, 120], Dex.Data.Species.Where(one => one.Generation <= 9).GroupBy(one => one.Generation).OrderBy(g => g.Key).Select(g => g.Count()));
        Assert.Equal(18, Dex.Data.Types.Length);
        Assert.Equal("Kanto", Dex.Data.Generations[0].Region);
        Assert.Equal(Dex.Data.Entries.Length, Dex.Data.Entries.Select(entry => entry.Name).Distinct().Count());
    }

    [Theory]
    [InlineData("Charizard", "Rock", 4), InlineData("Charizard", "Ground", 0), InlineData("Charizard", "Grass", .25), InlineData("Pikachu", "Ground", 2), InlineData("Gengar", "Normal", 0), InlineData("Bulbasaur", "Dragon", 1), InlineData("Alolan Ninetales", "Steel", 4)]
    public void Damage_matches_the_games(string target, string attack, double damage) =>
        Assert.Equal(damage, Dex.Damage(Dex.Data.Types.Single(type => type.Name == attack).Id, Known.Named(target).Types));

    [Theory]
    [InlineData("Pikachu", "Evolves from Pichu, by levelling up with high friendship")]
    [InlineData("Pikachu", "Evolves into Raichu, by using a Thunder Stone")]
    [InlineData("Alolan Sandshrew", "Evolves into Alolan Sandslash, by using an Ice Stone")]
    [InlineData("Eevee", "Evolves into Umbreon, by levelling up with high friendship at night")]
    [InlineData("Machoke", "Evolves into Machamp, by trading")]
    [InlineData("Rockruff", "Evolves into Midnight Lycanroc, at level 25 at night")]
    [InlineData("Mega Charizard X", "Usual form: Charizard, Fire and Flying")]
    public void Links_say_where_they_lead(string name, string link) => Assert.Contains(link, From(name));

    [Fact]
    public void Every_page_can_be_written_and_every_link_followed()
    {
        foreach (var entry in Dex.Data.Entries)
        {
            string page = PageText.About(Dex, entry, null);
            Assert.StartsWith(entry.Name + ", number " + entry.SpeciesId, page);
            Assert.DoesNotContain("{", page);
            Assert.DoesNotContain("  ", page);
            Assert.All(PageText.Links(Dex, entry), link => Assert.NotNull(Dex.Find(link.Id)));
        }
    }

    [Fact]
    public void Facts_are_worded_plainly()
    {
        Assert.Equal("0.4 metres (1 foot 4 inches)", PageText.Height(4));
        Assert.Equal("6 kilograms (13.2 pounds)", PageText.Weight(60));
        Assert.Equal("not known", PageText.Weight(0));
        Assert.Equal("87.5% male, 12.5% female", PageText.Gender(1));
        Assert.Equal("none", PageText.Gender(-1));
    }

    [Fact]
    public void Descriptions_belong_to_real_Pokemon_and_are_complete()
    {
        foreach (var (id, text) in Descriptions.Load())
        {
            Assert.NotNull(Dex.Find(id));
            Assert.EndsWith(".", text.Short);
            Assert.EndsWith(".", text.Full);
            Assert.InRange(text.Short.Length, 20, 170);
            Assert.InRange(text.Full.Length, 120, 900);
        }
        // Four modes of Koraidon and Miraidon have no picture. Everything else is described.
        var described = Descriptions.Load();
        Assert.Equal(Descriptions.NoPicture, Dex.Data.Entries.Select(one => one.Id).Where(id => !described.ContainsKey(id)).Order());
        Assert.Contains("There is no picture of this form.", PageText.About(Dex, Dex.Find(10264)!, null));
        Assert.Equal(described[10092], described[10093]);
        Assert.Throws<InvalidDataException>(() => Descriptions.Read("#1 Only one line.").ToArray());
        Assert.Equal((5, new Description("Short.", "Full one. More.")), Descriptions.Read("#5 Short.\r\nFull one.\r\nMore.\r\n\r\n").Single());
    }

    [Fact]
    public void Tables_are_read_with_quotes_and_line_breaks()
    {
        var table = new Table("id,text\r\n1,\"a, \"\"b\"\"\nc\"\r\n2,\n");
        Assert.Equal("a, \"b\"\nc", table.Rows[0]["text"]);
        Assert.Equal("", table.Rows[1]["text"]);
        Assert.Throws<InvalidDataException>(() => new Table("id,text\n1\n"));
        Assert.Throws<InvalidDataException>(() => new Table("id,text\n1,\"cut off"));
    }
}
