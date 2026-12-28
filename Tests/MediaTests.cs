using System.Text;
using System.Text.Json;

namespace AccessibleDex;

public sealed class MediaTests : IDisposable
{
    private const string Art = Media.Raw + "sprites/master/sprites/pokemon/other/official-artwork/", Cry = Media.Raw + "cries/main/cries/pokemon/";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2], Mp3 = [0xFF, 0xFB, 0x94, 0xC4];
    private readonly TempFolder folder = new();
    private readonly FakeWeb web = new();
    private readonly Media media;
    public MediaTests() => media = new(folder.Path, Known.Dex, web);
    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task A_picture_is_fetched_once_and_then_works_offline()
    {
        web.Pages[Art + "25.png"] = Png;
        string? path = await media.Picture(25, default);
        web.Down = true;
        Assert.Equal(path, await media.Picture(25, default));
        Assert.Equal(Png, File.ReadAllBytes(path!));
        Assert.Single(web.Asked);
    }

    [Fact]
    public async Task Missing_and_broken_downloads_are_not_kept()
    {
        Assert.Null(await media.Picture(10264, default));
        web.Pages[Art + "1.png"] = "<html>"u8.ToArray();
        await Assert.ThrowsAsync<HttpRequestException>(() => media.Picture(1, default));
        web.Down = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => media.Cry(1, false, default));
        Assert.Empty(Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_cry_is_named_after_what_is_in_it_and_classic_ones_fall_back()
    {
        web.Pages[Cry + "latest/10033.ogg"] = Mp3;
        web.Pages[Cry + "legacy/25.ogg"] = "RIFFxxxx"u8.ToArray();
        web.Pages[Cry + "latest/25.ogg"] = "OggSxxxx"u8.ToArray();
        Assert.EndsWith("10033.mp3", await media.Cry(10033, true, default));
        Assert.EndsWith("25-classic.wav", await media.Cry(25, true, default));
        Assert.EndsWith("25.ogg", await media.Cry(25, false, default));
        Assert.Null(await media.Cry(1, false, default));
    }

    [Fact]
    public async Task Without_the_internet_a_newer_cry_stands_in_for_an_older_one()
    {
        web.Pages[Cry + "latest/25.ogg"] = "OggSxxxx"u8.ToArray();
        await media.Cry(25, false, default);
        web.Down = true;
        Assert.EndsWith("25.ogg", await media.Cry(25, true, default));
        await Assert.ThrowsAsync<HttpRequestException>(() => media.Cry(1, true, default));
    }

    [Fact]
    public async Task Entries_are_English_joined_and_mended()
    {
        web.Pages["https://pokeapi.co/api/v2/pokemon-species/25/"] = JsonSerializer.SerializeToUtf8Bytes(new
        {
            flavor_text_entries = new[]
            {
                Text("When several of\nthese POKéMON\ngather, their\felectri\u00AD\ncity could build.", "red", "en"),
                Text("When several of these Pokémon gather, their electricity could build.", "blue", "en"),
                Text("Des que", "red", "fr"), Text("It keeps its tail raised.", "yellow", "en")
            }
        });
        var entries = await media.Entries(25, default);
        Assert.Equal(2, entries.Count);
        Assert.Equal(["Red", "Blue"], entries[0].Games);
        Assert.Equal("When several of these Pokémon gather, their electricity could build.", entries[0].Text);
        web.Down = true;
        Assert.Equal(2, (await media.Entries(25, default)).Count);
        Assert.Contains("Yellow: It keeps its tail raised.", PageText.Entries(entries));

        static object Text(string text, string game, string language) => new { flavor_text = text, version = new { name = game }, language = new { name = language } };
    }

    [Fact]
    public async Task Everything_can_be_stopped_and_taken_up_again()
    {
        foreach (var entry in Known.Dex.Data.Entries) { web.Pages[$"{Art}{entry.Id}.png"] = Png; web.Pages[$"{Cry}latest/{entry.Id}.ogg"] = Mp3; }
        web.Pages[Media.Raw + "pokeapi/master/data/v2/csv/pokemon_species_flavor_text.csv"] = Encoding.UTF8.GetBytes("species_id,version_id,language_id,flavor_text\n" + string.Concat(Known.Dex.Data.Species.Select(one => $"{one.Id},1,9,\"About {one.Id}\"\n")));
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => media.Everything(new Now(now => { if (now.Done == 100) stop.Cancel(); }), stop.Token));
        int kept = Directory.GetFiles(Path.Combine(folder.Path, "Pictures"), "*.png").Length;
        Assert.InRange(kept, 90, 200);
        web.Asked.Clear();
        int all = Known.Dex.Data.Entries.Length + 1;
        Assert.Equal(new DownloadProgress(all, all, 0), await media.Everything(null, default));
        Assert.Equal(Known.Dex.Data.Entries.Length - kept, web.Asked.Count(address => address.EndsWith(".png")));
        Assert.Empty(Directory.GetFiles(folder.Path, "*.part", SearchOption.AllDirectories));
        web.Down = true;
        Assert.Equal("About 7", (await media.Entries(7, default)).Single().Text);
    }

    [Fact]
    public async Task New_Pokemon_are_used_only_when_nothing_is_lost()
    {
        var packed = Known.Dex.Data;
        var fresh = packed with { Built = packed.Built.AddDays(9), Species = [.. packed.Species, packed.Species[0] with { Id = 5000, Name = "Browt" }], Entries = [.. packed.Entries, packed.Entries[0] with { Id = 5000, SpeciesId = 5000, Name = "Browt" }] };
        Assert.Equal(["Browt"], DexUpdate.Compare(packed, fresh)!);
        Assert.Null(DexUpdate.Compare(fresh, packed));
        DexUpdate.Save(folder.Path, fresh);
        Assert.NotNull(DexUpdate.Load(folder.Path).Find(5000));
        DexUpdate.Save(folder.Path, fresh with { Entries = fresh.Entries[5..] });
        Assert.Null(DexUpdate.Load(folder.Path).Find(5000));
        // Data fetched by an app that built it differently.
        DexUpdate.Save(folder.Path, fresh with { Format = packed.Format - 1 });
        Assert.Null(DexUpdate.Load(folder.Path).Find(5000));
        File.WriteAllText(Path.Combine(folder.Path, "Dex.json"), "{");
        Assert.Equal(packed.Built, DexUpdate.Load(folder.Path).Data.Built);
        await Assert.ThrowsAsync<HttpRequestException>(() => DexUpdate.Fetch(media, packed.Built, default));
    }

    private sealed class Now(Action<DownloadProgress> action) : IProgress<DownloadProgress> { public void Report(DownloadProgress value) => action(value); }
}
