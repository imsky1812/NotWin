using NotWin.Core.Tasks;

namespace NotWin.Core.Tests.Apps;

public class MachineTests
{
    private static byte[] Module(int size, int speed, int now)
    {
        var b = new byte[0x28 + 4];
        (b[0], b[1], b[0x0C], b[0x0D], b[0x0E]) = (17, 0x28, (byte)size, (byte)(size >> 8), 0x0D);
        (b[0x15], b[0x16], b[0x20], b[0x21]) = ((byte)speed, (byte)(speed >> 8), (byte)now, (byte)(now >> 8));
        b[0x28] = (byte)'A'; // a word, then two zeros
        return b[..(0x28 + 3)];
    }

    [Fact]
    public void ReadsTheModules()
    {
        byte[] raw = [.. new byte[8], .. Module(8192, 4800, 4400), .. Module(0, 0, 0), 127, 4, 0, 0, 0, 0];
        Assert.Equal(new MemoryModules(1, 2, 4400, "SODIMM"), MemoryModules.Read(raw));
        Assert.Null(MemoryModules.Read(new byte[8]));
        Assert.Null(MemoryModules.Read([.. new byte[8], 17, 200, 0, 0])); // cut off
    }

    [Fact]
    public void StartupBytes()
    {
        Assert.True(StartupSwitch.IsOn(null));
        Assert.True(StartupSwitch.IsOn(StartupSwitch.Bytes(true, DateTime.UtcNow)));
        Assert.False(StartupSwitch.IsOn(StartupSwitch.Bytes(false, DateTime.UtcNow)));
        Assert.True(StartupSwitch.IsOn([6]));
        Assert.False(StartupSwitch.IsOn([7]));
        Assert.Equal(12, StartupSwitch.Bytes(false, DateTime.UtcNow).Length);
    }

    [Theory]
    [InlineData("notepad", "notepad", "")]
    [InlineData("notepad a b.txt", "notepad", "a b.txt")]
    [InlineData("\"C:\\My Apps\\x.exe\" /q", "C:\\My Apps\\x.exe", "/q")]
    [InlineData("C:\\My Apps\\x.exe /q", "C:\\My Apps\\x.exe", "/q")]
    [InlineData("C:\\My Apps\\x.exe", "C:\\My Apps\\x.exe", "")]
    [InlineData("https://a.b/c d", "https://a.b/c d", "")]
    public void SplitsWhatIsTyped(string typed, string file, string args) => Assert.Equal((file, args), RunLine.Split(typed, f => f == "C:\\My Apps\\x.exe"));
}
