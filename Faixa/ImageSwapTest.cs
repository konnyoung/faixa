using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    public IEnumerable<(string Name, bool Ok)> ImageSwapTest(string dir)
    {
        const string In = "TransitionIn"; XElement O(string n) => doc.AllObjects().FirstOrDefault(x => Str(x, "Name") == n); string Src(XElement o) => Str(Prop(o, "Bitmap")?.Element("Bitmap"), "Source");
        string one = Path.Combine(dir, "troca1.png"), two = Path.Combine(dir, "troca2.png"), bad = Path.Combine(dir, "troca3.png"); File.WriteAllBytes(one, new Renderer(Examples.Tarja()).Png(null, 0, .1)); File.WriteAllBytes(two, new Renderer(TitleDoc.New()).Png(null, 0, .1)); File.WriteAllText(bad, "isto não é uma imagem");
        string Say(XElement o) { var c = new XElement(o); Prop(c, "Bitmap").Remove(); return c.ToString(); }
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        static MenuItem Entry(ContextMenu c) => c?.Items.OfType<MenuItem>().FirstOrDefault(i => (i.Header as TextBlock)?.Text == Tr("Substituir imagem..."));

        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 0; Edit(() => Insert("Image", one), true, true); string n = Str(sel, "Name"); SetTrack(sel, In, "Pos", new() { new(0, -200, 0, "Linear"), new(.5, 0, 0, "Linear") }); Edit(() => { SetMask(sel, O("Painel")); sel.SetAttributeValue("SizeMode", "Stretch"); foreach (var a in new[] { "Location", "Dimensions" }) sel.SetAttributeValue(a, O("Painel").Attribute(a).Value); }, true, true); UpdateLayout();
        string was = Say(sel), old = Src(sel); var pic = ren.Png(null, 0); int steps = undo.Count; imageFrom = () => two; SnapWindow(Path.Combine(dir, "imagem.png"));
        All<Button>(tabBody[Tr("Início")]).First(b => All<TextBlock>(b).Any(t => t.Text == Tr("Substituir imagem"))).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        yield return ("botão Substituir imagem troca o desenho", Src(O(n)) != old && doc.ImageData(Src(O(n))).SequenceEqual(File.ReadAllBytes(two)) && Program.Diff(pic, ren.Png(null, 0)) > 0 && status.Text.Contains("troca2.png"));
        yield return ("lugar, tamanho, animação e máscara continuam", Say(O(n)) == was && undo.Count == steps + 1);
        var file = Path.Combine(dir, "troca.faixa"); doc.SaveProject(file, Thumb()); var back = TitleDoc.Load(file); yield return ("salva só a imagem nova", back.Resources.Count == 1 && back.ImageData(Src(back.AllObjects().First(x => Str(x, "Name") == n))).SequenceEqual(File.ReadAllBytes(two)));
        Undo(); yield return ("desfazer volta a imagem antiga", Src(O(n)) == old && Program.Diff(pic, ren.Png(null, 0)) == 0);
        string now = doc.Root.ToString(); steps = undo.Count; yield return ("arquivo que não é imagem não muda nada e avisa", !SwapImage(O(n), bad) && doc.Root.ToString() == now && undo.Count == steps && status.Text.Contains("troca3.png"));
        yield return ("arquivo que sumiu também", !SwapImage(O(n), Path.Combine(dir, "nao-existe.png")) && doc.Root.ToString() == now); imageFrom = () => null; AskImage(O(n)); yield return ("cancelar a escolha não muda nada", doc.Root.ToString() == now && undo.Count == steps);

        imageFrom = () => two; Select(O(n)); var r = stage.TestBox; var mid = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); yield return ("duplo clique na imagem do palco acha a imagem", stage.TestImageAt(mid) == O(n) && stage.TestImageAt(new Point(r.Right + 40, r.Bottom + 40)) == null);
        var c = stage.TestMenuAt(mid); Entry(c)?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); yield return ("botão direito no palco substitui", Entry(c) != null && Src(O(n)) != old); Undo();
        Entry(LayerMenu(O(n)))?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); yield return ("botão direito na lista de camadas também", Src(O(n)) != old); Undo();
        yield return ("em texto e forma a opção não aparece", Entry(LayerMenu(O("Nome"))) == null && Entry(LayerMenu(O("Painel"))) == null); Select(O("Nome")); yield return ("duplo clique com outro objeto selecionado não abre", stage.TestImageAt(mid) == null);
        Select(O(n)); sel.SetAttributeValue("Locked", "True"); yield return ("imagem travada não abre no duplo clique", stage.TestImageAt(mid) == null);
        imageFrom = null; SetDoc(TitleDoc.New(), null); dirty = false;
    }
}