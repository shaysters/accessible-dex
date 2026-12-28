using System.Text.Json;
using System.Text.RegularExpressions;

namespace AccessibleDex;

/// <summary>The main window with stand-ins for everything outside it. Never shown, never online, never makes a sound.</summary>
internal sealed class Desk : IDisposable
{
    private readonly TempFolder folder = new();
    internal readonly FakeWeb Web = new();
    internal readonly SilentPlayer Player = new();
    internal readonly FakeUpdates Updates = new();
    internal readonly List<string> Said = [];
    internal readonly Collection Collection;
    internal readonly MainForm Form;

    internal Desk(Settings? settings = null, Action<string>? before = null)
    {
        before?.Invoke(folder.Path);
        Collection = new(folder.Path);
        Form = new(new(Known.Dex, new() { [25] = new("A small yellow mouse.", "Longer words.") }, Collection, new(folder.Path, "Settings.json", settings ?? new()), new(System.IO.Path.Combine(folder.Path, "Cache"), Known.Dex, Web), Player, new Random(1), folder.Path, Updates))
        { Speak = Said.Add, Ask = _ => throw new InvalidOperationException(), Tell = (_, _) => throw new InvalidOperationException(), AskSettings = _ => throw new InvalidOperationException(), OfferUpdate = _ => throw new InvalidOperationException("Unexpected window"), OpenPage = _ => throw new InvalidOperationException("Unexpected page") };
    }

    internal string[] Rows => [.. Form.List.Items.Cast<object>().Select(row => row.ToString()!)];
    internal void Go(string name) => Form.List.SelectedIndex = Array.FindIndex(Rows, row => row.StartsWith(name + ","));
    internal static void Pick(ComboBox box, string text) => box.SelectedIndex = Enumerable.Range(0, box.Items.Count).First(i => box.Items[i]!.ToString()!.StartsWith(text));
    public void Dispose() { Form.Dispose(); folder.Dispose(); }
}

internal sealed class SilentPlayer : ICryPlayer
{
    internal readonly List<string> Played = [];
    public event Action? Failed { add { } remove { } }
    public void Play(string file, int volume) => Played.Add(System.IO.Path.GetFileName(file));
    public void Stop() { }
    public void Dispose() { }
}

public sealed class MainFormTests
{
    private const string Cry = Media.Raw + "cries/main/cries/pokemon/latest/";

