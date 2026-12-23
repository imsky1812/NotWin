namespace NotWin.Core.Launcher;

/// <summary>What Search can do by itself ("lock", "dark mode"): items of kind <see cref="LaunchKind.Command"/>; the target says which.</summary>
public static class Commands
{
    public static IReadOnlyList<LaunchItem> All { get; } =
    [
        C("lock", "Lock", "lock screen"),
        C("sleep", "Sleep", "suspend"),
        C("restart", "Restart", "reboot"),
        C("shutdown", "Shut down", "power off", "shutdown", "turn off"),
        C("dark", "Switch dark and light", "dark mode", "light mode", "theme"),
        C("shot", "Take a screenshot", "screenshot", "snip"),
        C("clips", "Clipboard history", "clipboard", "copied"),
        C("quick", "Quick settings", "control center"),
    ];

    /// <summary>Open work could be lost: it takes a second press.</summary>
    public static bool Asks(string what) => what is "restart" or "shutdown";

    private static LaunchItem C(string what, string name, params string[] words) => new("cmd:" + what, name, LaunchKind.Command, what, words);
}
