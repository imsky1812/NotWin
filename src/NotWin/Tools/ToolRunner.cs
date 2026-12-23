using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media.Imaging;
using NotWin.Core.Notch;
using NotWin.Core.Tools;
using NotWin.Native;
using NotWin.Notch;
using SoftwareBitmap = Windows.Graphics.Imaging.SoftwareBitmap;
using BitmapPixelFormat = Windows.Graphics.Imaging.BitmapPixelFormat;
using BitmapAlphaMode = Windows.Graphics.Imaging.BitmapAlphaMode;
using Windows.Media.Ocr;

namespace NotWin.Tools;

/// <summary>
/// Runs the notch's tool buttons (spec §6.4). Region tools close the notch first (so it is not in the shot), then:
/// Grab text = OCR of a region to the clipboard; Color = a pixel's hex to the clipboard; Snip = the region to the
/// clipboard and a PNG in Pictures\Screenshots (user decision 2026-11-19). Phone opens Phone Link; Draw lets you draw on the
/// screen and copies + saves the result; Settings opens NotWin's settings. Each result shows as a card in the notch. OCR text is never
/// logged.
/// </summary>
public sealed class ToolRunner(NotchController notch, Action openSettings, string? dataDir = null)
{
    private bool _busy;

    public async void Run(TileKind tool)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            switch (tool)
            {
                case TileKind.GrabText: await GrabTextAsync(); break;
                case TileKind.Color: await ColorAsync(); break;
                case TileKind.Snip: await SnipAsync(); break;
                case TileKind.Phone: Phone(); break;
                case TileKind.Draw: await DrawAsync(); break;
                case TileKind.Settings: notch.Close(); openSettings(); break;
            }
        }
        catch (Exception e)
        {
            Log.Error($"tool {tool} failed", e);
            notch.NotifyLocal(Title(tool), "Something went wrong", "settings");
        }
        finally { _busy = false; }
    }

    private static string Title(TileKind k) => k switch
    {
        TileKind.GrabText => "Grab text",
        _ => k.ToString(),
    };

    // The notch hides for the whole pick so it is neither in the frozen shot nor over the picker.
    private async Task<PickResult?> PickAsync(PickMode mode)
    {
        notch.SetSuppressed(true);
        try
        {
            await Task.Delay(200); // let the hidden notch leave the screen before the capture
            return await RegionPicker.PickAsync(mode);
        }
        finally { notch.SetSuppressed(false); }
    }

    private async Task GrabTextAsync()
    {
        var pick = await PickAsync(PickMode.Region);
        if (pick is not null) await CopyTextOf(pick.Shot, "Grab text");
    }

    private async Task CopyTextOf(BitmapSource shot, string title)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) { notch.NotifyLocal(title, "No text recognition language installed", "text"); return; }
        using var bitmap = await ToSoftwareBitmapAsync(shot);
        var result = await engine.RecognizeAsync(bitmap);
        var text = ToolMath.JoinOcrLines(result.Lines.Select(l => l.Text));
        if (text.Length == 0) { notch.NotifyLocal(title, "No text found", "text"); return; }
        if (!SetClipboard(() => Clipboard.SetText(text))) { notch.NotifyLocal(title, "Clipboard is busy", "text"); return; }
        var words = ToolMath.WordCount(text);
        Log.Info($"grab text: {words} words");
        notch.NotifyLocal(title, words == 1 ? "Copied 1 word" : $"Copied {words} words", "text");
    }

    private async Task ColorAsync()
    {
        var pick = await PickAsync(PickMode.Point);
        if (pick?.Color is not { } c) return;
        var hex = ToolMath.Hex(c.R, c.G, c.B);
        if (!SetClipboard(() => Clipboard.SetText(hex))) { notch.NotifyLocal("Color", "Clipboard is busy", "picker"); return; }
        notch.NotifyLocal("Color", hex, "picker");
    }

    private async Task SnipAsync()
    {
        var pick = await PickAsync(PickMode.Region);
        if (pick is null) return;
        var copied = CopyAndSave(pick.Shot);
        Log.Info($"snip saved ({pick.Rect.Right - pick.Rect.Left}x{pick.Rect.Bottom - pick.Rect.Top}), copied={copied}");
        notch.NotifyLocal("Snip", copied ? "Copied and saved to Screenshots" : "Saved to Screenshots", "region");
    }

    /// <summary>Win+Shift+S: choose a part of the screen, draw on it, and copy, save, read or keep it.</summary>
    public async void Shot()
    {
        if (_busy) return;
        _busy = true;
        try { await ShotAsync(); }
        catch (Exception e)
        {
            Log.Error("screenshot failed", e);
            notch.NotifyLocal("Screenshot", "Something went wrong", "settings");
        }
        finally { _busy = false; }
    }

    private async Task ShotAsync()
    {
        ShotAct act;
        BitmapSource? picture;
        while (true)
        {
            notch.SetSuppressed(true);
            try
            {
                await Task.Delay(120);
                (act, picture) = await ShotWindow.TakeAsync();
            }
            finally { notch.SetSuppressed(false); }
            if (act != ShotAct.Later) break;
            await Task.Delay(3000);
        }
        if (picture is null) return;
        Log.Info($"screenshot {act} ({picture.PixelWidth}x{picture.PixelHeight})");
        switch (act)
        {
            case ShotAct.Text: await CopyTextOf(picture, "Copy text"); break;
            case ShotAct.Copy:
                // Windows saves every screenshot too, so nothing is lost when the clipboard moves on.
                notch.NotifyLocal("Screenshot", CopyAndSave(picture) ? "Copied and saved to Screenshots" : "Saved to Screenshots", "region");
                break;
            case ShotAct.Save:
                Save(picture);
                notch.NotifyLocal("Screenshot", "Saved to Screenshots", "region");
                break;
            case ShotAct.Shelf when dataDir is not null:
                var path = Save(picture);
                var store = new Core.Shelving.ShelfStore(dataDir);
                var shelf = Core.Shelving.ShelfList.From(store.Load(), _ => true);
                var kept = shelf.Add(path);
                if (kept) store.Save(shelf.Paths);
                notch.NotifyLocal("Screenshot", kept ? "On the Shelf" : "The Shelf is full, saved to Screenshots", "shelf");
                break;
        }
    }

    // Draw (user request 2026-11-19): pen on a frozen picture of the screen; Done copies it and saves a PNG.
    private async Task DrawAsync()
    {
        notch.SetSuppressed(true); // not in the picture, not over the toolbar
        BitmapSource? picture;
        try
        {
            await Task.Delay(200);
            picture = await DrawOverlay.DrawAsync();
        }
        finally { notch.SetSuppressed(false); }
        if (picture is null) return;
        var copied = CopyAndSave(picture);
        Log.Info($"draw saved ({picture.PixelWidth}x{picture.PixelHeight}), copied={copied}");
        notch.NotifyLocal("Draw", copied ? "Copied and saved to Screenshots" : "Saved to Screenshots", "draw");
    }

    // Copies the picture (the clipboard history picks it up) and saves it to Pictures\Screenshots.
    private static bool CopyAndSave(BitmapSource picture)
    {
        var copied = SetClipboard(() => Clipboard.SetImage(picture));
        Save(picture);
        return copied;
    }

    private static string Save(BitmapSource picture)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        var path = Path.Combine(dir, ToolMath.SnipFileName(DateTime.Now));
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(dir, ToolMath.SnipFileName(DateTime.Now).Replace(".png", $" ({n}).png")); // two within a second
        using (var fs = File.Create(path)) encoder.Save(fs);
        return path;
    }

    private void Phone()
    {
        notch.Close();
        if (!ShellLinkNative.Open(@"shell:AppsFolder\Microsoft.YourPhone_8wekyb3d8bbwe!App"))
            notch.NotifyLocal("Phone", "Phone Link isn't installed", "phone");
    }

    private static bool SetClipboard(Action set)
    {
        for (var i = 0; i < 3; i++)
        {
            try { set(); return true; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(20); }
        }
        return false;
    }

    private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        await stream.WriteAsync(ms.ToArray().AsBuffer());
        stream.Seek(0);
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    }
}
