using System.IO;
using System.IO.Compression;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using NotWin.Setup;

namespace NotWin.Tests;

// One-click setup (2026-11-21): the app rides at the end of NotWin-Setup.exe, and each PC signs it with its own
// certificate whose private key only ever lives in memory.
public sealed class SetupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nw-setup-" + Guid.NewGuid().ToString("N"));

    public SetupTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Write(string name, byte[] bytes)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllBytes(p, bytes);
        return p;
    }

    [Fact]
    public void Payload_RoundTrip_FindsTheZipAndStripsItForTheUninstaller()
    {
        var stub = Write("stub.exe", [1, 2, 3, 4, 5]);
        var zip = Write("payload.zip", [9, 8, 7]);
        var setup = Path.Combine(_dir, "setup.exe");
        Payload.Append(stub, zip, setup);

        var found = Payload.Find(setup);
        Assert.NotNull(found);
        Assert.Equal((5L, 3L), found!.Value);

        var copy = Path.Combine(_dir, "payload-out.zip");
        Payload.Extract(setup, found.Value, copy);
        Assert.Equal([9, 8, 7], File.ReadAllBytes(copy));

        var uninstaller = Path.Combine(_dir, "uninstall.exe");
        Payload.WriteStub(setup, uninstaller);
        Assert.Equal([1, 2, 3, 4, 5], File.ReadAllBytes(uninstaller));
        Assert.Null(Payload.Find(uninstaller));
    }

    [Fact]
    public void Payload_PlainExe_HasNone()
    {
        Assert.Null(Payload.Find(Write("plain.exe", [1, 2, 3])));
        Assert.Null(Payload.Find(Write("long.exe", new byte[64])));
    }

    [Fact]
    public void Certificate_IsACodeSigningLeafWithAnInMemoryKey()
    {
        using var cert = PerPcSigner.CreateCertificate();
        Assert.Equal("CN=NotWin Dev", cert.Subject); // must equal the package Publisher
        Assert.True(cert.HasPrivateKey);
        var eku = cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single();
        Assert.Equal(["1.3.6.1.5.5.7.3.3"], eku.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Select(o => o.Value!));
        Assert.False(cert.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        Assert.True(cert.NotAfter > DateTime.Now.AddYears(20));
    }

    [Fact]
    public void Sign_APortableExecutable_CarriesThatCertificate()
    {
        var pe = Path.Combine(_dir, "NotWin.Setup.dll");
        File.Copy(typeof(Payload).Assembly.Location, pe);
        using var cert = PerPcSigner.CreateCertificate();
        PerPcSigner.Sign(pe, cert);
#pragma warning disable SYSLIB0057 // reading the Authenticode signer of a signed file
        using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(pe));
#pragma warning restore SYSLIB0057
        Assert.Equal(cert.Thumbprint, signer.Thumbprint);
    }

    [Fact]
    public void Sign_AnMsix_CarriesThatCertificate()
    {
        var makeappx = FindMakeAppx();
        Assert.True(makeappx is not null, "makeappx.exe not in the NuGet cache: run build\\build.ps1 once");
        var content = Path.Combine(_dir, "pkg");
        Directory.CreateDirectory(Path.Combine(content, "Assets"));
        var repo = RepoRoot();
        File.Copy(Path.Combine(repo, @"src\NotWin\Package\AppxManifest.xml"), Path.Combine(content, "AppxManifest.xml"));
        File.Copy(Path.Combine(repo, @"src\NotWin\Package\Assets\logo.png"), Path.Combine(content, @"Assets\logo.png"));
        var msix = Path.Combine(_dir, "NotWin.msix");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(makeappx!, $"pack /nv /o /d \"{content}\" /p \"{msix}\"")
               { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!)
        {
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }

        using var cert = PerPcSigner.CreateCertificate();
        PerPcSigner.Sign(msix, cert);

        using var zip = ZipFile.OpenRead(msix);
        var entry = zip.GetEntry("AppxSignature.p7x");
        Assert.NotNull(entry);
        using var ms = new MemoryStream();
        using (var s = entry!.Open()) s.CopyTo(ms);
        var p7x = ms.ToArray();
        Assert.Equal("PKCX"u8.ToArray(), p7x[..4]);
        var cms = new SignedCms();
        cms.Decode(p7x[4..]);
        Assert.Equal(cert.Thumbprint, cms.SignerInfos[0].Certificate!.Thumbprint);
    }

    // A signature is appended to the exe, after the payload's own footer (SignPath signs the finished setup file).
    [Fact]
    public void Payload_InASignedSetup_IsStillFound()
    {
        var stub = Path.Combine(_dir, "stub.dll");
        File.Copy(typeof(Payload).Assembly.Location, stub);
        foreach (var size in new[] { 1000, 1001, 1003, 1007 }) // every kind of padding before the signature
        {
            var bytes = Enumerable.Range(0, size).Select(i => (byte)(i * 7)).ToArray();
            var zip = Write("payload.zip", bytes);
            var setup = Path.Combine(_dir, $"setup{size}.exe");
            Payload.Append(stub, zip, setup);
            using (var cert = PerPcSigner.CreateCertificate()) PerPcSigner.Sign(setup, cert);

            var found = Payload.Find(setup);
            Assert.Equal((new FileInfo(stub).Length, (long)size), found);
            var copy = Path.Combine(_dir, "payload-out.zip");
            Payload.Extract(setup, found!.Value, copy);
            Assert.Equal(bytes, File.ReadAllBytes(copy));
        }
    }

    [Fact]
    public void Payload_ASignedExeWithoutOne_HasNone()
    {
        var exe = Path.Combine(_dir, "signed.dll");
        File.Copy(typeof(Payload).Assembly.Location, exe);
        using var cert = PerPcSigner.CreateCertificate();
        PerPcSigner.Sign(exe, cert);
        Assert.Null(Payload.Find(exe));
    }

    [Fact]
    public void TrustedSignature_OnlyForAnIntactFileFromATrustedPublisher()
    {
        var microsoft = Path.Combine(_dir, "corelib.dll");
        File.Copy(typeof(object).Assembly.Location, microsoft); // signed by .NET
        Assert.True(TrustedSignature.IsTrusted(microsoft));

        var bytes = File.ReadAllBytes(microsoft);
        bytes[bytes.Length / 2] ^= 0xFF;
        Assert.False(TrustedSignature.IsTrusted(Write("changed.dll", bytes)));

        var own = Path.Combine(_dir, "own.dll");
        File.Copy(typeof(Payload).Assembly.Location, own);
        Assert.False(TrustedSignature.IsTrusted(own)); // unsigned
        using var cert = PerPcSigner.CreateCertificate();
        PerPcSigner.Sign(own, cert);
        Assert.False(TrustedSignature.IsTrusted(own)); // signed, but nobody trusts that certificate
        Assert.False(TrustedSignature.IsTrusted(Path.Combine(_dir, "missing.dll")));
    }

    [Fact]
    public void AlreadySigned_NeedsEveryNotWinFileThePackageAndTheUninstaller()
    {
        var app = Path.Combine(_dir, "app");
        Directory.CreateDirectory(app);
        foreach (var n in new[] { "NotWin.exe", "NotWin.dll", "uninstall.exe", "coreclr.dll" }) File.WriteAllBytes(Path.Combine(app, n), [0]);
        var msix = Write("NotWin.msix", [0]);

        Assert.True(Installer.AlreadySigned(app, msix, f => Path.GetFileName(f) != "coreclr.dll")); // not ours to sign
        foreach (var unsigned in new[] { "NotWin.exe", "NotWin.dll", "uninstall.exe", "NotWin.msix" })
            Assert.False(Installer.AlreadySigned(app, msix, f => Path.GetFileName(f) != unsigned));

        File.Delete(Path.Combine(app, "uninstall.exe"));
        Assert.False(Installer.AlreadySigned(app, msix, _ => true));
    }

    [Fact]
    public void FilesToSign_AreOnlyNotWinsOwnBinaries()
    {
        var app = Path.Combine(_dir, "app");
        Directory.CreateDirectory(Path.Combine(app, "runtimes"));
        foreach (var n in new[] { "NotWin.exe", "NotWin.dll", "NotWin.Core.dll", "NotWin.Watchdog.exe", "NotWin.DragHelper.exe",
                                  "coreclr.dll", "System.Private.CoreLib.dll", "NotWin.pdb", @"runtimes\NotWin.Fake.dll" })
            File.WriteAllBytes(Path.Combine(app, n), [0]);
        var names = PerPcSigner.FilesToSign(app).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["NotWin.Core.dll", "NotWin.DragHelper.exe", "NotWin.Watchdog.exe", "NotWin.dll", "NotWin.exe"], names);
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "NotWin.sln"))) d = d.Parent;
        return d!.FullName;
    }

    private static string? FindMakeAppx()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".nuget\packages\microsoft.windows.sdk.buildtools");
        if (!Directory.Exists(root)) return null;
        return Directory.EnumerateFiles(root, "makeappx.exe", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "x64").OrderDescending().FirstOrDefault();
    }
}
