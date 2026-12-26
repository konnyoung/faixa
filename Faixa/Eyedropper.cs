using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Faixa;

/// <summary>Conta-gotas: congela a tela inteira, em todos os monitores, e mostra uma lupa no ponteiro.</summary>
public static class Eyedropper
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    /// <summary>Resposta pronta, para os testes não cobrirem a tela.</summary>
    internal static Func<Color?> Fake;

    static BitmapSource Shoot(Int32Rect r)
    {
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), map = CreateCompatibleBitmap(screen, r.Width, r.Height), old = SelectObject(dc, map);
        try { if (map == IntPtr.Zero || !BitBlt(dc, 0, 0, r.Width, r.Height, screen, r.X, r.Y, 0x40CC0020)) return null; SelectObject(dc, old); var b = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(map, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0); b.Freeze(); return b; }
        finally { SelectObject(dc, old); DeleteObject(map); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
    }

    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
    /// <summary>Compara a foto da tela com o que o Windows diz de cada ponto. Só devolve a contagem.</summary>
    internal static (int Same, int Of) Check()
    {
        var all = new Int32Rect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); if (Shoot(all) is not { } shot) return (0, 1); int same = 0, of = 0; var dc = GetDC(IntPtr.Zero); var p = new byte[4];
        for (int i = 1; i < 10; i++) for (int j = 1; j < 10; j++) { int x = all.Width * i / 10, y = all.Height * j / 10; uint q = GetPixel(dc, all.X + x, all.Y + y); if (q == 0xFFFFFFFF) continue; shot.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0); of++; if (p[2] == (q & 255) && p[1] == (q >> 8 & 255) && p[0] == (q >> 16 & 255)) same++; }
        ReleaseDC(IntPtr.Zero, dc); return (same, of);
    }

    public static Color? Pick(Window owner)
    {
        if (Fake != null) return Fake();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); DwmFlush(); DwmFlush(); // o seletor precisa sair da tela antes da foto
        var all = new Int32Rect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); if (Shoot(all) is not { } shot) return null; double k = owner == null ? 1 : VisualTreeHelper.GetDpi(owner).DpiScaleX; Color? got = null;
        var glass = new Glass(shot, k); var w = new Window { Owner = owner, Title = Tr("Conta-gotas"), WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = all.X / k, Top = all.Y / k, Width = all.Width / k, Height = all.Height / k, Background = Brushes.Black, Content = glass, Cursor = Cursors.Cross };
        w.SourceInitialized += (_, _) => SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, all.X, all.Y, all.Width, all.Height, 0x14); void End(bool ok) { if (ok) got = glass.Now; w.Close(); }
        w.ContentRendered += (_, _) => glass.At = Mouse.GetPosition(glass); w.MouseMove += (_, e) => glass.At = e.GetPosition(glass); w.MouseWheel += (_, e) => glass.Zoom(e.Delta > 0 ? 1 : -1);
        w.PreviewMouseLeftButtonDown += (_, e) => { glass.At = e.GetPosition(glass); e.Handled = true; }; w.PreviewMouseLeftButtonUp += (_, _) => End(true); w.PreviewMouseRightButtonUp += (_, _) => End(false);
        w.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true; if (e.Key is Key.Escape) End(false); else if (e.Key is Key.Enter or Key.Space) End(true);
            var (dx, dy) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) }; if (dx != 0 || dy != 0) { var (x, y) = glass.Pixel; SetCursorPos(all.X + x + dx, all.Y + y + dy); }
        };
        w.ShowDialog(); return got;
    }

    /// <summary>A foto da tela, com a lupa.</summary>
    internal class Glass : FrameworkElement
    {
        readonly BitmapSource shot; readonly double k; Point at; int cells = 13; const double Side = 156;
        public Glass(BitmapSource b, double scale) { shot = b; k = scale; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); }
        public Point At { set { at = value; InvalidateVisual(); } }
        public void Zoom(int by) { cells = Math.Clamp(cells - by * 2, 5, 39); InvalidateVisual(); }
        public (int X, int Y) Pixel => (Math.Clamp((int)Math.Floor(at.X * k), 0, shot.PixelWidth - 1), Math.Clamp((int)Math.Floor(at.Y * k), 0, shot.PixelHeight - 1));
        public Color Now { get { var (x, y) = Pixel; var p = new byte[4]; shot.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0); return Color.FromRgb(p[2], p[1], p[0]); } }
        protected override void OnRender(DrawingContext dc)
        {
            double w = shot.PixelWidth / k, h = shot.PixelHeight / k; dc.DrawImage(shot, new(0, 0, w, h)); var (px, py) = Pixel; var c = Now;
            double x = at.X + 24, y = at.Y + 24; if (x + Side + 8 > w) x = at.X - 24 - Side; if (y + Side + 40 > h) y = at.Y - 24 - Side - 34; var box = new Rect(x, y, Side, Side); double one = Side / cells; int half = cells / 2;
            dc.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.Black, 1), new(x - 4, y - 4, Side + 8, Side + 40), 5, 5); dc.DrawRectangle(Brushes.Black, null, box);
            var from = new Int32Rect(Math.Max(0, px - half), Math.Max(0, py - half), 0, 0); from.Width = Math.Min(shot.PixelWidth, px + half + 1) - from.X; from.Height = Math.Min(shot.PixelHeight, py + half + 1) - from.Y;
            dc.DrawImage(new CroppedBitmap(shot, from), new(x + (from.X - px + half) * one, y + (from.Y - py + half) * one, from.Width * one, from.Height * one));
            var mid = new Rect(x + half * one, y + half * one, one, one); dc.DrawRectangle(null, new Pen(Brushes.Black, 3), mid); dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), mid);
            dc.DrawRectangle(new SolidColorBrush(c), new Pen(Brushes.Gray, 1), new(x, y + Side + 7, 26, 22)); dc.DrawText(new FormattedText($"#{c.R:X2}{c.G:X2}{c.B:X2}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, Brushes.Black, k), new(x + 34, y + Side + 8));
        }
    }
}