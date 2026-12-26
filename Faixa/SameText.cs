using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Um texto que copia o que está escrito em outro. O conteúdo é gravado no próprio Text, então fonte, cor, animação e quem o segue continuam sendo dele.</summary>
public static class SameText
{
    /// <summary>Nome do texto copiado.</summary>
    public static readonly string Of = "{" + Ed.NamespaceName + "}TextOf";
    public static bool Can(XElement o) => o.Name.LocalName is "TextBlock" or "Ticker" or "QRCode";
    static IEnumerable<XElement> Texts(XElement root) => root.Descendants().Where(Can);

    /// <summary>O texto de onde vem o conteúdo. Se ele também copia, vale o primeiro da fila; em círculo, ninguém copia.</summary>
    public static XElement Source(XElement o)
    {
        if (Str(o, Of) == "") return null; var all = Texts(RootOf(o)).ToList(); var seen = new HashSet<XElement> { o }; var at = o;
        while (Str(at, Of) is var n and not "" && all.FirstOrDefault(x => Str(x, "Name") == n) is { } to) { if (!seen.Add(to)) return null; at = to; }
        return at == o ? null : at;
    }
    /// <summary>Textos que este pode copiar, sem fechar um círculo.</summary>
    public static List<XElement> Choices(XElement o) => Texts(RootOf(o)).Where(x => x != o && !Leads(x, o)).ToList();
    static bool Leads(XElement from, XElement to) { var all = Texts(RootOf(from)).ToList(); var at = from; for (int i = 0; i <= all.Count && at != null; i++) { if (at == to) return true; var n = Str(at, Of); at = n == "" ? null : all.FirstOrDefault(x => Str(x, "Name") == n); } return false; }

    /// <summary>Escreve em cada cópia o texto de origem. Vem antes dos vínculos de tamanho.</summary>
    public static void Apply(XElement root)
    {
        foreach (var o in root.Descendants().Where(x => x.Attribute(Of) != null && Can(x)).ToList())
            if (Source(o) is { } from && Str(from, "Text") != Str(o, "Text")) { o.SetAttributeValue("Text", Str(from, "Text")); Follow.TextChanged(o); }
    }
    public static void Renamed(XElement root, string old, string name) { foreach (var x in root.Descendants().Where(x => Str(x, Of) == old).ToList()) x.SetAttributeValue(Of, name); }
    /// <summary>Quem copiava um texto que saiu fica com o último conteúdo e volta a ser um texto comum.</summary>
    public static void Loose(XElement root) { var names = Texts(root).Select(x => Str(x, "Name")).ToHashSet(); foreach (var x in root.Descendants().Where(x => x.Attribute(Of) != null && !names.Contains(Str(x, Of))).ToList()) x.SetAttributeValue(Of, null); }
}

public partial class MainWindow
{
    /// <summary>Linha "Copiar de" do grupo de texto.</summary>
    void SameRows(XElement o)
    {
        var from = SameText.Source(o); var list = SameText.Choices(o); if (from == null && list.Count == 0) return; double w = rowW, l = rowL; rowW = 210; rowL = 82;
        Combo(Tr("Copiar de"), from == null ? "" : Str(o, SameText.Of), list.AsEnumerable().Reverse().Select(x => (Str(x, "Name"), Str(x, "Name"))).Prepend(("", Tr("Nenhum"))).ToArray(), v => Edit(() => { o.SetAttributeValue(SameText.Of, v == "" ? null : v); if (v != "") o.SetAttributeValue(NowText.Format, null); }, true, true));
        ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Este texto fica sempre igual ao escolhido, no editor e no ao vivo. Fonte, cor e animação continuam sendo dele."); if (from != null) props.Children.Add(Btn(Tr("Ir para ") + Str(from, "Name"), () => Select(from), Tr("Seleciona o texto de origem para escrever nele"))); rowW = w; rowL = l;
    }
}