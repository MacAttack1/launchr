using System.Buffers.Binary;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Stores;

/// <summary>An app the signed-in account has a licence for, as the Steam client describes it.</summary>
public sealed record SteamApp(string Id, string Name, string? Cover, string? Hero, string? Folder = null);

/// <summary>
/// Reads which games an account owns from two caches of the Steam client: packageinfo.vdf lists the licences, and
/// appinfo.vdf (since late 2026 a folder of 256 parts) says what each app is. Nothing is asked of Steam's servers and no
/// key is needed. The layouts are documented by the community at github.com/ValveResourceFormat/SteamAppInfo, not by Valve.
/// </summary>
public static class SteamAccount
{
    const long Limit = 1L << 30;

    public static List<SteamApp> Read(string root, Action<string> log)
    {
        var cache = Path.Combine(root, "appcache");
        var licences = Path.Combine(cache, "packageinfo.vdf");
        if (!File.Exists(licences)) return [];
        var owned = ReadLicences(Load(licences));
        var one = Path.Combine(cache, "appinfo.vdf");
        var parts = Path.Combine(cache, "appinfo");
        // While Steam moves to the new layout both exist, and the single file is the complete one.
        var files = File.Exists(one) ? [one] : Directory.Exists(parts) ? Directory.GetFiles(parts, "appinfo_*.vdf") : [];
        var apps = new Dictionary<string, SteamApp>();
        foreach (var file in files)
            try { foreach (var app in ReadApps(Load(file), owned)) apps[app.Id] = app; }
            catch (Exception e) when (e is IOException or FormatException or ArgumentException or IndexOutOfRangeException or UnauthorizedAccessException) { log($"Skipped {file}: {e.Message}"); }
        return [.. apps.Values];
    }

    static byte[] Load(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // Steam may be running
        if (s.Length > Limit) throw new FormatException("larger than expected");
        var data = new byte[s.Length];
        s.ReadExactly(data);
        return data;
    }

    public static HashSet<uint> ReadLicences(byte[] data)
    {
        var r = new Reader(data);
        var version = r.U32() switch { 0x06565527 => 39, 0x06565528 => 40, var m => throw new FormatException($"unknown licence file {m:X}") };
        r.U32(); // universe
        var apps = new HashSet<uint>();
        while (r.U32() is not uint.MaxValue)
        {
            r.Skip(20 + 4 + (version >= 40 ? 8 : 0)); // hash, change number, token
            foreach (var package in r.Node(null).Children.Values)
                if (package["appids"] is { } ids)
                    foreach (var id in ids.Children.Values) if (uint.TryParse(id.Value, out var n)) apps.Add(n);
        }
        return apps;
    }

    public static IEnumerable<SteamApp> ReadApps(byte[] data, IReadOnlySet<uint> wanted)
    {
        var found = new List<SteamApp>();
        var r = new Reader(data);
        var magic = r.U32();
        var version = (int)(magic & 0xFF);
        if (magic >> 8 != 0x075644 || version is < 0x27 or > 0x2A) throw new FormatException($"unknown app file {magic:X}");
        r.U32(); // universe
        if (version == 0x2A) { ReadPart(); return found; }

        string[]? names = null;
        if (version >= 0x29)
        {
            var table = new Reader(data) { At = checked((int)r.I64()) };
            names = table.Strings(table.U32());
        }
        while (r.U32() is not 0 and var id)
        {
            var size = r.U32();
            var end = checked(r.At + (int)size);
            if (wanted.Contains(id))
            {
                r.Skip(4 + 4 + 8 + 20 + 4 + (version >= 0x28 ? 20 : 0)); // state, time, token, hash, change number, hash of what follows
                Add(id, r.Node(names));
            }
            r.At = end;
        }
        return found;

        void ReadPart()
        {
            r.Skip(8); // which part of how many
            uint count = r.U32(), indexSize = r.U32(), strings = r.U32(), tableSize = r.U32();
            r.Skip(12); // size of the data and two checksums
            var index = r.At;
            var start = checked(index + (int)indexSize + (int)tableSize);
            var table = new Reader(data) { At = index + (int)indexSize }.Strings(strings);
            for (var i = 0; i < count; i++)
            {
                uint id = r.U32(), offset = r.U32(); r.U32();
                var next = checked((int)r.U32() + r.At);
                if (wanted.Contains(id)) Add(id, new Reader(data) { At = checked(start + (int)offset + 20) }.Node(table));
                r.At = next;
            }
        }

        void Add(uint id, Vdf root)
        {
            var common = (root["appinfo"] ?? root)["common"];
            if (common?.Text("name") is not { Length: > 0 } name || !"game".Equals(common.Text("type"), StringComparison.OrdinalIgnoreCase)) return;
            if (common.Text("oslist") is { Length: > 0 } systems && !systems.Contains("windows", StringComparison.OrdinalIgnoreCase) && !(Machine.Linux && systems.Contains("linux", StringComparison.OrdinalIgnoreCase))) return;
            var art = common["library_assets_full"];
            string? Picture(string kind) => (art?[kind]?["image"] ?? art?[kind]?["image2x"]) is { } i ? i.Text("english") ?? i.Children.Values.FirstOrDefault()?.Value : null;
            found.Add(new(id.ToString(), name, Picture("library_capsule"), Picture("library_hero"), (root["appinfo"] ?? root)["config"]?.Text("installdir")));
        }
    }

    /// <summary>Little-endian reader with Valve's binary KeyValues. Everything is bounds-checked, because caches can be cut short.</summary>
    sealed class Reader(byte[] data)
    {
        public int At;
        ReadOnlySpan<byte> Take(int n) { if (n < 0 || At < 0 || At > data.Length - n) throw new FormatException("file ends early"); var s = data.AsSpan(At, n); At += n; return s; }
        public void Skip(int n) => Take(n);
        public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public long I64() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        string Text()
        {
            var end = At >= 0 && At < data.Length ? Array.IndexOf(data, (byte)0, At) : -1;
            if (end < 0) throw new FormatException("text without an end");
            var s = Encoding.UTF8.GetString(data, At, end - At);
            At = end + 1;
            return s;
        }
        public string[] Strings(uint count)
        {
            if (count > data.Length) throw new FormatException("impossible string count");
            var all = new string[count];
            for (var i = 0; i < all.Length; i++) all[i] = Text();
            return all;
        }

        public Vdf Node(string[]? names, int depth = 0)
        {
            if (depth > 64) throw new FormatException("nested too deeply");
            var children = new List<KeyValuePair<string, Vdf>>();
            while (Take(1)[0] is not (8 or 11) and var type)
            {
                var key = names is null ? Text() : U32() is var i && i < names.Length ? names[i] : throw new FormatException("unknown name");
                Vdf? value = type switch
                {
                    0 => Node(names, depth + 1),
                    1 => new Vdf(Text()),
                    2 => new Vdf(((int)U32()).ToString()),
                    3 or 4 or 6 => new Vdf(U32().ToString()), // number formats this program does not need
                    7 => new Vdf(((ulong)I64()).ToString()),
                    10 => new Vdf(I64().ToString()),
                    _ => throw new FormatException($"unknown value type {type}")
                };
                children.Add(new(key, value));
            }
            return new Vdf(children);
        }
    }
}
