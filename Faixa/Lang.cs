using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Xml.Linq;

namespace Faixa;

/// <summary>
/// Idioma da interface: português ou inglês. O texto em português é a chave da tradução.
/// O que é gravado em arquivo (tipos de controle, ações, curvas) continua sempre igual, e só a exibição é traduzida: um arquivo abre nos dois idiomas.
/// </summary>
public static class Lang
{
    /// <summary>Ao lado do programa, gravado pelo instalador: "pt", "en" ou "auto". Sem ele, vale o idioma do Windows.</summary>
    public const string FileName = "idioma.txt";
    public static readonly bool En = English(Chosen(), CultureInfo.CurrentUICulture);
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo(En ? "en-US" : "pt-BR");
    /// <summary>Nos testes, os títulos de exemplo mantêm os nomes em português.</summary>
    public static bool Testing;

    static string Chosen()
    {
        if (Environment.GetEnvironmentVariable("FAIXA_IDIOMA") is { Length: > 0 } v) return v;
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, FileName)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }
    public static bool English(string chosen, CultureInfo system) => chosen.Trim().ToLowerInvariant() switch { "en" => true, "pt" => false, _ => system.TwoLetterISOLanguageName != "pt" };
    /// <summary>Menus próprios do Windows dentro do programa, como Copiar e Colar, seguem o mesmo idioma.</summary>
    public static void Start() { CultureInfo.DefaultThreadCurrentUICulture = Culture; Thread.CurrentThread.CurrentUICulture = Culture; }

    public static string Tr(string pt) => En && pt != null && Faixa.English.Map.TryGetValue(pt, out var e) ? e : pt;
    /// <summary>Nome dado a algo novo, que depois é gravado.</summary>
    public static string Name(string pt) => Testing ? pt : Tr(pt);
    public static string TrF(FormattableString f) => string.Format(CultureInfo.CurrentCulture, Tr(f.Format), f.GetArguments());

    sealed class Shown : IValueConverter { public object Convert(object v, Type t, object p, CultureInfo c) => v is string s ? Tr(s) : v; public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException(); }
    /// <summary>Traduz só o que a caixa mostra; os itens continuam sendo os valores gravados.</summary>
    public static ComboBox Names(ComboBox c)
    {
        if (!En) return c; var t = new FrameworkElementFactory(typeof(TextBlock)); t.SetBinding(TextBlock.TextProperty, new Binding { Converter = new Shown() }); c.ItemTemplate = new DataTemplate { VisualTree = t }; return c;
    }

    static readonly Dictionary<string, string> Sample = new()
    {
        ["Nome"] = "Name", ["Cargo"] = "Role", ["Painel"] = "Panel", ["Marca"] = "Accent", ["Nome do convidado"] = "Guest name", ["Cargo ou assunto da entrevista"] = "Role or interview topic",
        ["Assunto"] = "Topic", ["Tarja de baixo"] = "Lower bar", ["Tarja de cima"] = "Upper bar", ["Marina Duarte"] = "Emily Carter", ["Repórter em Santos"] = "Reporter in London"
    };
    /// <summary>Títulos de exemplo com nomes e textos no idioma da interface.</summary>
    public static XElement Example(XElement root)
    {
        if (En && !Testing) foreach (var a in root.DescendantsAndSelf().Attributes()) if (Sample.TryGetValue(a.Value, out var s)) a.Value = s; return root;
    }
}
