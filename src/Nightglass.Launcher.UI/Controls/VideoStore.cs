using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Nightglass.Core.Themes;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>The colours of a video store besides those that every theme has.</summary>
public sealed record ShopPaint(string NeonA, string NeonB, string NeonC, string ShelfTop, string ShelfFace, string Strip, string StripInk, string SignEdge, string Paper, string PaperInk, string Lcd, string LcdBack);

/// <summary>What the parts of the video store share. The store is the one of No Late Fees, drawn again for LAUNCHR.</summary>
public static class Shop
{
    /// <summary>True while the theme in use is arranged as a video store.</summary>
    public static bool Here => Sky.Current.Theme.Layout == Arrangement.Store;
    public static ShopPaint Paint => Of(Sky.Current.Theme);
    public static ShopPaint Of(Theme t) => t.Id switch
    {
        "NoLateFees" => new("#FF2E88", "#2EE6FF", "#FFD21F", "#E9ECF2", "#B9BFCC", "#FFD21F", "#0A1446", "#C99A00", "#FFFBEA", "#1B1B1B", "#4DFF7C", "#050806"),
        "NoLateFeesNeon" => new("#FF2E88", "#2EE6FF", "#B26BFF", "#4A3674", "#251842", "#2EE6FF", "#12052A", "#A3005A", "#FFF6FB", "#1D0A3D", "#2EE6FF", "#05020C"),
        "NoLateFeesMall" => new("#FF4FA3", "#FFE14D", "#7B5CFF", "#F2F2F2", "#C9C9C9", "#FFE14D", "#0A3D41", "#B3226B", "#FFFDF3", "#10292B", "#FFE14D", "#041416"),
        "NoLateFeesHorror" => new("#FF2A2A", "#7DFF4D", "#FF8C1A", "#4A372D", "#2A1D16", "#7DFF4D", "#0B0404", "#5C0006", "#F4EAD2", "#1A0F0A", "#FF3B3B", "#080202"),
        _ => Derived(t)
    };
    static ShopPaint Derived(Theme t)
    {
        Rgb lamp = Rgb.Parse(t.Accent)!.Value, glow = Rgb.Parse(t.Glow)!.Value, back = Rgb.Parse(t.Background)!.Value, face = Rgb.Parse(t.Surface)!.Value; var (white, black) = (new Rgb(255, 255, 255), new Rgb(0, 0, 0));
        var lcd = lamp.Brightness > .25 ? lamp : lamp.Towards(white, .5);
        return new(lamp.ToString(), glow.Towards(white, .25).ToString(), lamp.Towards(glow, .5).Towards(white, .2).ToString(), face.Towards(white, .45).ToString(), face.Towards(white, .2).ToString(), t.Accent, t.OnAccent, lamp.Towards(black, .35).ToString(), "#FFFBEA", "#1B1B1B", lcd.ToString(), back.Towards(black, .8).ToString());
    }

