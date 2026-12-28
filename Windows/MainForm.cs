using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;
using Onj.SignedUpdater;
using Timer = System.Windows.Forms.Timer;

namespace AccessibleDex;

/// <summary>What the main window works with. Tests pass stand-ins.</summary>
internal sealed record AppServices(Dex Dex, Dictionary<int, Description> Descriptions, Collection Collection, JsonStore<Settings> Settings, Media Media, ICryPlayer Player, Random Random, string UserFolder, IUpdates Updates);

/// <summary>A choice in one of the filter boxes.</summary>
internal sealed record Choice(string Text, object? Value) { public override string ToString() => Text; }

internal sealed class MainForm : AppearanceForm
{
    /// <summary>A line of the list. Its words are asked for when needed, so a new mark shows at once.</summary>
    private sealed class Row(MainForm form, Entry entry)
    {
        internal Entry Entry => entry;
        public override string ToString() => PageText.Row(form.app.Dex, form.app.Collection, entry);
    }

    private const int Pause = 350;
    private readonly AppServices app;
    private readonly CancellationTokenSource closing = new();
    private readonly Timer typing = new() { Interval = Pause }, resting = new() { Interval = Pause }, hourly = new() { Interval = 3_600_000 };
    private readonly Stack<int> visited = new();
    private readonly FlowLayoutPanel badges = new() { AccessibleName = "", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
    private readonly Label title = new() { AutoSize = true, UseMnemonic = false, Dock = DockStyle.Fill };
    private readonly MenuStrip menu = new() { AccessibleName = "Menu" };
    private readonly Panel choices = new() { AccessibleName = "", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    private TableLayoutPanel left = null!;
    private CancellationTokenSource opening = new();
    private string searched = "";
    private bool filling, checking, checkingUpdates, updateFailed;
    private Version? offered;
    private StagedUpdate? waiting;
    private DateTime lastCheck;
    private DateOnly lastLook;

    internal readonly TextBox Search = new() { AccessibleName = "Search by name or number", Dock = DockStyle.Fill };
    internal readonly ComboBox Generations = Combo("Generation"), Types = Combo("Type"), SecondTypes = Combo("Second type"), Groups = Combo("Group"), Colors = Combo("Colour"), Shapes = Combo("Body shape"), MarksBox = Combo("My collection"), Sort = Combo("Order");
    internal readonly CheckBox Forms = Ui.Check("Also list other &forms"), Seen = Ui.Check("S&een"), Caught = Ui.Check("Cau&ght"), Favourite = Ui.Check("Fa&vourite");
    internal readonly TypeAheadListBox List = new() { AccessibleName = "Pokémon", Dock = DockStyle.Fill, IntegralHeight = false };
    internal readonly PictureBox Picture = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleRole = AccessibleRole.Graphic };
    internal readonly TextBox About = new() { AccessibleName = "About", ReadOnly = true, Multiline = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    internal readonly ListBox Links = new() { AccessibleName = "Evolutions and forms", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    internal readonly TextBox Line = new() { AccessibleName = "Status", ReadOnly = true, Dock = DockStyle.Fill };
    internal readonly Button Cry;
    internal Action<string> Speak;
    internal Func<string, bool> Ask;
    internal Action<string, string> Tell;
    internal Func<Settings, Settings?> AskSettings;
    /// <summary>Shows a new version. Gives it back once it is downloaded and wanted.</summary>
    internal Func<UpdateOffer, StagedUpdate?> OfferUpdate;
    /// <summary>False while another window of the app is open, which must not be interrupted.</summary>
    internal Func<bool> CanOffer;

    internal Entry? Current { get; private set; }

    internal MainForm(AppServices app)
    {
        this.app = app;
        Text = AppInfo.Name;
        ClientSize = new(1100, 760);
        MinimumSize = new(760, 560);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Speak = text => { if (Visible) Line.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, text); };
        Ask = text => MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        Tell = (heading, text) => { using var dialog = new TextDialog(heading, text); dialog.ClientSize = new(620, 460); dialog.Font = Font; dialog.ShowDialog(this); };
        AskSettings = now => { using var dialog = new SettingsDialog(now) { Font = Font }; return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Result : null; };

        OfferUpdate = offer => { using var dialog = new UpdateDialog(offer, app.Updates) { Font = Font }; return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Staged : null; };
        CanOffer = () => Visible && CanFocus && WindowState != FormWindowState.Minimized;
        lastLook = app.Dex.Data.Built;

        var data = app.Dex.Data;
        Fill(Generations, "Any", data.Generations.Select(one => new Choice(one.Region == "" ? one.Name : $"{one.Name}, {one.Region}", one.Id)));
        Fill(Types, "Any", data.Types.Select(one => new Choice(one.Name, one.Id)));
        Fill(SecondTypes, "Any", data.Types.Select(one => new Choice(one.Name, one.Id)));
        Fill(Groups, "All", [new("Legendary", Group.Legendary), new("Mythical", Group.Mythical), new("Legendary or mythical", Group.LegendaryOrMythical), new("Baby", Group.Baby), new("Mega forms", Group.Mega), new("Gigantamax forms", Group.Gigantamax), new("Regional forms", Group.Regional)]);
        Fill(Colors, "Any", data.Species.Select(one => one.Color).Where(one => one != "").Distinct().Order().Select(one => new Choice(one, one)));
        Fill(Shapes, "Any", data.Species.Select(one => one.Shape).Where(one => one != "").Distinct().Order().Select(one => new Choice(one, one)));
        Fill(MarksBox, "All Pokémon", [new("Seen", MarkFilter.Seen), new("Caught", MarkFilter.Caught), new("Favourites", MarkFilter.Favourite), new("Not seen yet", MarkFilter.NotSeen), new("Not caught yet", MarkFilter.NotCaught)]);
        Fill(Sort, "By number", [new("By name", SortBy.Name)]);

        Cry = Ui.Button("&Play cry", () => _ = PlayCry(asked: true));
        BuildMenu();
        Lay();
        Dress();

        Search.TextChanged += (_, _) => { typing.Stop(); typing.Start(); };
        Search.KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Down) { e.SuppressKeyPress = true; if (typing.Enabled) Refill(); if (List.Items.Count > 0) List.Focus(); } };
        typing.Tick += (_, _) => Refill();
        foreach (var box in new[] { Generations, Types, SecondTypes, Groups, Colors, Shapes, MarksBox, Sort }) box.SelectedIndexChanged += (_, _) => { if (!filling) { typing.Stop(); typing.Start(); } };
        Forms.CheckedChanged += (_, _) => { if (!filling) Refill(); };
        List.SelectedIndexChanged += (_, _) => { if (!filling && List.SelectedItem is Row row) Show(row.Entry); };
        List.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && List.SelectedItem != null) { e.SuppressKeyPress = true; ReadAbout(); } };
        // After opening a page the list does not hold, going back to the list goes to its nearest neighbour, not to the top.
        List.Enter += (_, _) => { if (List.SelectedIndex < 0 && List.Items.Count > 0) List.SelectedIndex = Math.Max(0, Nearest([.. List.Items.Cast<Row>().Select(row => row.Entry)])); };
        List.DoubleClick += (_, _) => { if (List.SelectedItem != null) _ = PlayCry(asked: true); };
        Links.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Follow(); } };
        Links.DoubleClick += (_, _) => Follow();
        hourly.Tick += (_, _) => Hourly(DateTime.UtcNow);
        resting.Tick += (_, _) => { resting.Stop(); _ = LoadPage(); };
        foreach (var (box, mark) in Marked) box.Click += (_, _) => SetMark(mark, box.Checked);
        app.Player.Failed += () => Say("The cry could not be played.");
        FormClosing += (_, _) => { closing.Cancel(); app.Player.Stop(); };
        Refill(quiet: true);
        ActiveControl = List;
        // Large words need all the room there is.
        if (app.Settings.Value.Text != TextSize.Normal) WindowState = FormWindowState.Maximized;
    }

    private (CheckBox Box, Mark Mark)[] Marked => [(Seen, Mark.Seen), (Caught, Mark.Caught), (Favourite, Mark.Favourite)];

    private void BuildMenu()
    {
        ToolStripMenuItem Menu(string text, params ToolStripItem[] items) { var item = new ToolStripMenuItem(text); item.DropDownItems.AddRange(items); return item; }
        menu.Items.AddRange([
            Menu("Po&kémon",
                MenuCommand.Create("Play &cry", () => _ = PlayCry(asked: true), Keys.Control | Keys.P),
                MenuCommand.Create("&Seen", () => Toggle(Mark.Seen), Keys.Control | Keys.E),
                MenuCommand.Create("Cau&ght", () => Toggle(Mark.Caught), Keys.Control | Keys.G),
                MenuCommand.Create("&Favourite", () => Toggle(Mark.Favourite), Keys.Control | Keys.D),
                MenuCommand.Create("&Back to the last one", Back, Keys.Alt | Keys.Left, "Alt+Left"),
                MenuCommand.Create("E&xit", Close, Keys.None, "Alt+F4")),
            Menu("&Browse",
                MenuCommand.Create("&Search", () => { Search.Focus(); Search.SelectAll(); }, Keys.Control | Keys.F),
                MenuCommand.Create("&List of Pokémon", () => List.Focus(), Keys.Control | Keys.L),
                MenuCommand.Create("&About this Pokémon", ReadAbout, Keys.Control | Keys.B),
                MenuCommand.Create("&Evolutions and forms", () => Links.Focus(), Keys.Control | Keys.O),
                MenuCommand.Create("Surprise &me", Surprise, Keys.Control | Keys.R),
                MenuCommand.Create("Show every&thing again", ClearChoices, Keys.Control | Keys.N),
                MenuCommand.Create("My &collection totals", () => Say(Totals()), Keys.Control | Keys.T)),
            Menu("&Tools",
                MenuCommand.Create("&Download everything...", DownloadAll),
                MenuCommand.Create("&Look for new Pokémon", () => _ = LookForNew(asked: true)),
                MenuCommand.Create("&Settings...", ChangeSettings, Keys.Control | Keys.Oemcomma, "Ctrl+Comma")),
            Menu("&Help",
                MenuCommand.Create("&How to use this app", () => Tell("How to use this app", HelpText), Keys.Control | Keys.H),
                MenuCommand.Create("&Check for updates...", () => _ = CheckForUpdates(Asked.ByUser)),
                MenuCommand.Create("&Donate", Donate),
                MenuCommand.Create("&About and credits", () => Tell("About and credits", CreditText)))]);
        MainMenuStrip = menu;
    }

    private void Lay()
    {
        var filters = new TableLayoutPanel { AccessibleName = "", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ColumnCount = 2 };
        filters.ColumnStyles.Add(new(SizeType.AutoSize));
        filters.ColumnStyles.Add(new(SizeType.Percent, 100));
        int tab = 0;
        foreach (var (label, box) in new (string, Control)[] { ("&Search:", Search), ("Ge&neration:", Generations), ("T&ype:", Types), ("Se&cond type:", SecondTypes), ("G&roup:", Groups), ("Co&lour:", Colors), ("Body sh&ape:", Shapes), ("&My collection:", MarksBox), ("&Order:", Sort) })
        {
            var words = Ui.Label(label);
            words.TabIndex = tab;
            box.TabIndex = tab + 1;
            // A wide box would push the column past its edge when the text is large. It still fills the space there is.
            box.Width = 60;
            filters.Controls.Add(words, 0, tab / 2);
            filters.Controls.Add(box, 1, tab / 2);
            tab += 2;
        }
        Forms.TabIndex = tab;
        filters.Controls.Add(Forms, 0, tab / 2);
        filters.SetColumnSpan(Forms, 2);
        choices.Controls.Add(filters);
        left = Ui.Stack(List, choices, List);
        var marks = Ui.Row(Cry, Seen, Caught, Favourite);
        var right = new TableLayoutPanel { AccessibleName = "", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new(6) };
        foreach (var style in new RowStyle[] { new(SizeType.AutoSize), new(SizeType.AutoSize), new(SizeType.Percent, 42), new(SizeType.Percent, 40), new(SizeType.AutoSize), new(SizeType.Percent, 18) }) right.RowStyles.Add(style);
        int place = 0;
        foreach (var part in new Control[] { title, badges, Picture, About, marks, Links }) { part.TabIndex = place; right.Controls.Add(part, 0, place++); }
        var split = new TableLayoutPanel { AccessibleName = "", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new(SizeType.Percent, 40));
        split.ColumnStyles.Add(new(SizeType.Percent, 60));
        left.TabIndex = 0;
        right.TabIndex = 1;
        split.Controls.Add(left, 0, 0);
        split.Controls.Add(right, 1, 0);
        menu.Dock = DockStyle.Top;
        var bottom = new Panel { AccessibleName = "", Dock = DockStyle.Bottom, Height = 32, Padding = new(6, 2, 6, 2), TabIndex = 1 };
        bottom.Controls.Add(Line);
        split.TabIndex = 0;
        Controls.AddRange([split, bottom, menu]);
        Line.SizeChanged += (_, _) => bottom.Height = Line.PreferredHeight + 6;
    }

    /// <summary>Puts the chosen text size on.</summary>
    private void Dress()
    {
        float size = app.Settings.Value.Text switch { TextSize.Large => 13, TextSize.VeryLarge => 17, _ => 10 };
        var old = Font;
        menu.Font = Font = new Font("Segoe UI", size);
        title.Font = new Font("Segoe UI", size * 1.7f, FontStyle.Bold);
        if (old.Size != size && !old.IsSystemFont) old.Dispose();
        // Large choices would push the list off a small screen, so they share the height and scroll to the one in use.
        bool share = app.Settings.Value.Text != TextSize.Normal;
        choices.AutoSize = !share;
        choices.AutoScroll = share;
        left.RowStyles[0] = share ? new(SizeType.Percent, 50) : new(SizeType.AutoSize);
        left.RowStyles[1] = new(SizeType.Percent, share ? 50 : 100);
    }

    private DexQuery Query => new(Search.Text, (int?)Chosen(Generations), (int?)Chosen(Types), (int?)Chosen(SecondTypes), (string?)Chosen(Colors), (string?)Chosen(Shapes),
        (Group?)Chosen(Groups) ?? Group.All, (MarkFilter?)Chosen(MarksBox) ?? MarkFilter.All, Forms.Checked, (SortBy?)Chosen(Sort) ?? SortBy.Number);

    private static object? Chosen(ComboBox box) => ((Choice)box.SelectedItem!).Value;

    /// <summary>Lists what fits, staying on the same Pokémon when it still does.</summary>
    internal void Refill(bool quiet = false)
    {
        typing.Stop();
        var found = Query.Run(app.Dex, app.Collection);
        filling = true;
        List.BeginUpdate();
        List.Items.Clear();
        List.Items.AddRange([.. found.Select(entry => new Row(this, entry))]);
        // After typing something new, the best match comes first.
        int at = Search.Text.Trim() == "" || Search.Text == searched ? Nearest(found) : 0;
        searched = Search.Text;
        if (found.Length > 0) List.SelectedIndex = Math.Max(0, at);
        List.EndUpdate();
        filling = false;
        if (found.Length > 0) Show(((Row)List.SelectedItem!).Entry);
        string count = found.Length == 0 ? "Nothing fits. Change the search or the choices, or press Ctrl+N to show everything again." : found.Length == 1 ? $"1 found: {found[0].Name}." : $"{found.Length:N0} found.";
        if (quiet) Line.Text = app.Collection.Damaged ? "Your collection file could not be read, so it was left as it is. Marks cannot be saved." : count; else Say(count);
    }

    /// <summary>Where the current Pokémon is, or else another form of it.</summary>
    private int Nearest(IReadOnlyList<Entry> rows)
    {
        int other = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id == Current?.Id) return i;
            if (other < 0 && rows[i].SpeciesId == Current?.SpeciesId) other = i;
        }
        return other;
    }

    internal void ClearChoices()
    {
        filling = true;
        foreach (var box in new[] { Generations, Types, SecondTypes, Groups, Colors, Shapes, MarksBox, Sort }) box.SelectedIndex = 0;
        Forms.Checked = false;
        Search.Text = "";
        filling = false;
        Refill();
    }

    /// <summary>Shows a Pokémon. The picture, cry and entries follow once the user stays on it for a moment.</summary>
    private void Show(Entry entry)
    {
        if (Current?.Id == entry.Id) return;
        opening.Cancel();
        opening.Dispose();
        opening = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        Current = entry;
        app.Player.Stop();
        var words = app.Descriptions.GetValueOrDefault(entry.Id);
        title.Text = $"{entry.Name}  #{entry.SpeciesId}";
        foreach (Control old in badges.Controls.Cast<Control>().ToArray()) old.Dispose();
        foreach (int type in entry.Types) badges.Controls.Add(new TypeBadge(app.Dex.TypeName(type)));
        SetPicture(null);
        Picture.AccessibleName = "Picture: " + (words?.Short ?? entry.Name);
        About.AccessibleName = "About " + entry.Name;
        About.Text = PageText.About(app.Dex, entry, words);
        About.Select(0, 0);
        Links.Items.Clear();
        Links.Items.AddRange(PageText.Links(app.Dex, entry));
        if (Links.Items.Count == 0) Links.Items.Add(new PageLink(0, "It does not evolve and has no other forms"));
        Links.SelectedIndex = 0;
        ShowMarks();
        resting.Stop();
        resting.Start();
    }

    internal async Task LoadPage()
    {
        if (Current is not { } entry) return;
        var c = opening.Token;
        var cry = app.Settings.Value.CryOnOpen ? PlayCry(asked: false) : Task.CompletedTask;
        await Task.WhenAll(cry, LoadPicture(entry, c), LoadEntries(entry, c));
    }

    private async Task LoadPicture(Entry entry, CancellationToken c)
    {
        try
        {
            string? path = await app.Media.Picture(entry.Id, c);
            if (c.IsCancellationRequested) return;
            if (path == null) { Line.Text = $"There is no picture of {entry.Name}."; return; }
            using var stream = new MemoryStream(await File.ReadAllBytesAsync(path, c));
            using var image = Image.FromStream(stream);
            if (!c.IsCancellationRequested) SetPicture(new Bitmap(image));
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or ArgumentException) { if (!c.IsCancellationRequested) Line.Text = "The picture could not be downloaded. Check the internet connection."; }
    }

    private async Task LoadEntries(Entry entry, CancellationToken c)
    {
        string text;
        try { text = PageText.Entries(await app.Media.Entries(entry.SpeciesId, c)); }
        catch (OperationCanceledException) { return; }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException) { text = "\r\nPokédex entries\r\nThey could not be downloaded. Check the internet connection.\r\n"; }
        if (c.IsCancellationRequested) return;
        // Added at the end, with the reading place kept, so nobody is thrown out of what they are reading.
        int start = About.SelectionStart, length = About.SelectionLength;
        About.Text += text;
        About.Select(start, length);
        About.ScrollToCaret();
    }

    private void SetPicture(Image? image)
    {
        var old = Picture.Image;
        Picture.Image = image;
        old?.Dispose();
    }

    internal async Task PlayCry(bool asked)
    {
        if (Current is not { } entry) return;
        var c = opening.Token;
        try
        {
            string? file = await app.Media.Cry(entry.Id, app.Settings.Value.ClassicCries, c);
            if (c.IsCancellationRequested) return;
            if (file != null) app.Player.Play(file, app.Settings.Value.CryVolume);
            else if (asked) Say($"There is no cry for {entry.Name}.");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException) { if (asked && !c.IsCancellationRequested) Say("The cry could not be downloaded. Check the internet connection."); }
        // Windows without its media parts fails in ways of its own.
        catch (Exception) { if (asked) Say("The cry could not be played."); }
    }

    private void ReadAbout() { About.Select(0, 0); About.Focus(); }

    internal void Follow()
    {
        if (Links.SelectedItem is not PageLink { Id: > 0 } link) return;
        if (Current != null) visited.Push(Current.Id);
        Open(link.Id);
    }

    internal void Back()
    {
        if (visited.TryPop(out int id)) Open(id); else Say("There is nothing to go back to.");
    }

    internal void Surprise()
    {
        var from = List.Items.Cast<Row>().Where(row => row.Entry.Id != Current?.Id).ToArray();
        if (from.Length == 0) { Say("There is nothing else in the list to pick from."); return; }
        if (Current != null) visited.Push(Current.Id);
        Open(from[app.Random.Next(from.Length)].Entry.Id);
    }

    private void Open(int id)
    {
        if (app.Dex.Find(id) is not { } entry) return;
        int row = -1;
        for (int i = 0; i < List.Items.Count && row < 0; i++) if (((Row)List.Items[i]).Entry.Id == id) row = i;
        // The list may not hold it. Its page opens all the same.
        filling = true;
        if (row >= 0) List.SelectedIndex = row; else List.ClearSelected();
        filling = false;
        Show(entry);
        bool there = About.Focused;
        ReadAbout();
        if (there) Say(entry.Name);
        else Line.Text = entry.Name;
    }

    private void ShowMarks()
    {
        foreach (var (box, mark) in Marked) box.Checked = Current != null && app.Collection.Has(mark, Current.Id);
    }

    private void Toggle(Mark mark) { if (Current != null) SetMark(mark, !app.Collection.Has(mark, Current.Id)); }

    internal void SetMark(Mark mark, bool on)
    {
        if (Current is not { } entry) return;
        try { app.Collection.Set(mark, entry.Id, on); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { ShowMarks(); Say("That could not be saved. " + error.Message); return; }
        ShowMarks();
        if (List.SelectedItem is Row row && row.Entry.Id == entry.Id)
        {
            filling = true;
            List.Items[List.SelectedIndex] = row;
            filling = false;
        }
        string word = mark switch { Mark.Seen => "seen", Mark.Caught => "caught", _ => "a favourite" };
        var (marked, all) = app.Collection.Count(app.Dex, mark);
        string total = mark == Mark.Favourite ? Favourites(marked) : $"{marked:N0} of {all:N0} {word}";
        Say($"{entry.Name} is {(on ? "" : "no longer ")}{word}. {total}.");
    }

    private static string Favourites(int number) => $"{number:N0} favourite{(number == 1 ? "" : "s")}";

    internal string Totals()
    {
        string Count(int? generation)
        {
            var (seen, all) = app.Collection.Count(app.Dex, Mark.Seen, generation);
            return $"{seen:N0} seen and {app.Collection.Count(app.Dex, Mark.Caught, generation).Marked:N0} caught out of {all:N0}";
        }
        string text = $"All: {Count(null)}, {Favourites(app.Collection.Count(app.Dex, Mark.Favourite).Marked)}.";
        return Chosen(Generations) is int chosen ? $"Generation {chosen}: {Count(chosen)}. {text}" : text;
    }

    private void DownloadAll()
    {
        if (!Ask("This downloads every picture, cry and Pokédex entry, about 200 megabytes, so the app works without the internet. You can stop it and go on later. Start now?")) return;
        using var dialog = new DownloadDialog(app.Media.Everything) { Font = Font };
        dialog.ShowDialog(this);
    }

    /// <summary>What happens once the window is there: how an update went, then the checks that are due.</summary>
    internal void Start(UpdateResult? updated) => Shown += (_, _) => Welcome(updated);

    internal void Welcome(UpdateResult? updated)
    {
        if (app.Collection.Damaged) Tell("Your collection could not be read", $"Your marks are not lost, but the file that holds them could not be read, so nothing is marked and new marks cannot be saved. The file was left as it is:\r\n{Path.Combine(app.UserFolder, "Collection.json")}\r\n\r\nIf you have a copy of it, close the app and put the copy in its place. If you move the file away, you start with an empty collection.");
        TellUpdateResult(updated);
        hourly.Start();
        Hourly(DateTime.UtcNow);
    }

    /// <summary>Looks for new versions once a day and for new Pokémon once a week, also when the app stays open for long.</summary>
    internal void Hourly(DateTime now)
    {
        if (now - lastCheck >= TimeSpan.FromDays(1)) { var asked = lastCheck == default ? Asked.AtStart : Asked.Daily; lastCheck = now; _ = CheckForUpdates(asked); }
        if (app.Settings.Value.FindNewPokemon && DateOnly.FromDateTime(now).DayNumber - lastLook.DayNumber >= 7) _ = LookForNew(asked: false);
    }

    internal enum Asked { ByUser, AtStart, Daily }

    internal async Task CheckForUpdates(Asked asked)
    {
        bool byUser = asked == Asked.ByUser;
        if (!byUser && !app.Settings.Value.CheckUpdates) return;
        if (!app.Updates.Available) { if (byUser) Say($"Updates will work once {AppInfo.Name} has been published."); return; }
        if (checkingUpdates) { if (byUser) Say("Already checking for updates."); return; }
        if (waiting != null) { if (byUser) Say(WaitingText); return; }
        checkingUpdates = true;
        try
        {
            if (byUser) Say("Checking for updates.");
            var offer = await app.Updates.Check(closing.Token);
            if (IsDisposed) return;
            if (offer == null) { if (byUser) Say($"You have the newest version, {AppInfo.Version}."); return; }
            if (!byUser && app.Settings.Value.InstallUpdates && !updateFailed)
            {
                var staged = await app.Updates.Download(offer, null, closing.Token);
                // It may have been turned off since.
                if (IsDisposed || !app.Settings.Value.InstallUpdates) return;
                waiting = staged;
                Say(WaitingText);
                return;
            }
            if (!byUser && offered == offer.Version) return;
            offered = offer.Version;
            if (asked != Asked.Daily && CanOffer()) { if (OfferUpdate(offer) is { } staged) Install(staged, Reopen.Normal); }
            else Say($"Version {offer.Version.ToString(3)} is available. To get it, choose Check for updates in the Help menu.");
        }
        catch (Exception error)
        {
            if (IsDisposed) return;
            // Tried again at the next hour.
            if (byUser) Say(AppUpdate.Explain(error)); else lastCheck = lastCheck.AddDays(-1);
        }
        finally { checkingUpdates = false; }
    }

    private string WaitingText => $"Version {waiting!.Version.ToString(3)} is ready. It will be installed after you close the window.";

    private void Install(StagedUpdate staged, Reopen reopen)
    {
        waiting = null;
        try { app.Updates.Start(staged, reopen); }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) { updateFailed = true; Say(AppUpdate.Explain(error)); return; }
        if (reopen != Reopen.No) Close();
    }

    internal void TellUpdateResult(UpdateResult? result)
    {
        if (result == null) return;
        if (result.Problem == null) { Say($"{AppInfo.Name} has been updated to version {result.Version}."); return; }
        // Trying again by itself could go wrong at every start.
        updateFailed = true;
        Tell("The update did not work", $"Version {result.Version} could not be installed. {result.Problem} You still have version {AppInfo.Version}, and nothing was lost. To try again, choose Check for updates in the Help menu.");
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (waiting != null && e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)) Install(waiting, Reopen.No);
    }

    /// <summary>Opens a web page in the browser. Tests put a stand-in here.</summary>
    internal Action<string> OpenPage = address => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    private void Donate()
    {
        try { OpenPage(AppInfo.Donate); Say("Opened the donation page on PayPal in your browser."); }
        catch (Exception) { Say("The donation page could not be opened. It is " + AppInfo.Donate); }
    }

    /// <summary>Comes to the front when the app is opened a second time.</summary>
    /// <returns>The window in front, which may be a dialog.</returns>
    internal nint BringUp()
    {
        if (WindowState == FormWindowState.Minimized) ShowWindow(Handle, 9);
        Activate();
        return GetLastActivePopup(Handle);
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32.dll")] private static extern nint GetLastActivePopup(nint window);

    /// <param name="asked">False when the app looks by itself. It then only speaks when there is something new.</param>
    internal async Task LookForNew(bool asked)
    {
        if (checking) return;
        checking = true;
        if (asked) Say("Looking for new Pokémon...");
        try
        {
            var next = await Task.Run(() => DexUpdate.Fetch(app.Media, DateOnly.FromDateTime(DateTime.UtcNow), closing.Token));
            var added = DexUpdate.Compare(app.Dex.Data, next);
            lastLook = DateOnly.FromDateTime(DateTime.UtcNow);
            if (added == null) { if (asked) Say("The new data is not complete right now, so the app keeps what it has. Try again another day."); return; }
            DexUpdate.Save(app.UserFolder, next);
            if (asked || added.Length > 0) Say(added.Length == 0 ? "There are no new Pokémon. You have them all." : $"{added.Length:N0} new: {string.Join(", ", added.Take(10))}{(added.Length > 10 ? " and more" : "")}. Close the app and open it again to see them.");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException) { if (asked) Say("It was not possible to look for new Pokémon. Check the internet connection and try again later."); }
        finally { checking = false; }
    }

    internal void ChangeSettings()
    {
        var before = app.Settings.Value;
        if (AskSettings(before) is not { } next || next == before) return;
        try { app.Settings.Save(next); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Say("The settings could not be saved. " + error.Message); return; }
        if (next.Text != before.Text) Dress();
        if (!next.InstallUpdates) waiting = null;
        Say(next.Appearance != before.Appearance ? "Saved. The new colours show when you open the app again." : "Saved.");
    }

    private void Say(string text)
    {
        if (IsDisposed) return;
        Line.Text = text;
        Speak(text);
    }

    private static ComboBox Combo(string name) => new() { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, MaxDropDownItems = 20 };
    private static void Fill(ComboBox box, string all, IEnumerable<Choice> choices) { box.Items.Add(new Choice(all, null)); box.Items.AddRange([.. choices]); box.SelectedIndex = 0; }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { typing.Dispose(); resting.Dispose(); hourly.Dispose(); SetPicture(null); opening.Dispose(); closing.Dispose(); }
        base.Dispose(disposing);
    }

    internal const string HelpText = """
        The list shows every Pokémon. Use the arrow keys, or type the start of a name to jump to it. The page next to the list always follows the Pokémon you are on.

        Press Enter in the list to read about the Pokémon. Press Tab from there for its cry, your marks, and its evolutions and other forms. Press Enter on an evolution or form to open it, and Alt+Left to go back.

        Press Shift+Tab from the list for the choices: generation, type, second type, group, colour, body shape and your collection. They work together, so Generation 1 with type Fire lists only those.

        Keys
        Ctrl+F: search by name or number
        Ctrl+L: the list
        Ctrl+B: about this Pokémon
        Ctrl+O: evolutions and forms
        Ctrl+P: play the cry
        Ctrl+R: surprise me, picked from what is in the list
        Ctrl+E: seen
        Ctrl+G: caught, which also means seen
        Ctrl+D: favourite
        Ctrl+T: how many you have seen and caught
        Ctrl+N: show everything again
        Alt+Left: back to the last one
        Ctrl+Comma: settings
        Ctrl+H: this help

        Pictures, cries and Pokédex entries are downloaded when you first open a Pokémon and then kept. Tools, Download everything gets them all at once.

        Once a day the app checks for a new version of itself, and once a week for new Pokémon. You can turn both off in the settings, or have new versions installed without being asked. Check for updates in the Help menu looks right away.
        """;

    internal static readonly string CreditText = $"""
        {AppInfo.Name} {AppInfo.Version}

        A free app made by fans. It is not made, approved or supported by Nintendo, Game Freak, Creatures or The Pokémon Company.

        Pokémon, their names, pictures, cries and Pokédex entries belong to The Pokémon Company, Nintendo, Game Freak and Creatures.

        The facts come from PokéAPI, pokeapi.co. Copyright (c) 2013-2023 Paul Hallett and PokéAPI contributors, BSD 3-Clause licence.

        The picture descriptions were written for this app.

        Cries are read with NVorbis by Andrew Ward, MIT licence.

        Updates use the Onj Signed Updater by Andre Louis, MIT licence.
        """;
}
