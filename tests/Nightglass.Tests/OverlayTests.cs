using Nightglass.Core.Device;
using Nightglass.Core.Performance;
namespace Nightglass.Tests;

public class OverlayTests
{
    static FrameStats Frames(params double[] times) { var f = new FrameStats(); f.AddRange(times); return f; }

    [Fact]
    public void Frame_times_become_frame_rates()
    {
        var f = new FrameStats();
        Assert.Null(f.Fps); Assert.Null(f.Low(.01));
        f.AddRange(Enumerable.Repeat(10.0, 500)); // five seconds at 100
        Assert.Equal(100, f.Fps!.Value, 1);
        f.AddRange(Enumerable.Repeat(20.0, 60)); // the last second at 50
        Assert.Equal(50, f.Fps!.Value, 1); Assert.Equal(20, f.Last);
        Assert.Equal(50, f.Low(.01)!.Value, 1);
        f.AddRange([double.NaN, 0, -3, double.PositiveInfinity]);
        Assert.Equal(20, f.Last); Assert.Equal(4, f.Recent(4).Length);
        f.AddRange(Enumerable.Repeat(10.0, 3000)); // older than thirty seconds is forgotten
        Assert.Equal(100, f.Low(.001)!.Value, 1);
        Assert.Equal(50, Frames([.. Enumerable.Repeat(10.0, 995), 20, 20, 20, 20, 100]).Low(.001 * 1.5)!.Value, 1); // one slow frame in a thousand is not the 0.15% low
    }

    [Fact]
    public void PresentMon_is_read_by_column_name()
    {
        var r = new PresentMonReader();
        Assert.Null(r.Read("warning: something")); Assert.False(r.Ready);
        Assert.Null(r.Read("Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,MsBetweenPresents,MsInPresentAPI")); Assert.True(r.Ready);
        Assert.Equal(new FrameLine(4120, "0xA", 6.94), r.Read("game.exe,4120,0xA,DXGI,0,6.94,0.1"));
        Assert.Equal(new FrameLine(4120, "0xA", 6.94), r.Read("odd, name.exe,4120,0xA,DXGI,0,6.94,0.1"));
        Assert.Null(r.Read("game.exe,4120,0xA,DXGI,0,NA,0.1")); Assert.Null(r.Read("cut")); Assert.Null(r.Read(""));
    }

    [Fact]
    public void Each_program_gets_its_own_frames_once()
    {
        var c = new FrameCollector();
        foreach (var f in new FrameLine[] { new(1, "a", 5), new(1, "a", 6), new(1, "b", 90), new(2, "a", 7) }) c.Add(f);
        Assert.Equal([5, 6], c.Take(1)); Assert.Empty(c.Take(1)); Assert.Equal([7], c.Take(2));
        for (var i = 0; i < 20000; i++) c.Add(new(3, "a", 1));
        Assert.InRange(c.Take(3).Length, 1, 4096);
        var (pid, times) = FrameProtocol.Read(FrameProtocol.Answer(77, [6.9444, 16.6]))!.Value;
        Assert.Equal(77, pid); Assert.Equal([6.944, 16.6], times);
        Assert.Null(FrameProtocol.Read("hello")); Assert.Null(FrameProtocol.ReadRequest("-4")); Assert.Null(FrameProtocol.ReadRequest("4 5")); Assert.Equal(12, FrameProtocol.ReadRequest("12"));
    }

    [Fact]
    public void A_MangoHud_file_is_understood()
    {
        var c = HudConfig.Parse("\uFEFF# my file\r\nfps\r\ncpu_stats=0\ngpu_temp\ngpu_text=RTX # mine\nposition=bottom-right\nfont_size=36\nbackground_alpha=0.8\ngpu_color=ff00aa\ncpu_color=red\nram\nfps_limit=60\ntoggle_hud=Shift_R+F12\nframe_timing=0\ncustom_text=Hello\nfps_metrics=avg,0.01\n");
        Assert.True(c is { Fps: true, Cpu: false, GpuTemperature: true, Gpu: true, Ram: true, Vram: false, Graph: false, Lows: true, Average: true, Hidden: false });
        Assert.Equal(("RTX", HudPlace.BottomRight, 1.5, 0.8, "FF00AA", "2E97CB", "Hello"), (c.GpuText, c.Place, c.Scale, c.Opacity, c.GpuColour, c.CpuColour, c.Notes.Single()));
        Assert.True(HudConfig.Parse("no_display").Hidden);
        Assert.True(HudConfig.Parse("preset=2\nram=0") is { Horizontal: true, Ram: false, Battery: true });
        Assert.True(HudConfig.Parse("position=top-right\nfps_only") is { FpsOnly: true, Cpu: false, Place: HudPlace.TopRight });
        Assert.True(HudConfig.Parse("") is { Fps: true, Gpu: true, Cpu: true });
    }

    [Fact]
    public void Missing_measurements_leave_no_gap()
    {
        var bare = new PerformanceSample(23, null, 7.4, 16);
        var rows = Hud.Rows(HudConfig.Preset(4) with { Time = false }, bare, new(), null, DateTime.Now);
        Assert.Equal(["CPU", "RAM", "FPS"], rows.Select(r => r.Label));
        var full = bare with { GpuPercent = 81, GpuCelsius = 64.4, GpuFanRpm = 1500, CpuMhz = 4200, VramUsedGb = 5.2 };
        rows = Hud.Rows(HudConfig.Preset(4), full, Frames(10, 10, 10), new(72, false, TimeSpan.FromMinutes(155), 11.24), DateTime.Now);
        Assert.Equal(["", "GPU", "CPU", "VRAM", "RAM", "BATT", "FPS", "AVG", "1%", "0.1%"], rows.Select(r => r.Label));
        Assert.Equal(["81", "64", "1500"], rows[1].Cells.Select(x => x.Number)); Assert.Equal("2:35", rows[5].Cells[2].Number);
        Assert.Equal("100", Hud.Rows(HudConfig.Preset(1), full, Frames(10, 10), null, DateTime.Now).Single().Cells.Single().Number);
        Assert.Equal("–", Hud.Rows(HudConfig.Preset(1), full, new(), null, DateTime.Now).Single().Cells.Single().Number);
        Assert.Contains(Hud.Rows(HudConfig.Preset(3), full with { DeviceCelsius = 48 }, new(), null, DateTime.Now), r => r.Label == "SYS");
        Assert.DoesNotContain(Hud.Rows(HudConfig.Preset(3), full with { DeviceCelsius = 48, CpuCelsius = 71 }, new(), null, DateTime.Now), r => r.Label == "SYS");
    }

    [Fact]
    public void Every_item_can_be_chosen_alone_and_sensors_travel()
    {
        foreach (var i in Enum.GetValues<HudItem>()) Assert.Equal([i], HudConfig.Of([i]).Items);
        Assert.True(HudConfig.Of([]).Hidden); Assert.Equal(HudConfig.Preset(4).Items, HudConfig.Of(HudConfig.Preset(4).Items).Items);
        var r = new SensorReading { CpuCelsius = 71.26, GpuWatts = 131, Driver = true };
        Assert.Equal(r with { CpuCelsius = 71.3 }, SensorReading.Read(r.Write())); Assert.Null(SensorReading.Read("=1;2")); Assert.Null(SensorReading.Read("4120 8.3")); Assert.Null(FrameProtocol.Read(r.Write()));
    }
}
