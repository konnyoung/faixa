using System.Globalization;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Texto que mostra a hora do computador. A hora é escrita no próprio Text, então fonte, sombra, espremer e quem o segue funcionam como em qualquer texto.</summary>
public static class NowText
{
    /// <summary>Formato da hora; sem o atributo, o texto é comum.</summary>
    public static readonly string Format = "{" + Ed.NamespaceName + "}Now";
    /// <summary>Segundos somados à hora do computador.</summary>
    public static readonly string Shift = "{" + Ed.NamespaceName + "}NowShift";
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR"), Us = CultureInfo.GetCultureInfo("en-US");
    /// <summary>A data fala o idioma em que o formato foi escrito, não o da tela: o título fica igual em qualquer computador.</summary>
    static CultureInfo Of(string format) => format.Contains("MMMM d") || format.Contains("tt") ? Us : Pt;
    public static readonly string[] Formats = Lang.En ? new[] { "HH:mm:ss", "HH:mm", "H:mm", "h:mm tt", "MM/dd/yyyy", "dd/MM/yyyy", "dddd, MMMM d", "MMMM d, yyyy" } : new[] { "HH:mm:ss", "HH:mm", "H:mm", "H'h'mm", "dd/MM/yyyy", "dddd, d 'de' MMMM", "d 'de' MMMM 'de' yyyy" };

    public static bool On(XElement o) => o.Name == "TextBlock" && Str(o, Format) != "";
    public static IEnumerable<XElement> In(XElement root) => root.Descendants("TextBlock").Where(On);
    public static string Say(string format, DateTime at) { try { return at.ToString(format, Of(format)); } catch (FormatException) { return at.ToString("HH:mm:ss", Pt); } }
    static string Say(XElement o, DateTime at) => Say(Str(o, Format), at.AddSeconds(Math.Clamp(Num(o, Shift), -86400, 86400)));

    public static bool Stale(XElement root, DateTime at) => In(root).Any(o => Str(o, "Text") != Say(o, at));
    /// <summary>Escreve a hora. Quem chama refaz os vínculos.</summary>
    public static void Write(XElement root, DateTime at) { foreach (var o in In(root).ToList()) { var s = Say(o, at); if (Str(o, "Text") == s) continue; o.SetAttributeValue("Text", s); Follow.TextChanged(o); } }
}