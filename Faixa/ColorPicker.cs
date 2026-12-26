using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Faixa;

/// <summary>Cores recentes e favoritas, guardadas na pasta do usuário.</summary>
public static class ColorStore
{
    public class Data { public List<string> Recent { get; set; } = new(); public List<string> Mine { get; set; } = new(); }
    static string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".faixa", "cores.json"); static Data data;
    public static string File { get => file; set { file = value; data = null; } }
    public static Data All { get { if (data != null) return data; try { data = JsonSerializer.Deserialize<Data>(System.IO.File.ReadAllText(file)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { } data ??= new(); data.Recent ??= new(); data.Mine ??= new(); return data; } }
    static void Save() { try { Directory.CreateDirectory(Path.GetDirectoryName(file)); System.IO.File.WriteAllText(file, JsonSerializer.Serialize(data)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } } // sem poder gravar, vale até fechar
    static void First(List<string> l, Color c, int max) { l.Remove(c.ToString()); l.Insert(0, c.ToString()); if (l.Count > max) l.RemoveRange(max, l.Count - max); Save(); }
    public static void Used(Color c) => First(All.Recent, c, 12);
    public static void Keep(Color c) => First(All.Mine, c, 23);
    public static void Forget(string c) { All.Mine.Remove(c); Save(); }
}

/// <summary>Seletor de cores: quadro ou roda, conta-gotas, números, combinações, cores do título, recentes e favoritas.</summary>
public class ColorPicker : StackPanel
{
    const double Wide = 300, Tall = 168; static bool round; // quadro ou roda, como ficou da última vez
    static readonly Brush Ink = Flat("#1F2A30"), Soft = Flat("#5F6B73"), Edge = Flat("#B9C1C8");
    static readonly string[] Ready =
    {
        "#FFFFFFFF", "#FFF4EFE6", "#FFD5DADF", "#FF9AA5A9", "#FF56616C", "#FF1F2A30", "#FF000000", "#FFFFD23F", "#FFF2A541", "#FFE4572E", "#FFD63B30", "#FF8E1B14",
        "#FFF48FB1", "#FFC2185B", "#FF7A3E8E", "#FF4A2C82", "#FF2F5DA8", "#FF1D6FB5", "#FF4FC3F7", "#FF2A7F86", "#FF14592A", "#FF3E8E4F", "#FF9CCC65", "#FF795548"
    };
    public const string DropI = "M13.2,2.2 C14.6,0.8 16.7,0.8 17.9,2.1 C19.2,3.3 19.2,5.4 17.8,6.8 L15.6,9 L16.5,9.9 L15.1,11.3 L8.7,4.9 L10.1,3.5 L11,4.4 Z M8.3,7.1 L12.9,11.7 L6.6,18 C5.6,19 4.3,18.6 3.6,18.9 L2.2,19.6 L0.4,17.8 L1.1,16.4 C1.4,15.7 1,14.4 2,13.4 Z";

    double h, s, v; byte a; readonly Color first; readonly List<Action> shows = new(); readonly List<(TextBox Box, Action Commit)> boxes = new(); readonly StackPanel saved = new(); readonly WrapPanel mix = new(); readonly Color[] used;
    public Color Now { get; private set; }
    public event Action<Color> Picked; public event Action Dropper;

    public ColorPicker(Color c, IEnumerable<Color> title)
    {
        Width = Wide; Margin = new(12); first = c; used = title.Distinct().Take(12).ToArray(); Take(c);
        // topo: como escolher, e o conta-gotas
        var top = new DockPanel { Margin = new(0, 0, 0, 8) }; var kinds = new StackPanel { Orientation = Orientation.Horizontal }; var two = new List<ToggleButton>(); Surface area = null, bar = null;
        foreach (var (name, on) in new[] { (Tr("Quadro"), false), (Tr("Roda"), true) }) { var b = new ToggleButton { Content = name, IsChecked = round == on, Padding = new(12, 3, 12, 3), Margin = new(0, 0, 4, 0), BorderBrush = Edge }; b.Click += (_, _) => { round = on; two[0].IsChecked = !on; two[1].IsChecked = on; area.InvalidateVisual(); bar.InvalidateVisual(); }; two.Add(b); kinds.Children.Add(b); }
        var drop = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Theme.Icon(DropI, Ink, 14), new TextBlock { Text = Tr("Conta-gotas"), Margin = new(6, 0, 0, 0) } } }, ToolTip = Tr("Pega uma cor de qualquer lugar da tela"), Padding = new(9, 3, 9, 3), BorderBrush = Edge }; drop.Click += (_, _) => Dropper?.Invoke();
        DockPanel.SetDock(drop, Dock.Right); top.Children.Add(drop); top.Children.Add(kinds); Children.Add(top);

        // quadro ou roda, com as barras ao lado
        area = new Surface(236, Tall, PaintArea, p =>
        {
            if (!round) { s = p.X; v = 1 - p.Y; } else { double x = (p.X * 236 - 118) / (Tall / 2), y = (p.Y * Tall - Tall / 2) / (Tall / 2); s = Math.Min(1, Math.Sqrt(x * x + y * y)); if (s > .001) h = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360; if (v < .02) v = 1; }
            Say();
        }, null);
        bar = new Surface(22, Tall, PaintBar, p => { if (round) v = 1 - p.Y; else h = Math.Min(359.99, p.Y * 360); Say(); }, n => { if (round) v = Math.Clamp(v + n * .01, 0, 1); else h = (h - n * 2 + 360) % 360; Say(); }) { Margin = new(10, 0, 0, 0) };
        var see = new Surface(22, Tall, PaintAlpha, p => { a = (byte)Math.Round((1 - p.Y) * 255); Say(); }, n => { a = (byte)Math.Clamp(a + n * 2.55, 0, 255); Say(); }) { Margin = new(10, 0, 0, 0), ToolTip = Tr("Opacidade") };
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { area, bar, see } }); foreach (var x in new[] { area, bar, see }) shows.Add(x.InvalidateVisual);

        // antes, agora e o código
        var line = new DockPanel { Margin = new(0, 9, 0, 6) }; var pair = new Surface(96, 26, (dc, z) => { dc.DrawRectangle(Checks, null, new(z)); dc.DrawRectangle(new SolidColorBrush(first), null, new(0, 0, 48, 26)); dc.DrawRectangle(new SolidColorBrush(Now), null, new(48, 0, 48, 26)); dc.DrawRectangle(null, new Pen(Edge, 1), new(.5, .5, 95, 25)); }, p => { if (p.X < .5 && Now != first) Set(first); }, null) { ToolTip = Tr("Antes e agora. Clique em antes para voltar.") }; shows.Add(pair.InvalidateVisual);
        line.Children.Add(pair); var hex = new TextBox { Margin = new(8, 0, 0, 0), Padding = new(5, 0, 5, 0), Height = 26, VerticalContentAlignment = VerticalAlignment.Center, BorderBrush = Edge, ToolTip = Tr("Código da cor. Aceita também #RRGGBB, RRGGBB ou o nome em inglês.") }; line.Children.Add(hex); Children.Add(line);
        Watch(hex, () => Now.ToString(), t => { if (Read(t) is { } n) Set(n); }, null);

        var grid = new UniformGrid { Columns = 7 }; Children.Add(grid);
        void Num(string name, double max, Func<double> get, Action<double> put, bool turn = false)
        {
            var tb = new TextBox { Height = 22, FontSize = 12, Padding = new(1, 0, 1, 0), TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, BorderBrush = Edge }; void Go(double x) { put(turn ? (x % 360 + 360) % 360 : Math.Clamp(x, 0, max)); Say(); }
            Watch(tb, () => Math.Round(get()).ToString(CultureInfo.InvariantCulture), t => { if (double.TryParse(t.Trim().TrimEnd('%', '°').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)) Go(x); }, by => Go(Math.Round(get()) + by));
            grid.Children.Add(new StackPanel { Margin = new(0, 0, 4, 0), Children = { new TextBlock { Text = name, FontSize = 10.5, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Center }, tb } });
        }
        void Rgb(int i, double x) { var n = Now; if (i == 0) n.R = (byte)Math.Round(x); else if (i == 1) n.G = (byte)Math.Round(x); else n.B = (byte)Math.Round(x); Take(n); }
        Num(Tr("Verm."), 255, () => Now.R, x => Rgb(0, x)); Num(Tr("Verde"), 255, () => Now.G, x => Rgb(1, x)); Num(Tr("Azul"), 255, () => Now.B, x => Rgb(2, x));
        Num(Tr("Matiz"), 360, () => h, x => h = x, true); Num(Tr("Satur."), 100, () => s * 100, x => s = x / 100); Num(Tr("Brilho"), 100, () => v * 100, x => v = x / 100); Num(Tr("Opac."), 100, () => a / 2.55, x => a = (byte)Math.Round(x * 2.55));

        // cores prontas
        Children.Add(Title(Tr("Combinam com esta"))); Children.Add(mix); shows.Add(Mix);
        if (used.Length > 0) { Children.Add(Title(Tr("Neste título"))); Children.Add(Row(used.Select(x => (x, "", true)))); }
        Children.Add(saved); Saved(); Children.Add(Title(Tr("Paleta"))); Children.Add(Row(Ready.Select(x => (Renderer.Col(x), "", false)))); foreach (var x in shows) x();
    }

    // ---------- a cor ----------
    void Take(Color c) { var (h1, s1, v1) = Hsv(c); if (s1 > 0) h = h1; if (v1 > 0) s = s1; v = v1; a = c.A; Now = c; } // no cinza e no preto, o matiz de antes fica guardado
    void Say() { Now = Rgb(h, s, v, a); foreach (var x in shows) x(); Picked?.Invoke(Now); }
    public void Set(Color c) { Take(c); foreach (var x in shows) x(); Picked?.Invoke(c); }
    /// <summary>Grava o que foi digitado e ainda não confirmado.</summary>
    public void Commit() { foreach (var b in boxes) b.Commit(); }
    void Swatch(Color c, bool own) { if (!own && a > 0) c.A = a; Set(c); }

    public static Color Rgb(double h, double s, double v, byte a = 255)
    {
        double k(double n) { double x = (n + h / 60) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(x, 4 - x), 1)); } byte b(double x) => (byte)Math.Round(Math.Clamp(x, 0, 1) * 255); return Color.FromArgb(a, b(k(5)), b(k(3)), b(k(1)));
    }
    public static (double H, double S, double V) Hsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b)); double h = d == 0 ? 0 : max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4; return ((h * 60 + 360) % 360, max == 0 ? 0 : d / max, max);
    }
    public static Color? Read(string t)
    {
        t = (t ?? "").Trim(); if (t.Length is 3 or 6 or 8 && t.All(Uri.IsHexDigit)) t = "#" + t; try { return ColorConverter.ConvertFromString(t) as Color?; } catch (Exception ex) when (ex is FormatException or NotSupportedException or ArgumentException) { return null; }
    }

    // ---------- desenho ----------
    static Brush Flat(string c) { var b = new SolidColorBrush(Renderer.Col(c)); b.Freeze(); return b; }
    static readonly Brush Checks = MakeChecks(); static Brush MakeChecks()
    {
        var g = new DrawingGroup(); g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new(0, 0, 10, 10)))); g.Children.Add(new GeometryDrawing(Flat("#C9CED3"), null, new GeometryGroup { Children = { new RectangleGeometry(new(0, 0, 5, 5)), new RectangleGeometry(new(5, 5, 5, 5)) } })); var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new(0, 0, 10, 10), ViewportUnits = BrushMappingMode.Absolute }; b.Freeze(); return b;
    }
    static readonly BitmapSource Wheel = MakeWheel(); static BitmapSource MakeWheel()
    {
        int n = (int)Tall * 2; var px = new byte[n * n * 4]; double r = n / 2.0; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            double dx = x + .5 - r, dy = y + .5 - r, d = Math.Sqrt(dx * dx + dy * dy), k = Math.Clamp(r - d, 0, 1); if (k <= 0) continue; var c = Rgb((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360, Math.Min(1, d / r), 1); int i = (y * n + x) * 4; px[i] = (byte)(c.B * k); px[i + 1] = (byte)(c.G * k); px[i + 2] = (byte)(c.R * k); px[i + 3] = (byte)(255 * k);
        }
        var b = BitmapSource.Create(n, n, 192, 192, PixelFormats.Pbgra32, null, px, n * 4); b.Freeze(); return b;
    }
    static LinearGradientBrush Fade(Color a, Color b, bool down) => new(a, b, new(0, 0), down ? new Point(0, 1) : new Point(1, 0));
    static void Dot(DrawingContext dc, Point p, Color c) { c.A = 255; dc.DrawEllipse(null, new Pen(Brushes.Black, 1), p, 8, 8); dc.DrawEllipse(new SolidColorBrush(c), new Pen(Brushes.White, 2), p, 6.5, 6.5); }
    static void Mark(DrawingContext dc, double y) { y = Math.Clamp(y, 2, Tall - 2); dc.DrawRoundedRectangle(null, new Pen(Brushes.Black, 1), new(-.5, y - 4, 23, 8), 2, 2); dc.DrawRoundedRectangle(null, new Pen(Brushes.White, 2), new(1, y - 2.5, 20, 5), 1, 1); }
    void PaintArea(DrawingContext dc, Size z)
    {
        if (round)
        {
            var c = new Point(z.Width / 2, Tall / 2); dc.DrawImage(Wheel, new(c.X - Tall / 2, 0, Tall, Tall)); dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)((1 - v) * 255), 0, 0, 0)), null, c, Tall / 2, Tall / 2); double g = h * Math.PI / 180; Dot(dc, new(c.X + Math.Cos(g) * s * Tall / 2, c.Y + Math.Sin(g) * s * Tall / 2), Now); return;
        }
        var r = new Rect(z); dc.DrawRectangle(new SolidColorBrush(Rgb(h, 1, 1)), null, r); dc.DrawRectangle(Fade(Colors.White, Color.FromArgb(0, 255, 255, 255), false), null, r); dc.DrawRectangle(Fade(Color.FromArgb(0, 0, 0, 0), Colors.Black, true), null, r); Dot(dc, new(s * z.Width, (1 - v) * z.Height), Now);
    }
    void PaintBar(DrawingContext dc, Size z)
    {
        if (round) dc.DrawRectangle(Fade(Rgb(h, s, 1), Colors.Black, true), null, new(z)); else dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(Rgb(i * 60 % 360, 1, 1), i / 6.0))), new Point(0, 0), new Point(0, 1)), null, new(z)); Mark(dc, (round ? 1 - v : h / 360) * z.Height);
    }
    void PaintAlpha(DrawingContext dc, Size z) { var c = Now; c.A = 255; var n = c; n.A = 0; dc.DrawRectangle(Checks, null, new(z)); dc.DrawRectangle(Fade(c, n, true), null, new(z)); Mark(dc, (1 - a / 255.0) * z.Height); }

    // ---------- números e cores prontas ----------
    void Watch(TextBox tb, Func<string> get, Action<string> put, Action<int> step)
    {
        void Go() { if (tb.Text != get()) { put(tb.Text); tb.Text = get(); } } boxes.Add((tb, Go)); shows.Add(() => tb.Text = get()); int sum = 0; int Much() => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        tb.GotKeyboardFocus += (_, _) => tb.SelectAll(); tb.LostKeyboardFocus += (_, _) => Go();
        tb.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); tb.SelectAll(); e.Handled = true; } else if (step != null && e.Key is Key.Up or Key.Down) { Go(); step((e.Key == Key.Up ? 1 : -1) * Much()); tb.SelectAll(); e.Handled = true; } };
        if (step != null) tb.PreviewMouseWheel += (_, e) => { e.Handled = true; if (MainWindow.Notches(ref sum, e.Delta) is var n and not 0) { Go(); step(n * Much()); } };
    }
    static TextBlock Title(string t) => new() { Text = t, FontSize = 11, Foreground = Soft, Margin = new(0, 8, 0, 3) };
    Border Chip(Color c, string tip, bool own)
    {
        var b = new Border { Width = 21, Height = 19, Margin = new(0, 0, 4, 4), CornerRadius = new(3), BorderBrush = Edge, BorderThickness = new(1), Background = Checks, Cursor = Cursors.Hand, ToolTip = (tip == "" ? "" : tip + "  ") + c, Tag = c, Child = new Border { CornerRadius = new(2), Background = new SolidColorBrush(c) } }; b.MouseLeftButtonDown += (_, e) => { Swatch(c, own); e.Handled = true; }; return b;
    }
    WrapPanel Row(IEnumerable<(Color C, string Tip, bool Own)> all) { var w = new WrapPanel(); foreach (var x in all) w.Children.Add(Chip(x.C, x.Tip, x.Own)); return w; }
    void Mix()
    {
        mix.Children.Clear(); void Add(string n, double h1, double s1, double v1) => mix.Children.Add(Chip(Rgb((h1 + 360) % 360, Math.Clamp(s1, 0, 1), Math.Clamp(v1, 0, 1)), n, false));
        if (s < .02) { for (int i = 0; i <= 10; i++) Add(TrF($"Cinza {i * 10}%"), h, 0, i / 10.0); return; }
        double k = Math.Max(v, .35); Add(Tr("Bem mais claro"), h, s * .35, v + (1 - v) * .8); Add(Tr("Mais claro"), h, s * .65, v + (1 - v) * .5); Add(Tr("Mais escuro"), h, s, v * .7); Add(Tr("Bem mais escuro"), h, s, v * .4);
        Add(Tr("Oposta"), h + 180, s, k); Add(Tr("Vizinha"), h - 30, s, k); Add(Tr("Vizinha"), h + 30, s, k); Add(Tr("Tríade"), h - 120, s, k); Add(Tr("Tríade"), h + 120, s, k); Add(Tr("Quase oposta"), h + 150, s, k); Add(Tr("Quase oposta"), h - 150, s, k);
    }
    void Saved()
    {
        saved.Children.Clear(); var d = ColorStore.All; if (d.Recent.Count > 0) { saved.Children.Add(Title(Tr("Recentes"))); saved.Children.Add(Row(d.Recent.Select(x => (Renderer.Col(x), "", true)))); }
        saved.Children.Add(Title(Tr("Minhas cores"))); var w = Row(d.Mine.Select(x => (Renderer.Col(x), "", true))); foreach (Border b in w.Children) { var c = b.Tag.ToString(); b.ToolTip = c + Tr("  Botão direito tira daqui."); b.MouseRightButtonUp += (_, e) => { ColorStore.Forget(c); Saved(); e.Handled = true; }; }
        var add = new Button { Content = "+", Width = 21, Height = 19, Padding = new(0), BorderBrush = Edge, ToolTip = Tr("Guardar a cor atual") }; add.Click += (_, _) => { ColorStore.Keep(Now); Saved(); }; w.Children.Add(add); saved.Children.Add(w);
    }

    /// <summary>Abre o seletor junto a um botão. "pick" recebe cada mudança; "done" avisa que terminou.</summary>
    public static Popup Open(FrameworkElement at, Color c, Func<IEnumerable<Color>> title, Action<Color> pick, Action done)
    {
        var box = new ColorPicker(c, title()); bool changed = false, eye = false; box.Picked += x => { changed = true; pick(x); };
        var frame = new Border { Background = Flat("#F9FAFB"), BorderBrush = Edge, BorderThickness = new(1), CornerRadius = new(4), Resources = Theme.Styles(), Child = box }; System.Windows.Documents.TextElement.SetFontFamily(frame, new("Segoe UI")); System.Windows.Documents.TextElement.SetFontSize(frame, 13);
        var pop = new Popup { PlacementTarget = at, StaysOpen = false, AllowsTransparency = true, Child = frame }; pop.Closed += (_, _) => { box.Commit(); if (changed && !eye) ColorStore.Used(box.Now); done(); };
        box.Dropper += () => { eye = true; pop.IsOpen = false; var n = Take(at, box.Now, pick, done) ?? box.Now; if (at.IsLoaded) Open(at, n, title, pick, done); };
        pop.IsOpen = true; return pop;
    }
    /// <summary>Conta-gotas direto. Mantém a opacidade que já estava, menos quando era invisível.</summary>
    public static Color? Take(DependencyObject at, Color old, Action<Color> pick, Action done)
    {
        if (Eyedropper.Pick(at is Window w ? w : Window.GetWindow(at)) is not { } c) return null; if (old.A > 0) c.A = old.A; pick(c); done(); ColorStore.Used(c); return c;
    }

    /// <summary>Área que se clica e arrasta. O ponto vai de 0 a 1.</summary>
    internal class Surface : FrameworkElement
    {
        readonly Action<DrawingContext, Size> paint; readonly Action<Point> moved; readonly Action<int> wheel; int sum;
        public Surface(double w, double h, Action<DrawingContext, Size> p, Action<Point> m, Action<int> n) { Width = w; Height = h; paint = p; moved = m; wheel = n; ClipToBounds = false; Cursor = Cursors.Hand; }
        protected override void OnRender(DrawingContext dc) { dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); paint(dc, RenderSize); }
        internal void To(Point p) => moved(new(Math.Clamp(p.X / Width, 0, 1), Math.Clamp(p.Y / Height, 0, 1)));
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); To(e.GetPosition(this)); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) To(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); e.Handled = true; }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (wheel == null) return; e.Handled = true; if (MainWindow.Notches(ref sum, e.Delta) is var n and not 0) wheel(n); }
    }
}