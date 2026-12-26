using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Texto com a hora do computador.</summary>
    public IEnumerable<(string Name, bool Ok)> NowTest(string dir)
    {
        XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); void Pump(double sec) { var end = DateTime.Now.AddSeconds(sec); do { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } while (DateTime.Now < end); }
        var day = new DateTime(2026, 12, 22, 7, 5, 9); yield return ("formatos em português", NowText.Formats.Select(f => NowText.Say(f, day)).SequenceEqual(En ? new[] { "07:05:09", "07:05", "7:05", "7:05 AM", "12/22/2026", "22/12/2026", "Tuesday, December 22", "December 22, 2026" } : new[] { "07:05:09", "07:05", "7:05", "7h05", "22/12/2026", "terça-feira, 22 de dezembro", "22 de dezembro de 2026" }));
        bool Now(string t) => Enumerable.Range(-2, 4).Any(i => DateTime.Now.AddSeconds(i).ToString("HH:mm:ss") == t);

        // ---- editor
        SetDoc(new TitleDoc { Root = new XElement("Composition", new XAttribute("Width", "1920"), new XAttribute("Height", "1080")) }, null); tabs.SelectedIndex = 0; AddObject("Clock"); var o = sel; yield return ("a ferramenta cria um texto com a hora", o.Name == "TextBlock" && NowText.On(o) && Now(Str(o, "Text")));
        o.SetAttributeValue("Location", "400,300,0"); o.SetAttributeValue("Dimensions", "700,120,0"); dirty = false; int steps = undo.Count; string a = Str(o, "Text"); Pump(1.3); yield return ($"anda sozinho no palco, sem sujar o arquivo nem o desfazer ({a} para {Str(o, "Text")})", Str(o, "Text") != a && Now(Str(o, "Text")) && !dirty && undo.Count == steps);
        yield return ("dois cliques não abrem a edição e explicam", !stage.EditText(o) && stage.Editing == null && Said(hint, "mostra a hora sozinho")); hint = null;
        Edit(() => o.SetAttributeValue(NowText.Shift, "3600")); NowText.Write(doc.Root, day); yield return ("acerto soma segundos", Str(o, "Text") == "08:05:09"); Edit(() => o.SetAttributeValue(NowText.Shift, null)); Edit(() => o.SetAttributeValue(NowText.Format, null), true); a = Str(o, "Text"); Pump(1.2); yield return ("desligar deixa um texto comum", Str(o, "Text") == a && stage.EditText(o)); stage.EndText(); Undo(); o = sel; yield return ("desfazer religa", NowText.On(o));

        // ---- largura fixa: fonte com números de larguras diferentes
        foreach (var font in new[] { "Georgia", "Futura Hv BT", "Segoe UI" })
        {
            o.SetAttributeValue("FontFamily", font); o.SetAttributeValue("FontSize", "85"); o.SetAttributeValue("TextWordWrapping", "NoWrap"); o.SetAttributeValue("TextAlign", "Center"); (double W, byte[] Png) At(string t) { o.SetAttributeValue("Text", t); return (Follow.Area(o).Width, ren.Png(null, 0)); }
            var x = At("11:11:11"); var y = At("20:48:36"); var z = At("11:11:11"); // os dois-pontos ficam no mesmo lugar: compara só as colunas deles
            var ft = Renderer.LayOf(o, null); var colon = ft.Text.BuildHighlightGeometry(new Point(ft.X, ft.Y), 2, 1).Bounds; var strip = new Rect(400 + Math.Floor(colon.X) + 1, 300, Math.Max(2, Math.Floor(colon.Width) - 2), 120); int Ink(byte[] png) => Program.Count(png, strip, c => c.A > 128);
            yield return ($"{font}: a hora não balança quando os números mudam", x.W == y.W && Ink(x.Png) > 20 && Math.Abs(Ink(x.Png) - Ink(y.Png)) < 12 && Program.Diff(x.Png, z.Png) == 0 && Program.Diff(x.Png, y.Png) > 500);
        }
        var plain = new XElement(o); plain.SetAttributeValue(NowText.Format, null); byte[] Alone(XElement e) => new Renderer(new TitleDoc { Root = new XElement("Composition", new XAttribute("Width", "1920"), new XAttribute("Height", "1080"), e) }).Png(null, 0); o.SetAttributeValue("Text", "20:48:36"); plain.SetAttributeValue("Text", "20:48:36"); o.SetAttributeValue("FontFamily", "Segoe UI"); plain.SetAttributeValue("FontFamily", "Segoe UI"); int off = Program.Diff(Alone(new XElement(o)), Alone(plain)); yield return ($"em fonte de números iguais, sai como o texto comum ({off} pontos)", off < 400);
        TextAnim.SetQuick(o, "TransitionIn", "Fade"); double end = TextAnim.End(o, "TransitionIn"); int jump = Program.Diff(ren.Png("TransitionIn", end - .0001), ren.Png("TransitionIn", end + .01)); yield return ($"letra por letra mostra os números certos e não pula no fim ({jump} pontos)", jump < 80); o.SetAttributeValue("TextAnim", null);
        beat.Stop(); o.SetAttributeValue("Text", "10:45:16"); UpdateLayout(); BuildProps(); SnapWindow(Path.Combine(dir, "hora.png")); beat.Start(); yield return ("a exportação avisa que no GTZIP a hora fica parada", doc.Losses().Any(x => Said(x, "hora fica parada")) && !doc.BuildExport().ToString().Contains("faixa")); beat.Stop();

        // ---- no ar
        SetDoc(TitleDoc.New(), null); foreach (var x in doc.AllObjects().ToList()) foreach (var b in new[] { "TransitionIn", "TransitionOut" }) foreach (var k in KeyProps) SetTrack(x, b, k.Id, new()); O("Nome").SetAttributeValue(NowText.Format, "HH:mm:ss"); O("Nome").SetAttributeValue("TextWordWrapping", "NoWrap"); O("Nome").SetAttributeValue("Text", "00:00:00"); Follow.Start(O("Painel"), O("Nome")); var file = Path.Combine(dir, "hora.faixa"); doc.SaveProject(file, Thumb()); var air = LiveTitle.Load("h", file);
        yield return ("a hora não aparece entre os campos para digitar", !air.Fields.Any(f => f.Name == "Nome") && air.Fields.Any(f => f.Name == "Cargo"));
        using (var e = new LiveEngine())
        {
            string err = null; e.Error += x => err = x; e.Add(air); e.In("h"); Thread.Sleep(500); var turns = new List<double>(); byte[] was = null; var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < 3.3) { var f = e.Grab(); var at = DateTime.Now; int n = 0; if (was != null) for (int i = (860 * 1920 + 150) * 4; i < 950 * 1920 * 4 && n < 30; i += 4) if (Math.Abs(f[i] - was[i]) > 60) n++; if (n >= 30) turns.Add(at.Millisecond > 500 ? at.Millisecond - 1000 : at.Millisecond); was = (byte[])f.Clone(); }
            yield return ($"no ar, vira a cada segundo junto com o computador (diferença de {string.Join(", ", turns.Select(x => x.ToString("0")))} ms)", turns.Count is 3 or 4 && turns.All(x => Math.Abs(x) < 90) && err == null && Now(Str(air.Doc.AllObjects().First(x => Str(x, "Name") == "Nome"), "Text")));
            e.Set("h", "Nome", "texto"); Thread.Sleep(120); yield return ("um controle do painel não apaga a hora", Now(Str(air.Doc.AllObjects().First(x => Str(x, "Name") == "Nome"), "Text"))); e.Out("h"); Thread.Sleep(600); var still = air.Doc; Thread.Sleep(1200); yield return ("fora do ar não trabalha à toa", ReferenceEquals(still, air.Doc)); e.SetCue("h"); Thread.Sleep(1300); yield return ("na prévia a hora também anda", !ReferenceEquals(still, air.Doc)); var old = air.Doc; e.In("h"); Thread.Sleep(80); yield return ("volta ao ar já com a hora certa", Now(Str(air.Doc.AllObjects().First(x => Str(x, "Name") == "Nome"), "Text")));
        }
        beat.Start(); dirty = false;
    }
}