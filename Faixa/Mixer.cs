using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Faixa;

/// <summary>Quadro de vídeo sem giro, recorte nem sombra: pode ir direto para a imagem final.</summary>
public sealed class RawVisual : ContainerVisual { public BitmapSource Bmp; public Rect To; }

/// <summary>
/// Monta o quadro que vai ao ar. O WPF desenha tudo, menos os quadros de vídeo: uma imagem de tela cheia leva 40 ms nele
/// e cerca de 2 ms aqui. A ordem das camadas é mantida.
/// </summary>
sealed class Mixer
{
    [ThreadStatic] static Mixer mine; public static Mixer Mine => mine ??= new();
    byte[] tmp = Array.Empty<byte>(), sum = Array.Empty<byte>(), shot = Array.Empty<byte>();

    /// <param name="parts">Cada título, com a janela dele em Children[0], como sai do Renderer.</param>
    public void Draw(IEnumerable<ContainerVisual> parts, RenderTargetBitmap rt, byte[] into, int w, int h)
    {
        bool open = false, empty = true; rt.Clear();
        void Flush(byte[] to, ref bool blank)
        {
            if (!open) return; if (blank) rt.CopyPixels(to, w * 4, 0); else { Room(ref tmp, to.Length); rt.CopyPixels(tmp, w * 4, 0); Over(to, tmp, 255); } blank = false; open = false; rt.Clear();
        }
        foreach (var v in parts)
        {
            var root = (ContainerVisual)v.Children[0]; if (!root.Children.Cast<Visual>().Any(c => c is RawVisual)) { rt.Render(v); open = true; continue; }
            var kids = root.Children.Cast<Visual>().ToList(); double op = v.Opacity * root.Opacity; var m = root.Transform?.Value ?? Matrix.Identity; m.Append(v.Transform?.Value ?? Matrix.Identity);
            var clip = Rect.Intersect(new Rect(0, 0, w, h), root.Clip is { } g ? Rect.Transform(g.Bounds, m) : new Rect(0, 0, w, h)); if (clip.IsEmpty) continue;
            bool group = kids.Count > 1 && op < 1, none = true; Flush(into, ref empty); if (group) { Room(ref sum, into.Length); Array.Clear(sum); } var to = group ? sum : into; double own = group ? 1 : op;
            if (kids.Count > 1) { v.Opacity = 1; root.Opacity = 1; } root.Children.Clear(); void Pass(ref bool blank) { if (root.Children.Count == 0) return; rt.Render(v); open = true; root.Children.Clear(); Flush(to, ref blank); }
            foreach (var kid in kids)
            {
                if (kid is not RawVisual r) { root.Children.Add(kid); continue; }
                if (group) Pass(ref none); else Pass(ref empty); if (!group && empty) { Array.Clear(into); empty = false; } none = false; Put(to, w, r.Bmp, Rect.Transform(r.To, m), clip, own * r.Opacity);
            }
            if (group) { Pass(ref none); if (empty) { Array.Clear(into); empty = false; } Over(into, sum, (int)Math.Round(op * 255)); } else Pass(ref empty);
        }
        Flush(into, ref empty); if (empty) Array.Clear(into);
    }
    static void Room(ref byte[] b, int size) { if (b.Length < size) b = new byte[size]; }

    static uint Scale(uint p, uint k) { uint a = (p & 0x00FF00FF) * k + 0x00800080, b = (p >> 8 & 0x00FF00FF) * k + 0x00800080; a = a + (a >> 8 & 0x00FF00FF) >> 8 & 0x00FF00FF; b = b + (b >> 8 & 0x00FF00FF) & 0xFF00FF00; return a | b; }
    static void Row(Span<uint> to, ReadOnlySpan<uint> from, uint k)
    {
        for (int x = 0; x < from.Length; x++) { uint s = from[x]; if (s == 0) continue; if (k < 255) s = Scale(s, k); uint a = s >> 24; to[x] = a == 255 ? s : s + Scale(to[x], 255 - a); }
    }
    /// <summary>Põe uma imagem do mesmo tamanho por cima. As cores já vêm multiplicadas pela transparência.</summary>
    static void Over(byte[] to, byte[] from, int k)
    {
        if (k <= 0) return; const int Rows = 1 << 14; int n = to.Length / 4;
        Parallel.For(0, (n + Rows - 1) / Rows, i => { int at = i * Rows, len = Math.Min(Rows, n - at); Row(MemoryMarshal.Cast<byte, uint>(to.AsSpan(at * 4, len * 4)), MemoryMarshal.Cast<byte, uint>(from.AsSpan(at * 4, len * 4)), (uint)k); });
    }

