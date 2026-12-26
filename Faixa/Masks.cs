using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Máscaras: um objeto só aparece dentro do contorno de outro. Dá para montar pelos dois lados.</summary>
public partial class MainWindow
{
    const string MaskI = "F0 M2,4 H18 V16 H2 Z M10,6.2 A3.8,3.8 0 1 0 10.01,6.2 Z", ClipI = "M4,3 H6 V11 H12 V7.5 L18,12 L12,16.5 V13 H4 Z";

    static string MaskName(XElement o) => Str(Prop(o, "Mask")?.Element("Mask"), "Object");
    static XElement MaskOf(XElement o) => o.Parent != null && MaskName(o) is var n and not "" ? Objects(o.Parent).FirstOrDefault(x => x != o && Str(x, "Name") == n) : null;
    /// <summary>Quem este objeto recorta.</summary>
    static List<XElement> Masked(XElement mask) => mask.Parent == null ? new() : Objects(mask.Parent).Where(x => x != mask && MaskOf(x) == mask).ToList();
    static void SetMask(XElement o, XElement mask) { Prop(o, "Mask")?.Remove(); if (mask != null && mask != o) Prop(o, "Mask", true).Add(new XElement("Mask", new XAttribute("Object", Str(mask, "Name")))); }
    /// <summary>Máscara escondida que não recorta mais ninguém volta a aparecer, para não sumir sem explicação.</summary>
    static void FreeMasks(XElement root) { foreach (var o in root.Descendants().Where(e => Str(e, Matte) == "True" && IsObject(e)).ToList()) if (Masked(o).Count == 0) o.SetAttributeValue(Matte, null); }
    static List<XElement> Above(XElement o) => o.ElementsAfterSelf().Where(IsObject).ToList();

    void MaskRows(XElement o)
    {
        var others = Objects(o.Parent).Where(x => x != o).Reverse().ToList(); if (others.Count == 0) return; var now = MaskOf(o); var mine = Masked(o); Head(Tr("Máscara"));
        Combo(Tr("Recortar por"), now == null ? "" : Str(now, "Name"), others.Select(x => (Str(x, "Name"), Str(x, "Name"))).Prepend(("", Tr("Nenhuma"))).ToArray(), n => Edit(() => SetMask(o, others.FirstOrDefault(x => Str(x, "Name") == n)), true, true));
        ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Este objeto só aparece dentro do contorno da camada escolhida, inclusive durante a animação.");
        var pick = Theme.MenuButton(mine.Count == 0 ? Tr("Escolher...") : mine.Count == 1 ? Str(mine[0], "Name") : TrF($"{mine.Count} camadas"), () => MaskItems(o).Select(i => ((i.On ? "✓  " : "") + i.Label, (string)null, i.Act))); pick.BorderBrush = Line; pick.Background = Brushes.White;
        Row(Tr("Usar como máscara de"), pick); ((FrameworkElement)props.Children[^1]).ToolTip = Tr("As camadas escolhidas só aparecem dentro do contorno deste objeto.");
        if (now != null) props.Children.Add(Check(TrF($"Esconder {Str(now, "Name")}"), Str(now, Matte) == "True", on => Edit(() => now.SetAttributeValue(Matte, on ? "True" : null), true, true), Tr("Ela continua recortando, mas não aparece")));
        if (mine.Count > 0) props.Children.Add(Check(Tr("Esconder este objeto"), Str(o, Matte) == "True", on => Edit(() => o.SetAttributeValue(Matte, on ? "True" : null), true, true), Tr("Ele continua recortando, mas não aparece")));
    }

    /// <summary>Camadas que este objeto pode recortar. Clicar liga ou desliga.</summary>
    List<(string Label, bool On, Action Act)> MaskItems(XElement mask)
    {
        var r = new List<(string, bool, Action)>(); var up = Above(mask);
        if (up.Count > 1) { bool all = up.All(x => MaskOf(x) == mask); r.Add((Tr("Tudo que está acima"), all, () => Edit(() => { foreach (var x in up) SetMask(x, all ? null : mask); }, true, true))); }
        foreach (var x in Objects(mask.Parent).Where(x => x != mask).Reverse()) { bool on = MaskOf(x) == mask; r.Add((Str(x, "Name"), on, () => Edit(() => SetMask(x, on ? null : mask), true, true))); }
        return r;
    }

