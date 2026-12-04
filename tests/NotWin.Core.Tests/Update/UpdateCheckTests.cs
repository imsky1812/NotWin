using NotWin.Core.Update;

namespace NotWin.Core.Tests.Update;

public sealed class UpdateCheckTests
{
    [Fact]
    public void Tag_without_revision_is_not_newer_than_four_part_current()
    {
        var d = UpdateCheck.Decide("v1.5.3", new Version(1, 5, 3, 0), null);
        Assert.False(d.IsUpdate);
    }

    [Fact]
    public void Higher_patch_is_an_update()
    {
        var d = UpdateCheck.Decide("v1.5.4", new Version(1, 5, 3, 0), null);
        Assert.True(d.IsUpdate);
        Assert.Equal(new Version(1, 5, 4), d.Latest);
    }

    [Fact]
    public void Prerelease_or_garbage_tag_is_no_update()
    {
        Assert.False(UpdateCheck.Decide("v1.6.0-beta", new Version(1, 5, 3, 0), null).IsUpdate);
        Assert.False(UpdateCheck.Decide("latest", new Version(1, 5, 3, 0), null).IsUpdate);
        Assert.Null(UpdateCheck.ParseTag("v1.6.0-beta"));
    }

    [Fact]
    public void Already_notified_version_still_an_update_but_not_renotified()
    {
        var d = UpdateCheck.Decide("v1.5.4", new Version(1, 5, 3, 0), "v1.5.4");
        Assert.True(d.IsUpdate);
        Assert.False(d.ShouldNotify);
    }

    [Fact]
    public void New_version_should_notify()
    {
        Assert.True(UpdateCheck.Decide("v1.5.4", new Version(1, 5, 3, 0), "v1.5.3").ShouldNotify);
    }

    [Fact]
    public void PickSetupAsset_returns_matching_url_else_null()
    {
        var assets = new[]
        {
            ("source.zip", "https://x/s.zip"),
            ("NotWin-Setup.exe", "https://github.com/imsky1812/NotWin/releases/download/v1.5.4/NotWin-Setup.exe"),
        };
        Assert.EndsWith("NotWin-Setup.exe", UpdateCheck.PickSetupAssetUrl(assets));
        Assert.Null(UpdateCheck.PickSetupAssetUrl(new[] { ("source.zip", "https://x/s.zip") }));
    }

    [Fact]
    public void IsTrustedAssetUrl_only_passes_https_github()
    {
        Assert.True(UpdateCheck.IsTrustedAssetUrl("https://github.com/imsky1812/NotWin/releases/download/v1.5.4/NotWin-Setup.exe"));
        Assert.False(UpdateCheck.IsTrustedAssetUrl("https://evil.example/NotWin-Setup.exe"));
        Assert.False(UpdateCheck.IsTrustedAssetUrl("http://github.com/x/NotWin-Setup.exe"));
        Assert.False(UpdateCheck.IsTrustedAssetUrl(null));
    }

    [Fact]
    public void ApiUrl_is_pinned_releases_latest()
    {
        Assert.Equal("https://api.github.com/repos/imsky1812/NotWin/releases/latest",
            UpdateCheck.LatestReleaseApiUrl("imsky1812", "NotWin"));
    }
}