    public static IBrush Brush(string colour) => new SolidColorBrush(Color.Parse(colour));
    public static Color A(string colour, double alpha) { var c = Color.Parse(colour); return Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B); }
    public static readonly FontFamily Display = new("avares://Nightglass.Launcher.UI/Assets#VT323, Segoe UI Symbol, Consolas"), Letters = new("avares://Nightglass.Launcher.UI/Assets#Archivo, Segoe UI"), Printer = new("Courier New, Cascadia Mono, Consolas, monospace");
    /// <summary>Signs are written in capitals.</summary>
    public static string Loud(string s) => s.ToUpper(CultureInfo.CurrentCulture);
    public static TextBlock Caps(string text, double size, IBrush ink, double spacing = 0, FontWeight weight = FontWeight.ExtraBold) => new() { Text = Loud(text), FontSize = size, FontWeight = weight, FontFamily = Letters, Foreground = ink, LetterSpacing = spacing, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    static readonly Dictionary<(string, string, string), Bitmap> Carpets = [];
    /// <summary>The carpet of a cinema or an arcade: small shapes in the colours of the neon signs.</summary>
    public static void Carpet(DrawingContext c, double w, double h, ShopPaint p, double t, double size = 220)
    {
        if (!Carpets.TryGetValue((p.NeonA, p.NeonB, p.NeonC), out var tile))
        {
            if (Carpets.Count > 12) Carpets.Clear();
            var made = new RenderTargetBitmap(new(440, 440));
            using (var d = made.CreateDrawingContext()) using (d.PushTransform(Matrix.CreateScale(2, 2)))
            {
                Pen Line(string colour, double wide) => new(Brush(colour), wide, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                foreach (var (x, y, colour) in new[] { (18, 30, p.NeonA), (128, 140, p.NeonB), (40, 172, p.NeonA) }) d.DrawGeometry(null, Line(colour, 4), StreamGeometry.Parse(FormattableString.Invariant($"M{x} {y}q10 -14 20 0t20 0")));
                foreach (var (x, y) in new[] { (98, 28), (178, 88) }) d.DrawGeometry(null, Line(p.NeonC, 4), StreamGeometry.Parse(FormattableString.Invariant($"M{x} {y}l12 20h-24z")));
                foreach (var (x, y, colour) in new[] { (170, 34, p.NeonB), (62, 98, p.NeonC == p.NeonB ? p.NeonA : p.NeonB), (110, 198, p.NeonC) }) d.DrawEllipse(null, Line(colour, 3.5), new(x, y), 8, 8);
                foreach (var (x, y) in new[] { (22, 92), (92, 142), (196, 186) }) d.DrawGeometry(null, Line(p.NeonC, 4), StreamGeometry.Parse(FormattableString.Invariant($"M{x} {y}l12 12m0 -12l-12 12")));
                foreach (var (x, y, colour) in new[] { (140, 70, p.NeonA), (12, 130, p.NeonB), (200, 142, p.NeonA), (70, 60, p.NeonB), (150, 208, p.NeonC) }) d.DrawEllipse(Brush(colour), null, new(x, y), 3.2, 3.2);
            }
            Carpets[(p.NeonA, p.NeonB, p.NeonC)] = tile = made;
        }
        // It goes twice across a tile to the side and once down in a minute, so that it ends where it began.
        double dx = t / 60 * 2 * size % size, dy = t / 60 * size % size;
        using (c.PushTransform(Matrix.CreateTranslation(-w / 2, -h / 2) * Matrix.CreateRotation(-4 * Math.PI / 180) * Matrix.CreateTranslation(w / 2, h / 2)))
            for (var y = -2 * size + dy; y < h + size; y += size) for (var x = -2 * size + dx; x < w + size; x += size) c.DrawImage(tile, new(0, 0, 440, 440), new(x, y, size, size));
    }

    public static FormattedText Words(string text, double size, IBrush ink, FontFamily? font = null, FontWeight weight = FontWeight.ExtraBold) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(font ?? Letters, FontStyle.Normal, weight), size, ink);
    /// <summary>Letters with room between them, in the middle of <paramref name="x"/>. Returns their width.</summary>
    public static double Spaced(DrawingContext c, string text, double x, double y, double size, double gap, IBrush ink, FontFamily? font = null, FontWeight weight = FontWeight.ExtraBold, double align = .5)
    {
        var letters = StringInfo.GetTextElementEnumerator(text); List<FormattedText> all = [];
        while (letters.MoveNext()) all.Add(Words(letters.GetTextElement(), size, ink, font, weight));
        var wide = all.Sum(l => l.WidthIncludingTrailingWhitespace + gap) - gap; x -= wide * align;
        foreach (var l in all) { c.DrawText(l, new(x, y)); x += l.WidthIncludingTrailingWhitespace + gap; }
        return wide;
    }
}

/// <summary>A drawing that moves as long as it is seen. It stands still with reduced motion, behind other windows, and after a while on a battery.</summary>
public abstract class Living : Control
{
    readonly DispatcherTimer _timer;
    long _last;
    protected double Time { get; private set; }
    protected Living(int milliseconds) { _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(Motion.Thrifty ? Math.Max(80, milliseconds) : milliseconds) }; _timer.Tick += (_, _) => Step(); IsHitTestVisible = false; }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _last = Environment.TickCount64; if (!Motion.Still) _timer.Start(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _timer.Stop(); }
    void Step()
    {
        var (now, before) = (Environment.TickCount64, _last); _last = now;
        if (Motion.Still) { _timer.Stop(); return; }
        if (Motion.Resting || !IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not Window { IsActive: true }) return;
        Time += Math.Min(.25, (now - before) / 1000.0);
        Moved(); InvalidateVisual();
    }
    protected virtual void Moved() { }
}

