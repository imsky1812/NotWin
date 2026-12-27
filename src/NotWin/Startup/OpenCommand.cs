using System.Runtime.InteropServices;
using NotWin.Native;
using NotWin.Shell;

namespace NotWin.Startup;

/// <summary>
/// The NotWin entry in the Start menu runs <c>NotWin.exe --open</c>: it starts the shell, or, when one is running
/// already, asks that one to show its window (<see cref="OpenWindow"/>) by broadcasting a registered window message.
/// </summary>
public static class OpenCommand
{
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    public static void AskRunning()
    {
        var msg = RegisterWindowMessage(TaskbarController.OpenMessageName);
        if (msg == 0) return;
        ForegroundNative.AllowAnyForeground(); // the click was given to this process; pass it on
        PostMessage(HwndBroadcast, msg, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
