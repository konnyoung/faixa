using System.IO;
using System.Windows;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Animações prontas no gráfico de valor e velocidade.</summary>
    public IEnumerable<(string Name, bool Ok)> GraphBarTest(string dir)
    {
        const string In = "TransitionIn", Out = "TransitionOut"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); bool Is(double a, double b, double tol = .011) => Math.Abs(a - b) <= tol; XElement A(int i = 0) => ReadyOf(sel).ElementAt(i); XElement L() => TextAnim.Of(sel, storyboard);
        void To(int seg, int side, double t, double v) { var g = graph.TestGrip(seg, side); graph.TestDrag(g, graph.TestSpot(t, v) - g); }
        tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); foreach (var x in doc.AllObjects().ToList()) foreach (var b in new[] { In, Out }) foreach (var q in KeyProps) SetTrack(x, b, q.Id, new()); foreach (var b in new[] { In, Out }) foreach (var a in Anims(doc.Root, b).ToList()) a.Remove();
        O("Nome").SetAttributeValue("Text", "OLHA AQUI GENTE"); Select(O("Painel")); Seek(0); graphProp = null; ShowGraph(true); UpdateLayout(); yield return ("sem nenhuma animação, o gráfico fica vazio", graph.Prop == null);

        // ---- prontas
        AddAnim("Fade"); Edit(() => { PutSpan(sel, A(), .2, 1); SetEase(A(), "Linear"); }); UpdateLayout(); yield return ("a pronta aparece no gráfico ao ser adicionada", graph.Prop == "Bar0" && (graph.TestDot(0) - graph.TestSpot(.2, 0)).Length < 1 && (graph.TestDot(1) - graph.TestSpot(1.2, 100)).Length < 1);
        int un = undo.Count; graph.TestDrag(graph.TestDot(1), graph.TestSpot(1.5, 100) - graph.TestDot(1)); yield return ("arrastar o fim muda a duração num só desfazer", Is(SpanOf(sel, A()).Len, 1.3) && Is(SpanOf(sel, A()).At, .2) && undo.Count == un + 1); graph.TestDrag(graph.TestDot(0), graph.TestSpot(.5, 40) - graph.TestDot(0)); yield return ("arrastar o começo mantém o fim", Is(SpanOf(sel, A()).At, .5) && Is(SpanOf(sel, A()).Len, 1)); Undo(); Undo(); Select(O("Painel")); yield return ("depois de desfazer, continua na mesma animação", graph.Prop == "Bar0" && Is(SpanOf(sel, A()).Len, 1));
        var flat = ren.Png(In, .45); To(1, 0, .8, 0); To(1, 1, .7, 100); var c = Curve(EaseOf(A())); yield return ($"as alças mudam a curva ({EaseOf(A())})", c != null && Is(c[0], .6, .02) && Is(c[1], 0, .02) && Is(c[2], .5, .02) && Is(c[3], 1, .02)); yield return ("e o que aparece na tela segue a curva", Program.Diff(flat, ren.Png(In, .45)) > 500);
        yield return ("a curva do vMix mais parecida vai junto, e o GTZIP sai limpo", Str(A(), "Interpolation") == "CubicEasingInOut" && !doc.BuildExport().ToString().Contains("faixa") && Str(Anims(doc.BuildExport(), In).First(a => a.Name == "Fade"), "Interpolation") == "CubicEasingInOut" && doc.Losses().Any(x => Said(x, "curva personalizada da animação pronta")));
        SnapWindow(Path.Combine(dir, "grafico-pronta.png")); GraphKind(true); To(1, 0, .5, 0); graph.TestDrag(graph.TestGrip(1, 0), new(0, -60)); yield return ("na velocidade também se edita", Curve(EaseOf(A()))[1] > .05); GraphKind(false);
        Edit(() => SetEase(A(), "0.3,-0.6,0.5,1.6")); bool alive = true; foreach (var kind in new[] { "Zoom", "ZoomFade", "Bounce", "Expand", "Reveal", "Rotate", "Fly", "Fade" }) { Edit(() => A().Name = kind); UpdateLayout(); for (double t = 0; t < 1.4; t += .1) alive &= ren.Png(In, t) != null; alive &= graph.TestDot(0) != graph.TestDot(1); } yield return ("curva que passa do ponto funciona em todas", alive);
        Edit(() => A().Name = "Rotate"); yield return ("Rotate mostra graus", (graph.TestDot(0) - graph.TestSpot(.2, 360)).Length < 1 && (graph.TestDot(1) - graph.TestSpot(1.2, 0)).Length < 1); foreach (var kind in new[] { "Hidden", "RotateContinuous" }) { Edit(() => A().Name = kind); SnapWindow(Path.Combine(dir, "x.png")); graph.TestDouble(new(200, 120)); } yield return ("as que não têm curva não dão erro", graph.Prop == "Bar0");
        Edit(() => { A().Name = "Fade"; SetEase(A(), "CubicEasingIn"); }); yield return ("escolher uma curva da lista tira a personalizada", A().Attribute(Ed + "Ease") == null && Str(A(), "Interpolation") == "CubicEasingIn"); AddAnim("Zoom"); yield return ("com duas, o gráfico mostra a selecionada", graph.Prop == "Bar1"); line.TestPick(A(), sel); yield return ("e troca ao escolher a outra", graph.Prop == "Bar0");
        PutKey(sel, In, "Pos", 0, -50, 0); PutKey(sel, In, "Pos", 1, 0, 0); Changed(true, true); line.TestLabel(sel, "Pos", "name"); yield return ("clicar na propriedade mostra os keyframes dela", graph.Prop == "Pos"); line.TestLabel(sel, "Bar0", "name"); yield return ("e clicar na linha da pronta volta para ela", graph.Prop == "Bar0" && BarTitle("Bar0").Contains("keyframes"));

        // ---- letras
        Select(O("Nome")); AddLetters(() => TextAnim.SetQuick(sel, In, "Fade")); UpdateLayout(); yield return ("letras: a primeira na frente e as outras atrás", graph.Prop == TextBar && graph.TestEchoes == 12 && (graph.TestDot(1) - graph.TestSpot(.3, 100)).Length < 1); graph.TestDrag(graph.TestDot(1), graph.TestSpot(.6, 100) - graph.TestDot(1)); yield return ("puxar o fim muda a duração de cada letra", Is(Num(L(), "Dur"), .6) && Num(L(), "Start") == 0);
        var soft = ren.Png(In, .4); To(1, 0, .4, 0); yield return ("a curva das letras se edita e muda a tela", Curve(Str(L(), "Ease")) is { } e && Is(e[0], .667, .02) && Is(e[1], 0, .02) && Program.Diff(soft, ren.Png(In, .4)) > 200); SnapWindow(Path.Combine(dir, "grafico-letras.png")); GraphKind(true); SnapWindow(Path.Combine(dir, "velocidade-letras.png")); GraphKind(false);
        Edit(() => L().SetAttributeValue("Order", "Center")); graph.TestDrag(graph.TestDot(0), graph.TestSpot(.3, 0) - graph.TestDot(0)); yield return ("em outra ordem, o ponto continua no lugar certo", (graph.TestDot(0) - graph.TestSpot(.3, 0)).Length < 2); Edit(() => L().SetAttributeValue("Fx", "Type")); SnapWindow(Path.Combine(dir, "x.png")); graph.TestDouble(new(200, 120)); yield return ("sem fade, explica que não há curva", graph.Prop == TextBar && Said(NoCurve(L()), "Sem fade")); Edit(() => L().SetAttributeValue("Fx", "Fade"));
        ShowGraph(false); line.TestLabel(sel, TextBar, "options"); Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); Shoot(barPop, Path.Combine(dir, "opcoes-curva.png")); SeeGraph(L()); Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); yield return ("Editar no gráfico abre na animação", graphOn && barPop == null && graph.Prop == TextBar);

        // ---- saída e arquivo
        sbBox.SelectedIndex = 1; AddLetters(() => TextAnim.SetQuick(sel, Out, "Fade")); UpdateLayout(); yield return ("na saída a curva desce", graph.TestDot(0).Y < graph.TestDot(1).Y); Select(O("Painel")); AddAnim("Fade"); Edit(() => { PutSpan(sel, A(), 0, 1); SetEase(A(), "0.8,0,0.9,0.4"); }); yield return ("e a pronta também", graph.Prop == "Bar0" && graph.TestDot(0).Y < graph.TestDot(1).Y);
        var file = Path.Combine(dir, "curvas.faixa"); doc.SaveProject(file, Thumb()); var back = LiveTitle.Load("c", file).Doc; yield return ("salva a curva e vai ao ar igual", Anims(back.Root, Out).Any(a => EaseOf(a) == "0.8,0,0.9,0.4") && Program.Diff(ren.Png(Out, .5), new Renderer(back).Png(Out, .5)) == 0); ShowGraph(false); graphProp = null; sbBox.SelectedIndex = 0; tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
}