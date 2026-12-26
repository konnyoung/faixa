using System.Windows;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Revelar acima de 100% só faz sentido em formas; no resto, a caixa inchava sem mostrar nada a mais.</summary>
    public IEnumerable<(string Name, bool Ok)> RevealTest(string dir)
    {
        const string In = "TransitionIn"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); bool Is(double a, double b) => Math.Abs(a - b) < .01;
        tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); foreach (var q in KeyProps) { SetTrack(O("Nome"), In, q.Id, new()); SetTrack(O("Painel"), In, q.Id, new()); }
        // projeto salvo com 704%, como o do usuário
        var full = Renderer.Box(O("Nome")); SetAnchor(O("Nome"), 0, .5); SetTrack(O("Nome"), In, "Size", new() { new(.2, 0, 1, "Linear"), new(.6, 1, 1, "Linear") });
        var k7 = O("Nome").Descendants(Ed + "K").Last(k => Is(Num(k, "A"), 1)); k7.SetAttributeValue("A", "7.04"); SetDoc(new TitleDoc { Root = XElement.Parse(doc.Root.ToString()) }, null); Select(O("Nome")); UpdateLayout(); Seek(1);
        yield return ("projeto salvo com 704% abre com a caixa do texto no tamanho certo", Str(sel.Descendants(Ed + "K").Last(), "A") == "7.04" && Is(Renderer.Shown(sel, In, 1).Width, full.Width) && Is(ValueOf(sel, "Size", 0), 100)); Seek(.4);
        yield return ("e o texto abre aos poucos até o segundo keyframe", Is(Renderer.Shown(sel, In, .4).Width, full.Width / 2)); Seek(.6);
        line.TestScrub("Size", 0, 704); yield return ("arrastar o número do texto para em 100% e explica", Is(Track(sel, In, "Size")[^1].A, 1) && Str(sel.Descendants(Ed + "K").Last(), "A") == "1" && status.Text.Contains("100%"));
        yield return ("digitar 300 também para em 100%", line.TestType("Size", 0, "300") && Is(ValueOf(sel, "Size", 0), 100)); line.TestType("Size", 0, "40"); yield return ("abaixo de 100% continua livre", Is(ValueOf(sel, "Size", 0), 40));
        Select(O("Painel")); Seek(.5); line.TestType("Size", 0, "300"); yield return ("em formas, passar de 100% continua valendo", Is(PoseNow(sel).W, 3) && Is(Renderer.Shown(sel, In, .5).Width, Renderer.Box(sel).Width * 3));
        Select(O("Nome")); foreach (var a in new[] { In }) SetTrack(sel, a, "Size", new()); sel.SetAttributeValue(StillSize, "5,1"); yield return ("valor fixo antigo acima de 100% também", Is(PoseAt(sel, null, 0).W, 1));
        tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
}