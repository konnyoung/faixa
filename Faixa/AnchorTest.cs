using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Âncora separada para a entrada e para a saída.</summary>
    public IEnumerable<(string Name, bool Ok)> AnchorPairTest(string dir)
    {
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        const string In = "TransitionIn", Out = "TransitionOut"; bool Near(Point a, Point b, double tol = .4) => (a - b).Length < tol; bool Is(XElement o, string b, double x, double y) => (AnchorOf(o, b) - new Point(x, y)).Length < .001;
        XElement New(string name = "Marca") { SetDoc(TitleDoc.New(), null); var o = doc.AllObjects().First(x => Str(x, "Name") == name); foreach (var q in doc.AllObjects().ToList()) if (q != o) q.Remove(); foreach (var b in new[] { In, Out }) foreach (var p in KeyProps) SetTrack(o, b, p.Id, new()); foreach (var a in Anims(doc.Root, Out).ToList()) a.Remove(); o.SetAttributeValue("Location", "400,300,0"); o.SetAttributeValue("Dimensions", "600,200,0"); Select(o); return o; }
        void Go(int i) => sbBox.SelectedIndex = i; void Keys(XElement o, string b, string p, double a0, double b0, double a1, double b1) => SetTrack(o, b, p, new() { new(0, a0, b0, "Linear"), new(1, a1, b1, "Linear") });
        tabs.SelectedIndex = 3; Go(0); var o = New(); Keys(o, In, "Scale", 0, 1, 1, 1); Keys(o, Out, "Scale", 1, 1, 0, 1); var still = ren.Png(null, 0); UpdateLayout();
        yield return ("âncora da entrada não mexe na da saída", line.TestType("Anchor", 0, "0") && Is(o, In, 0, .5) && Is(o, Out, .5, .5)); Go(1); UpdateLayout(); yield return ("a linha de baixo mostra a da etapa aberta", ValueOf(o, "Anchor", 0) == 50);
        Seek(0); stage.Refresh(); var b0 = stage.TestBox; stage.TestDrag("anchor", new(b0.Width / 2 - 3, 2)); yield return ("arrastar a mira na saída muda só a dela", Is(o, Out, 1, .5) && Is(o, In, 0, .5) && Program.Diff(still, ren.Png(null, 0)) == 0 && Program.Diff(still, ren.Png(Out, 0)) == 0);
        Seek(.5); var half = stage.TestBox; Go(0); Seek(.5); var into = stage.TestBox; yield return ("entra crescendo da esquerda e sai fechando na direita", Math.Abs(half.Right - b0.Right) < .4 && Math.Abs(half.Width - b0.Width / 2) < .4 && Math.Abs(into.Left - b0.Left) < .4 && Math.Abs(into.Width - b0.Width / 2) < .4);
        var ex = doc.BuildExport(); yield return ("no GTZIP, cada etapa sai com o seu lado", Str(Anims(ex, In).Single(), "Direction", "Left") == "Left" && Str(Anims(ex, Out).Single(), "Direction", "Left") == "Right" && Anims(ex, Out).Single().Name == "Expand" && !ex.ToString().Contains("faixa"));
        var file = Path.Combine(dir, "ancora.faixa"); doc.SaveProject(file, Thumb()); yield return ("salva, reabre e vai ao ar igual", Program.Diff(ren.Png(Out, .5), new Renderer(LiveTitle.Load("a", file).Doc).Png(Out, .5)) == 0);
        Go(1); Seek(.4); UpdateLayout(); BuildProps(); stage.Refresh(); SnapWindow(Path.Combine(dir, "ancora.png"));

        // ---- título que fica no ar escalado, girado e revelado em parte
        foreach (var name in new[] { "Marca", "Nome" })
        {
            Go(0); o = New(name); o.SetAttributeValue(Fit, null); SetBaseRot(o, 12); Keys(o, In, "Rot", 0, 0, 25, 0); Keys(o, In, "Scale", 0, 0, .7, 1.3); Keys(o, In, "Size", 0, 1, .6, .8); Keys(o, In, "Pos", -90, 0, 40, 15); SetAnchor(o, 0, 1); still = ren.Png(null, 0); bool ok = true, kept = true;
            foreach (var (x, y) in new[] { (1.0, 0.0), (.5, .5), (.2, .9), (0, 1) }) { SetAnchor(o, x, y, Out); ok &= Program.Diff(still, ren.Png(Out, 0)) < 40; kept &= Program.Diff(still, ren.Png(null, 0)) == 0; } yield return ($"{name}: a saída começa na pose em que a entrada terminou, com qualquer âncora", ok && kept);
            SetAnchor(o, 1, 0, Out); Keys(o, Out, "Rot", 25, 0, 80, 0); Keys(o, Out, "Scale", .7, 1.3, .2, .4); Keys(o, Out, "Size", .6, .8, .3, .1); Go(1); Seek(0); var at = stage.TestAnchor; bool fix = true; foreach (var t in new[] { .3, .6, 1 }) { Seek(t); fix &= Near(at, stage.TestAnchor); } yield return ($"{name}: na saída, tudo gira e encolhe em torno da mira dela", fix);
            Seek(.5); double worst = 0; foreach (var (dx, dy) in new[] { (-41.0, 48.0), (130, -20), (-7, -90), (55, 61) }) { SetAnchor(o, 1, 0, Out); var p0 = Renderer.Place(o, PoseNow(o), Out).Anchor; var to = p0 + new Vector(dx, dy); var a = AnchorFor(o, to).Value; SetAnchor(o, a.X, a.Y, Out); worst = Math.Max(worst, (Renderer.Place(o, PoseNow(o), Out).Anchor - to).Length); } yield return ($"{name}: a mira cai onde o mouse pede no meio da saída (maior erro {worst:0.000})", worst < .1);
            SetAnchor(o, 1, 0, Out); Seek(.1); PickTool("Anchor"); var want = stage.TestAnchor + new Vector(-23, 31); stage.TestDrag("anchor", new(-23, 31)); PickTool(null); var got = AnchorOf(o, Out); bool snapped = new[] { got.X, got.Y }.Any(v => v is 0 or .5 or 1); double miss = (want - stage.TestAnchor).Length; yield return ($"{name}: arrastar a mira acompanha o mouse, com o ímã de 8 px (erro {miss:0.0}, ficou em {got})", miss < (snapped ? 11.5 : .8) && Program.Diff(still, ren.Png(null, 0)) == 0 && Is(o, In, 0, 1));
        }

        // ---- sem keyframes, mexendo pela saída
        Go(0); o = New(); SetAnchor(o, 0, 0, In); SetAnchor(o, 1, 1, Out); Go(1); Seek(0); stage.Refresh(); var pin = stage.TestAnchor; stage.TestDrag("W", new(-50, 0)); yield return ("escala fixa pela saída parte da âncora dela", Near(pin, stage.TestAnchor) && PoseNow(o).SX > 1.02); stage.TestDrag("rot", new(60, 30)); yield return ("rotação fixa também", Near(pin, stage.TestAnchor) && Math.Abs(BaseRot(o)) > 1);
        Go(0); o = New(); AddObject("Layer"); o = sel; o.SetAttributeValue("Location", "300,300,0"); o.SetAttributeValue("Dimensions", "600,300,0"); SetAnchor(o, 0, 0, In); SetAnchor(o, 1, 1, Out); Go(1); Seek(0); stage.Refresh(); pin = stage.TestAnchor; Edit(() => PutValue("Rot", 0, 20, PoseNow(o))); stage.Refresh(); yield return ("camada gira pela âncora da saída", Near(pin, stage.TestAnchor) && Math.Abs(PoseNow(o).Rot - 20) < .01);

        // ---- arquivos antigos, fora das animações, copiar e desfazer
        Go(0); o = New(); o.SetAttributeValue(AnchorName, "0,1"); Keys(o, Out, "Scale", 1, 1, 0, 0); yield return ("arquivo antigo continua com uma âncora só para as duas", Is(o, Out, 0, 1)); tabs.SelectedIndex = 1; SetAnchor(o, .3, .3, AnchorBoard); yield return ("fora das animações, a âncora vale para as duas", Is(o, Out, .3, .3) && o.Attribute(AnchorOut) == null); tabs.SelectedIndex = 3;
        Edit(() => SetAnchor(sel, 1, 1, Out), true); SetAnchor(sel, .1, .1); yield return ("mas não apaga a da saída já separada", Is(sel, Out, 1, 1) && Is(sel, In, .1, .1)); Button Copy() => All<Button>(this).FirstOrDefault(x => x.Content is string c && (Said(c, "Usar na") || Said(c, "Igual à"))); BuildProps(); UpdateLayout(); var btn = Copy(); bool there = btn?.Content as string == TrF($"Usar na {Tr("saída")}") && btn.IsEnabled; btn?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); UpdateLayout(); yield return ("botão copia o ponto para a outra etapa", there && Is(sel, Out, .1, .1) && Copy()?.IsEnabled == false); Undo(); yield return ("desfazer separa de novo", Is(sel, Out, 1, 1) && Is(sel, In, .1, .1));
        tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
}