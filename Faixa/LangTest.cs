using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Apoio aos testes, que rodam nos dois idiomas procurando os textos pelo português.</summary>
public static class LangSay
{
    /// <summary>Se o texto mostrado traz este trecho, no idioma da tela.</summary>
    public static bool Said(string shown, string pt) => shown != null && (shown.Contains(pt) || En && Faixa.English.Map.Any(m => m.Key.Contains(pt) && Regex.IsMatch(shown, Regex.Replace(Regex.Escape(m.Value), @"\\\{\d[^}]*}", ".*"), RegexOptions.Singleline)));
    /// <summary>"Grupo/Campo", como os campos numéricos são guardados.</summary>
    public static string Slot(string pt) => string.Join("/", pt.Split('/').Select(Tr));
}

public partial class MainWindow
{
    /// <summary>O projeto novo vem sem nada e tudo funciona com ele vazio.</summary>
    public IEnumerable<(string Name, bool Ok)> BlankTest(string dir)
    {
        Mode(false); UpdateLayout(); SnapWindow(Path.Combine(dir, "vazio.png"));
        yield return ("o Faixa abre com o projeto vazio", !doc.AllObjects().Any() && !dirty && path == null);
        bool all = true; int n = 0; foreach (var (l, _, act) in FileMenu().Where(i => i.Item1.StartsWith(Tr("Novo título Full HD").Split(' ')[0]) && i.Item1 != Tr("Novo: tarja que segue o texto"))) { SetDoc(TitleDoc.New(), null); act(); n++; all &= !doc.AllObjects().Any() && !dirty; }
        yield return ("os quatro tamanhos do menu Arquivo também vêm vazios", all && n == 4 && Str(doc.Root, "Width") == "1080" && Str(doc.Root, "Height") == "1920");
        SetDoc(TitleDoc.Blank(), null); for (int i = 0; i < 6; i++) { tabs.SelectedIndex = i; UpdateLayout(); if (i == 3) { SnapWindow(Path.Combine(dir, "vazio-animacoes.png")); Seek(.5); OnlyKeyed(true); UpdateLayout(); OnlyKeyed(false); } } tabs.SelectedIndex = 0;
        var png = ren.Png(null, 0, .1); yield return ("todas as abas e o desenho funcionam sem objetos", png.Length > 0);
        string file = Path.Combine(dir, "vazio.faixa"), gt = Path.Combine(dir, "vazio.gtzip"); doc.SaveProject(file, png); doc.ExportGtzip(gt, png); doc.ExportXml(Path.Combine(dir, "vazio.xml"));
        yield return ("vazio salva, exporta e abre de novo", !TitleDoc.Load(file).AllObjects().Any() && !TitleDoc.Load(gt).AllObjects().Any() && !doc.Losses().Any());
        using (var e = new LiveEngine()) { e.Add(LiveTitle.Load("v", file)); e.In("v"); e.Grab(); bool clear = e.Grab().All(b => b == 0); e.Out("v"); e.Grab(); yield return ("vazio no ar não mostra nada e não trava", clear); }
        Edit(() => Insert("TextBlock", null), true, true); yield return ("o primeiro objeto entra selecionado", doc.AllObjects().Count() == 1 && sel == doc.AllObjects().First());
        Undo(); yield return ("desfazer volta ao vazio", !doc.AllObjects().Any() && sel == null); Redo(); Select(doc.AllObjects().First()); tabs.SelectedIndex = 3; AddAnim("Fly"); yield return ("e dá para animar o que foi criado", Anims(doc.Root, "TransitionIn").Count() == 1); tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
    public IEnumerable<(string Name, bool Ok)> LangTest(string dir)
    {
        var br = CultureInfo.GetCultureInfo("pt-BR"); var pt = CultureInfo.GetCultureInfo("pt-PT"); var us = CultureInfo.GetCultureInfo("en-US"); var fr = CultureInfo.GetCultureInfo("fr-FR");
        yield return ("sem escolha, segue o idioma do Windows", !Lang.English("", br) && !Lang.English("auto", pt) && Lang.English("auto\r\n", us) && Lang.English("", fr));
        yield return ("a escolha da instalação vale mais que o Windows", Lang.English("en", br) && !Lang.English("pt\r\n", us) && Lang.English(" EN ", br));
        SetDoc(TitleDoc.New(), null); Mode(false); Lang.Testing = false; var d = TitleDoc.New(); var bar = Examples.Tarja(); Lang.Testing = true; var names = d.AllObjects().Select(o => TitleDoc.Str(o, "Name")).ToList();
        yield return ("título novo vem no idioma da tela", names.Contains(En ? "Name" : "Nome") && !names.Contains(En ? "Nome" : "Name") && bar.AllObjects().Any(o => TitleDoc.Str(o, "Text") == (En ? "Reporter in London" : "Repórter em Santos")));
        yield return ("as animações do título novo acham os objetos", TitleDoc.Anims(d.Root, "TransitionOut").All(a => names.Contains(TitleDoc.Str(a, "Object"))) && TitleDoc.Anims(d.Root, "TransitionOut").Any());
        // passa por todas as telas e junta tudo o que aparece escrito
        var seen = new HashSet<string>(); void Read(DependencyObject o)
        {
            if (o is TextBlock t && t.Text != "") seen.Add(t.Text); if (o is FrameworkElement { ToolTip: string tip }) seen.Add(tip); if (o is ContentControl { Content: string s }) seen.Add(s); if (o is HeaderedItemsControl { Header: string h }) seen.Add(h);
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) Read(c); if (o is System.Windows.Media.Visual) for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) if (LogicalTreeHelper.GetParent(System.Windows.Media.VisualTreeHelper.GetChild(o, i)) == null) Read(System.Windows.Media.VisualTreeHelper.GetChild(o, i));
        }
        string tag = En ? "en" : "pt"; int shot = 0; void Look() { UpdateLayout(); Read(this); SnapWindow(Path.Combine(dir, $"idioma-{tag}-{++shot:00}.png")); }
        foreach (var type in new[] { "TextBlock", "Rectangle", "QRCode", "Clock", "Layer" })
        {
            Edit(() => Insert(type, null), true, true); if (type == "Rectangle") { Edit(() => Follow.Add(sel, doc.AllObjects().First(x => TitleDoc.Str(x, "Name") == "Nome")), true); }
            for (int i = 0; i < 6; i++) { if (type is not "TextBlock" && i == 5) continue; tabs.SelectedIndex = i; if (i == 3 && type == "TextBlock") AddAnim("Fly"); UpdateLayout(); if (type is "TextBlock" or "Rectangle" or "QRCode" && i < 3) Look(); else Read(this); }
        }
        Select(null); tabs.SelectedIndex = 0; Read(this); foreach (var (l, _, _) in FileMenu()) seen.Add(l); Mode(true); Live.Assemble(true); foreach (var (l, _, _) in FileMenu()) seen.Add(l);
        foreach (var t in LiveView.Types) { Lang.Testing = false; var v = Live.AddWidget(t); Lang.Testing = true; var f = v.Sheet(); Read(f.Body); foreach (var i in f.Body.Children) if (i is ComboBox { ItemTemplate: { } tp } c) foreach (var x in c.Items) seen.Add(Tr(x as string)); }
        Look(); Live.Assemble(false); Look(); Read(new NdiHelp()); Mode(false);
        File.WriteAllLines(Path.Combine(dir, $"idioma-{tag}.txt"), seen.OrderBy(x => x));
        // em inglês não pode sobrar frase do dicionário em português, nem texto com acento que não venha de um título
        var left = En ? seen.Where(s => Faixa.English.Map.TryGetValue(s, out var e) && e != s && !new[] { "Nome", "Cargo", "Painel", "Marca" }.Contains(s) || s.Any(ch => "áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ".Contains(ch)) && !s.Contains("(Â)")).ToList() : new(); File.WriteAllLines(Path.Combine(dir, "sobrou.txt"), left);
        yield return ($"nenhum texto sem tradução nas telas ({seen.Count} textos, {left.Count} sobraram)", left.Count == 0 && seen.Count > 200);
        Live.NewTest(); SetDoc(TitleDoc.New(), null); tabs.SelectedIndex = 0; dirty = false;
    }
}
