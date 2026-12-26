using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Quem segue acompanha também a escala e a posição em que o alvo termina.</summary>
    public IEnumerable<(string Name, bool Ok)> FollowPoseTest(string dir)
    {
        const string In = "TransitionIn", Out = "TransitionOut"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); bool Is(double a, double b, double tol = .6) => Math.Abs(a - b) <= tol; Rect Bx(string n) => Renderer.Box(O(n));
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c))); bool Says(string s) => All<TextBlock>(this).Any(x => Said(x.Text, s));
        Rect Ink(string n, string b, double t) { var keep = doc.AllObjects().Where(x => Str(x, "Name") != n).ToList(); foreach (var x in keep) x.SetAttributeValue("Opacity", "0"); var png = ren.Png(b, t); foreach (var x in keep) x.SetAttributeValue("Opacity", null); var (l, r) = Program.InkX(png, 600 / 1080.0, 1); return new Rect(l, 0, Math.Max(0, r + 1 - l), 1); }
        void Fresh(string mode = "Right", bool motion = true)
        {
            SetDoc(TitleDoc.New(), null); foreach (var o in doc.AllObjects().ToList()) foreach (var b in new[] { In, Out }) foreach (var q in KeyProps) SetTrack(o, b, q.Id, new()); foreach (var a in Anims(doc.Root, Out).ToList()) a.Remove(); foreach (var n in new[] { "Nome", "Cargo" }) O(n).SetAttributeValue("TextWordWrapping", "NoWrap"); Prop(O("Painel"), "Effects")?.Remove();
            O("Painel").SetAttributeValue("Dimensions", "300,130,0"); O("Painel").SetAttributeValue("Location", "200,850,0"); SetAnchor(O("Painel"), 0, 0); O("Marca").SetAttributeValue("Location", "500,850,0"); O("Marca").SetAttributeValue("Dimensions", "20,40,0"); O("Marca").Remove(); O("Painel").AddAfterSelf(new XElement(O("Painel"))); var m = O("Painel").ElementsAfterSelf().First(); m.SetAttributeValue("Name", "Marca"); m.SetAttributeValue("Location", "500,850,0"); m.SetAttributeValue("Dimensions", "20,40,0"); m.SetAttributeValue(AnchorName, null);
            Edit(() => { Follow.Start(m, O("Painel")); Follow.SetMode(m, Follow.H, mode); if (motion) m.SetAttributeValue(Follow.Motion, "True"); }, true); Select(O("Painel"));
        }

        // ---- puxar a tarja dentro das animações, sem cronômetro: muda a escala fixa
        tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; Fresh(); scaleLink = false; Seek(0); stage.Refresh(); double x0 = Bx("Marca").X; stage.TestDrag("E", new(60, 0)); double edge = Follow.Area(O("Painel")).Right; yield return ($"puxar a tarja nas animações leva quem segue a borda ({x0:0} para {Bx("Marca").X:0})", Is(Bx("Marca").X, edge) && Bx("Marca").X > x0 + 60 && Is(Bx("Painel").Width, 300) && Is(Ink("Marca", In, 0).Left, edge, 1.1)); Undo(); yield return ("desfazer traz de volta", Is(Bx("Marca").X, x0));
        UpdateLayout(); yield return ("digitar a escala na linha de baixo também leva", line.TestType("Scale", 0, "200") && Is(Bx("Marca").X, 800)); scaleLink = true;

        // ---- com keyframes que terminam fora de 100% e fora do lugar
        Fresh(); Edit(() => { SetTrack(O("Painel"), In, "Scale", new() { new(0, .5, 1, "Linear"), new(1, 3, 1, "Linear") }); SetTrack(O("Painel"), In, "Pos", new() { new(0, 0, 0, "Linear"), new(1, 50, 0, "Linear") }); }, true); bool stuck = true; foreach (var t in new[] { .2, .5, 1 }) { var a = Ink("Painel", In, t); var b = Ink("Marca", In, t); stuck &= Is(b.Left, a.Right, 1.6); } yield return ("na entrada, fica colada na borda o tempo todo e no fim", stuck && Is(Bx("Marca").X, 1150));
        var air = Path.Combine(dir, "pose.faixa"); doc.SaveProject(air, Thumb()); yield return ("no ar sai igual", Program.Diff(ren.Png(In, .5), new Renderer(LiveTitle.Load("p", air).Doc).Png(In, .5)) == 0); int df = Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = doc.BuildExport(), Resources = doc.Resources }).Png(null, 0)); yield return ($"e no GTZIP termina igual (pontos diferentes: {df})", df < 300 && !doc.BuildExport().ToString().Contains("aixa"));
        Fresh("Size", false); Edit(() => O("Painel").SetAttributeValue(StillOf("Scale"), "2,1"), true); yield return ("mesma largura usa a largura que se vê", Is(Bx("Marca").Width, Follow.Area(O("Painel")).Width + 2 * (Vec(O("Marca"), Follow.Pad, 0, 0, 0, 0)[0])) && Bx("Marca").Width >= 600);
        Fresh("Right", false); Edit(() => { O("Painel").SetAttributeValue(StillOf("Size"), "0.5,1"); }, true); yield return ("revelar em parte também conta", Is(Bx("Marca").X, 350));

        // ---- texto escalado
        Fresh(); Edit(() => Follow.Start(O("Painel"), O("Nome")), true); double w1 = Bx("Painel").Width, t1 = Follow.Ink(O("Nome")).Width; Edit(() => { SetAnchor(O("Nome"), 0, .5); O("Nome").SetAttributeValue(StillOf("Scale"), "1.5,1.5"); }, true); yield return ("texto aumentado pela escala alarga a tarja", Is(Bx("Painel").Width - w1, t1 * .5)); df = Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = doc.BuildExport(), Resources = doc.Resources }).Png(null, 0)); yield return ($"GTZIP com o texto escalado termina igual (pontos diferentes: {df})", df < 500);
        Edit(() => { O("Painel").SetAttributeValue(Follow.LimW, "0,500"); O("Nome").SetAttributeValue("Text", "Um nome muito comprido mesmo"); }, true); var fitArea = Follow.Area(O("Nome")); yield return ("largura máxima respeita a escala do texto", Is(Bx("Painel").Width, 500, 1.5) && fitArea.Right <= Bx("Painel").Right + 1 && fitArea.Width > 300);

        // ---- arquivo salvo por versão antiga não sai do lugar ao abrir
        Fresh(); O("Painel").SetAttributeValue(StillOf("Scale"), "2,1"); var was = Bx("Marca"); var old = Path.Combine(dir, "antigo-pose.xml"); doc.Root.SetAttributeValue(Follow.Mark, null); File.WriteAllText(old, doc.Root.ToString()); SetDoc(TitleDoc.Load(old), null); yield return ("arquivo antigo abre com tudo no mesmo lugar", (Bx("Marca").TopLeft - was.TopLeft).Length < .01 && Bx("Marca").Width == was.Width); Edit(() => O("Painel").SetAttributeValue(StillOf("Scale"), "3,1"), true); yield return ("e passa a acompanhar a escala", Is(Bx("Marca").X, was.X + 300));

        // ---- aviso de alvo parado
        Fresh(); tabs.SelectedIndex = 1; Select(O("Marca")); UpdateLayout(); bool told = Says("ainda não tem animação"); Edit(() => PutKey(O("Painel"), In, "Pos", 0, 0, 0), true); Edit(() => PutKey(O("Painel"), In, "Pos", 1, 90, 0), true); BuildProps(); UpdateLayout(); yield return ("avisa quando o seguido não tem animação", told && !Says("ainda não tem animação")); tabs.SelectedIndex = 0; dirty = false;
    }
}