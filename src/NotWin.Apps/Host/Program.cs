namespace NotWin.Apps.Host;

internal static class Program
{
    /// <summary>Which program this is, is its own name: NotWin.Calculator.exe is the calculator.</summary>
    [System.STAThread]
    public static int Main(string[] args) => AppStart.Run(typeof(Program).Assembly.GetName().Name!["NotWin.".Length..], args);
}
