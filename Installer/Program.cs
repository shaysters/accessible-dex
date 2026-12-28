using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AccessibleDex.Installer
{
    /// <summary>
    /// The setup, or the uninstaller when no app is packed inside. For trials: /folder=X puts the app somewhere else, /shortcuts=X the icons.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string Given(string name) => args.Where(arg => arg.StartsWith("/" + name + "=")).Select(arg => arg.Substring(name.Length + 2)).FirstOrDefault();
            string shortcuts = Given("shortcuts"), remove = Given("remove");
            using (var zip = typeof(Program).Assembly.GetManifestResourceStream("app.zip"))
            {
                if (zip != null) { Application.Run(new SetupWindow(zip, Path.GetFullPath(Given("folder") ?? Work.Usual).TrimEnd('\\'), shortcuts)); return; }
            }
            if (remove != null) { Application.Run(new RemoveWindow(Path.GetFullPath(remove).TrimEnd('\\'), shortcuts)); return; }
            // A program cannot delete itself, so a copy does the work.
            string here = Application.ExecutablePath, copy = Path.Combine(Path.GetTempPath(), "AccessibleDex-Uninstall.exe");
            try
            {
                File.Copy(here, copy, true);
                Process.Start(new ProcessStartInfo(copy, "\"/remove=" + Path.GetDirectoryName(here) + "\"" + (shortcuts == null ? "" : " \"/shortcuts=" + shortcuts + "\"")) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is System.ComponentModel.Win32Exception)
            {
                MessageBox.Show("The uninstaller could not start. " + error.Message, Work.Name);
            }
        }
    }

    /// <summary>A text to read, a choice, two buttons. The text gets the focus whenever it changes, so a screen reader reads it.</summary>
    internal abstract class StepWindow : Form
    {
        private readonly TextBox words = new TextBox { AccessibleName = "Information", ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, TabIndex = 0 };
        protected readonly CheckBox Choice = new CheckBox { AutoSize = true, TabIndex = 1 };
        protected readonly ProgressBar Bar = new ProgressBar { AccessibleName = "Progress", Dock = DockStyle.Fill, Visible = false, TabIndex = 2 };
        protected readonly Button Go = new Button { AutoSize = true, TabIndex = 0 }, Leave_ = new Button { Text = "Cancel", AutoSize = true, TabIndex = 1 };
        protected readonly string Folder, Shortcuts;
        private bool busy, done;

        protected StepWindow(string title, string folder, string shortcuts)
        {
            (Folder, Shortcuts) = (folder, shortcuts);
            Text = title;
            Font = new Font("Segoe UI", 11);
            ClientSize = new Size(600, 380);
            MinimumSize = new Size(480, 320);
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, TabIndex = 3 };
            buttons.Controls.Add(Go);
            buttons.Controls.Add(Leave_);
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 4 };
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int row = 1; row < 4; row++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(words, 0, 0);
            grid.Controls.Add(Choice, 0, 1);
            grid.Controls.Add(Bar, 0, 2);
            grid.Controls.Add(buttons, 0, 3);
            Controls.Add(grid);
            AcceptButton = Go;
            CancelButton = Leave_;
            Leave_.Click += (sender, e) => Close();
            Go.Click += async (sender, e) => await Press();
            FormClosing += (sender, e) => e.Cancel = busy && e.CloseReason == CloseReason.UserClosing;
            Shown += (sender, e) => { words.Focus(); words.Select(0, 0); };
        }

        /// <summary>The focus stays on the button for a moment. Without that pause a screen reader takes the text for one it has already read.</summary>
        protected async Task Say(params string[] lines)
        {
            words.Text = string.Join("\r\n\r\n", lines);
            words.Select(0, 0);
            if (!Visible) return;
            if (words.Focused)
            {
                (Go.Visible && Go.Enabled ? Go : Leave_).Focus();
                await Task.Delay(250);
                if (IsDisposed) return;
            }
            words.Focus();
        }

        private async Task Press()
        {
            if (busy) return;
            if (done) { Finish(); Close(); return; }
            if (Work.IsOpen(Folder)) { await Say(Work.Name + " is open. Close it, then press " + Go.Text.Replace("&", "") + " again."); return; }
            busy = true;
            await Begin();
            Go.Enabled = Leave_.Enabled = Choice.Enabled = false;
            Bar.Visible = true;
            try
            {
                bool choice = Choice.Checked;
                await Task.Run(() => Do(choice));
                done = true;
                Choice.Visible = Bar.Visible = false;
                Leave_.Text = "Close";
                Go.Enabled = Leave_.Enabled = true;
                busy = false;
                await Ended(choice);
            }
            catch (Exception error)
            {
                Bar.Visible = false;
                Go.Enabled = Leave_.Enabled = Choice.Enabled = true;
                busy = false;
                await Say("It did not work. " + error.Message, Trouble);
            }
        }

        protected abstract string Trouble { get; }
        protected abstract Task Begin();
        protected abstract void Do(bool choice);
        protected abstract Task Ended(bool choice);
        protected virtual void Finish() { }
    }

    internal sealed class SetupWindow : StepWindow
    {
        private readonly string before;
        private string[] missing = new string[0];

        internal SetupWindow(Stream zip, string folder, string shortcuts) : base("Set up " + Work.Name + " " + Work.Version, folder, shortcuts)
        {
            before = Work.Found(folder);
            Go.Text = before == null ? "&Install" : "&Update";
            Choice.Text = "Put an icon on the &desktop";
            string first = before == null ? "This installs " + Work.Name + " " + Work.Version + ", a Pokédex for blind and sighted people."
                : new Version(before) > new Version(Work.Version) ? "You have version " + before + ", which is newer than this one. Going on puts the older version " + Work.Version + " in its place."
                : before == Work.Version ? "Version " + before + " is already installed. Going on installs it again."
                : "You have version " + before + ". This updates it to version " + Work.Version + ".";
            _ = Say(first, before == null ? "It is only for you on this computer and needs no administrator password. You find it in the Start menu afterwards." : "Your collection, settings and downloads stay as they are.",
                "The app checks for new versions by itself once a day. You can change that in its settings.",
                "It is a free app made by fans. It is not made, approved or supported by Nintendo, Game Freak, Creatures or The Pokémon Company.",
                "It goes into this folder:\r\n" + folder);
        }

        protected override string Trouble => before == null ? "Nothing was installed. You can try again." : "Your earlier version is still there. You can try again.";
        protected override Task Begin() => Say("Installing. This takes a moment.");

        protected override void Do(bool desktop)
        {
            using (var zip = typeof(SetupWindow).Assembly.GetManifestResourceStream("app.zip"))
                Work.Install(zip, Folder, percent => BeginInvoke((Action)(() => Bar.Value = percent)));
            missing = Work.Register(Folder, desktop, Shortcuts);
        }

        protected override Task Ended(bool desktop)
        {
            Go.Text = "&Open " + Work.Name;
            if (missing.Length > 0) return Say(Work.Name + " " + Work.Version + " is installed, but Windows did not allow this: " + string.Join(", ", missing) + ".", "You can always open the app from its folder:\r\n" + Path.Combine(Folder, Work.AppFile));
            return Say(Work.Name + " " + Work.Version + " is installed. You find it in the Start menu" + (desktop ? " and on the desktop." : "."), "To remove it, open Installed apps in the Windows settings.");
        }

        protected override void Finish() => Process.Start(new ProcessStartInfo(Path.Combine(Folder, Work.AppFile)) { WorkingDirectory = Folder, UseShellExecute = false });
    }

    internal sealed class RemoveWindow : StepWindow
    {
        internal RemoveWindow(string folder, string shortcuts) : base("Uninstall " + Work.Name, folder, shortcuts)
        {
            Go.Text = "&Uninstall";
            Choice.Text = "Also &delete my collection and settings";
            _ = Say("This removes " + Work.Name + " and the pictures and cries it downloaded.", "Your seen, caught and favourite marks stay unless you tick the box, so they are there if you install it again.", "Folder:\r\n" + folder);
        }

        protected override string Trouble => "Some of it may still be there. You can try again.";
        protected override Task Begin() => Say("Uninstalling.");
        protected override void Do(bool everything) => Work.Remove(Folder, everything, Shortcuts);

        protected override Task Ended(bool everything)
        {
            Go.Visible = false;
            AcceptButton = Leave_;
            return Say(Work.Name + " has been removed.", everything ? "Your collection and settings were deleted too." : Directory.Exists(Path.Combine(Folder, "User")) ? "Your collection and settings are still in this folder:\r\n" + Path.Combine(Folder, "User") : "There were no saved marks or settings.");
        }
    }
}
