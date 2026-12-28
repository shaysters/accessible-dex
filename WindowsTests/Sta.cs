using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace AccessibleDex;

/// <summary>Runs a test the way the app runs: on one window thread with a message loop. Fails after 30 seconds instead of hanging.</summary>
internal static class Sta
{
    internal static void Run(Func<Desk, Task> test, Func<Desk>? make = null)
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try
            {
                using var desk = (make ?? (() => new Desk()))();
                var work = test(desk);
                var watch = Stopwatch.StartNew();
                while (!work.IsCompleted) { if (watch.Elapsed.TotalSeconds > 30) throw new TimeoutException("The test did not finish"); Application.DoEvents(); Thread.Sleep(1); }
                work.GetAwaiter().GetResult();
            }
            catch (Exception error) { problem = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (problem != null) ExceptionDispatchInfo.Throw(problem);
    }

    internal static void Run(Action<Desk> test, Func<Desk>? make = null) => Run(desk => { test(desk); return Task.CompletedTask; }, make);
}
