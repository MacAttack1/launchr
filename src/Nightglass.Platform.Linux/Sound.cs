using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightglass.Core.Music;
using Nightglass.Core.Themes;
namespace Nightglass.Platform.Linux;

/// <summary>One stream to the sound system.</summary>
sealed unsafe class Stream16 : IDisposable
{
    const string Lib = "libasound.so.2";
    [DllImport(Lib)] static extern int snd_pcm_open(out nint pcm, string name, int stream, int mode);
    [DllImport(Lib)] static extern int snd_pcm_set_params(nint pcm, int format, int access, uint channels, uint rate, int resample, uint latency);
    [DllImport(Lib)] static extern nint snd_pcm_writei(nint pcm, void* data, nuint frames);
    [DllImport(Lib)] static extern int snd_pcm_recover(nint pcm, int error, int silent);
    [DllImport(Lib)] static extern int snd_pcm_drain(nint pcm);
    [DllImport(Lib)] static extern int snd_pcm_close(nint pcm);
    readonly nint _pcm;
    readonly int _channels;
    public Stream16(int rate, int channels, int milliseconds)
    {
        _channels = channels;
        try { Check(snd_pcm_open(out _pcm, "default", 0, 0)); } catch (DllNotFoundException) { throw new IOException("there is no sound system"); }
        try { Check(snd_pcm_set_params(_pcm, 2, 3, (uint)channels, (uint)rate, 1, (uint)milliseconds * 1000)); } catch { Dispose(); throw; }
    }
    static void Check(int result) { if (result < 0) throw new IOException($"the sound system answered {result}"); }
    /// <summary>Returns when the sound system has taken it, which keeps the pace.</summary>
    public void Write(ReadOnlySpan<short> samples)
    {
        fixed (short* p = samples)
            for (var at = 0; at < samples.Length;)
            {
                var n = snd_pcm_writei(_pcm, p + at, (nuint)((samples.Length - at) / _channels));
                if (n < 0) Check(snd_pcm_recover(_pcm, (int)n, 1)); else at += (int)n * _channels;
            }
    }
    public void Finish() => snd_pcm_drain(_pcm);
    public void Dispose() => snd_pcm_close(_pcm);
}

/// <summary>Plays the menu music on a stream of its own. It fades in and out and lets go of the sound system in silence.</summary>
public sealed class MusicPlayer
{
    readonly Action<string> _log;
    readonly AutoResetEvent _wake = new(false);
    volatile MusicWish? _wish;
    CancellationTokenSource? _composing;
    /// <summary>What could not be played. It is tried again after a silence, for example after a game.</summary>
    (Tune, string?)? _broken;

    public MusicPlayer(Action<string> log) { _log = log; new Thread(Run) { IsBackground = true, Name = "Menu music", Priority = ThreadPriority.AboveNormal }.Start(); }

    /// <summary>Null for silence. Returns at once.</summary>
    public void Play(MusicWish? wish) { _wish = wish; if (wish is null) { try { _composing?.Cancel(); } catch (ObjectDisposedException) { } _broken = null; } _wake.Set(); }

    static bool Same(MusicWish? a, MusicWish? b) => a is not null && b is not null && (a.Tune, a.File) == (b.Tune, b.File);

    void Run()
    {
        while (true)
        {
            if (_wish is not { } wish || _broken == (wish.Tune, wish.File)) { _wake.WaitOne(); continue; }
            try { if (wish.File is { } f) { using var file = new SoundFile(f); Sound(wish, SoundFile.Rate, file.Fill); } else if (Compose(wish.Tune) is { } tape && Same(_wish, wish)) { var at = 0; Sound(wish, Composer.Rate, into => at = Loop(tape, at, into)); } _broken = null; }
            catch (OperationCanceledException) { }
            catch (Exception e) { _broken = (wish.Tune, wish.File); _log($"Menu music {(wish.File is null ? wish.Tune : Path.GetFileName(wish.File))}: {e.Message}"); }
        }
    }
    short[]? Compose(Tune tune)
    {
        using var c = _composing = new CancellationTokenSource();
        try { return _wish is null ? null : Composer.Compose(tune, c.Token); } finally { _composing = null; }
    }
    static int Loop(short[] tape, int at, Span<short> into) { while (into.Length > 0) { var n = Math.Min(into.Length, tape.Length - at); tape.AsSpan(at, n).CopyTo(into); into = into[n..]; at = (at + n) % tape.Length; } return at; }

