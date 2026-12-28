using Onj.SignedUpdater;

namespace AccessibleDex;

/// <summary>Stands in for the download page and for replacing files.</summary>
internal sealed class FakeUpdates : IUpdates
{
    public bool Available { get; set; } = true;
    internal UpdateOffer? Offer;
    internal Exception? Trouble;
    internal int Checks, Downloads;
    internal TaskCompletionSource? Wait;
    internal readonly List<(string Version, Reopen Reopen)> Started = [];

    internal static UpdateOffer New(string version, string notes = "## New\n- **Better** picks") => GitHubUpdates.Select([new GitHubRelease { Tag = "v" + version, Notes = notes, Assets =
        [.. new[] { "", ".json", ".json.sig" }.Select(end => new GitHubAsset { Name = $"a-{version}.zip{end}", Size = 1, Url = "https://github.com/a" })] }], "v", "a-{version}.zip", new(0, 0, 1));

    public Task<UpdateOffer?> Check(CancellationToken c) { Checks++; return Trouble != null ? Task.FromException<UpdateOffer?>(Trouble) : Task.FromResult(Offer); }
    public async Task<StagedUpdate> Download(UpdateOffer offer, Action<int>? percent, CancellationToken c)
    {
        Downloads++;
        percent?.Invoke(50);
        if (Wait != null) await Wait.Task.WaitAsync(c);
        return Trouble != null ? throw Trouble : new("folder", offer.Version);
    }
    public void Start(StagedUpdate staged, Reopen reopen) => Started.Add((staged.Version.ToString(3), reopen));
}

public class UpdateWindowTests
{
    private static readonly Settings Alone = new(InstallUpdates: true);

    private static Func<Desk> Published(string? version = "0.2.0", Settings? settings = null) => () =>
    {
        var desk = new Desk(settings);
        desk.Updates.Offer = version == null ? null : FakeUpdates.New(version);
        desk.Form.CanOffer = () => true;
        return desk;
    };

    [Fact]
    public void CheckingSaysWhenThereIsNothingNew() => Sta.Run(async desk =>
    {
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Equal(["Checking for updates.", $"You have the newest version, {AppInfo.Version}."], desk.Said);
    }, Published(null));

    [Fact]
    public void BeforePublishingCheckingSaysSo() => Sta.Run(async desk =>
    {
        desk.Updates.Available = false;
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Equal("Updates will work once Accessible Dex has been published.", desk.Said.Single());
        Assert.Equal(0, desk.Updates.Checks);
    }, Published());

    [Fact]
    public void AcceptingClosesTheAppAndStartsTheUpdate() => Sta.Run(async desk =>
    {
        _ = desk.Form.Handle;
        desk.Form.OfferUpdate = offer => new("folder", offer.Version);
        bool closed = false;
        desk.Form.FormClosed += (_, _) => closed = true;
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        Assert.Equal(("0.2.0", Reopen.Normal), Assert.Single(desk.Updates.Started));
        Assert.True(closed);
    }, Published());

    [Fact]
    public void ChoosingLaterIsNotAskedAgain() => Sta.Run(async desk =>
    {
        int offers = 0;
        desk.Form.OfferUpdate = _ => { offers++; return null; };
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        await desk.Form.CheckForUpdates(MainForm.Asked.Daily);
        Assert.Equal(1, offers);
        Assert.Empty(desk.Updates.Started);
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Equal(2, offers);
    }, Published());

    [Fact]
    public void ALaterFindOrAnOpenWindowIsNotInterrupted() => Sta.Run(async desk =>
    {
        const string text = "Version 0.2.0 is available. To get it, choose Check for updates in the Help menu.";
        await desk.Form.CheckForUpdates(MainForm.Asked.Daily);
        Assert.Equal(text, desk.Said.Single());
        desk.Form.CanOffer = () => false;
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Equal(text, desk.Said[^1]);
    }, Published());

    [Fact]
    public void TheSettingTurnsAutomaticChecksOff() => Sta.Run(async desk =>
    {
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        await desk.Form.CheckForUpdates(MainForm.Asked.Daily);
        Assert.Equal(0, desk.Updates.Checks);
        desk.Form.OfferUpdate = _ => null;
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Equal(1, desk.Updates.Checks);
    }, Published(settings: new(CheckUpdates: false)));

    [Fact]
    public void InstallingWithoutAskingWaitsForTheWindowToClose() => Sta.Run(async desk =>
    {
        _ = desk.Form.Handle;
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        Assert.Empty(desk.Updates.Started);
        Assert.Equal("Version 0.2.0 is ready. It will be installed after you close the window.", desk.Said.Single());
        desk.Form.Close();
        Assert.Equal(("0.2.0", Reopen.No), Assert.Single(desk.Updates.Started));
    }, Published(settings: Alone));

