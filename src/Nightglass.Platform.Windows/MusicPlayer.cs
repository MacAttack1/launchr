using System.Runtime.InteropServices;
using Nightglass.Core.Music;
namespace Nightglass.Platform.Windows;

/// <summary>
/// Plays the menu music on a stream of its own, so that interface sounds are heard over it. It fades in and out, and lets
/// go of the sound device as soon as nothing is to be heard.
/// </summary>
public sealed unsafe class MusicPlayer : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public nint Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }
    [DllImport("winmm")] static extern int waveOutOpen(out nint h, uint device, in Format f, nint callback, nint instance, uint flags);
    [DllImport("winmm")] static extern int waveOutPrepareHeader(nint h, Header* p, int size);
    [DllImport("winmm")] static extern int waveOutUnprepareHeader(nint h, Header* p, int size);
    [DllImport("winmm")] static extern int waveOutWrite(nint h, Header* p, int size);
    [DllImport("winmm")] static extern int waveOutReset(nint h);
    [DllImport("winmm")] static extern int waveOutClose(nint h);

    const int Buffers = 5, Done = 1;
    readonly Action<string> _log;
    readonly AutoResetEvent _wake = new(false), _played = new(false);
    readonly Thread _thread;
    volatile MusicWish? _wish;
    volatile bool _end;
    CancellationTokenSource? _composing;
    /// <summary>What could not be played. It is tried again after a silence, for example after a game.</summary>
    (Core.Themes.Tune, string?)? _broken;

    public MusicPlayer(Action<string> log) { _log = log; _thread = new(Run) { IsBackground = true, Name = "Menu music", Priority = ThreadPriority.AboveNormal }; _thread.Start(); }

    /// <summary>Null for silence. Returns at once.</summary>
    public void Play(MusicWish? wish) { _wish = wish; if (wish is null) { try { _composing?.Cancel(); } catch (ObjectDisposedException) { } _broken = null; } _wake.Set(); }
    public void Dispose() { _end = true; Play(null); _thread.Join(2000); }

    static bool Same(MusicWish? a, MusicWish? b) => a is not null && b is not null && (a.Tune, a.File) == (b.Tune, b.File);

    void Run()
    {
        while (!_end)
        {
            if (_wish is not { } wish || _broken == (wish.Tune, wish.File)) { _wake.WaitOne(); continue; }
            try { using var source = Open(wish); if (source is not null && Same(_wish, wish)) Sound(source, wish); _broken = null; }
            catch (OperationCanceledException) { }
            catch (Exception e) { _broken = (wish.Tune, wish.File); _log($"Menu music {(wish.File is null ? wish.Tune : Path.GetFileName(wish.File))}: {e.Message}"); }
        }
    }

    ISource? Open(MusicWish wish)
    {
        if (wish.File is { } f) return new FileSource(f);
        using var c = _composing = new CancellationTokenSource();
        try { return _wish is null ? null : new Tape(Composer.Compose(wish.Tune, c.Token)); } finally { _composing = null; }
    }

    void Sound(ISource source, MusicWish wish)
    {
        var format = new Format { Tag = 1, Channels = (short)source.Channels, Rate = source.Rate, Bits = 16, Block = (short)(source.Channels * 2), Bytes = source.Rate * source.Channels * 2 };
        var result = waveOutOpen(out var device, uint.MaxValue, format, _played.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000);
        if (result != 0) throw new IOException(result is 2 or 6 ? "there is no sound device" : $"the sound device answered {result}");
        var samples = source.Rate / 12 * source.Channels; // a twelfth of a second in each
        var size = sizeof(Header);
        var headers = (Header*)NativeMemory.AllocZeroed(Buffers, (nuint)size); var data = (short*)NativeMemory.AllocZeroed((nuint)(Buffers * samples), 2);
        try
        {
            for (var i = 0; i < Buffers; i++) { headers[i].Data = (nint)(data + i * samples); headers[i].Length = (uint)samples * 2; Check(waveOutPrepareHeader(device, headers + i, size)); headers[i].Flags |= Done; }
            _log($"Menu music: {(wish.File is null ? wish.Tune : "own file")}, {source.Rate} Hz");
            double loud = 0;
            while (true)
            {
                var stay = Same(_wish, wish) && !_end;
                if (!stay && loud < .0005) break;
                for (var i = 0; i < Buffers; i++)
                {
                    if ((headers[i].Flags & Done) == 0) continue;
                    stay = Same(_wish, wish) && !_end;
                    // Loudness is heard in steps of the same ratio, so the setting is squared.
                    var goal = stay && _wish is { } w ? w.Loud * w.Loud : 0;
                    var span = new Span<short>(data + i * samples, samples);
                    source.Read(span);
                    var slide = 1 - Math.Exp(-1.0 / (source.Rate * (goal > loud ? .9 : .16)));
                    for (var k = 0; k < span.Length; k += source.Channels) { loud += (goal - loud) * slide; for (var c = 0; c < source.Channels; c++) span[k + c] = (short)(span[k + c] * loud); }
                    headers[i].Flags &= ~(uint)Done;
                    Check(waveOutWrite(device, headers + i, size));
                }
                _played.WaitOne(500);
            }
            for (var wait = 0; wait < 20 && Enumerable.Range(0, Buffers).Any(i => (headers[i].Flags & Done) == 0); wait++) _played.WaitOne(50);
        }
        finally
        {
            waveOutReset(device);
            for (var i = 0; i < Buffers; i++) waveOutUnprepareHeader(device, headers + i, size);
            waveOutClose(device);
            NativeMemory.Free(headers); NativeMemory.Free(data);
        }
    }
    /// <summary>Plays to the end or until it is stopped, then fades quickly.</summary>
    internal static void Once(short[] samples, int rate, int channels, CancellationToken stop)
    {
        var format = new Format { Tag = 1, Channels = (short)channels, Rate = rate, Bits = 16, Block = (short)(channels * 2), Bytes = rate * channels * 2 };
        using var played = new AutoResetEvent(false);
        Check(waveOutOpen(out var device, uint.MaxValue, format, played.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000));
        var part = rate / 12 * channels; var size = sizeof(Header);
        var headers = (Header*)NativeMemory.AllocZeroed(3, (nuint)size); var data = (short*)NativeMemory.AllocZeroed((nuint)(3 * part), 2);
        try
        {
            for (var i = 0; i < 3; i++) { headers[i].Data = (nint)(data + i * part); headers[i].Length = (uint)part * 2; Check(waveOutPrepareHeader(device, headers + i, size)); headers[i].Flags |= Done; }
            var at = 0; double loud = 1; var over = false;
            while (true)
            {
                var busy = false;
                for (var i = 0; i < 3; i++)
                {
                    if ((headers[i].Flags & Done) == 0) { busy = true; continue; }
                    if (over) continue;
                    var span = new Span<short>(data + i * part, part); span.Clear();
                    var n = Math.Min(part, samples.Length - at); samples.AsSpan(at, n).CopyTo(span); at += n;
                    if (stop.IsCancellationRequested) for (var k = 0; k < span.Length; k++) { loud = Math.Max(0, loud - 1.0 / part); span[k] = (short)(span[k] * loud); }
                    over = at >= samples.Length || loud <= 0;
                    headers[i].Flags &= ~(uint)Done; Check(waveOutWrite(device, headers + i, size)); busy = true;
                }
                if (!busy) break;
                played.WaitOne(500);
            }
        }
        finally
        {
            waveOutReset(device);
            for (var i = 0; i < 3; i++) waveOutUnprepareHeader(device, headers + i, size);
            waveOutClose(device); NativeMemory.Free(headers); NativeMemory.Free(data);
        }
    }
    static void Check(int result) { if (result != 0) throw new IOException($"the sound device answered {result}"); }

    interface ISource : IDisposable { int Rate { get; } int Channels { get; } /// <summary>Fills all of it, and begins again at the end.</summary>
        void Read(Span<short> into); }

    sealed class Tape(short[] samples) : ISource
    {
        int _at;
        public int Rate => Composer.Rate;
        public int Channels => 2;
        public void Read(Span<short> into) { while (into.Length > 0) { var n = Math.Min(into.Length, samples.Length - _at); samples.AsSpan(_at, n).CopyTo(into); into = into[n..]; _at = (_at + n) % samples.Length; } }
        public void Dispose() { }
    }
    sealed class FileSource(string file) : ISource
    {
        readonly SoundFile _file = new(file);
        public int Rate => _file.Rate;
        public int Channels => _file.Channels;
        public void Read(Span<short> into)
        {
            var again = false;
            while (into.Length > 0) { var n = _file.Read(into); into = into[n..]; if (n > 0) { again = false; continue; } if (again) { into.Clear(); return; } _file.Rewind(); again = true; }
        }
        public void Dispose() => _file.Dispose();
    }
}

