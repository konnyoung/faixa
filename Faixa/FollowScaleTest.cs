using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Seguir o tamanho com uma camada que a animação estica.</summary>
    public IEnumerable<(string Name, bool Ok)> FollowScaleTest(string dir)
    {
        const string In = "TransitionIn", Out = "TransitionOut"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        (double L, double R) Vis(string n, string b = null, double t = 0) { var o = O(n); var k = PoseAt(o, b, t); var c = Renderer.Place(o, k, b).Center; double w = Renderer.Shown(o, b, t).Width * k.SX; return (c.X - w / 2, c.X + w / 2); } bool Is(double a, double b, double tol = .6) => Math.Abs(a - b) <= tol; Button Fix() => All<Button>(this).FirstOrDefault(x => x.Content as string == Tr("Corrigir o tamanho"));
        void Fresh(double still = 0, double anchor = 0) // barra de 1 ponto esticada pela animação, como se desenha no After
        {
            SetDoc(TitleDoc.New(), null); foreach (var o in doc.AllObjects().ToList()) foreach (var b in new[] { In, Out }) foreach (var q in KeyProps) SetTrack(o, b, q.Id, new()); foreach (var a in Anims(doc.Root, Out).ToList()) a.Remove(); var p = O("Painel"); Prop(p, "Effects")?.Remove(); O("Nome").SetAttributeValue("TextWordWrapping", "NoWrap"); O("Nome").SetAttributeValue("Text", "EDUARDO FORTUNATO");
            p.SetAttributeValue("Dimensions", "1,130,0"); p.SetAttributeValue("Location", "144,850,0"); SetAnchor(p, anchor, .5); if (still > 0) p.SetAttributeValue(StillOf("Scale"), $"{F(still)},1"); else { SetTrack(p, In, "Scale", new() { new(.2, 0, 1, "Suave"), new(.6, 30.39, 1, "0.02,0.001,0.434,1") }); SetTrack(p, Out, "Scale", new() { new(0, 30.39, 1, "Linear"), new(.5, 0, 1, "Linear") }); } Select(p); Changed(true, true);
        }
        void Right(string n, out double a, out double b) { var r = Follow.Area(O("Nome")); (a, b) = Vis(n); a = r.Left - a; b -= r.Right; }

        tabs.SelectedIndex = 1; foreach (var (still, anchor, name) in new[] { (0.0, 0.0, "com keyframes"), (0, 1, "com keyframes e âncora na direita"), (30.39, .5, "com escala fixa") })
        {
            Fresh(still, anchor); double left = Vis("Painel").L; Edit(() => Follow.Add(O("Painel"), O("Nome")), true); Right("Painel", out var a, out var b); yield return ($"tarja fina {name} fica do tamanho do texto ({Vis("Painel").R - Vis("Painel").L:0} de largura)", Is(a, b) && a is >= 0 and <= 200 && PoseAt(O("Painel"), null, 0).SX == 1);
        }
        Fresh(); var was = Enumerable.Range(0, 8).Select(i => PoseAt(O("Painel"), In, i / 10.0).SX / 30.39).ToList(); Edit(() => Follow.Add(O("Painel"), O("Nome")), true); yield return ("a animação continua a mesma, em proporção", was.Select((x, i) => Is(PoseAt(O("Painel"), In, i / 10.0).SX, x, .002)).All(x => x) && Is(PoseAt(O("Painel"), Out, .25).SX, .5, .002) && Is(Vis("Painel", In, .4).L, Vis("Painel").L));
        double w0 = Vis("Painel").R; O("Nome").SetAttributeValue("Text", "Ana"); Changed(true, true); Right("Painel", out var a1, out var b1); yield return ("e acompanha quando o texto muda", Vis("Painel").R < w0 - 100 && Is(a1, b1)); var ex = doc.BuildExport(); int df = Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = ex, Resources = doc.Resources }).Png(null, 0)); yield return ($"GTZIP sai do mesmo tamanho (pontos diferentes: {df})", df < 300 && Anims(ex, In).Any(x => x.Name == "Expand"));
        Undo(); Fresh(); var full = ren.Png(null, 0); Edit(() => Follow.Settle(O("Painel"), true, true, true)); yield return ("passar o tamanho para a caixa não muda a imagem", Program.Diff(full, ren.Png(null, 0)) == 0 && Is(Renderer.Box(O("Painel")).Width, 30.39, .01)); Undo();
        Fresh(); Edit(() => Follow.Add(O("Painel"), O("Nome")), true); Undo(); yield return ("desfazer volta a tarja fina e a escala", Renderer.Box(O("Painel")).Width == 1 && PoseAt(O("Painel"), null, 0).SX == 30.39 && Follow.Target(O("Painel")) == null);
        Fresh(); Edit(() => { Follow.Add(O("Painel"), O("Nome")); Follow.SetMode(O("Painel"), Follow.H, "None"); }, true); O("Painel").SetAttributeValue(StillOf("Scale"), "4,1"); Edit(() => Follow.SetMode(O("Painel"), Follow.H, "Size"), true); Right("Painel", out var a2, out var b2); yield return ("trocar o modo para mesma largura também corrige", Is(a2, b2));

        // ---- arquivo que já veio com a escala multiplicando
        Fresh(); var bad = O("Painel"); bad.SetAttributeValue(Follow.Of, "Nome"); bad.SetAttributeValue(Follow.H, "Size"); bad.SetAttributeValue(Follow.Pad, "20,0,20,0"); Changed(true, true); BuildProps(); UpdateLayout(); var btn = Fix(); double huge = Vis("Painel").R - Vis("Painel").L; SnapWindow(Path.Combine(dir, "gigante.png")); btn?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); UpdateLayout(); Right("Painel", out var a3, out var b3); yield return ($"arquivo já gigante ({huge:0}) tem aviso e botão que corrige", btn != null && huge > 5000 && Is(a3, 20) && Is(b3, 20) && Fix() == null); Undo(); yield return ("e o botão se desfaz", Vis("Painel").R - Vis("Painel").L > 5000);
        SetDoc(TitleDoc.New(), null); Edit(() => Follow.Start(O("Painel"), O("Nome")), true); Select(O("Painel")); UpdateLayout(); yield return ("tarja normal não mostra aviso", Fix() == null); tabs.SelectedIndex = 0; dirty = false;
    }
}