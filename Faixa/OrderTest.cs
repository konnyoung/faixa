using System.IO;
using System.Windows.Threading;
using System.Xml.Linq;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>A ordem da lista decide quem fica na frente no ar.</summary>
    public IEnumerable<(string Name, bool Ok)> StackTest(string dir)
    {
        void Pump() { var end = DateTime.Now.AddSeconds(.15); while (DateTime.Now < end) { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } }
        Live.NewTest(); Mode(true); var color = new[] { "#FFFF0000", "#FF00FF00", "#FF0000FF" };
        var n = new[] { "fundo", "meio", "frente" }.Select((x, i) =>
        {
            var d = TitleDoc.Blank(); d.Root.Add(new XElement("Rectangle", new XAttribute("Name", "R"), new XAttribute("Location", "400,300,0"), new XAttribute("Dimensions", "600,300,0"), new XElement("Rectangle.Fill", new XElement("Brush", new XAttribute("Color", color[i])))));
            var f = Path.Combine(dir, x + ".faixa"); d.SaveProject(f, Thumb()); return Live.AddTitle(f);
        }).ToArray();
        string Seen() { Pump(); var px = Live.Engine.Grab(); int at = (450 * 1920 + 700) * 4; return px[at + 2] > 200 ? n[0] : px[at + 1] > 200 ? n[1] : px[at] > 200 ? n[2] : "nada"; }
        foreach (var x in n) Live.Title("Entrar", x); Live.Engine.Grab(); Pump();

        yield return ("sem mexer, o último carregado fica na frente e em cima na lista", Seen() == n[2] && Live.TestRows.SequenceEqual(n.Reverse()));
        bool idle = !Live.TestRowGrips; Live.Assemble(true); yield return ("os dois tracinhos só aparecem com o painel em edição", idle && Live.TestRowGrips); Pump(); SnapWindow(Path.Combine(dir, "ordem-titulos.png"));
        var after = Live.TestRowSlide(n[0], null, -20, -500); yield return ("arrastar para o alto põe na frente, na hora, com todos no ar", after[0] == n[0] && Live.TestRows.SequenceEqual(new[] { n[0], n[2], n[1] }) && Seen() == n[0] && n.All(x => Live.Get(x).Phase == "on"));
        Live.Undo(); yield return ("desfazer volta a ordem, também no ar", Live.TestRows.SequenceEqual(n.Reverse()) && Seen() == n[2]);
        Live.Dirty = false; Live.TestRowSlide(n[1], null, 60, 0); yield return ("ir e voltar não muda nada", !Live.Dirty && Live.TestRows.SequenceEqual(n.Reverse()));
        Live.TestRowSlide(n[2], null, 40); yield return ("descer um lugar troca só com o vizinho", Live.TestRows.SequenceEqual(new[] { n[1], n[2], n[0] }) && Seen() == n[1] && Live.Dirty);
        Live.TestRowSlide(n[0], () => { Live.Title("Alternar", n[1]); Live.Engine.Grab(); Pump(); }, -500); Pump(); yield return ("título que muda no ar durante o arraste não atrapalha", Live.TestRows[0] == n[0] && Live.Get(n[1]).Phase is "off" or "out" && Seen() == n[0]);
        Live.TestRowSlide(n[1], null, -500); Live.Title("Entrar", n[1]); Live.Engine.Grab(); var want = Live.TestRows; Live.Reload(Live.Show.Titles.First(t => t.Name == n[1]).Path); yield return ("recarregar o arquivo mantém o lugar", Live.TestRows.SequenceEqual(want) && want[0] == n[1] && Seen() == n[1]);
        var show = Path.Combine(dir, "ordem.faixashow"); Live.SaveAs(show); Live.Open(show); foreach (var x in n) Live.Title("Entrar", x); Live.Engine.Grab(); yield return ("o painel guarda a ordem", Live.TestRows.SequenceEqual(want) && Seen() == n[1]);
        var gone = Path.Combine(dir, "sumido.faixashow"); File.WriteAllText(gone, File.ReadAllText(show)); var s = Faixa.Show.Parse(File.ReadAllText(gone)); yield return ("a ordem fica no arquivo do fundo para a frente, como nos painéis antigos", s.Titles.Select(t => t.Name).SequenceEqual(want.AsEnumerable().Reverse()));
        Live.NewTest(); Mode(false); dirty = false; Live.Dirty = false;
    }
}
