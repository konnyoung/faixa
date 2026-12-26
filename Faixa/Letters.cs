using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Faixa;

/// <summary>Medição do desenho das letras contra uma referência feita 8 vezes maior e reduzida.</summary>
public static class LetterCheck
{
    static BitmapSource Shot(FormattedText ft, bool outline, double x, double y, int w, int h, int k)
    {
        var v = new DrawingVisual { Transform = new ScaleTransform(k, k) }; using (var dc = v.RenderOpen()) { dc.DrawRectangle(Brushes.Black, null, new(0, 0, w, h)); if (outline) dc.DrawGeometry(Brushes.White, null, ft.BuildGeometry(new(x, y))); else dc.DrawText(ft, new(x, y)); }
        var r = new RenderTargetBitmap(w * k, h * k, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
    }
    static byte[] Gray(BitmapSource b) { var p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); var g = new byte[p.Length / 4]; for (int i = 0; i < g.Length; i++) g[i] = p[i * 4 + 1]; return g; }
    public static void Compare(string dir)
    {
        Directory.CreateDirectory(dir); var log = new List<string>(); foreach (var f in Fonts.SystemFontFamilies.Where(f => f.Source.Contains("utura"))) log.Add(f.Source + ": " + string.Join(", ", f.GetTypefaces().Select(t => $"{t.Weight}/{t.Style}/{t.Stretch}")));
        foreach (var (name, fam, weight, text, size) in new[] { ("manchete", "Futura Hv BT", FontWeights.Normal, "AQUI VAI O TEXTO", 40.0), ("descricao", "Futura Bk BT", FontWeights.Normal, "Descrição sobre a", 32.0), ("segoe", "Segoe UI", FontWeights.Bold, "Nome do convidado", 40.0) })
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Kerning.Face(fam, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.White, 1); int w = 420, h = 60; double x = 6.3, y = 4.4;
            var big = Gray(Shot(ft, true, x, y, w, h, 8)); var truth = new double[w * h]; for (int j = 0; j < h * 8; j++) for (int i = 0; i < w * 8; i++) truth[j / 8 * w + i / 8] += big[j * w * 8 + i] / 64.0;
            var a = Shot(ft, false, x, y, w, h, 1); var b = Shot(ft, true, x, y, w, h, 1); double Err(byte[] g) => Math.Sqrt(g.Select((q, i) => (q - truth[i]) * (q - truth[i])).Sum() / truth.Count(q => q > 0)); int Tones(byte[] g) => g.Where(q => q is > 8 and < 247).Count(); double Ink(byte[] g) => g.Sum(q => (double)q) / truth.Sum() * 100;
            log.Add($"{name}: DrawText erro {Err(Gray(a)):0.0}, meios-tons {Tones(Gray(a))}, tinta {Ink(Gray(a)):0.0}% | contorno erro {Err(Gray(b)):0.0}, meios-tons {Tones(Gray(b))}, tinta {Ink(Gray(b)):0.0}%");
            var t = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, truth.Select(q => (byte)Math.Round(q)).ToArray(), w); var all = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(all, BitmapScalingMode.NearestNeighbor); using (var dc = all.RenderOpen()) { int n = 0; foreach (var im in new BitmapSource[] { a, b, t }) dc.DrawImage(im, new(0, n++ * 305, w * 5, h * 5)); }
            var o = new RenderTargetBitmap(1300, 915, 96, 96, PixelFormats.Pbgra32); o.Render(all); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(o)); using var s = File.Create(Path.Combine(dir, name + ".png")); e.Save(s);
        }
        // custo por quadro, com o mesmo título, no motor de verdade
        var doc = TitleDoc.New(); var ren = new Renderer(doc, new()); var rt = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); void Frame(string b, double t) { rt.Clear(); rt.Render(ren.Build(b, t)); } for (int i = 0; i < 20; i++) Frame(null, 0);
        foreach (var (what, b) in new[] { ("parado", (string)null), ("entrando", "TransitionIn") }) { var all = new List<double>(); for (int i = 0; i < 150; i++) { var w = System.Diagnostics.Stopwatch.StartNew(); Frame(b, i / 150.0); all.Add(w.Elapsed.TotalMilliseconds); } all.Sort(); log.Add($"quadro {what}: mediana {all[75]:0.00} ms, pior 5% {all[142]:0.00} ms"); }
        File.WriteAllLines(Path.Combine(dir, "letras.txt"), log);
    }
}