    void Put(byte[] to, int w, BitmapSource b, Rect r, Rect clip, double opacity)
    {
        uint k = (uint)Math.Round(Math.Clamp(opacity, 0, 1) * 255); int sw = b.PixelWidth, sh = b.PixelHeight; if (k == 0 || r.Width <= 0 || r.Height <= 0) return;
        var see = Rect.Intersect(r, clip); if (see.IsEmpty) return; Room(ref shot, sw * sh * 4); b.CopyPixels(shot, sw * 4, 0); var px = shot;
        bool Whole(double v) => Math.Abs(v - Math.Round(v)) < .002; int x0 = (int)Math.Floor(see.Left + .002), x1 = (int)Math.Ceiling(see.Right - .002), y0 = (int)Math.Floor(see.Top + .002), y1 = (int)Math.Ceiling(see.Bottom - .002); if (x1 <= x0) return;
        if (Whole(r.X) && Whole(r.Y) && Math.Abs(r.Width - sw) < .002 && Math.Abs(r.Height - sh) < .002 && Whole(see.Right) && Whole(see.Bottom) && Whole(see.X) && Whole(see.Y))
        {
            int dx = (int)Math.Round(r.X), dy = (int)Math.Round(r.Y);
            Parallel.For(y0, y1, y => Row(MemoryMarshal.Cast<byte, uint>(to.AsSpan((y * w + x0) * 4, (x1 - x0) * 4)), MemoryMarshal.Cast<byte, uint>(px.AsSpan(((y - dy) * sw + x0 - dx) * 4, (x1 - x0) * 4)), k)); return;
        }
        // Outro tamanho ou posição quebrada: mistura os quatro pontos vizinhos, como o WPF, e suaviza a borda.
        static (int A, int B, uint F, double Part) At(int i, double from, double len, int n, double lo, double hi)
        {
            double s = Math.Clamp((i + .5 - from) * n / len - .5, 0, n - 1); int a = (int)s; return (a, Math.Min(n - 1, a + 1), (uint)Math.Round((s - a) * 255), Math.Clamp(Math.Min(i + 1, hi) - Math.Max(i, lo), 0, 1));
        }
        var cols = Enumerable.Range(x0, x1 - x0).Select(x => At(x, r.X, r.Width, sw, see.Left, see.Right)).ToArray();
        Parallel.For(y0, y1, y =>
        {
            var (ya, yb, yf, yp) = At(y, r.Y, r.Height, sh, see.Top, see.Bottom); var s = MemoryMarshal.Cast<byte, uint>(px.AsSpan()); var a = s.Slice(ya * sw, sw); var c = s.Slice(yb * sw, sw); Span<uint> line = new uint[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                var (xa, xb, xf, xp) = cols[i]; uint p = a[xa], q = a[xb], u = c[xa], v = c[xb]; if ((p | q | u | v) == 0) continue;
                uint top = p == q ? p : Scale(p, 255 - xf) + Scale(q, xf), low = u == v ? u : Scale(u, 255 - xf) + Scale(v, xf), mix = top == low ? top : Scale(top, 255 - yf) + Scale(low, yf); double part = xp * yp; line[i] = part < .998 ? Scale(mix, (uint)Math.Round(part * 255)) : mix;
            }
            Row(MemoryMarshal.Cast<byte, uint>(to.AsSpan((y * w + x0) * 4, cols.Length * 4)), line, k);
        });
    }
}
