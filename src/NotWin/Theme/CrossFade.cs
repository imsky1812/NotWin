using System.Diagnostics;
using System.Windows.Threading;
using NotWin.Native;

namespace NotWin.Theme;

/// <summary>
/// Light to dark as one soft change: the old look lies over the screen while everything beneath it is drawn again, then
/// fades away. One picture for the dock, the notch, the widgets and the windows alike.
/// </summary>
internal static class CrossFade
{
    private const double Ms = 280;
    private static Action? s_end;

    /// <summary>Before the colours change; the fade starts once what follows is done.</summary>
    public static void Begin()
    {
        s_end?.Invoke();
        if (!Motion.On || ScreenVeil.Take() is not { } veil) return;
        var clock = new Stopwatch();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        // If drawing hangs, the old picture must not stay over the screen.
        var guard = new Timer(_ => veil.Fade(0), null, 1500, Timeout.Infinite);
        void End()
        {
            s_end = null;
            timer.Stop();
            guard.Dispose();
            veil.Dispose();
        }
        s_end = End;
        timer.Tick += (_, _) =>
        {
            var t = clock.Elapsed.TotalMilliseconds / Ms;
            if (t >= 1 || !veil.Fade(1 - t * t * (3 - 2 * t))) End();
        };
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => { clock.Start(); timer.Start(); });
    }
}