    /// <summary>Menu do botão direito na lista de camadas.</summary>
    ContextMenu LayerMenu(XElement o)
    {
        var c = new ContextMenu(); MenuItem Add(ItemsControl to, string t, Action act, bool on = false, string key = null) { var i = new MenuItem { Header = new TextBlock { Text = t }, IsChecked = on, InputGestureText = key ?? "" }; if (act != null) i.Click += (_, e) => { e.Handled = true; act(); }; to.Items.Add(i); return i; }
        Add(c, Tr("Renomear"), () => Dispatcher.BeginInvoke(() => BeginRename(o), System.Windows.Threading.DispatcherPriority.Background), key: Tr("Duplo clique")); if (o.Name == "Image") Add(c, Tr("Substituir imagem..."), () => AskImage(o)); c.Items.Add(new Separator());
        var others = Objects(o.Parent).Where(x => x != o).Reverse().ToList(); var now = MaskOf(o); var below = o.ElementsBeforeSelf().LastOrDefault(IsObject);
        if (now != null) Add(c, TrF($"Soltar da máscara {Str(now, "Name")}"), () => Edit(() => SetMask(o, null), true, true)); else if (below != null) Add(c, TrF($"Recortar pela camada de baixo ({Str(below, "Name")})"), () => Edit(() => SetMask(o, below), true, true));
        if (others.Count > 0)
        {
            var by = Add(c, Tr("Recortar por"), null); foreach (var x in others) Add(by, Str(x, "Name"), () => Edit(() => SetMask(o, now == x ? null : x), true, true), now == x);
            var use = Add(c, Tr("Usar como máscara de"), null); foreach (var i in MaskItems(o)) Add(use, i.Label, i.Act, i.On);
            if (Masked(o).Count > 0) { bool hid = Str(o, Matte) == "True"; Add(c, Tr("Esconder a máscara, mas continuar recortando"), () => Edit(() => o.SetAttributeValue(Matte, hid ? null : "True"), true, true), hid); }
            c.Items.Add(new Separator());
        }
        Add(c, Tr("Duplicar"), Duplicate, key: "Ctrl+D"); Add(c, Tr("Excluir"), Delete, key: "Delete"); return c;
    }
    void MenuOnLayers() => tree.PreviewMouseRightButtonDown += (_, e) =>
    {
        var y = e.GetPosition(tree).Y; var o = layerRows.Where(r => At(r.Row) is var b && b.Height > 0 && y >= b.Top - 2 && y <= b.Bottom + 2).Select(r => r.O).FirstOrDefault(); if (o == null) return; e.Handled = true; Select(o); var c = LayerMenu(o); c.PlacementTarget = tree; c.IsOpen = true;
    };

    /// <summary>Sinal na lista: quem recorta e quem é recortado. Clicar leva ao outro lado.</summary>
    Button MaskSign(XElement o)
    {
        var mine = Masked(o); var by = MaskOf(o); if (mine.Count == 0 && by == null) return null; bool hid = Str(o, Matte) == "True";
        string tip = mine.Count > 0 ? Tr("Máscara de ") + string.Join(", ", mine.Select(x => Str(x, "Name"))) + (hid ? Tr(". Escondida: só recorta.") : "") : TrF($"Só aparece dentro de {Str(by, "Name")}"); if (mine.Count > 0 && by != null) tip += TrF($". Também só aparece dentro de {Str(by, "Name")}");
        var b = Theme.IconButton(mine.Count > 0 ? MaskI : ClipI, tip + Tr(". Clique para selecionar."), mine.Count > 0 ? B("#5AA7E8") : LayerSoft, () => Select(mine.Count > 0 ? mine[0] : by), 13); b.Padding = new(3); return b;
    }
}