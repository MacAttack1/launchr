using Nightglass.Core.Files;
namespace Nightglass.Tests;

public class FileTests
{
    [Fact] public void Folders_come_first_and_hidden_files_stay_hidden()
    {
        using var d = new TempDir(); d.Write("b.txt", "1"); d.Write("A.JPG", "1"); d.Write(".secret", "1"); d.Write("zoo/x.mp4", "1");
        Assert.Equal([("zoo", FileKind.Folder), ("A.JPG", FileKind.Picture), ("b.txt", FileKind.Other)], Folders.Read(d.Path).Select(e => (e.Name, e.Kind)));
    }
    [Theory, InlineData("a.txt", true), InlineData("", false), InlineData("a/b", false), InlineData("a:b", false), InlineData("x.", false), InlineData("con.txt", false), InlineData(" a", false)]
    public void Names_that_windows_refuses_are_refused(string name, bool ok) => Assert.Equal(ok, Folders.ValidName(name));
    [Fact] public void Nothing_is_ever_replaced()
    {
        using var d = new TempDir(); d.Write("one/a.txt", "new"); d.Write("two/a.txt", "old"); string P(string n) => Path.Combine(d.Path, n);
        Assert.Equal(P("two/a (2).txt"), Folders.Put(P("one/a.txt"), P("two"), move: false)); Assert.Equal(("old", "new"), (File.ReadAllText(P("two/a.txt")), File.ReadAllText(P("two/a (2).txt"))));
        Folders.Put(P("one/a.txt"), P("two"), move: true); Assert.False(File.Exists(P("one/a.txt"))); Assert.True(File.Exists(P("two/a (3).txt")));
        Assert.Throws<IOException>(() => Folders.Rename(P("two/a.txt"), "a (2).txt")); Assert.Equal("old", File.ReadAllText(P("two/a.txt")));
        Assert.Equal(P("two/a.txt"), Folders.Put(P("two/a.txt"), P("two"), move: true)); // it is there already
    }
    [Fact] public void Folders_are_copied_whole_or_not_at_all()
    {
        using var d = new TempDir(); d.Write("g/in/a.bin", new string('x', 3000)); d.Write("g/b.bin", "1"); Directory.CreateDirectory(Path.Combine(d.Path, "t")); string P(string n) => Path.Combine(d.Path, n);
        long seen = 0; Folders.Put(P("g"), P("t"), false, n => seen = n); Assert.Equal((3001, 3001), (seen, Folders.SizeOf(P("t/g"))));
        Assert.Throws<IOException>(() => Folders.Put(P("g"), P("g/in"), false)); Assert.False(Directory.Exists(P("g/in/g")));
        using var stop = new CancellationTokenSource(); stop.Cancel(); Assert.ThrowsAny<OperationCanceledException>(() => Folders.Put(P("g"), P("t"), false, null, stop.Token)); Assert.False(Directory.Exists(P("t/g (2)"))); Assert.True(File.Exists(P("g/b.bin")));
    }
    [Theory, InlineData(6, 90), InlineData(3, 180), InlineData(8, 270), InlineData(1, 0)] public void Pictures_of_phones_are_turned(int note, int degrees)
    {
        byte[] exif = [0xFF, 0xD8, 0xFF, 0xE1, 0, 34, .. "Exif\0\0MM\0*"u8, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)note, 0, 0, 0, 0, 0, 0, 0xFF, 0xDA];
        Assert.Equal(degrees, PictureTurn.Of(new MemoryStream(exif))); Assert.Equal(0, PictureTurn.Of(new MemoryStream(exif[..20]))); Assert.Equal(0, PictureTurn.Of(new MemoryStream([1, 2, 3])));
    }
}