/// <summary>The two reels of a cassette behind its window.</summary>
public sealed class Reels : Living
{
    readonly double _turn; readonly bool _frame;
    /// <param name="turn">Seconds for one turn.</param>
    public Reels(double height, double turn = 3, bool frame = true) : base(40) { (_turn, _frame) = (turn, frame); Height = height; Width = height * 1.66; VerticalAlignment = VerticalAlignment.Center; }
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height; var lamp = Ui.Brush("Signal"); var pale = new SolidColorBrush(Color.Parse("#D5DAE6"));
        if (_frame) c.DrawRectangle(new SolidColorBrush(Color.Parse("#14141C")), new Pen(lamp, h * .055), new Rect(h * .03, h * .03, w - h * .06, h - h * .06), h * .13, h * .13);
        c.DrawRectangle(new SolidColorBrush(Color.Parse("#2A2C38")), null, new Rect(w * .16, h * .28, w * .68, h * .44), h * .22, h * .22);
        // One reel is fuller than the other, and the tape goes from the one to the other.
        foreach (var (x, full) in new[] { (w * .335, .205), (w * .665, .175) })
        {
            c.DrawEllipse(new SolidColorBrush(Color.Parse("#08080C")), null, new(x, h * .5), h * full, h * full);
            using (c.PushTransform(Matrix.CreateRotation(Time / _turn * 2 * Math.PI) * Matrix.CreateTranslation(x, h * .5)))
            {
                c.DrawEllipse(pale, null, new(0, 0), h * .125, h * .125);
                for (var i = 0; i < 3; i++) using (c.PushTransform(Matrix.CreateRotation(i * Math.PI * 2 / 3))) c.FillRectangle(new SolidColorBrush(Color.Parse("#14141C")), new(-h * .022, -h * .125, h * .044, h * .075));
                c.DrawEllipse(new SolidColorBrush(Color.Parse("#14141C")), null, new(0, 0), h * .038, h * .038);
            }
        }
    }
}

/// <summary>A shelf with a strip of paper along its edge.</summary>
public sealed class Shelf : Panel
{
    public Shelf(string words)
    {
        var p = Shop.Paint; ClipToBounds = true; Height = 24; IsHitTestVisible = false;
        static LinearGradientBrush Down(Color a, Color b) => new() { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(a, 0), new(b, 1) } };
        Color top = Color.Parse(p.ShelfTop), face = Color.Parse(p.ShelfFace); Color Dark(Color x, double k) => Color.FromRgb((byte)(x.R * k), (byte)(x.G * k), (byte)(x.B * k));
        var line = Shop.Caps(string.Concat(Enumerable.Repeat(words + " · ", Math.Max(6, 340 / (words.Length + 3)))), 10.5, Shop.Brush(p.StripInk), 1.9, FontWeight.Bold); line.TextTrimming = TextTrimming.None; line.Margin = new(8, 0);
        Children.AddRange([
            new Border { Height = 7, VerticalAlignment = VerticalAlignment.Top, Background = Down(Dark(top, .86), top), CornerRadius = new(2, 2, 0, 0) },
            new Border { Margin = new(0, 7, 0, 0), Background = Down(face, Dark(face, .72)), CornerRadius = new(0, 0, 2, 2) },
            new Border { Margin = new(24, 8, 24, 2), Background = Shop.Brush(p.Strip), ClipToBounds = true, Child = line }]);
    }
}

