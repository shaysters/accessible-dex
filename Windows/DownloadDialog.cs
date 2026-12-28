using System.Windows.Forms.Automation;

namespace AccessibleDex;

/// <summary>Fetches everything for offline use. It says how far it is every ten percent.</summary>
internal sealed class DownloadDialog : AppearanceForm
{
    internal readonly ProgressBar Bar = new() { AccessibleName = "Progress", Dock = DockStyle.Fill, Height = 28 };
    internal readonly TextBox Line = new() { AccessibleName = "Status", ReadOnly = true, Dock = DockStyle.Fill };
    internal readonly Button Stop = new() { Text = "Stop", AutoSize = true };
    private readonly Func<IProgress<DownloadProgress>, CancellationToken, Task<DownloadProgress>> work;
    private readonly CancellationTokenSource stopping = new();
    private int said;
    private bool finished;

    internal DownloadDialog(Func<IProgress<DownloadProgress>, CancellationToken, Task<DownloadProgress>> work)
    {
        this.work = work;
        Text = "Download everything";
        ClientSize = new(520, 150);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        CancelButton = Stop;
        Line.Text = "Starting...";
        Stop.Click += (_, _) => Close();
        Controls.Add(Ui.Stack(Line, Line, Bar, Ui.Row(Stop)));
        Shown += async (_, _) => await Run();
        FormClosing += (_, _) => stopping.Cancel();
    }

    internal async Task Run()
    {
        try
        {
            var end = await work(new Progress<DownloadProgress>(Show), stopping.Token);
            finished = true;
            Bar.Value = Bar.Maximum;
            Say(end.Failed == 0 ? "Finished. Everything now works without the internet." : $"Finished, but {end.Failed:N0} could not be downloaded. Start this again later to get the rest.");
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { finished = true; Say("The files could not be saved. " + error.Message); }
        if (!IsDisposed) Stop.Text = "Close";
    }

    private void Show(DownloadProgress now)
    {
        if (finished || IsDisposed || now.All == 0) return;
        Bar.Maximum = now.All;
        Bar.Value = Math.Max(Bar.Value, Math.Min(now.Done, now.All));
        int percent = Bar.Value * 100 / now.All;
        string text = $"{percent}%, {Bar.Value:N0} of {now.All:N0}";
        if (percent / 10 > said) { said = percent / 10; Say(text); } else Line.Text = text;
    }

    private void Say(string text)
    {
        if (IsDisposed) return;
        Line.Text = text;
        if (Visible) Line.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, text);
    }

    protected override void Dispose(bool disposing) { if (disposing) stopping.Dispose(); base.Dispose(disposing); }
}
