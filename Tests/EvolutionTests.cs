namespace AccessibleDex;

public class EvolutionTests
{
    private static Dex Dex => Known.Dex;
    private static string[] Of(string name) => [.. PageText.Evolutions(Dex, Known.Named(name)).Select(link => link.Text)];

    [Fact]
    public void The_whole_line_is_told_from_every_stage()
    {
        Assert.Equal(["Evolves into Ivysaur, at level 16", "Then Ivysaur evolves into Venusaur, at level 32"], Of("Bulbasaur"));
        Assert.Equal(["Evolves from Bulbasaur, at level 16", "Evolves into Venusaur, at level 32"], Of("Ivysaur"));
        Assert.Equal(["Evolves from Ivysaur, at level 32", "Ivysaur evolves from Bulbasaur, at level 16"], Of("Venusaur"));
        Assert.Equal(["Evolves into Silcoon, at level 7, 50% of the time", "Then Silcoon evolves into Beautifly, at level 10", "Evolves into Cascoon, at level 7, 50% of the time", "Then Cascoon evolves into Dustox, at level 10"], Of("Wurmple"));
        Assert.Equal(8, Of("Eevee").Length);
    }

    [Theory]
    [InlineData("Mega Venusaur", "Venusaur evolves from Ivysaur, at level 32")]
    [InlineData("Gigantamax Pikachu", "Pikachu evolves into Raichu, by using a Thunder Stone")]
    [InlineData("Zen Galarian Darmanitan", "Standard Galarian Darmanitan evolves from Galarian Darumaka, by using an Ice Stone")]
    [InlineData("Gigantamax Low Key Toxtricity", "Low Key Toxtricity evolves from Toxel, at level 30 depending on its nature")]
    [InlineData("Gigantamax Rapid Strike Urshifu", "Rapid Strike Urshifu evolves from Kubfu, by using a Scroll of Waters")]
    [InlineData("Mega Meowstic (Mega Female)", "Female Meowstic evolves from Espurr, at level 25 if it is female")]
    [InlineData("Totem Alolan Raticate", "Alolan Raticate evolves from Alolan Rattata, at level 20 at night")]
    [InlineData("Totem Alolan Marowak", "Alolan Marowak evolves from Cubone, at level 28 at night in Alola")]
    [InlineData("Hero Form Palafin", "Palafin evolves from Finizen, at level 38 while playing together with others")]
    [InlineData("Blade Aegislash", "Aegislash evolves from Doublade, by using a Dusk Stone")]
    [InlineData("Zen Darmanitan", "Darmanitan evolves from Darumaka, at level 35")]
    [InlineData("Roaming Form Gimmighoul", "Evolves into Gholdengo, by levelling up with 999 Gimmighoul Coins")]
    [InlineData("Cosmoem", "Evolves into Lunala, at level 53 in Moon, Ultra Moon, Shield or Violet")]
    [InlineData("Sandy Wormadam", "Evolves from Burmy, at level 20 if it is female and wears a sandy cloak")]
    public void Forms_show_the_line_they_belong_to(string name, string line) => Assert.Contains(line, Of(name));

    [Theory]
    [InlineData("Farfetch’d")]
    [InlineData("Basculin")]
    [InlineData("Mega Floette")]
    [InlineData("Cosplay Pikachu")]
    [InlineData("Tauros")]
    public void What_does_not_evolve_says_so(string name)
    {
        Assert.Empty(Of(name));
        Assert.Contains("\r\nEvolutions\r\nIt does not evolve.\r\n", PageText.About(Dex, Known.Named(name), null));
    }

    [Fact]
    public void Every_page_agrees_with_every_other()
    {
        foreach (var entry in Dex.Data.Entries)
        {
            var lines = PageText.Evolutions(Dex, entry);
            Assert.Equal(lines.Length, lines.Select(line => line.Id).Distinct().Count());
            Assert.DoesNotContain(entry.Id, lines.Select(line => line.Id));
            Assert.Equal(lines.Length, lines.Select(line => line.Text).Distinct().Count());
            string page = PageText.About(Dex, entry, null);
            foreach (var line in lines)
            {
                Assert.Contains(line.Text, page);
                // Whatever this one leads to must lead back.
                Assert.Contains(Dex.Evolving(entry).Id, PageText.Evolutions(Dex, Dex.Find(line.Id)!).Select(back => back.Id));
            }
        }
        // Every species that has a parent or child names it on its usual page or on one of its other forms.
        Assert.All(Dex.Data.Evolutions, one => Assert.Contains(one.To, PageText.Evolutions(Dex, Dex.Find(one.From)!).Select(line => line.Id)));
        // No evolution may read exactly like another from the same Pokémon, apart from Toxel, whose nature decides.
        var same = Dex.Data.Evolutions.GroupBy(one => (one.From, one.How)).Where(all => all.Count() > 1).Select(all => Dex.Find(all.Key.From)!.Name).Order();
        Assert.Equal(["Toxel", "Wurmple"], same);
    }
}