/// <summary>A sign that hangs from the ceiling over an aisle.</summary>
public sealed class HangingSign : Panel
{
    public HangingSign(string aisle, string name)
    {
        var p = Shop.Paint; var ink = Ui.Brush("OnSignal"); ClipToBounds = false;
        var chip = new Border { Background = ink, CornerRadius = new(3), Padding = new(7, 3), VerticalAlignment = VerticalAlignment.Center, Child = Shop.Caps(aisle, 12, Ui.Brush("Signal"), .8) };
        var text = Shop.Caps(name, 32, ink, -.3); text.TextWrapping = TextWrapping.NoWrap; text.MaxWidth = 440;
        var glow = new Border { CornerRadius = new(5), BoxShadow = new(new BoxShadow { Blur = 34, Spread = 4, Color = Color.FromArgb(0xD0, Sky.Current.Lamp.R, Sky.Current.Lamp.G, Sky.Current.Lamp.B) }), BorderBrush = Brushes.White, BorderThickness = new(3), Margin = new(-4, 14, -4, -4) }; glow.Classes.Add("rim");
        Border Wire(HorizontalAlignment side) => new() { Width = 1.5, Height = 22, Background = new SolidColorBrush(Color.Parse("#90A0A8C0")), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top, Margin = new(62, -4, 62, 0) };
        Children.AddRange([Wire(HorizontalAlignment.Left), Wire(HorizontalAlignment.Right), glow,
            new Border { Margin = new(0, 18, 0, 0), Background = Ui.Brush("Signal"), BorderBrush = Shop.Brush(p.SignEdge), BorderThickness = new(0, 0, 0, 5), CornerRadius = new(5), Padding = new(20, 6, 22, 5), BoxShadow = new(new BoxShadow { OffsetY = 8, Blur = 18, Color = Color.Parse("#80000000") }), Child = Ui.Line(11, chip, text) }]);
    }
}

/// <summary>The name of the store on a slanted board, next to a turning cassette.</summary>
public sealed class StoreLogo : StackPanel
{
    public StoreLogo()
    {
        Orientation = Orientation.Horizontal; Spacing = 14; VerticalAlignment = VerticalAlignment.Top;
        var p = Shop.Paint;
        var board = new Border { Background = Ui.Brush("Signal"), BorderBrush = Shop.Brush(p.SignEdge), BorderThickness = new(0, 0, 4, 4), CornerRadius = new(4), Padding = new(14, 1, 12, 1), Child = Shop.Caps("No Late Fees", 31, Ui.Brush("OnSignal"), -.8), RenderTransform = new SkewTransform(-8, 0), RenderTransformOrigin = RelativePoint.Center, HorizontalAlignment = HorizontalAlignment.Left };
        var line = Shop.Caps(T("Video · Games · Rentals"), 11, Ui.Brush("Mist"), 4, FontWeight.Bold); line.Margin = new(4, 5, 0, 0);
        Children.AddRange([new Reels(38), Ui.Stack(0, board, line)]);
        ((Control)Children[0]).VerticalAlignment = VerticalAlignment.Top; ((Control)Children[0]).Margin = new(0, 3, 0, 0);
        Avalonia.Automation.AutomationProperties.SetName(this, "No Late Fees");
    }
}

/// <summary>The lines of an old television, darker corners, and the bright bar that runs down when a tape is out of step.</summary>
public sealed class Television : Panel
{
    static event Action? Slipped;
    /// <summary>The picture jumps for a moment.</summary>
    public static void Slip() => Slipped?.Invoke();