    [Fact]
    public void TurningItOffStopsAWaitingUpdate() => Sta.Run(async desk =>
    {
        _ = desk.Form.Handle;
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        desk.Form.AskSettings = now => now with { InstallUpdates = false };
        desk.Form.ChangeSettings();
        desk.Form.Close();
        Assert.Empty(desk.Updates.Started);
    }, Published(settings: Alone));

    [Fact]
    public void AutomaticTroubleStaysQuietAndIsTriedAgainAtTheNextHour() => Sta.Run(async desk =>
    {
        var now = DateTime.UtcNow;
        desk.Updates.Trouble = new HttpRequestException("no Wi-Fi yet");
        desk.Form.Hourly(now);
        Assert.Empty(desk.Said);
        desk.Updates.Trouble = null;
        desk.Form.Hourly(now.AddHours(1));
        Assert.Equal(2, desk.Updates.Checks);
        Assert.StartsWith("Version 0.2.0 is available.", desk.Said.Single());
        desk.Form.Hourly(now.AddHours(2));
        Assert.Equal(2, desk.Updates.Checks);
        desk.Form.Hourly(now.AddHours(26));
        Assert.Equal(3, desk.Updates.Checks);
        desk.Updates.Trouble = new HttpRequestException("no");
        await desk.Form.CheckForUpdates(MainForm.Asked.ByUser);
        Assert.Contains("could not be reached", desk.Said[^1]);
    }, Published());

    [Fact]
    public void TheResultIsToldAndAFailureIsNotRepeatedByItself() => Sta.Run(async desk =>
    {
        var told = new List<string>();
        desk.Form.Tell = (_, text) => told.Add(text);
        desk.Form.OfferUpdate = _ => null;
        desk.Form.TellUpdateResult(null);
        desk.Form.TellUpdateResult(new("0.2.0", null));
        Assert.Empty(told);
        Assert.Equal("Accessible Dex has been updated to version 0.2.0.", desk.Said.Single());
        desk.Form.TellUpdateResult(new("0.3.0", "One of its files was in use."));
        Assert.Contains("One of its files was in use.", Assert.Single(told));
        await desk.Form.CheckForUpdates(MainForm.Asked.AtStart);
        Assert.Equal(0, desk.Updates.Downloads);
    }, Published(settings: Alone));

    [Fact]
    public void NewPokemonAreLookedForOnceAWeekAndQuietly() => Sta.Run(async desk =>
    {
        var built = Known.Dex.Data.Built.ToDateTime(new(12, 0), DateTimeKind.Utc);
        desk.Web.Down = true;
        desk.Form.Hourly(built.AddDays(6));
        Assert.Empty(desk.Web.Asked);
        desk.Form.Hourly(built.AddDays(7));
        for (int turn = 0; turn < 300 && desk.Web.Asked.IsEmpty; turn++) await Task.Delay(10);
        Assert.NotEmpty(desk.Web.Asked);
        await Task.Delay(100);
        Assert.Empty(desk.Said);
    }, Published(null));

    [Fact]
    public void LookingForPokemonCanBeTurnedOff() => Sta.Run(async desk =>
    {
        desk.Form.Hourly(DateTime.UtcNow.AddYears(1));
        await Task.Delay(100);
        Assert.Empty(desk.Web.Asked);
    }, Published(null, new(FindNewPokemon: false)));

    [Fact]
    public void TheWindowShowsWhatIsNewAndDownloads() => Sta.Run(_ =>
    {
        var updates = new FakeUpdates { Wait = new() };
        using var dialog = new UpdateDialog(FakeUpdates.New("0.2.0"), updates);
        Assert.Equal("Version 0.2.0 is available", dialog.Text);
        Assert.Equal("New\r\n- Better picks", dialog.Notes.Text);
        Assert.True(dialog.Notes.ReadOnly);
        Assert.Equal("&Install and restart", dialog.Install.Text);
        var download = dialog.Download();
        Assert.Equal("Downloading, 50 percent.", dialog.Progress.Text);
        Assert.False(dialog.Install.Enabled);
        Assert.Equal("Stop download", dialog.Later.Text);
        updates.Wait.SetResult();
        Pump(download);
        Assert.Equal(new Version(0, 2, 0, 0), dialog.Staged!.Version);
    });

    [Fact]
    public void AFailedDownloadCanBeTriedAgain() => Sta.Run(_ =>
    {
        var updates = new FakeUpdates { Trouble = new HttpRequestException("no") };
        using var dialog = new UpdateDialog(FakeUpdates.New("0.2.0"), updates);
        Pump(dialog.Download());
        Assert.Contains("could not be reached", dialog.Progress.Text);
        Assert.True(dialog.Install.Enabled);
        Assert.Equal("Later", dialog.Later.Text);
        Assert.Null(dialog.Staged);
    });

    private static void Pump(Task task)
    {
        for (int turn = 0; turn < 300 && !task.IsCompleted; turn++) { Application.DoEvents(); Thread.Sleep(10); }
        Assert.True(task.IsCompletedSuccessfully);
    }
}
