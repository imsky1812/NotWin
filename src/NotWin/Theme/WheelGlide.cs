using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;

namespace NotWin.Theme;

/// <summary>The mouse wheel moves every list of the shell smoothly (user 2026-12-23); see <see cref="Glide"/>.</summary>
internal static class WheelGlide
{
    private static readonly ConditionalWeakTable<ScrollViewer, Runner> s_runners = [];
    private static bool s_on;
    private static double s_pace = 1;

    /// <summary>For the whole process. A class handler of ScrollViewer itself runs before the jump WPF would make.</summary>
    /// <param name="pace">1: the shell's calm pace; the programs, with their long lists, go as far as WPF does.</param>
    public static void Install(double pace = 1)
    {
        s_pace = pace;
        if (s_on) return;
        s_on = true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler((s, e) =>
        {
            if (!e.Handled && s is ScrollViewer v && Turn(v, e.Delta)) e.Handled = true;
        }));
    }

    /// <summary>False when this one is better left to WPF: nothing to scroll, or a list that moves by whole rows.</summary>
    internal static bool Turn(ScrollViewer v, int delta)
    {
        var lines = SystemParameters.WheelScrollLines;
        if (delta == 0 || lines <= 0 || v.ScrollableHeight <= 0 || !ByPixel(v)) return false;
        s_runners.GetValue(v, x => new Runner(x)).Push(Glide.Way(delta, lines) * s_pace);
        return true;
    }

    private static bool ByPixel(ScrollViewer v) =>
        !v.CanContentScroll || v.TemplatedParent is ItemsControl list && VirtualizingPanel.GetScrollUnit(list) == ScrollUnit.Pixel;

    private sealed class Runner(ScrollViewer v)
    {
        private readonly Glide _glide = new();
        private TimeSpan _last;
        private bool _running;

        public void Push(double way)
        {
            if (!Motion.On) { v.ScrollToVerticalOffset(v.VerticalOffset + way); return; }
            _glide.Push(way);
            if (_running) return;
            (_running, _last) = (true, TimeSpan.Zero);
            CompositionTarget.Rendering += Frame; // only while it moves
        }

        private void Frame(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == _last) return; // WPF can ask twice for one frame
            var seconds = _last == TimeSpan.Zero ? 1 / 60.0 : (now - _last).TotalSeconds;
            _last = now;
            // Out of sight, or the user has taken hold of the scroll bar.
            if (!v.IsVisible || Mouse.LeftButton == MouseButtonState.Pressed) _glide.Stop();
            var move = _glide.Step(seconds, v.VerticalOffset, v.ScrollableHeight - v.VerticalOffset, VisualTreeHelper.GetDpi(v).DpiScaleY);
            if (move != 0) v.ScrollToVerticalOffset(v.VerticalOffset + move);
            if (_glide.Moving) return;
            _running = false;
            CompositionTarget.Rendering -= Frame;
        }
    }
}