    readonly Bar _bar = new() { IsVisible = false };
    DispatcherTimer? _run;
    static readonly WriteableBitmap Lines = Make();
    static WriteableBitmap Make()
    {
        var b = new WriteableBitmap(new(4, 3), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var l = b.Lock();
        for (var y = 0; y < 3; y++) for (var x = 0; x < 4; x++) System.Runtime.InteropServices.Marshal.WriteInt32(l.Address, y * l.RowBytes + x * 4, y == 2 ? 0x29 << 24 : 0);
        return b;
    }
    public Television()
    {
        IsHitTestVisible = false; ClipToBounds = true;
        Children.AddRange([
            new Border { Background = new ImageBrush(Lines) { TileMode = TileMode.Tile, Stretch = Stretch.Fill, DestinationRect = new(0, 0, 4, 3, RelativeUnit.Absolute) } },
            new Border { Background = new RadialGradientBrush { RadiusX = new(.78, RelativeUnit.Relative), RadiusY = new(.82, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#00000000"), .62), new(Color.Parse("#78000000"), 1) } } },
            _bar]);
        void Show() => IsVisible = Shop.Here;
        Show();
        AttachedToVisualTree += (_, _) => { Sky.Changed += Show; Slipped += Run; Show(); };
        DetachedFromVisualTree += (_, _) => { Sky.Changed -= Show; Slipped -= Run; _run?.Stop(); };
    }
    void Run()
    {
        if (Motion.Still || !IsVisible) return;
        _bar.IsVisible = true;
        Motion.Run(0, 100, 620, v => { _bar.RenderTransform = new TranslateTransform(0, (v / 100 * 1.3 - .2) * Bounds.Height); if (v >= 100) _bar.IsVisible = false; }, ref _run);
    }
    /// <summary>Torn white lines, as when the tape does not run evenly.</summary>
    sealed class Bar : Control
    {
        public Bar() { Height = 74; VerticalAlignment = VerticalAlignment.Top; }
        public override void Render(DrawingContext c)
        {
            var random = new Random(9); var w = Bounds.Width;
            c.FillRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#00FFFFFF"), 0), new(Color.Parse("#38FFFFFF"), .5), new(Color.Parse("#00FFFFFF"), 1) } }, new(0, 0, w, 74));
            for (var i = 0; i < 110; i++) { var y = 8 + random.NextDouble() * 58; c.FillRectangle(new SolidColorBrush(Colors.White, .15 + random.NextDouble() * .55), new(random.NextDouble() * w, y, 8 + random.NextDouble() * w * .09, 1 + random.NextDouble() * 1.6)); }
        }
    }
}

/// <summary>The front of the store at night: neon signs that flicker above a patterned carpet. A press opens the door.</summary>
public sealed class Storefront : Living
{
    readonly TaskCompletionSource _in = new();
    readonly long _since = Environment.TickCount64;
    DispatcherTimer? _leave;
    Bitmap? _first, _second; Size _made;
    /// <summary>For pictures of one moment.</summary>
    public double? At { get; init; }
    public Task Entered => _in.Task;

    public Storefront() : base(Motion.Thrifty ? 120 : 33) { ClipToBounds = true; IsHitTestVisible = true; Focusable = false; PointerPressed += (_, e) => { e.Handled = true; Enter(); }; Avalonia.Automation.AutomationProperties.SetName(this, T("Press to enter the store")); }

    public void Enter()
    {
        if (_leave is not null || _in.Task.IsCompleted) return;
        if (Motion.Still) { _in.TrySetResult(); return; }
        Television.Slip();
        // The door opens: the picture comes nearer and goes.
        RenderTransformOrigin = RelativePoint.Center;
        Motion.Run(0, 100, 480, v => { Opacity = 1 - v / 100; RenderTransform = new ScaleTransform(1 + v / 380, 1 + v / 380); if (v >= 100) _in.TrySetResult(); }, ref _leave);
    }

    static double Keys(double at, params (double At, double Value)[] keys) { for (var i = 1; i < keys.Length; i++) if (at <= keys[i].At) return keys[i - 1].Value + (keys[i].Value - keys[i - 1].Value) * (at - keys[i - 1].At) / (keys[i].At - keys[i - 1].At); return keys[^1].Value; }

    /// <summary>Glass tubes: white inside, their colour around them. Drawn once, because so much glow is slow to draw.</summary>
    static Bitmap Neon(string text, double size, string colour, double w, double h)
    {
        var b = new RenderTargetBitmap(new(Math.Max(1, (int)w), Math.Max(1, (int)h)));
        using var c = b.CreateDrawingContext();
        var words = Shop.Words(text, size, Brushes.White);
        var shape = words.BuildGeometry(new((w - words.Width) / 2, (h - words.Height) / 2))!;
        for (var i = 22; i > 0; i--) c.DrawGeometry(null, new Pen(new SolidColorBrush(Shop.A(colour, .012 + .10 * Math.Pow(1 - i / 22.0, 2.2))), size * (.03 + .031 * i), lineJoin: PenLineJoin.Round), shape);
        var tint = Color.Parse(colour);
        c.DrawGeometry(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Colors.White, 0), new(Color.FromRgb((byte)(255 - (255 - tint.R) * .22), (byte)(255 - (255 - tint.G) * .22), (byte)(255 - (255 - tint.B) * .22)), 1) } }, new Pen(new SolidColorBrush(tint), size * .022, lineJoin: PenLineJoin.Round), shape);
        return b;
    }

    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height, u = Math.Min(h / 100, w / 160), t = At ?? Time; if (w < 2 || h < 2) return;
        var p = Shop.Paint; var back = Sky.Current.Deep; IBrush white = new SolidColorBrush(Color.Parse("#E8F5E4"));
        c.FillRectangle(new SolidColorBrush(Color.FromRgb((byte)(back.R * .35), (byte)(back.G * .35), (byte)(back.B * .35))), new(0, 0, w, h));
        using (c.PushOpacity(.24)) Shop.Carpet(c, w, h, p, t, 27.5 * u);
        c.FillRectangle(new RadialGradientBrush { RadiusX = new(.62, RelativeUnit.Relative), RadiusY = new(.66, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#00000000"), .1), new(Color.Parse("#D8000004"), 1) } }, new(0, 0, w, h));

        Size one = new(118 * u, 34 * u), two = new(118 * u, 42 * u);
        if (_made != Bounds.Size) { _first = Neon("NO LATE", 19 * u, p.NeonA, one.Width, one.Height); _second = Neon("FEES", 25 * u, Sky.Current.Theme.Accent == p.NeonA ? p.NeonB : Sky.Current.Theme.Accent, two.Width, two.Height); _made = Bounds.Size; }
        var (a, b) = (Keys(t % 4 / 4, (0, 1), (.18, 1), (.2, .35), (.22, 1), (.6, 1), (.63, .35), (.66, 1), (1, 1)), Keys(t % 7 / 7, (0, 1), (.4, 1), (.42, .5), (.43, .9), (.45, 1), (1, 1)));
        using (c.PushTransform(Matrix.CreateRotation(-3 * Math.PI / 180) * Matrix.CreateTranslation(w / 2, h * .41)))
        {
            using (c.PushOpacity(a)) c.DrawImage(_first!, new(0, 0, _first!.Size.Width, _first.Size.Height), new(-one.Width / 2, -one.Height / 2 - 10.5 * u, one.Width, one.Height));
            using (c.PushOpacity(b)) c.DrawImage(_second!, new(0, 0, _second!.Size.Width, _second.Size.Height), new(-two.Width / 2, -two.Height / 2 + 9.5 * u, two.Width, two.Height));
        }
        var line = Shop.Loud(T("Video games · Rentals · Retro"));
        double size = 3.5 * u, gap = Math.Min(1.7 * u, 52 * u / line.Length);
        foreach (var off in new[] { .35, .18 }) foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Shop.Spaced(c, line, w / 2 + dx * off * u, h * .622 + dy * off * u, size, gap, new SolidColorBrush(Shop.A(p.NeonB, .28)));
        Shop.Spaced(c, line, w / 2, h * .622, size, gap, new SolidColorBrush(Color.Parse("#E9FDFF")));

        // The sign in the door.
        var open = Shop.Words(T("OPEN"), 5.2 * u, new SolidColorBrush(Color.Parse("#FFE3E0"))); var box = new Rect(-open.Width / 2 - 2.4 * u, -open.Height / 2 - .7 * u, open.Width + 4.8 * u, open.Height + 1.4 * u);
        using (c.PushTransform(Matrix.CreateRotation(6 * Math.PI / 180) * Matrix.CreateTranslation(w / 2 + 54 * u, h * .135)))
        {
            foreach (var (wide, alpha) in new[] { (3.4, .10), (2.0, .18), (1.1, .35) }) c.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#FF2B2B"), alpha), wide * u), box, 1.4 * u, 1.4 * u);
            c.DrawRectangle(new SolidColorBrush(Color.Parse("#60000000")), new Pen(new SolidColorBrush(Color.Parse("#FF5148")), .5 * u), box, 1.4 * u, 1.4 * u);
            c.DrawText(open, new(-open.Width / 2, -open.Height / 2));
        }

        using (c.PushOpacity(Motion.Still ? 1 : .45 + .55 * (.5 + .5 * Math.Cos(t / 1.4 * 2 * Math.PI))))
        {
            var press = Shop.Loud(T("Press to enter the store")); var step = .22 * u; var wide = press.Sum(ch => Shop.Words(ch.ToString(), 2.5 * u, Brushes.White).WidthIncludingTrailingWhitespace + step);
            var x = w / 2 - (wide + 7 * u) / 2;
            c.DrawEllipse(new SolidColorBrush(Color.Parse("#2FA84A")), null, new(x + 2.5 * u, h * .757), 2.5 * u, 2.5 * u);
            var key = Shop.Words("A", 3 * u, Brushes.White); c.DrawText(key, new(x + 2.5 * u - key.Width / 2, h * .757 - key.Height / 2));
            Shop.Spaced(c, press, x + 7 * u, h * .757 - 1.45 * u, 2.5 * u, step, new SolidColorBrush(Color.Parse("#E6E9F5")), align: 0);
        }

        // What a video recorder writes into the corners.
        var (edge, osd) = (6.4 * u, 4.6 * u); var on = t % 1.2 < .75;
        void Osd(string s, bool right, bool foot) { var f = Shop.Words(s, osd, white, Shop.Display, FontWeight.Normal); c.DrawText(f, new(right ? w - edge - f.Width : edge, foot ? h - edge - f.Height * .7 : edge - f.Height * .3)); }
        void Arrow(double x, double y, int way) => c.DrawGeometry(white, null, new PolylineGeometry([new(x, y - 1.2 * u), new(x + 2 * u * way, y), new(x, y + 1.2 * u)], true));
        if (on || Motion.Still) Arrow(edge, edge + 1.1 * u, 1);
        var play = Shop.Words("PLAY", osd, white, Shop.Display, FontWeight.Normal); c.DrawText(play, new(edge + 4 * u, edge - play.Height * .3));
        Osd(DateTime.Now.ToString("t"), true, false);
        var gone = TimeSpan.FromSeconds(At ?? (Environment.TickCount64 - _since) / 1000.0); Osd(FormattableString.Invariant($"SP  {(int)gone.TotalHours}:{gone.Minutes:00}:{gone.Seconds:00}"), false, true);
        var tracking = Shop.Words("TRACKING", osd, white, Shop.Display, FontWeight.Normal); c.DrawText(tracking, new(w - edge - tracking.Width - 9 * u, h - edge - tracking.Height * .7));
        Arrow(w - edge - 5 * u, h - edge + .1 * u, -1); Arrow(w - edge - 2 * u, h - edge + .1 * u, 1);
    }
}

/// <summary>The blue picture of a video recorder before the film begins.</summary>
public sealed class Recorder : Living
{
    /// <summary>Told the seconds that went by, for what moves with it.</summary>
    public event Action<double>? Beat;
    /// <summary>True when the game has come up.</summary>
    public bool Ready { get; set; }
    public Recorder() : base(33) => ClipToBounds = true;
    protected override void Moved() => Beat?.Invoke(Time);
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height, u = Math.Min(h / 100, w / 160), t = Time; if (w < 2 || h < 2) return;
        c.FillRectangle(new SolidColorBrush(Color.Parse("#1532D6")), new(0, 0, w, h));
        c.FillRectangle(new RadialGradientBrush { RadiusX = new(.7, RelativeUnit.Relative), RadiusY = new(.7, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#30FFFFFF"), 0), new(Color.Parse("#00000000"), .55), new(Color.Parse("#66000020"), 1) } }, new(0, 0, w, h));
        IBrush white = Brushes.White; var (edge, osd) = (6.4 * u, 5.4 * u);
        if (t % 1 < .6 || Motion.Still) c.DrawGeometry(white, null, new PolylineGeometry([new(edge, edge - .3 * u), new(edge + 2.6 * u, edge + 1.3 * u), new(edge, edge + 2.9 * u)], true));
        var play = Shop.Words("PLAY", osd, white, Shop.Display, FontWeight.Normal); c.DrawText(play, new(edge + 4.6 * u, edge - play.Height * .26));
        var sp = Shop.Words(FormattableString.Invariant($"SP  {(int)t / 3600}:{(int)t / 60 % 60:00}:{(int)t % 60:00}"), osd, white, Shop.Display, FontWeight.Normal); c.DrawText(sp, new(w - edge - sp.Width, edge - sp.Height * .26));
        // A piece runs along the track. When the game is there it fills it.
        var (tw, th, y) = (54 * u, 1.1 * u, h * .865); var x = w / 2 - tw / 2;
        c.DrawRectangle(new SolidColorBrush(Colors.White, .22), null, new Rect(x, y, tw, th));
        if (Ready) c.FillRectangle(white, new(x, y, tw, th));
        else using (c.PushClip(new Rect(x, y, tw, th))) { var at = Motion.Still ? .35 : t % 1.4 / 1.4; c.FillRectangle(white, new(x - tw * .3 + at * tw * 1.3, y, tw * .3, th)); }
        if (Motion.Still) return;
        var band = (t % 3.2 / 3.2 * 1.25 - .15) * h; var random = new Random((int)(t * 24));
        c.FillRectangle(new SolidColorBrush(Colors.White, .07), new(0, band, w, 9 * u));
        for (var i = 0; i < 46; i++) c.FillRectangle(new SolidColorBrush(Colors.White, .12 + random.NextDouble() * .4), new(random.NextDouble() * w, band + random.NextDouble() * 9 * u, 6 + random.NextDouble() * w * .06, Math.Max(1, .22 * u)));
    }
}

/// <summary>Paper from a till, torn off at both ends.</summary>
public sealed class Paper : Decorator
{
    const double Tooth = 6;
    public Paper(Control child) { Child = child; Padding = new(30, 24); }
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height; var n = Math.Max(1, (int)Math.Round(w / (Tooth * 2))); var step = w / n;
        var g = new StreamGeometry();
        using (var d = g.Open())
        {
            d.BeginFigure(new(0, Tooth), true);
            for (var i = 0; i < n; i++) { d.LineTo(new((i + .5) * step, 0)); d.LineTo(new((i + 1) * step, Tooth)); }
            d.LineTo(new(w, h - Tooth));
            for (var i = n; i > 0; i--) { d.LineTo(new((i - .5) * step, h)); d.LineTo(new((i - 1) * step, h - Tooth)); }
            d.EndFigure(true);
        }
        using (c.PushTransform(Matrix.CreateTranslation(5, 12))) using (c.PushOpacity(.35)) c.DrawGeometry(Brushes.Black, null, g);
        c.DrawGeometry(Shop.Brush(Shop.Paint.Paper), null, g);
    }
}

/// <summary>Bars and digits at the foot of a receipt. They come from the game's own key and mean nothing else.</summary>
public sealed class Barcode : Control
{
    readonly uint _seed;
    public Barcode(string key) { _seed = Shopper(key); Height = 54; }
    public static uint Shopper(string key) { var n = 2166136261u; foreach (var ch in key) n = (n ^ ch) * 16777619; return n; }
    public override void Render(DrawingContext c)
    {
        var random = new Random((int)(_seed & 0x7FFFFFFF)); var ink = Shop.Brush(Shop.Paint.PaperInk); double x = 0, w = Bounds.Width;
        while (x < w - 6) { double bar = 1.5 + random.Next(4) * 1.8, gap = 1.5 + random.Next(3) * 1.8; c.FillRectangle(ink, new(x, 0, Math.Min(bar, w - x), 36)); x += bar + gap; }
        var digits = $"{_seed % 10} {_seed / 10 % 100000:00000} {_seed / 7 % 100000:00000} {_seed / 3 % 10}";
        Shop.Spaced(c, digits, w / 2, 38, 12, 1, ink, Shop.Printer, FontWeight.Bold);
    }
}

/// <summary>A jagged star with a word on it.</summary>
public sealed class Burst : Control
{
    readonly string _word;
    public Burst(string word, double size) { _word = word; Width = Height = size; IsHitTestVisible = false; }
    public override void Render(DrawingContext c)
    {
        var r = Bounds.Width / 2; var p = Shop.Paint;
        var points = Enumerable.Range(0, 24).Select(i => (i % 2 == 0 ? r : r * .78, i * Math.PI / 12)).Select(v => new Point(r + v.Item1 * Math.Cos(v.Item2), r + v.Item1 * Math.Sin(v.Item2))).ToList();
        c.DrawGeometry(Shop.Brush(p.NeonA), new Pen(Brushes.White, 1.5), new PolylineGeometry(points, true));
        var t = Shop.Words(_word, r * .56, Brushes.White); if (t.Width > r * 1.45) t.SetFontSize(r * .56 * r * 1.45 / t.Width);
        using (c.PushTransform(Matrix.CreateRotation(-12 * Math.PI / 180) * Matrix.CreateTranslation(r, r))) c.DrawText(t, new(-t.Width / 2, -t.Height / 2));
    }
}