    delegate void Source(Span<short> into);
    void Sound(MusicWish wish, int rate, Source source)
    {
        using var stream = new Stream16(rate, 2, 300);
        _log($"Menu music: {(wish.File is null ? wish.Tune : "own file")}");
        var part = new short[rate / 12 * 2]; double loud = 0;
        while (true)
        {
            var stay = Same(_wish, wish);
            if (!stay && loud < .0005) break;
            // Loudness is heard in steps of the same ratio, so the setting is squared.
            var goal = stay && _wish is { } w ? w.Loud * w.Loud : 0;
            source(part);
            var slide = 1 - Math.Exp(-1.0 / (rate * (goal > loud ? .9 : .16)));
            for (var k = 0; k < part.Length; k += 2) { loud += (goal - loud) * slide; part[k] = (short)(part[k] * loud); part[k + 1] = (short)(part[k + 1] * loud); }
            stream.Write(part);
        }
    }
}

/// <summary>Reads a music file with ffmpeg, as two channels.</summary>
public sealed class SoundFile : IDisposable
{
    public const int Rate = 48000;
    readonly string _path;
    Process? _p;
    public SoundFile(string path) { _path = path; Open(); }

    void Open()
    {
        Dispose();
        var info = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-nostdin", "-v", "quiet", "-i", "file:" + _path, "-map", "0:a:0", "-f", "s16le", "-ac", "2", "-ar", Rate.ToString(), "-" }) info.ArgumentList.Add(a);
        try { _p = Process.Start(info); } catch (System.ComponentModel.Win32Exception) { throw new IOException("ffmpeg is missing"); }
        if (_p is null) throw new IOException("the file cannot be read");
    }
    /// <summary>0 at the end.</summary>
    public int Read(Span<short> into)
    {
        var bytes = MemoryMarshal.AsBytes(into); var got = 0;
        while (got < bytes.Length && _p!.StandardOutput.BaseStream.Read(bytes[got..]) is > 0 and var n) got += n;
        return got / 4 * 2;
    }
    /// <summary>Fills all of it, and begins again at the end.</summary>
    public void Fill(Span<short> into)
    {
        var again = false;
        while (into.Length > 0) { var n = Read(into); into = into[n..]; if (n > 0) { again = false; continue; } if (again) throw new IOException("there is no sound in the file"); Open(); again = true; }
    }
    /// <summary>All of a short file.</summary>
    public static (short[] Samples, int Rate, int Channels) ReadAll(string path, int seconds)
    {
        using var f = new SoundFile(path);
        var all = new short[Rate * 2 * seconds];
        var n = f.Read(all);
        if (n == 0) throw new IOException("there is no sound in the file");
        return (all[..n], Rate, 2);
    }
    public void Dispose() { if (_p is null) return; try { _p.Kill(); } catch (InvalidOperationException) { } _p.Dispose(); _p = null; }
}

/// <summary>One sound at a time. A new one ends the one before it with a short fade.</summary>
public sealed class SingleSound(Action<string> log)
{
    volatile CancellationTokenSource? _now;
    public void Stop() { _now?.Cancel(); _now = null; }
    public void Play(short[] samples, int rate, int channels)
    {
        Stop();
        var mine = _now = new CancellationTokenSource();
        new Thread(() =>
        {
            try
            {
                using var stream = new Stream16(rate, channels, 60);
                var part = rate / 50 * channels;
                for (var at = 0; at < samples.Length; at += part)
                {
                    var now = samples.AsSpan(at, Math.Min(part, samples.Length - at)).ToArray();
                    if (mine.IsCancellationRequested) { for (var k = 0; k < now.Length; k++) now[k] = (short)(now[k] * (1 - (double)k / now.Length)); stream.Write(now); break; }
                    stream.Write(now);
                }
                stream.Finish();
            }
            catch (IOException e) { log("Sound: " + e.Message); }
        }) { IsBackground = true, Name = "Sound" }.Start();
    }
}
