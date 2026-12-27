using NotWin.Core.Update;

namespace NotWin.Core.Tests.Update;

public sealed class ReleaseNotesTests
{
    [Fact]
    public void Null_or_empty_gives_no_lines()
    {
        Assert.Empty(ReleaseNotes.ToLines(null));
        Assert.Empty(ReleaseNotes.ToLines("   "));
    }

    [Fact]
    public void Headings_kept_as_text_bullets_marked_boilerplate_dropped()
    {
        var body = "## What's new\n\n- Added the update checker\n* Fixed a crash\n\nDownload **NotWin-Setup.exe** below and run it.";
        var lines = ReleaseNotes.ToLines(body);
        Assert.Equal("What's new", lines[0]);
        Assert.Equal("• Added the update checker", lines[1]);
        Assert.Equal("• Fixed a crash", lines[2]);
        Assert.DoesNotContain(lines, l => l.StartsWith("Download", StringComparison.Ordinal));
    }

    [Fact]
    public void Plain_text_without_bullets_is_kept_as_lines()
    {
        var lines = ReleaseNotes.ToLines("Just a quick fix release.");
        Assert.Equal(["Just a quick fix release."], lines);
    }

    [Fact] // as the notes of 1.5.15 were written
    public void PlainWords_AndNothingMeantForThePageOnGitHub() => Assert.Equal(
        ["What's new", "• Dock. Unread numbers.", "See the privacy policy."],
        ReleaseNotes.ToLines("## What's new\n\n- **Dock**. Unread numbers.\n\nSee the [privacy policy](https://x.y/z).\n\nNotWin will offer this update by itself, or download **NotWin-Setup.exe** below.\n\n## Code signing policy\n\nNot signed."));
}
