using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Text;

namespace NotWin.Setup;

/// <summary>
/// The app rides at the end of NotWin-Setup.exe: [setup exe][payload.zip][zip length, int64 LE]["NWSETUP1"].
/// Windows ignores bytes after a PE image, so the exe still runs; cutting the tail off gives the uninstaller.
/// When the finished file is signed, the signature comes after all that (see <see cref="ContentEnd"/>).
/// </summary>
public static class Payload
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("NWSETUP1");
    private const int FooterLength = 16;

    public static void Append(string stubExe, string zip, string output)
    {
        using var o = File.Create(output);
        using (var s = File.OpenRead(stubExe)) s.CopyTo(o);
        long length;
        using (var z = File.OpenRead(zip)) { length = z.Length; z.CopyTo(o); }
        Span<byte> footer = stackalloc byte[FooterLength];
        BinaryPrimitives.WriteInt64LittleEndian(footer, length);
        Magic.CopyTo(footer[8..]);
        o.Write(footer);
    }

    /// <summary>Where the zip starts and how long it is, or null for an exe with no payload (the uninstaller).</summary>
    public static (long Offset, long Length)? Find(string exe)
    {
        using var s = File.OpenRead(exe);
        var contentEnd = ContentEnd(s);
        // A signature starts on a multiple of 8, so up to 7 zero bytes can sit between the footer and it.
        var padding = contentEnd < s.Length ? 7 : 0;
        Span<byte> footer = stackalloc byte[FooterLength];
        for (var end = contentEnd; end >= FooterLength && end >= contentEnd - padding; end--)
        {
            s.Seek(end - FooterLength, SeekOrigin.Begin);
            s.ReadExactly(footer);
            if (!footer[8..].SequenceEqual(Magic)) continue;
            var length = BinaryPrimitives.ReadInt64LittleEndian(footer);
            var offset = end - FooterLength - length;
            return length > 0 && offset > 0 ? (offset, length) : null;
        }
        return null;
    }

    /// <summary>Where the file's own bytes end: at its Authenticode signature if it has one, else at the end of the file.</summary>
    private static long ContentEnd(FileStream s)
    {
        try
        {
            using var pe = new PEReader(s, PEStreamOptions.LeaveOpen);
            var signature = pe.PEHeaders.PEHeader?.CertificateTableDirectory ?? default;
            // For this one directory the "address" is a position in the file.
            return signature.Size > 0 && signature.RelativeVirtualAddress > 0 && signature.RelativeVirtualAddress < s.Length
                ? signature.RelativeVirtualAddress : s.Length;
        }
        catch (BadImageFormatException) { return s.Length; }
    }

    public static void Extract(string exe, (long Offset, long Length) at, string zipOut)
    {
        using var s = File.OpenRead(exe);
        using var o = File.Create(zipOut);
        Copy(s, o, at.Offset, at.Length);
    }

    /// <summary>Writes the exe without its payload (the uninstaller kept in Program Files).</summary>
    public static void WriteStub(string exe, string output)
    {
        var at = Find(exe);
        using var s = File.OpenRead(exe);
        using var o = File.Create(output);
        Copy(s, o, 0, at?.Offset ?? s.Length);
    }

    private static void Copy(Stream from, Stream to, long offset, long count)
    {
        from.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[1 << 16];
        while (count > 0)
        {
            var n = from.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (n <= 0) throw new EndOfStreamException("setup file is cut short");
            to.Write(buffer, 0, n);
            count -= n;
        }
    }
}