    [Fact]
    public void It_opens_on_the_whole_list_with_the_first_page_ready() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Assert.Equal(Known.Dex.Data.Species.Length, Form.List.Items.Count);
        Assert.Equal("Bulbasaur, 1, Grass and Poison", desk.Rows[0]);
        Assert.StartsWith("Bulbasaur, number 1", Form.About.Text);
        Assert.Equal("About Bulbasaur", Form.About.AccessibleName);
        Assert.Empty(desk.Said);
    });

    [Fact]
    public void The_page_follows_the_list_and_carries_the_description() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        desk.Go("Pikachu");
        Assert.Contains("A small yellow mouse.\r\nLonger words.", Form.About.Text);
        Assert.Equal("Picture: A small yellow mouse.", Form.Picture.AccessibleName);
        desk.Go("Raichu");
        Assert.Contains("has not been described yet", Form.About.Text);
        Assert.Contains("Evolves from Pikachu, by using a Thunder Stone", Form.Links.Items.Cast<object>().Select(one => one.ToString()));
    });

    [Fact]
    public void Every_evolution_can_be_opened_from_the_first_stage() => Sta.Run(desk =>
    {
        desk.Go("Bulbasaur");
        desk.Form.Links.SelectedIndex = 1;
        desk.Form.Follow();
        Assert.Equal("Venusaur", desk.Form.Current!.Name);
        desk.Form.Back();
        Assert.Equal("Bulbasaur", desk.Form.Current!.Name);
    });

    [Fact]
    public void Choices_and_search_work_together_and_can_be_cleared() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Desk.Pick(Form.Generations, "Generation 1");
        Desk.Pick(Form.Types, "Fire");
        Desk.Pick(Form.SecondTypes, "Flying");
        Form.Refill();
        Assert.Equal(["Charizard, 6, Fire and Flying", "Moltres, 146, Fire and Flying"], desk.Rows.Select(row => row.Replace("Flying and Fire", "Fire and Flying")));
        Assert.Equal("2 found.", desk.Said[^1]);
        Form.Search.Text = "zzz";
        Form.Refill();
        Assert.Empty(desk.Rows);
        Assert.StartsWith("Nothing fits.", desk.Said[^1]);
        Form.ClearChoices();
        Assert.Equal(Known.Dex.Data.Species.Length, Form.List.Items.Count);
        Assert.Equal("", Form.Search.Text);
    });

    [Fact]
    public void Links_open_forms_outside_the_list_and_back_returns() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        desk.Go("Charizard");
        Form.Links.SelectedIndex = Form.Links.Items.Cast<object>().ToList().FindIndex(one => one.ToString()!.Contains("Mega Charizard X"));
        Form.Follow();
        Assert.Equal("Mega Charizard X", Form.Current!.Name);
        Assert.Equal(-1, Form.List.SelectedIndex);
        Form.SetMark(Mark.Caught, true);
        Assert.StartsWith("Mega Charizard X is caught. 1 of ", desk.Said[^1]);
        Form.Back();
        Assert.Equal("Charizard", Form.Current!.Name);
        Assert.False(Form.Caught.Checked);
        Form.Back();
        Assert.Equal("There is nothing to go back to.", desk.Said[^1]);
        // Going back to the list from a page it does not hold stays near it.
        Form.Links.SelectedIndex = Form.Links.Items.Cast<object>().ToList().FindIndex(one => one.ToString()!.Contains("Mega Charizard X"));
        Form.Follow();
        Form.Refill();
        Assert.Equal("Charizard", Form.Current!.Name);
    });

    [Fact]
    public void Changing_a_choice_keeps_the_place_among_search_results() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Form.Search.Text = "saur";
        Form.Refill();
        Assert.Equal("Bulbasaur", Form.Current!.Name);
        desk.Go("Venusaur");
        Desk.Pick(Form.Types, "Grass");
        Form.Refill();
        Assert.Equal("Venusaur", Form.Current!.Name);
        Form.Search.Text = "ivy";
        Form.Refill();
        Assert.Equal("Ivysaur", Form.Current!.Name);
    });

    [Fact]
    public void A_damaged_collection_is_told_at_the_start() => Sta.Run(desk =>
    {
        var told = new List<string>();
        desk.Form.Tell = (_, text) => told.Add(text);
        desk.Form.Welcome(null);
        Assert.Contains("Collection.json", Assert.Single(told));
        Assert.Contains("not lost", told[0]);
    }, () => new Desk(new(CheckUpdates: false, FindNewPokemon: false), folder => File.WriteAllText(System.IO.Path.Combine(folder, "Collection.json"), "{broken")));

    [Fact]
    public void Marks_show_in_the_list_the_boxes_and_the_totals() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        desk.Go("Pikachu");
        int row = Form.List.SelectedIndex;
        Form.SetMark(Mark.Caught, true);
        Assert.Equal("Pikachu, 25, Electric, caught", desk.Rows[row]);
        Assert.Equal(row, Form.List.SelectedIndex);
        Assert.True(Form.Seen.Checked && Form.Caught.Checked && !Form.Favourite.Checked);
        Form.SetMark(Mark.Favourite, true);
        Assert.Equal("Pikachu is a favourite. 1 favourite.", desk.Said[^1]);
        Desk.Pick(Form.Generations, "Generation 1");
        Assert.StartsWith("Generation 1: 1 seen and 1 caught out of 151.", Form.Totals());
        Form.SetMark(Mark.Seen, false);
        Assert.False(Form.Caught.Checked);
    });

    [Fact]
    public void Marks_that_cannot_be_saved_are_not_shown() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Assert.StartsWith("Your collection file could not be read", Form.Line.Text);
        Form.SetMark(Mark.Caught, true);
        Assert.False(Form.Caught.Checked);
        Assert.StartsWith("That could not be saved.", desk.Said[^1]);
    }, () => new Desk(before: folder => System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "Collection.json"), "broken")));

    [Fact]
    public void Cries_play_only_when_asked() => Sta.Run(async desk =>
    {
        var Form = desk.Form;
        desk.Web.Pages[Cry + "1.ogg"] = [0xFF, 0xFB, 1, 1];
        await Form.LoadPage();
        Assert.Empty(desk.Player.Played);
        await Form.PlayCry(asked: true);
        Assert.Equal(["1.mp3"], desk.Player.Played);
        desk.Go("Ivysaur");
        await Form.PlayCry(asked: true);
        Assert.Equal("There is no cry for Ivysaur.", desk.Said[^1]);
    });

    [Fact]
    public void Cries_play_by_themselves_when_the_setting_is_on() => Sta.Run(async desk =>
    {
        var Form = desk.Form;
        desk.Web.Pages[Cry + "1.ogg"] = [0xFF, 0xFB, 1, 1];
        await Form.LoadPage();
        Assert.Equal(["1.mp3"], desk.Player.Played);
    }, () => new Desk(new(CryOnOpen: true)));

    [Fact]
    public void Entries_arrive_without_moving_the_reader() => Sta.Run(async desk =>
    {
        var Form = desk.Form;
        desk.Web.Pages["https://pokeapi.co/api/v2/pokemon-species/1/"] = JsonSerializer.SerializeToUtf8Bytes(new { flavor_text_entries = new[] { new { flavor_text = "A strange seed.", version = new { name = "red" }, language = new { name = "en" } } } });
        Form.About.Select(40, 0);
        await Form.LoadPage();
        Assert.EndsWith("Pokédex entries\r\nRed: A strange seed.\r\n", Form.About.Text);
        Assert.Equal(40, Form.About.SelectionStart);
        Assert.Contains("no picture", Form.Line.Text);
        Assert.Empty(desk.Said);
    });

    [Fact]
    public void Without_internet_the_rest_still_works_and_says_why() => Sta.Run(async desk =>
    {
        var Form = desk.Form;
        desk.Web.Down = true;
        await Form.LoadPage();
        Assert.Contains("They could not be downloaded. Check the internet connection.", Form.About.Text);
        Assert.Contains("could not be downloaded", Form.Line.Text);
        await Form.PlayCry(asked: true);
        Assert.StartsWith("The cry could not be downloaded.", desk.Said[^1]);
        await Form.LookForNew(asked: true);
        Assert.StartsWith("It was not possible to look for new Pokémon.", desk.Said[^1]);
    });

    [Fact]
    public void Surprise_picks_from_the_list_and_never_the_same_one() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Desk.Pick(Form.Groups, "Baby");
        Form.Refill();
        string[] names = [.. desk.Rows.Select(row => row.Split(',')[0])];
        for (int i = 0; i < 60; i++)
        {
            string before = Form.Current!.Name;
            Form.Surprise();
            Assert.NotEqual(before, Form.Current!.Name);
            Assert.Contains(Form.Current.Name, names);
        }
    });

    [Fact]
    public void Everything_has_a_name_and_no_access_key_is_used_twice() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        var all = All(Form).ToArray();
        Assert.All(all.Where(one => one is TextBox or ComboBox or ListBox or PictureBox), one => Assert.False(string.IsNullOrEmpty(one.AccessibleName), one.GetType().Name));
        var keys = all.Where(one => one is ButtonBase or Label { UseMnemonic: true }).Select(one => one.Text).Concat(Form.MainMenuStrip!.Items.Cast<ToolStripItem>().Select(one => one.Text!)).Where(text => text.Contains('&')).Select(text => char.ToLowerInvariant(text[text.IndexOf('&') + 1])).ToArray();
        Assert.Equal(keys.Distinct().Count(), keys.Length);
        foreach (ToolStripMenuItem top in Form.MainMenuStrip.Items)
        {
            var inside = top.DropDownItems.Cast<ToolStripMenuItem>().ToArray();
            Assert.Equal(inside.Length, inside.Select(one => char.ToLowerInvariant(one.Text![one.Text!.IndexOf('&') + 1])).Distinct().Count());
        }
        static IEnumerable<Control> All(Control top) => top.Controls.Cast<Control>().SelectMany(one => All(one).Prepend(one));
    });

    [Fact]
    public void Help_names_every_key_and_no_key_is_on_the_function_row() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        var items = Form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(top => top.DropDownItems.Cast<ToolStripMenuItem>()).ToArray();
        var keys = items.Where(one => one.ShortcutKeys != Keys.None).ToArray();
        Assert.Equal(keys.Length, keys.Select(one => one.ShortcutKeys).Distinct().Count());
        Assert.All(keys, one => Assert.InRange((int)(one.ShortcutKeys & Keys.KeyCode), 0, (int)Keys.OemPeriod));
        Assert.All(keys, one => Assert.False((one.ShortcutKeys & Keys.KeyCode) is >= Keys.F1 and <= Keys.F24));
        Assert.All(keys, one => Assert.Contains(one.ShortcutKeyDisplayString + ":", MainForm.HelpText));
        Assert.Equal(keys.Length, Regex.Matches(MainForm.HelpText, @"^\s*(Ctrl|Alt)\+\w+:", RegexOptions.Multiline).Count);
    });

    [Fact]
    public void Donate_in_the_help_menu_opens_the_page_and_says_so() => Sta.Run(desk =>
    {
        var donate = desk.Form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().Single(top => top.Text == "&Help").DropDownItems.Cast<ToolStripMenuItem>().Single(one => one.Text == "&Donate");
        var opened = new List<string>();
        desk.Form.OpenPage = opened.Add;
        donate.PerformClick();
        Assert.Equal("https://www.paypal.com/paypalme/shaysters", Assert.Single(opened));
        Assert.Equal("Opened the donation page on PayPal in your browser.", desk.Said.Last());
        desk.Form.OpenPage = _ => throw new System.ComponentModel.Win32Exception();
        donate.PerformClick();
        Assert.Equal("The donation page could not be opened. It is https://www.paypal.com/paypalme/shaysters", desk.Said.Last());
    });

    [Fact]
    public void Every_type_colour_is_easy_to_read() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        foreach (var type in Known.Dex.Data.Types)
        {
            using var badge = new TypeBadge(type.Name);
            Assert.True(TypeBadge.Contrast(badge.BackColor, badge.ForeColor) >= 4.5, type.Name);
        }
    });

    [Fact]
    public void Settings_are_kept() => Sta.Run(desk =>
    {
        var Form = desk.Form;
        Form.AskSettings = now => now with { Text = TextSize.VeryLarge, ClassicCries = true };
        Form.ChangeSettings();
        Assert.Equal("Saved.", desk.Said[^1]);
        Assert.Equal(17, Form.Font.Size);
        using var dialog = new SettingsDialog(new(AppearanceMode.Dark, TextSize.Large, true, true, 30, true, true, false));
        Assert.Equal(new Settings(AppearanceMode.Dark, TextSize.Large, true, true, 30, true, true, false), dialog.Result);
        dialog.CheckUpdates.Checked = false;
        Assert.False(dialog.InstallUpdates.Enabled || dialog.Result.InstallUpdates);
    });

    [Fact]
    public void The_download_window_says_how_it_ended() => Sta.Run(async desk =>
    {
        var Form = desk.Form;
        using var good = new DownloadDialog((_, _) => Task.FromResult(new DownloadProgress(5, 5, 0)));
        await good.Run();
        Assert.StartsWith("Finished. Everything", good.Line.Text);
        Assert.Equal("Close", good.Stop.Text);
        using var partly = new DownloadDialog((_, _) => Task.FromResult(new DownloadProgress(5, 5, 2)));
        await partly.Run();
        Assert.Contains("2 could not be downloaded", partly.Line.Text);
    });
}
