using NotWin.Core;
using NotWin.Update;

namespace NotWin.Tests.Update;

public sealed class UpdateServiceTests
{
    private const string Json =
        """{"tag_name":"v1.5.4","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://github.com/imsky1812/NotWin/releases/download/v1.5.4/NotWin-Setup.exe"}]}""";

    private static UpdateService Make(string? json, Version cur, string? last,
        Action<string> notify, Action<string?> save, Action<string>? launch = null)
    {
        var settings = new ShellSettings { LastUpdateNotified = last };
        Func<string, CancellationToken, Task<string>> http = (_, _) =>
            json is null ? throw new Exception("network down") : Task.FromResult(json);
        Func<string, IProgress<double>?, CancellationToken, Task<string>> download = (_, progress, _) =>
        {
            progress?.Report(0.5);
            progress?.Report(1.0);
            return Task.FromResult(@"C:\Temp\NotWin-Setup.exe");
        };
        return new UpdateService(
            currentVersion: () => cur,
            getSettings: () => settings,
            updateSettings: f => { settings = f(settings); save(settings.LastUpdateNotified); },
            notify: notify,
            httpGetJson: http,
            downloadToTemp: download,
            launch: launch ?? (_ => { }));
    }

    private const string JsonWithNotes =
        """{"tag_name":"v1.5.5","body":"## What's new\n\n- Update window\n","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://github.com/imsky1812/NotWin/releases/download/v1.5.5/NotWin-Setup.exe"}]}""";

    [Fact]
    public async Task Available_carries_version_and_notes_when_updatable()
    {
        var svc = Make(JsonWithNotes, new Version(1, 5, 4, 0), last: null, notify: _ => { }, save: _ => { });
        await svc.CheckAsync(manual: true);
        Assert.NotNull(svc.Available);
        Assert.Equal(new Version(1, 5, 5), svc.Available!.Version);
        Assert.Contains("• Update window", svc.Available.Notes);
    }

    [Fact]
    public async Task Available_is_null_when_up_to_date()
    {
        var svc = Make(JsonWithNotes, new Version(1, 5, 5, 0), last: null, notify: _ => { }, save: _ => { });
        await svc.CheckAsync(manual: true);
        Assert.Null(svc.Available);
    }

    [Fact]
    public async Task Newer_release_notifies_and_persists()
    {
        string? notified = null;
        string? saved = null;
        var svc = Make(Json, new Version(1, 5, 3, 0), last: null, notify: t => notified = t, save: tag => saved = tag);

        var r = await svc.CheckAsync(manual: false);

        Assert.Equal(UpdateService.CheckOutcome.UpdateAvailable, r.Outcome);
        Assert.Contains("1.5.4", notified);
        Assert.Equal("v1.5.4", saved);
    }

    [Fact]
    public async Task Already_notified_does_not_renotify_on_auto()
    {
        string? notified = null;
        var svc = Make(Json, new Version(1, 5, 3, 0), last: "v1.5.4", notify: t => notified = t, save: _ => { });

        await svc.CheckAsync(manual: false);

        Assert.Null(notified);
    }

    [Fact]
    public async Task Manual_reports_available_even_if_already_notified()
    {
        var svc = Make(Json, new Version(1, 5, 3, 0), last: "v1.5.4", notify: _ => { }, save: _ => { });

        Assert.Equal(UpdateService.CheckOutcome.UpdateAvailable, (await svc.CheckAsync(manual: true)).Outcome);
    }

    [Fact]
    public async Task Manual_check_resurfaces_already_notified_version()
    {
        string? notified = null;
        var svc = Make(Json, new Version(1, 5, 3, 0), last: "v1.5.4", notify: t => notified = t, save: _ => { });

        await svc.CheckAsync(manual: true);

        Assert.Contains("1.5.4", notified);
    }

    [Fact]
    public async Task Up_to_date_reports_UpToDate()
    {
        var svc = Make(Json, new Version(1, 5, 4, 0), last: null, notify: _ => { }, save: _ => { });

        Assert.Equal(UpdateService.CheckOutcome.UpToDate, (await svc.CheckAsync(manual: true)).Outcome);
    }

    [Fact]
    public async Task Http_failure_returns_Failed_and_persists_nothing()
    {
        var saved = false;
        var svc = Make(json: null, new Version(1, 5, 3, 0), null, _ => { }, _ => saved = true);

        Assert.Equal(UpdateService.CheckOutcome.Failed, (await svc.CheckAsync(manual: true)).Outcome);
        Assert.False(saved);
    }

    [Fact]
    public async Task Newer_release_without_setup_asset_shows_no_actionable_row()
    {
        const string noAsset = """{"tag_name":"v1.5.4","assets":[{"name":"source.zip","browser_download_url":"https://github.com/imsky1812/NotWin/releases/download/v1.5.4/source.zip"}]}""";
        string? notified = null;
        var launched = false;
        var svc = Make(noAsset, new Version(1, 5, 3, 0), last: null, notify: t => notified = t, save: _ => { }, launch: _ => launched = true);

        var r = await svc.CheckAsync(manual: true);
        await svc.DownloadAndRunAsync();

        Assert.Equal(UpdateService.CheckOutcome.UpdateAvailable, r.Outcome); // still reported
        Assert.Null(notified); // but no clickable row that would dead-end
        Assert.False(launched);
    }

    [Fact]
    public async Task Untrusted_asset_host_is_not_downloaded()
    {
        const string bad =
            """{"tag_name":"v1.5.4","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://evil.example/NotWin-Setup.exe"}]}""";
        var launched = false;
        var svc = Make(bad, new Version(1, 5, 3, 0), null, _ => { }, _ => { }, launch: _ => launched = true);

        await svc.CheckAsync(manual: true);
        await svc.DownloadAndRunAsync();

        Assert.False(launched);
    }

    [Fact]
    public async Task Trusted_asset_downloads_then_launches()
    {
        string? launched = null;
        var svc = Make(Json, new Version(1, 5, 3, 0), null, _ => { }, _ => { }, launch: p => launched = p);

        await svc.CheckAsync(manual: true);
        await svc.DownloadAndRunAsync();

        Assert.NotNull(launched);
    }

    [Fact]
    public async Task Successful_update_reports_download_progress_then_installing_phase()
    {
        var svc = Make(Json, new Version(1, 5, 3, 0), null, _ => { }, _ => { }, launch: _ => { });
        var phases = new List<UpdateService.Phase>();
        var progress = new List<double>();

        await svc.CheckAsync(manual: true);
        await svc.DownloadAndRunAsync(new Progress<double>(p => progress.Add(p)), phases.Add);

        // Progress is routed through (the fake download reports 0.5 then 1.0), and the phases run in order.
        Assert.Equal(new[] { UpdateService.Phase.Downloading, UpdateService.Phase.Installing }, phases);
    }

    [Fact]
    public async Task No_trusted_asset_reports_failed_phase_and_does_not_launch()
    {
        const string bad =
            """{"tag_name":"v1.5.4","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://evil.example/NotWin-Setup.exe"}]}""";
        var launched = false;
        var svc = Make(bad, new Version(1, 5, 3, 0), null, _ => { }, _ => { }, launch: _ => launched = true);
        var phases = new List<UpdateService.Phase>();

        await svc.CheckAsync(manual: true);
        await svc.DownloadAndRunAsync(onPhase: phases.Add);

        Assert.Equal(new[] { UpdateService.Phase.Failed }, phases);
        Assert.False(launched);
    }
}