/// <summary>Reads a music file with the decoders that Windows brings: MP3, AAC, FLAC, WAV and WMA.</summary>
public sealed unsafe class SoundFile : IDisposable
{
    [DllImport("mfplat")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat")] static extern int MFCreateMediaType(out nint type);
    [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, nint attributes, out nint reader);
    static readonly Guid Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), Audio = new("73647561-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71"),
        Seconds = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Channel = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Depth = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    const uint First = 0xFFFFFFFD, All = 0xFFFFFFFE;
    static bool _started;
    nint _reader;
    readonly int _bits;
    short[] _rest = []; int _at, _count;
    public int Rate { get; }
    public int Channels { get; }

    static nint V(nint o, int slot) => (*(nint**)o)[slot];
    static void Release(nint o) { if (o != 0) Marshal.Release(o); }
    static void Check(int hr, string what) { if (hr < 0) throw new IOException($"{what} (0x{hr:X8})"); }

    public SoundFile(string path)
    {
        try
        {
            if (!_started) { Check(MFStartup(0x20070, 1), "Windows' media functions are missing"); _started = true; }
            Check(MFCreateSourceReaderFromURL(path, 0, out _reader), "Windows cannot open the file");
            ((delegate* unmanaged[Stdcall]<nint, uint, int, int>)V(_reader, 4))(_reader, All, 0);
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int, int>)V(_reader, 4))(_reader, First, 1), "there is no sound in the file");
            Check(MFCreateMediaType(out var wanted), "no media type");
            try
            {
                Guid* pair = stackalloc Guid[2]; var guid = (delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)V(wanted, 24);
                (pair[0], pair[1]) = (Major, Audio); guid(wanted, pair, pair + 1);
                (pair[0], pair[1]) = (Sub, Pcm); guid(wanted, pair, pair + 1);
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)V(_reader, 7))(_reader, First, 0, wanted), "Windows has no decoder for it");
            }
            finally { Release(wanted); }
            nint now; Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)V(_reader, 6))(_reader, First, &now), "no format");
            try
            {
                static int Number(nint type, Guid key) { uint v; Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)V(type, 7))(type, &key, &v), "no format"); return (int)v; }
                (Rate, Channels, _bits) = (Number(now, Seconds), Number(now, Channel), Number(now, Depth));
            }
            finally { Release(now); }
            if (Channels is < 1 or > 8 || _bits is not (8 or 16 or 24 or 32)) throw new IOException($"{Channels} channels with {_bits} bits cannot be played");
        }
        catch { Dispose(); throw; }
    }

    /// <summary>0 at the end.</summary>
    public int Read(Span<short> into)
    {
        while (_at == _count) if (!Next()) return 0;
        var n = Math.Min(into.Length, _count - _at);
        _rest.AsSpan(_at, n).CopyTo(into); _at += n;
        return n;
    }

    bool Next()
    {
        uint stream, flags; long time; nint sample;
        Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)V(_reader, 9))(_reader, First, 0, &stream, &flags, &time, &sample), "reading failed");
        if (sample == 0) return (flags & 2) == 0; // 2 is the end
        try
        {
            nint buffer; Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)V(sample, 41))(sample, &buffer), "no samples");
            try
            {
                byte* data; uint most, length; Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)V(buffer, 3))(buffer, &data, &most, &length), "no samples");
                var wide = _bits / 8; _count = (int)length / wide; _at = 0;
                if (_rest.Length < _count) _rest = new short[_count];
                for (var i = 0; i < _count; i++) _rest[i] = _bits switch { 8 => (short)((data[i] - 128) << 8), _ => *(short*)(data + i * wide + wide - 2) }; // the upper sixteen bits
                ((delegate* unmanaged[Stdcall]<nint, int>)V(buffer, 4))(buffer);
            }
            finally { Release(buffer); }
        }
        finally { Release(sample); }
        return true;
    }

    /// <summary>All of a short file, with at most two channels.</summary>
    public static (short[] Samples, int Rate, int Channels) ReadAll(string path, int seconds)
    {
        using var f = new SoundFile(path);
        var all = new short[f.Rate * f.Channels * seconds]; int at = 0, n;
        while (at < all.Length && (n = f.Read(all.AsSpan(at))) > 0) at += n;
        if (f.Channels <= 2) return (all[..at], f.Rate, f.Channels);
        var two = new short[at / f.Channels * 2];
        for (var i = 0; i < two.Length / 2; i++) (two[i * 2], two[i * 2 + 1]) = (all[i * f.Channels], all[i * f.Channels + 1]);
        return (two, f.Rate, 2);
    }

    public void Rewind()
    {
        var none = Guid.Empty; byte* place = stackalloc byte[24]; new Span<byte>(place, 24).Clear(); *(short*)place = 20; // a 64-bit number, zero
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, byte*, int>)V(_reader, 8))(_reader, &none, place), "the file cannot be played again");
        _at = _count = 0;
    }
    public void Dispose() { Release(_reader); _reader = 0; }
}

/// <summary>One longer sound that nothing interrupts except <see cref="Stop"/>.</summary>
public sealed class SingleSound
{
    volatile CancellationTokenSource? _now;
    public void Stop() { _now?.Cancel(); _now = null; }
    public void Play(short[] samples, int rate, int channels)
    {
        Stop();
        var mine = _now = new CancellationTokenSource();
        new Thread(() => { try { MusicPlayer.Once(samples, rate, channels, mine.Token); } catch (IOException) { } }) { IsBackground = true, Name = "Start sound" }.Start();
    }
}
