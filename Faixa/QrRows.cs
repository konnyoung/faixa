using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    void QrRows(XElement o)
    {
        var note = Note(QrCode.Advice(o)); props.Children.Add(note); void Put(string a, string v) => Edit(() => o.SetAttributeValue(a, v), true); void Tip(string t) => ((FrameworkElement)props.Children[^1]).ToolTip = t;
        Head(Tr("Aparência do QR")); rowW = WideRow;
        NumRow(Tr("Margem int."), Num(o, QrCode.Inner, QrCode.Quiet), v => Put(QrCode.Inner, Math.Abs(v - QrCode.Quiet) < .001 ? null : F(Math.Clamp(v, 0, 40)))); Tip(Tr("Fundo em volta do código, medido em quadradinhos do próprio código. O recomendado é 4 ou mais."));
        NumRow(Tr("Margem ext."), Num(o, QrCode.Outer), v => Put(QrCode.Outer, v <= 0 ? null : F(v))); Tip(Tr("Espaço vazio entre a borda do objeto e o fundo, em pixels."));
        NumRow(Tr("Cantos"), Num(o, QrCode.Radius), v => Put(QrCode.Radius, v <= 0 ? null : F(v))); Tip(Tr("Arredonda os cantos do fundo, em pixels."));
        void Paint(string label, string a, string normal) => ColorRow(label, Str(o, a, normal), v => { o.SetAttributeValue(a, v == normal ? null : v); note.Text = QrCode.Advice(o); });
        Paint(Tr("Código"), QrCode.Ink, "#FF000000"); Paint(Tr("Fundo"), QrCode.Back, "#FFFFFFFF"); if (QrCode.Styled(o)) Row("", Btn(Tr("Voltar ao padrão"), () => Edit(() => QrCode.Reset(o), true), Tr("Preto no branco, com a margem recomendada")));
    }

    /// <summary>QR Code no editor, na exportação e no ao vivo. A leitura de verdade é conferida fora, com outro programa.</summary>
    public IEnumerable<(string Name, bool Ok)> QrTest(string dir)
    {
        XElement O() => doc.AllObjects().First(x => x.Name == "QRCode"); byte[] Pic() => ren.Png(null, 0); int Black(byte[] png, Rect r) => Program.Count(png, r, c => c.A > 200 && c.R < 60 && c.G < 60 && c.B < 60); int White(byte[] png, Rect r) => Program.Count(png, r, c => c.A > 200 && c.R > 220 && c.G > 220 && c.B > 220);
        SetDoc(new TitleDoc { Root = new XElement("Composition", new XAttribute("Width", "1920"), new XAttribute("Height", "1080")) }, null); tabs.SelectedIndex = 1; Edit(() => AddObject("QRCode"), true, true); Edit(() => { O().SetAttributeValue("Location", "200,300,0"); O().SetAttributeValue("Dimensions", "290,290,0"); O().SetAttributeValue("Text", "vmix.com"); }, true); var all = new Rect(200, 300, 290, 290); var one = Pic(); int dark = Black(one, all);
        yield return ($"o código aparece, com margem branca ({dark} pontos escuros)", dark > 15000 && Black(one, new(200, 300, 290, 38)) == 0 && Black(one, new(241, 341, 68, 8)) > 500 && White(one, new(202, 302, 286, 34)) > 9000);
        Edit(() => O().SetAttributeValue("Text", "https://www.exemplo.com.br/programa"), true); yield return ("trocar o texto troca o código", Program.Diff(one, Pic()) > 2000); foreach (var bad in new[] { "", "   ", new string('a', 3000) }) { Edit(() => O().SetAttributeValue("Text", bad), true); yield return ($"texto {(bad.Length > 9 ? "grande demais" : "vazio")} fica só o fundo e explica", Black(Pic(), all) == 0 && Said(QrCode.Advice(O()), bad.Length > 9 ? "Texto grande demais" : "Digite o link")); }
        Edit(() => O().SetAttributeValue("Text", "vmix.com"), true); Edit(() => O().SetAttributeValue(QrCode.Inner, "10"), true); var wide = Pic(); yield return ("margem interna maior encolhe só o código", Black(wide, all) is var d2 && d2 < dark * .7 && d2 > 1000 && White(wide, new(202, 302, 286, 60)) > 16000);
        Edit(() => { QrCode.Reset(O()); O().SetAttributeValue(QrCode.Outer, "40"); }, true); yield return ("margem externa deixa a borda vazia", White(Pic(), new(200, 300, 290, 38)) == 0 && White(Pic(), new(245, 345, 200, 20)) > 3000); Edit(() => { QrCode.Reset(O()); O().SetAttributeValue(QrCode.Radius, "40"); }, true); yield return ("cantos arredondados", White(Pic(), new(200, 300, 10, 10)) == 0 && White(Pic(), new(300, 302, 20, 20)) == 400);
        Edit(() => { QrCode.Reset(O()); O().SetAttributeValue(QrCode.Ink, "#FFFFFF00"); }, true); yield return ("avisa quando a cor atrapalha a leitura", Said(QrCode.Advice(O()), "bem mais escuro que")); Edit(() => { QrCode.Reset(O()); O().SetAttributeValue(QrCode.Inner, "0"); }, true); yield return ("e quando a margem é pequena", Said(QrCode.Advice(O()), "margem interna")); Edit(() => O().SetAttributeValue(QrCode.Outer, "9999"), true); yield return ("margem exagerada não quebra", Pic().Length > 0);
        Edit(() => { QrCode.Reset(O()); O().SetAttributeValue("Dimensions", "600,290,0"); O().SetAttributeValue(QrCode.Ink, "#FF102A6B"); O().SetAttributeValue(QrCode.Back, "#FFFFE9A8"); O().SetAttributeValue(QrCode.Inner, "6"); O().SetAttributeValue(QrCode.Outer, "10"); O().SetAttributeValue(QrCode.Radius, "36"); }, true); tabs.SelectedIndex = 0; Select(O()); UpdateLayout(); SnapWindow(Path.Combine(dir, "qr.png")); yield return ("com cor boa não reclama", Said(QrCode.Advice(O()), "Para trocar, digite e"));
        var file = Path.Combine(dir, "qr.faixa"); doc.SaveProject(file, Thumb()); yield return ("salva e reabre com a mesma aparência", Program.Diff(Pic(), new Renderer(TitleDoc.Load(file)).Png(null, 0)) == 0); var ex = doc.BuildExport().Descendants("QRCode").First(); yield return ("GTZIP sai só com o que o vMix conhece, e avisa", Str(ex, "Text") == "vmix.com" && !ex.ToString().Contains("Qr" + "I") && !ex.ToString().Contains("faixa") && doc.Losses().Any(x => x.Contains("QR Code")));
        var air = LiveTitle.Load("q", file); yield return ("o link aparece nos campos do ao vivo", air.Fields.Any(f => f.Kind == "Texto" && f.Value == "vmix.com")); string n = Str(O(), "Name"); using (var e = new LiveEngine()) { e.Add(air); e.In("q"); e.Grab(); var a = (byte[])e.Grab().Clone(); e.Set("q", n, "https://outro.link/ao-vivo"); e.Grab(); var b = e.Grab(); int moved = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i] - b[i]) > 60) moved++; yield return ($"trocar o link ao vivo troca o código no ar ({moved} pontos)", moved > 2000); }
        Edit(() => QrCode.Reset(O()), true); yield return ("no padrão, a exportação não avisa nada do QR", !doc.Losses().Any(x => x.Contains("QR Code"))); dirty = false;
    }

    /// <summary>Faixa.exe --qr pasta: grava códigos de todos os tamanhos e níveis, e títulos com QR, para outro programa ler.</summary>
    public static void QrSamples(string dir)
    {
        Directory.CreateDirectory(dir); var list = new List<string>();
        void Save(string name, string text, XElement o, double w, double h) { var root = new XElement("Composition", new XAttribute("Width", F(w)), new XAttribute("Height", F(h)), o); File.WriteAllBytes(Path.Combine(dir, name + ".png"), new Renderer(new TitleDoc { Root = root }).Png(null, 0)); list.Add(name + "\t" + text); }
        XElement Qr(string text, double x, double y, double size, params (string, string)[] look) { var o = new XElement("QRCode", new XAttribute("Name", "Q"), new XAttribute("Dimensions", $"{F(size)},{F(size)},0"), new XAttribute("Location", $"{F(x)},{F(y)},0"), new XAttribute("Text", text)); foreach (var (a, v) in look) o.SetAttributeValue(a, v); return o; }
        int k = 0; foreach (var t in new[] { "vmix.com", "https://www.youtube.com/watch?v=abc123&t=10s", "Atenção: programação às 21h", "00020126580014BR.GOV.BCB.PIX0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Teste6008SANTOS62070503***6304ABCD", new string('x', 900) })
        { k++; Save($"titulo{k}", t, Qr(t, 40.3, 25.7, k == 5 ? 900 : 300), k == 5 ? 1000 : 400, k == 5 ? 1000 : 400); if (k < 5) { Save($"cores{k}", t, Qr(t, 20, 20, 400, (QrCode.Inner, "8"), (QrCode.Outer, "12"), (QrCode.Radius, "50"), (QrCode.Ink, "#FF102A6B"), (QrCode.Back, "#FFFFE9A8")), 440, 440); } }
        var rnd = new Random(7); string full = ""; // cheio: cada tamanho com o texto que de fato leva a ele
        for (int v = 1; v <= 40; v++) for (int l = -1; l < 4; l++) { var text = "V" + v + "N" + l; if (l < 0) { while (QrCode.Encode(full + "abcdefgh") is var next && next != null && next.GetLength(0) <= v * 4 + 17) full += string.Concat(Enumerable.Range(0, 8).Select(_ => "abcdefghijkmnpqrstuvwxyz0123456789/.-_?=&"[rnd.Next(41)])); text = full; } var m = QrCode.Encode(text, l < 0 ? 1 : v, l); if (l < 0 && m.GetLength(0) != v * 4 + 17) throw new Exception("tamanho " + v); int n = m.GetLength(0), z = 3; var px = new byte[(n + 8) * z * (n + 8) * z]; int w = (n + 8) * z; for (int y = 0; y < w; y++) for (int x = 0; x < w; x++) { int r = y / z - 4, c = x / z - 4; px[y * w + x] = (byte)(r >= 0 && c >= 0 && r < n && c < n && m[r, c] ? 0 : 255); } var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(w, w, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, px, w))); using var f = File.Create(Path.Combine(dir, $"v{v}n{l}.png")); e.Save(f); list.Add($"v{v}n{l}\t{text}"); }
        File.WriteAllLines(Path.Combine(dir, "lista.txt"), list);
    }
}