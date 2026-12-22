using NotWin.Core;

namespace NotWin.Core.Tests;

public sealed class PinRulesTests
{
    private const string Lnk = @"C:\pins\App.lnk";

    [Fact]
    public void Import_TargetExists_UsesLnkAndExeKey()
    {
        var p = PinRules.FromShortcut("Notepad", Lnk, @"C:\Windows\notepad.exe", targetExists: true, aumid: null);
        Assert.Equal(new PinnedApp(@"c:\windows\notepad.exe", "Notepad", Lnk, @"c:\windows\notepad.exe"), p);
    }

    [Fact]
    public void Import_StaleTargetWithAumid_IsKeptAndLaunchesThroughAppsFolder()
    {
        var p = PinRules.FromShortcut("Spotify", Lnk, @"C:\old\spotify.exe", targetExists: false, aumid: "Spotify.App");
        Assert.NotNull(p);
        Assert.Equal("Spotify.App", p.AppId);
        Assert.Equal(@"shell:AppsFolder\Spotify.App", p.LaunchPath);
        Assert.Null(p.TargetExe);
    }

    [Fact]
    public void Import_StaleTargetWithoutAumid_IsSkipped()
        => Assert.Null(PinRules.FromShortcut("Old", Lnk, @"C:\old\old.exe", targetExists: false, aumid: null));

    [Fact]
    public void Import_NoTargetButAumid_UsesLnk()
    {
        var p = PinRules.FromShortcut("Mail", Lnk, target: null, targetExists: false, aumid: "microsoft.windowscommunicationsapps!Mail");
        Assert.Equal(Lnk, p?.LaunchPath);
    }

    [Fact]
    public void Name_PrefersIndexedName()
        => Assert.Equal("WhatsApp", PinRules.Name("5319275A.WhatsAppDesktop!App", indexedName: "WhatsApp", exeDescription: "Application Frame Host", fallback: "WhatsApp Beta"));

    [Fact]
    public void Name_PackagedApp_NeverUsesHostExeDescription()
        => Assert.Equal("Calculator", PinRules.Name("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", indexedName: null, exeDescription: "Application Frame Host", fallback: "Calculator"));

    [Fact]
    public void Name_DesktopApp_UsesExeDescriptionThenFallback()
    {
        Assert.Equal("Google Chrome", PinRules.Name(@"c:\chrome\chrome.exe", null, "Google Chrome", "chrome"));
        Assert.Equal("chrome", PinRules.Name(@"c:\chrome\chrome.exe", null, "  ", "chrome"));
    }

    [Fact]
    public void ClassifyPin_PackagedAumid_IsPackaged()
        => Assert.Equal(PinRules.PinKind.Packaged,
            PinRules.ClassifyPin("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", exeExists: false));

    // The Gemini bug (user 2026-12-19): a PWA / Store app whose AUMID has no '!' still launches through its
    // shell:AppsFolder moniker, so it must be pinnable — the old code treated it as "nothing to launch".
    [Fact]
    public void ClassifyPin_AppsFolderMonikerWithoutBang_IsAppsFolder()
        => Assert.Equal(PinRules.PinKind.AppsFolder,
            PinRules.ClassifyPin("com.google.Gemini", @"shell:AppsFolder\com.google.Gemini", exeExists: false));

    [Fact]
    public void ClassifyPin_DesktopExeThatExists_IsProgram()
        => Assert.Equal(PinRules.PinKind.Program, PinRules.ClassifyPin(@"c:\apps\thing.exe", @"c:\apps\thing.exe", exeExists: true));

    [Fact]
    public void ClassifyPin_NonShellTargetWithNoExe_IsNone()
        => Assert.Equal(PinRules.PinKind.None, PinRules.ClassifyPin(@"c:\apps\gone.exe", @"c:\apps\gone.exe", exeExists: false));

    [Fact]
    public void ClassifyPin_EmptyAppId_IsNone()
        => Assert.Equal(PinRules.PinKind.None, PinRules.ClassifyPin("", @"shell:AppsFolder\whatever", exeExists: false));
}
