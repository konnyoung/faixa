using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Arrastar o cursor, os pontos e as barras com o gráfico aberto não pode pesar.</summary>
    public IEnumerable<(string Name, bool Ok)> SpeedTest(string dir)
    {
        const string In = "TransitionIn"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); O("Nome").SetAttributeValue("Text", "OLHA AQUI GENTE, TÁ ACABANDO O PRAZO"); O("Cargo").SetAttributeValue("Text", "Cargo ou assunto da entrevista de hoje no jornal");
        Select(O("Cargo")); AddLetters(() => TextAnim.SetQuick(sel, In, "Fade")); Select(O("Nome")); AddLetters(() => TextAnim.SetQuick(sel, In, "Fade")); UpdateLayout(); double t = 0, worst = 0;
        double Ms(Action a) { for (int i = 0; i < 3; i++) a(); var all = Enumerable.Range(0, 15).Select(_ => { var w = Stopwatch.StartNew(); a(); return w.Elapsed.TotalMilliseconds; }).OrderBy(x => x).ToArray(); return all[7]; } void Step() { t = (t + .05) % 1.5; Seek(t); UpdateLayout(); }
        string One(string n) { double all = Ms(Step), g = Ms(() => { graph.InvalidateVisual(); graph.UpdateLayout(); }); worst = Math.Max(worst, g); string d = ""; if (graphOn && graph.Prop != null) { graph.TestHold(graph.TestDot(1), new(1, 0)); double k = 0; double drag = Ms(() => { graph.TestMore(new(5 + k++ % 9, 0)); UpdateLayout(); }); graph.TestDrop(); worst = Math.Max(worst, drag / 3); d = $", ponto {drag:0.0}"; } return $" | {n}: cursor {all:0.0}, gráfico {g:0.0}{d}"; }
        string r = ""; ShowGraph(true); r += One("letras"); GraphKind(true); r += One("velocidade"); GraphKind(false); Select(O("Painel")); AddAnim("Fade"); r += One("fade");
        SetDoc(TitleDoc.New(), null); Select(O("Nome")); AddLetters(() => TextAnim.SetQuick(sel, In, "Fade")); UpdateLayout(); int n0 = graph.TestEchoes; Edit(() => sel.SetAttributeValue("Text", "ABCDE")); bool fresh = graph.TestEchoes == 4 && n0 != 4; Edit(() => TextAnim.Of(sel, In).SetAttributeValue("By", "Word")); fresh &= graph.TestEchoes == 0;
        ShowGraph(false); graphProp = null; tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false; yield return ($"o gráfico não pesa ao arrastar{r}", worst < 25); yield return ("trocar o texto ou o tipo refaz a conta das letras", fresh);
    }
}