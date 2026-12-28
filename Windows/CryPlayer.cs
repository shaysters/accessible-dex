using System.Windows.Media;

namespace AccessibleDex;

internal interface ICryPlayer : IDisposable
{
    void Play(string file, int volume);
    void Stop();
    /// <summary>Raised when a sound could not be played.</summary>
    event Action? Failed;
}

internal sealed class CryPlayer : ICryPlayer
{
    private MediaPlayer? player;
    private string? temporary;
    public event Action? Failed;

    public void Play(string file, int volume)
    {
        Stop();
        if (Path.GetExtension(file) == ".ogg")
        {
            string path = Path.Combine(Path.GetTempPath(), "AccessibleDex-" + Guid.NewGuid().ToString("N") + ".wav");
            File.WriteAllBytes(path, Sound.WavFromOgg(File.ReadAllBytes(file)));
            file = temporary = path;
        }
        player = new MediaPlayer { Volume = volume / 100.0 };
        player.MediaEnded += (_, _) => Stop();
        player.MediaFailed += (_, _) => { Stop(); Failed?.Invoke(); };
        player.Open(new Uri(Path.GetFullPath(file)));
        player.Play();
    }

    public void Stop()
    {
        player?.Close();
        player = null;
        if (temporary == null) return;
        try { File.Delete(temporary); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Windows clears its temporary folder. */ }
        temporary = null;
    }

    public void Dispose() => Stop();
}
