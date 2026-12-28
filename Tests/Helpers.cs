using System.Collections.Concurrent;
using System.Net;

namespace AccessibleDex;

internal sealed class TempFolder : IDisposable
{
    internal string Path { get; } = Directory.CreateTempSubdirectory("AccessibleDexTest").FullName;
    public void Dispose() => Directory.Delete(Path, true);
}

/// <summary>Answers from memory. Anything not set up is "not found".</summary>
internal sealed class FakeWeb : HttpMessageHandler
{
    internal readonly Dictionary<string, byte[]> Pages = [];
    internal readonly ConcurrentQueue<string> Asked = [];
    internal bool Down;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken c)
    {
        c.ThrowIfCancellationRequested();
        string address = request.RequestUri!.AbsoluteUri;
        Asked.Enqueue(address);
        if (Down) throw new HttpRequestException("down");
        return Task.FromResult(Pages.TryGetValue(address, out var page) ? new HttpResponseMessage { Content = new ByteArrayContent(page) } : new(HttpStatusCode.NotFound));
    }
}

internal static class Known
{
    internal static readonly Dex Dex = Dex.Packed();
    internal static Entry Named(string name) => Dex.Data.Entries.Single(entry => entry.Name == name);
}
