using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>A wallpaper the user applies in Windows gets NotWin's blur and dots by itself (user 2026-12-22).</summary>
public sealed class WallpaperAdoptionTests
{
    private const string Own = @"C:\Users\me\AppData\Roaming\NotWin\wallpaper";

    [Theory]
    [InlineData(@"C:\Users\me\Pictures\batman.jpg", true)]
    [InlineData(@"C:\Windows\Web\Wallpaper\Windows\img0.jpg", true)]
    [InlineData(@"C:\Users\me\Pictures\custom_dark_photo.jpg", true)] // a user's file that only looks like ours
    [InlineData(null, false)] // solid colour
    [InlineData("", false)]
    [InlineData(@"C:\Users\me\AppData\Roaming\NotWin\wallpaper\custom_dark_4.png", false)] // our own output: never blur the blur
    [InlineData(@"c:\users\me\appdata\roaming\notwin\WALLPAPER\custom_light_9.png", false)]
    [InlineData(@"C:\Program Files\NotWin\Wallpapers\nothing_lucent_dark.png", false)]
    [InlineData(@"C:\x\lucent_tint_dark_a.png", false)]
    [InlineData(@"C:\Users\me\AppData\Roaming\Microsoft\Windows\Themes\TranscodedWallpaper", false)] // could be a copy of ours
    [InlineData(@"C:\Users\me\AppData\Local\Packages\MicrosoftWindows.Client.CBS_x\LocalCache\Microsoft\IrisService\1\a.jpg", false)] // Spotlight
    [InlineData(@"C:\Users\me\AppData\Local\Packages\Microsoft.Windows.ContentDeliveryManager_x\LocalState\Assets\b", false)]
    public void ShouldAdopt(string? current, bool expected) => Assert.Equal(expected, WallpaperAdoption.ShouldAdopt(current, Own));
}
