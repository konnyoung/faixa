using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Copiar e colar objetos, organizar, agrupar, estilos prontos e a galeria de animações.</summary>
public partial class MainWindow
{
    const string CutI = "F0 M5,12 A3,3 0 1 1 4.99,12 Z M5,13.7 A1.3,1.3 0 1 0 5.01,13.7 Z M15,12 A3,3 0 1 1 14.99,12 Z M15,13.7 A1.3,1.3 0 1 0 15.01,13.7 Z M5.2,1.5 L7,1.5 L14.6,12.2 L13,13.2 Z M14.8,1.5 L13,1.5 L5.4,12.2 L7,13.2 Z";
    const string PasteI = "F0 M3,3 H7 V1.5 H13 V3 H17 V18.5 H3 Z M5,5 V16.5 H15 V5 H13 V6.5 H7 V5 Z", BrushI = "M13,1 H17 V9 H13 Z M12,10 H18 V13 C18,16 15,19 11,19 C12.5,17 12,15 12,10 Z M2,3 H10 V5 H2 Z M2,7 H10 V9 H2 Z M2,11 H9 V13 H2 Z";
    const string GroupI = "F0 M1,1 H6 V3 H14 V1 H19 V6 H17 V14 H19 V19 H14 V17 H6 V19 H1 V14 H3 V6 H1 Z M5,6 V14 H6 V15 H14 V14 H15 V6 H14 V5 H6 V6 Z", AlignI = "M2,1 H4 V19 H2 Z M6,4 H18 V8 H6 Z M6,12 H13 V16 H6 Z", DockI = "F0 M1,2 H19 V18 H1 Z M3,4 V12 H17 V4 Z", PlayI = "M5,3 L16,10 L5,17 Z";
    static readonly Brush Green = B("#2E9E4F");

    /// <summary>Botão de faixa: ícone e nome, três por coluna.</summary>
    static Button Cmd(string icon, string text, string tip, Action act, bool on = true)
    {
        var b = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Theme.Icon(icon, Ink, 15), new TextBlock { Text = text, Margin = new(7, 0, 0, 0) } } }, ToolTip = tip, Height = 32, Padding = new(7, 0, 9, 0), Margin = new(0, 0, 4, 3), HorizontalContentAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, IsEnabled = on, Focusable = false };
        b.Click += (_, _) => act(); return b;
    }
    static Button CmdMenu(string icon, string text, string tip, Func<IEnumerable<(string Label, Action Act)>> items)
    {
        Button b = null; b = Cmd(icon, text + "  ▾", tip, () => { var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom }; foreach (var (l, a) in items()) if (l == "-") m.Items.Add(new Separator()); else { var i = new MenuItem { Header = l }; i.Click += (_, _) => a(); m.Items.Add(i); } m.IsOpen = true; }); return b;
    }

    // ---------- copiar e colar objetos ----------
    /// <summary>Cópia solta do documento: o objeto, as animações dele e as imagens que usa.</summary>
    record Piece(XElement Obj, List<(string Board, XElement A)> Anims, List<Res> Images); Piece clip;
    Piece Take(XElement o)
    {
        var names = o.DescendantsAndSelf().Where(IsObject).Select(x => Str(x, "Name")).ToHashSet(); var src = o.DescendantsAndSelf().Attributes("Source").Select(a => a.Value).ToHashSet();
        return new(new XElement(o), doc.Root.Elements("Storyboard").SelectMany(b => b.Elements("Storyboard.Animations").Elements().Where(a => names.Contains(Str(a, "Object"))).Select(a => (Str(b, "Type", "TransitionIn"), new XElement(a)))).ToList(), doc.Resources.Where(r => src.Contains(r.FileName)).ToList());
    }
    /// <summary>Põe a cópia na composição com nomes livres. Vínculos com camadas que não existem ali são soltos.</summary>
    XElement Put(Piece c, XElement comp, XElement after, double shift, bool keepName)
    {
        var o = new XElement(c.Obj); var used = doc.AllObjects().Select(x => Str(x, "Name")).ToHashSet(); var to = new Dictionary<string, string>();
        foreach (var x in o.DescendantsAndSelf().Where(IsObject).ToList())
        {
            string old = Str(x, "Name"), nm = old; if (!keepName || used.Contains(old)) { int i = 1; while (used.Contains(old + " " + i)) i++; nm = old + " " + i; } used.Add(nm); to[old] = nm;
            if (nm != old) { if (x == o) x.SetAttributeValue("Name", nm); else Rename(x, nm); }
        }
        if (shift != 0) { var l = Vec(o, "Location", 0, 0, 0); o.SetAttributeValue("Location", $"{F(l[0] + shift)},{F(l[1] + shift)},0"); }
        if (after != null) after.AddAfterSelf(o); else if (Objects(comp).LastOrDefault() is { } last) last.AddAfterSelf(o); else comp.AddFirst(o);
        foreach (var (b, a) in c.Anims) { var a2 = new XElement(a); a2.SetAttributeValue("Object", to[Str(a, "Object")]); Storyboard(comp, b, true).Element("Storyboard.Animations").Add(a2); }
        foreach (var r in c.Images) if (!doc.Resources.Any(x => x.FileName == r.FileName)) doc.Resources.Add(r);
        Loose(o); return o;
    }
    /// <summary>Solta do objeto o que aponta para camadas que não estão na composição dele.</summary>
    static void Loose(XElement o)
    {
        Follow.Loose(o); foreach (var n in new[] { "Mask", "Bounding" }) if (Str(Prop(o, n)?.Element(n), "Object") is var r and not "" && !Objects(o.Parent).Any(x => x != o && Str(x, "Name") == r)) Prop(o, n).Remove();
    }
    void CopyObj() { if (sel == null) { status.Text = Tr("Selecione um objeto primeiro."); return; } clip = Take(sel); keyClip.Clear(); status.Text = TrF($"{Str(sel, "Name")} copiado."); if (tabs.SelectedIndex == 0) BuildProps(); }
    void CutObj() { if (sel == null) return; clip = Take(sel); keyClip.Clear(); Delete(); }
    void PasteObj()
    {
        if (clip == null) { status.Text = Tr("Nada copiado ainda."); return; } var comp = sel == null ? doc.Root : CompOf(sel); bool there = Objects(comp).Any(x => Vec(x, "Location", 0, 0, 0).SequenceEqual(Vec(clip.Obj, "Location", 0, 0, 0)) && x.Name == clip.Obj.Name);
        Edit(() => sel = Put(clip, comp, sel, there ? 20 : 0, true), true, true);
    }
    void Duplicate() { if (sel != null) Edit(() => sel = Put(Take(sel), CompOf(sel), sel, 20, false), true, true); }

    // ---------- organizar ----------
    /// <summary>Encosta ou centraliza o objeto na composição dele. Com a posição animada, grava no tempo atual.</summary>
    void Align(string to)
    {
        if (sel == null) return; var c = CompOf(sel); double w = Num(c, "Width", 1920), h = Num(c, "Height", 1080); var b = Renderer.Box(sel);
        Edit(() => { var k = PoseNow(sel); double x = b.X + k.X, y = b.Y + k.Y; switch (to) { case "Left": x = 0; break; case "Center": x = (w - b.Width) / 2; break; case "Right": x = w - b.Width; break; case "Top": y = 0; break; case "Middle": y = (h - b.Height) / 2; break; case "Bottom": y = h - b.Height; break; } MoveTo(x, y); }, true);
    }
    /// <summary>Estica até as bordas da composição.</summary>
    void DockTo(string to)
    {
        if (sel == null) return; var c = CompOf(sel); double w = Num(c, "Width", 1920), h = Num(c, "Height", 1080); var b = Renderer.Box(sel);
        var r = to switch { "Top" => new Rect(0, 0, w, b.Height), "Bottom" => new Rect(0, h - b.Height, w, b.Height), "Left" => new Rect(0, 0, b.Width, h), "Right" => new Rect(w - b.Width, 0, b.Width, h), "Width" => new Rect(0, b.Y, w, b.Height), "Height" => new Rect(b.X, 0, b.Width, h), _ => new Rect(0, 0, w, h) };
        Edit(() => { sel.SetAttributeValue("Location", $"{F(r.X)},{F(r.Y)},0"); sel.SetAttributeValue("Dimensions", $"{F(r.Width)},{F(r.Height)},0"); Follow.Absorb(sel); }, true);
    }
    void AskGroup()
    {
        if (sel == null) return; var all = Objects(CompOf(sel)).Reverse().Select(x => Str(x, "Name")).ToList(); var pick = new List<string> { Str(sel, "Name") };
        var f = new Dialogs.Form(Tr("Agrupar em uma camada")); f.Links(Tr("Objetos que entram na camada"), pick, all, v => pick = v); if (f.Run() && pick.Count > 0) Group(Objects(CompOf(sel)).Where(x => pick.Contains(Str(x, "Name"))).ToList());
    }
    /// <summary>Junta os objetos em uma camada nova, sem mudar o desenho. Vínculos entre eles continuam.</summary>
    void Group(List<XElement> list)
    {
        if (list.Count == 0) return; var comp = CompOf(list[0]); double w = Num(comp, "Width", 1920), h = Num(comp, "Height", 1080);
        // A camada corta o que passa dela. Com animação, ela ocupa o título inteiro; parada, abraça os objetos com folga para a sombra.
        var names = list.SelectMany(o => o.DescendantsAndSelf().Where(IsObject)).Select(x => Str(x, "Name")).ToHashSet(); bool moves = list.Any(o => o.DescendantsAndSelf().Any(x => x.Name == Ed + "Track")) || doc.Root.Elements("Storyboard").Descendants().Any(a => names.Contains(Str(a, "Object")));
        var r = moves ? new Rect(0, 0, w, h) : list.Select(o => { var b = Renderer.Box(o); double pad = BaseRot(o) != 0 ? Math.Max(b.Width, b.Height) / 2 : 0; foreach (var e in o.Descendants("Effect")) { var at = Vec(e, "Offset", 0, 0); pad = Math.Max(pad, Math.Max(Math.Abs(at[0]), Math.Abs(at[1])) + Num(e, "BlurAmount") * 3); } b.Inflate(pad, pad); return b; }).Aggregate(Rect.Union);
        if (r.Width < 1 || r.Height < 1) return;
        Edit(() =>
        {
            var inner = new XElement("Composition", new XAttribute("Width", F(r.Width)), new XAttribute("Height", F(r.Height)));
            var layer = new XElement("Layer", new XAttribute("Name", Unique(Tr("Camada"))), new XAttribute("Location", $"{F(r.X)},{F(r.Y)},0"), new XAttribute("Dimensions", $"{F(r.Width)},{F(r.Height)},0"), new XElement("Layer.Composition", inner));
            list[^1].AddAfterSelf(layer); foreach (var o in list) { o.Remove(); var b = Vec(o, "Location", 0, 0, 0); o.SetAttributeValue("Location", $"{F(b[0] - r.X)},{F(b[1] - r.Y)},0"); inner.Add(o); }
            foreach (var o in list) Loose(o); foreach (var o in Objects(comp).ToList()) Loose(o); sel = layer;
        }, true, true);
    }
    /// <summary>Tira os objetos de dentro da camada e apaga a camada vazia.</summary>
    void Ungroup()
    {
        if (sel?.Name != "Layer" || Inner(sel) is not { } inner) { status.Text = Tr("Selecione uma camada."); return; } var layer = sel; var box = Renderer.Box(layer); double kx = box.Width / Math.Max(1, Num(inner, "Width", box.Width)), ky = box.Height / Math.Max(1, Num(inner, "Height", box.Height)); var list = Objects(inner).ToList();
        if (list.Count == 0) { Delete(); return; }
        Edit(() =>
        {
            foreach (var o in list)
            {
                var b = Renderer.Box(o); o.Remove(); layer.AddBeforeSelf(o); o.SetAttributeValue("Location", $"{F(box.X + b.X * kx)},{F(box.Y + b.Y * ky)},0"); if (Math.Abs(kx - 1) + Math.Abs(ky - 1) < 1e-6) continue;
                o.SetAttributeValue("Dimensions", $"{F(b.Width * kx)},{F(b.Height * ky)},0"); if (o.Name.LocalName is "TextBlock" or "Ticker") o.SetAttributeValue("FontSize", F(Num(o, "FontSize", Renderer.DefaultFont) * ky));
                foreach (var bd in KeyBoards) if (Track(o, bd, "Pos") is { Count: > 0 } tr) SetTrack(o, bd, "Pos", tr.Select(k => k with { A = k.A * kx, B = k.B * ky }).ToList());
            }
            RemoveRefs(layer); layer.Remove(); foreach (var o in list) Loose(o); sel = list[^1];
        }, true, true);
    }

    void ClipRows()
    {
        Head(Tr("Área de transferência"), Tr("Início")); props.Children.Add(Cmd(CutI, Tr("Recortar"), "Ctrl+X", CutObj, sel != null)); props.Children.Add(Cmd(Theme.CopyI, Tr("Copiar"), "Ctrl+C", CopyObj, sel != null)); props.Children.Add(Cmd(PasteI, Tr("Colar"), Tr("Ctrl+V. Também funciona em outro título."), PasteObj, clip != null));
    }
    void ArrangeRows()
    {
        Head(Tr("Organizar"), Tr("Início")); void C(Button b) => props.Children.Add(b); (string, Action) A(string l, string to) => (l, () => Align(to)); (string, Action) D(string l, string to) => (l, () => DockTo(to));
        C(Cmd(Theme.UpI, Tr("Frente"), Tr("Trazer para a frente"), () => Reorder(1))); C(Cmd(Theme.DownI, Tr("Trás"), Tr("Mandar para trás"), () => Reorder(-1)));
        C(CmdMenu(AlignI, Tr("Alinhar"), Tr("Encosta ou centraliza no título"), () => new[] { A(Tr("À esquerda"), "Left"), A(Tr("No centro, na horizontal"), "Center"), A(Tr("À direita"), "Right"), ("-", null), A(Tr("Em cima"), "Top"), A(Tr("No meio, na vertical"), "Middle"), A(Tr("Embaixo"), "Bottom") }));
        C(CmdMenu(DockI, Tr("Encaixar"), Tr("Estica até as bordas do título"), () => new[] { D(Tr("Largura toda, onde está"), "Width"), D(Tr("Altura toda, onde está"), "Height"), ("-", null), D(Tr("Na borda de cima"), "Top"), D(Tr("Na borda de baixo"), "Bottom"), D(Tr("Na borda esquerda"), "Left"), D(Tr("Na borda direita"), "Right"), ("-", null), D(Tr("Título inteiro"), "All") }));
        C(Cmd(GroupI, Tr("Agrupar"), Tr("Junta objetos em uma camada (Ctrl+G)"), AskGroup)); if (sel.Name == "Layer") C(Cmd(Theme.UpI, Tr("Desagrupar"), Tr("Tira os objetos de dentro da camada"), Ungroup));
    }

    // ---------- estilos ----------
    static readonly string[] Paint = { "Fill", "Stroke", "Effects" }, TextLook = { "FontFamily", "FontWeight", "FontStyle", "TextEffect", "FontSize" };
    static bool Styled(XElement o) => o.Name.LocalName is not ("Layer" or "Image" or "QRCode"); XElement look;
    /// <summary>Leva cores, contorno e sombra; entre textos, também a fonte.</summary>
    static void Dress(XElement o, XElement from)
    {
        string a = from.Name.LocalName, b = o.Name.LocalName; foreach (var n in Paint) { o.Element(b + "." + n)?.Remove(); if (from.Element(a + "." + n) is { } x) o.Add(new XElement(b + "." + n, x.Nodes())); }
        o.SetAttributeValue("StrokeThickness", (string)from.Attribute("StrokeThickness")); if (a is "TextBlock" or "Ticker" && b is "TextBlock" or "Ticker") foreach (var n in TextLook) if (from.Attribute(n) != null || n is "FontStyle" or "TextEffect" or "FontWeight") o.SetAttributeValue(n, (string)from.Attribute(n));
    }
    static XElement Fill(string c) => new("Brush", new XAttribute("Color", c));
    static XElement Grade(string c1, string c2, bool down) => new("Brush", new XAttribute("Color", c1), new XAttribute("Type", "LinearGradient"), new XAttribute("StartPoint", "0,0"), new XAttribute("EndPoint", down ? "0,1" : "1,0"), new XElement("Brush.Stops", new XElement("GradientStop", new XAttribute("Color", c1)), new XElement("GradientStop", new XAttribute("Color", c2), new XAttribute("Position", "1"))));
    static XElement Glow(string c, double x, double y, double blur) => new("Effect", new XAttribute("Type", "Shadow"), new XAttribute("Mode", "Shadow"), new XAttribute("Color", c), new XAttribute("Offset", $"{F(x)},{F(y)}"), new XAttribute("BlurAmount", F(blur)));
    static XElement Look(XElement fill, XElement fx = null, string line = null, double thick = 0)
    {
        var o = new XElement("Rectangle", new XElement("Rectangle.Fill", fill), new XElement("Rectangle.Stroke", Fill(line ?? "#FF000000"))); if (thick > 0) o.SetAttributeValue("StrokeThickness", F(thick)); if (fx != null) o.Add(new XElement("Rectangle.Effects", fx)); return o;
    }
    /// <summary>Estilos prontos do Faixa, montados com cor, degradê, contorno e sombra que o vMix também desenha.</summary>
    static (string Name, XElement Look)[] Looks(bool text) => text
        ? new[] { (Tr("Branco"), Look(Fill("#FFFFFFFF"))), (Tr("Branco com sombra"), Look(Fill("#FFFFFFFF"), Glow("#B0000000", 0, 4, 5))), (Tr("Branco com contorno"), Look(Fill("#FFFFFFFF"), null, "#FF10151A", 4)), (Tr("Escuro"), Look(Fill("#FF1F2A30"))),
                  (Tr("Amarelo"), Look(Fill("#FFFFD23F"), Glow("#B0000000", 0, 3, 3))), (Tr("Dourado"), Look(Grade("#FFFFE9A8", "#FFC98A1B", true), Glow("#A0000000", 0, 3, 4))), (Tr("Azul com brilho"), Look(Fill("#FFDCF3FF"), Glow("#FF2E9BFF", 0, 0, 9))), (Tr("Sombra dura"), Look(Fill("#FFFFFFFF"), Glow("#FFD63B30", 5, 5, 0))) }
        : new[] { (Tr("Azul"), Look(Grade("#FF1D6FB5", "#FF0E3F73", false))), (Tr("Vermelho"), Look(Grade("#FFD63B30", "#FF8E1B14", false))), (Tr("Grafite"), Look(Grade("#FF3B4650", "#FF161B20", true))), (Tr("Preto translúcido"), Look(Fill("#B0000000"))),
                  (Tr("Branco com sombra"), Look(Fill("#FFF7F8FA"), Glow("#90000000", 0, 6, 8))), (Tr("Dourado"), Look(Grade("#FFF3CB62", "#FFB67A14", true))), (Tr("Verde"), Look(Grade("#FF2E9E4F", "#FF14592A", false))), (Tr("Vidro"), Look(Fill("#38FFFFFF"), Glow("#70000000", 0, 4, 8), "#90FFFFFF", 2)) };
    static readonly Dictionary<string, ImageSource> shots = new();
    /// <summary>Miniatura desenhada pelo próprio motor do Faixa.</summary>
    static ImageSource Shot(bool text, int i)
    {
        string key = text + "/" + i; if (shots.TryGetValue(key, out var im)) return im; var o = new XElement(text ? "TextBlock" : "Rectangle", new XAttribute("Name", "a"), new XAttribute("Location", text ? "0,0,0" : "18,16,0"), new XAttribute("Dimensions", text ? "168,88,0" : "132,56,0"));
        if (text) { o.SetAttributeValue("Text", "Abc"); o.SetAttributeValue("FontFamily", "Segoe UI"); o.SetAttributeValue("FontSize", "54"); o.SetAttributeValue("TextAlign", "Center"); o.SetAttributeValue("VerticalAlign", "Center"); }
        Dress(o, Looks(text)[i].Look); if (text) o.SetAttributeValue("FontWeight", "Bold"); var d = new TitleDoc { Root = new XElement("Composition", new XAttribute("Width", "168"), new XAttribute("Height", "88"), o) };
        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(new Renderer(d).Png(null, 0)); b.EndInit(); b.Freeze(); return shots[key] = b;
    }
    void StyleRows(XElement o)
    {
        if (!Styled(o)) return; bool text = o.Name.LocalName is "TextBlock" or "Ticker"; Head(Tr("Copiar estilo"), Tr("Estilos")); props.Children.Add(Cmd(Theme.CopyI, Tr("Copiar estilo"), Tr("Guarda cores, contorno, sombra e fonte deste objeto"), () => { look = new XElement(o); BuildProps(); })); props.Children.Add(Cmd(BrushI, Tr("Aplicar o copiado"), look == null ? Tr("Copie o estilo de um objeto primeiro") : Tr("Deixa este objeto com o estilo copiado"), () => Edit(() => Dress(o, look), true), look != null));
        Head(Tr("Estilos prontos"), Tr("Estilos")); var g = new UniformGrid { Columns = 8, Rows = 1, Height = 88 }; int i = 0;
        foreach (var (name, l) in Looks(text))
        {
            var b = new Button { ToolTip = name, Width = 112, Margin = new(0, 0, 6, 0), Padding = new(3), Focusable = false, Content = new StackPanel { Children = { new Border { Background = B("#79858C"), CornerRadius = new(3), Child = new Image { Source = Shot(text, i++), Width = 104, Height = 54 } }, new TextBlock { Text = name, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 2, 0, 0) } } } };
            b.Click += (_, _) => Edit(() => { if (text) { string w = Str(o, "FontWeight", "Regular"), it = (string)o.Attribute("FontStyle"), up = (string)o.Attribute("TextEffect"); Dress(o, l); o.SetAttributeValue("FontWeight", w); o.SetAttributeValue("FontStyle", it); o.SetAttributeValue("TextEffect", up); } else Dress(o, l); }, true); g.Children.Add(b);
        }
        props.Children.Add(g);
    }

    // ---------- galeria de animações ----------
    static readonly (string Id, string Tip, string Icon)[] Gallery =
    {
        ("None", Tr("Sem animação"), "M4,5.4 L5.4,4 L10,8.6 L14.6,4 L16,5.4 L11.4,10 L16,14.6 L14.6,16 L10,11.4 L5.4,16 L4,14.6 L8.6,10 Z"), ("Fade", Tr("Aparece aos poucos"), "M2,5 H9 V15 H2 Z M11,5 H13.5 V15 H11 Z M15.5,5 H16.7 V15 H15.5 Z M18.4,5 H19 V15 H18.4 Z"),
        ("Fly", Tr("Vem de uma borda da tela"), "M1,9 H7 V5.5 L12,10 L7,14.5 V11 H1 Z M13.5,5 H19 V15 H13.5 Z"), ("Zoom", Tr("Cresce ou diminui"), "F0 M8,2 A6,6 0 1 1 7.99,2 Z M8,4 A4,4 0 1 0 8.01,4 Z M12,13.4 L13.4,12 L18.5,17 L17,18.5 Z"),
        ("ZoomFade", Tr("Cresce e aparece junto"), "F0 M2,3 H18 V17 H2 Z M3.5,4.5 V15.5 H16.5 V4.5 Z M7,7.5 H13 V12.5 H7 Z"), ("Reveal", Tr("Uma cortina descobre o objeto"), "F0 M2,4 H10 V16 H2 Z M11,4 H18 V16 H11 Z M12.5,5.5 V14.5 H16.5 V5.5 Z"),
        ("Expand", Tr("Abre a partir de uma borda"), "M1,10 L6,5 V8.5 H14 V5 L19,10 L14,15 V11.5 H6 V15 Z"), ("Rotate", Tr("Gira ao entrar"), "M10,3 V0 L15,4.5 L10,9 V6 A5,5 0 1 0 15,11 H18 A8,8 0 1 1 10,3 Z"), ("RotateContinuous", Tr("Gira sem parar"), "M10,3 V0 L14,4 L10,8 V5.5 A5,5 0 0 0 5,10.5 H2.5 A7.5,7.5 0 0 1 10,3 Z M10,17 V20 L6,16 L10,12 V14.5 A5,5 0 0 0 15,9.5 H17.5 A7.5,7.5 0 0 1 10,17 Z"),
        ("Bounce", Tr("Quica ao chegar"), "M1,17 H19 V18.5 H1 Z M14,4 A3.5,3.5 0 1 1 13.99,4 Z M1.5,15 L4.2,7 H5.8 L8.5,15 H7 L5,9 L3,15 Z"), ("Hidden", Tr("Fica escondido durante a etapa"), "M2,9 H18 V11 H2 Z")
    };
    int slot;
    /// <summary>Animações prontas do objeto nesta etapa: até três ou mais lugares, a galeria, os ajustes e a direção.</summary>
    void AnimRows(XElement o, XElement only = null)
    {
        var list = Anims(CompOf(o), storyboard).Where(a => Str(a, "Object") == Str(o, "Name")).ToList(); if (only != null) slot = list.IndexOf(only); slot = Math.Clamp(slot, 0, list.Count); var cur = list.ElementAtOrDefault(slot);
        Head(Tr("Animações prontas")); var box = new StackPanel { Width = 396, Margin = new(0, 0, 10, 0) }; var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 4) }; box.Children.Add(row);
        for (int i = 0; i < Math.Max(3, list.Count + 1); i++)
        {
            int n = i; var t = new ToggleButton { Content = (i + 1).ToString(), IsChecked = i == slot, Width = 24, Height = 22, Margin = new(0, 0, 3, 0), BorderBrush = Line, IsEnabled = i <= list.Count, FontWeight = i < list.Count ? FontWeights.Bold : FontWeights.Normal, Focusable = false, ToolTip = i < list.Count ? list[i].Name.LocalName : Tr("Lugar vazio: escolha uma animação para somar") };
            t.Click += (_, _) => { slot = n; animSel = list.ElementAtOrDefault(n); keySel.Clear(); BuildProps(); line.InvalidateVisual(); }; row.Children.Add(t);
        }
        row.Children.Add(new TextBlock { Text = Animated(o, storyboard) && !IsSeq(cur) ? Tr("Este objeto tem keyframes nesta etapa. Eles valem no lugar.") : cur == null ? Tr("Escolha uma animação") : cur.Name.LocalName, Foreground = Soft, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 0, 0, 0) });
        var g = new UniformGrid { Columns = 6, Rows = 2 }; box.Children.Add(g);
        if (o.Name == "Image") g.Columns = 7; foreach (var (id, tip, icon) in o.Name == "Image" ? Gallery.Concat(SeqGallery) : Gallery)
        {
            var b = new ToggleButton { Height = 42, Margin = new(0, 0, 3, 2), BorderBrush = Line, ToolTip = tip, Focusable = false, IsChecked = cur?.Name.LocalName == id || cur == null && id == "None", Content = new StackPanel { Children = { Theme.Icon(icon, Ink, 17), new TextBlock { Text = id switch { "RotateContinuous" => "RotateCont.", Seq => "ImageSeq.", SeqLoop => "Seq. Loop", _ => id }, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center } } } };
            b.Click += (_, _) => PickAnim(o, cur, id); g.Children.Add(b);
        }
        props.Children.Add(box); if (cur == null) return;

        if (IsSeq(cur)) { SeqAdjust(o, cur); return; }
        Head(Tr("Ajuste"), Tr("Animações")); NumRow(Tr("Atraso s"), Num(cur, "Delay"), v => Edit(() => cur.SetAttributeValue("Delay", v <= 0 ? null : F(v)))); NumRow(Tr("Duração s"), Num(cur, "Duration", 1), v => Edit(() => cur.SetAttributeValue("Duration", F(Math.Max(0, v)))));
        Combo(Tr("Curva"), BarCurve(cur), WithOwn(Curves, BarCurve(cur)), v => Edit(() => SetEase(cur, v)));
        var del = Btn(Tr("Remover"), () => DeleteAnims(cur), Tr("Apaga esta animação (Delete)")); del.Padding = new(10, 0, 10, 0); del.Height = 25; Row("", del);
        Head(Tr("Direção"), Tr("Animações")); var pad = new UniformGrid { Columns = 3, Rows = 3, Width = 108, Height = 100, Margin = new(0, 0, 12, 0) }; string dir = Str(cur, "Direction", "Left");
        foreach (var (id, face, tip) in Ways)
        { var b = new ToggleButton { Content = face, ToolTip = tip, FontSize = 15, IsChecked = dir == id, BorderBrush = Line, Margin = new(0, 0, 2, 2), Focusable = false }; b.Click += (_, _) => Edit(() => cur.SetAttributeValue("Direction", id == "Left" ? null : id), true); pad.Children.Add(b); }
        props.Children.Add(pad);
    }
    void PickAnim(XElement o, XElement cur, string id)
    {
        if (id is Seq or SeqLoop) { PickSeq(o, cur, id); return; } if (IsSeq(cur) && id != "None") cur = null; // as outras somam à sequência, não entram no lugar dela
        if (id == "None") { if (cur != null) DeleteAnims(cur); else BuildProps(); return; }
        if (cur != null) Edit(() => cur.Name = id, true); else { double at = time; time = 0; AddAnim(id); time = at; Changed(true, false); } // na galeria, a animação começa junto com a etapa
    }

    // ---------- tocar pela lista de camadas ----------
    bool previewing;
    /// <summary>Mostra a entrada ou a saída sem sair da aba. No fim, o título volta parado.</summary>
    void Preview(string board)
    {
        bool same = timer.IsEnabled && storyboard == board; Stop(); if (same) { stage.Refresh(); return; } int i = Array.FindIndex(Boards, b => b.Id == board); if (sbBox.SelectedIndex != i) sbBox.SelectedIndex = i; bool still = tabs.SelectedIndex != 3; showStatic = true; TogglePlay(); previewing = still;
    }
    /// <summary>Tocando entrada e saída em sequência, com um segundo de título parado no meio.</summary>
    bool both;
    void PreviewBoth(string first = "TransitionIn") { bool same = both && NextOf(first) is var n && (storyboard == first || storyboard == n); Stop(); if (same) { stage.Refresh(); return; } Preview(first); both = true; }
    static string NextOf(string board) => board switch { "TransitionIn" => "TransitionOut", Swap1 => Swap2, _ => null };
    /// <summary>A etapa que tocava chegou ao fim.</summary>
    void Ended()
    {
        bool pair = both, next = both && NextOf(storyboard) != null; bool still = previewing; Stop(); time = Renderer.Length(doc, storyboard);
        if (next) { Preview(NextOf(storyboard)); both = true; previewing = still; } else if (pair && storyboard == "TransitionOut") sbBox.SelectedIndex = 0; // volta para a entrada, com o título à vista
    }
    const string OutI = "M2,2 V18 L12,10 Z M14,2 H18 V18 H14 Z", BothI = "M1,2 V18 L10,10 Z M10,2 V18 L19,10 Z", ChangeI = "M1,5 H12 V1 L19,7 L12,13 V9 H1 Z M19,15 H8 V11.5 L2,17 L8,22 V18.5 H19 Z";
    /// <summary>Primeiro grupo da aba Animações. Vale para o título inteiro, então aparece mesmo sem nada selecionado.</summary>
    void PlayRows()
    {
        Head(Tr("Reproduzir"), Tr("Animações")); var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 8, 0) };
        void Big(string text, string tip, string icon, Action act)
        {
            var face = new StackPanel { Children = { Theme.Icon(icon, Green, 30), new TextBlock { Text = text, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) } } };
            var b = new Button { Content = face, ToolTip = tip, Width = 68, Height = 84, VerticalContentAlignment = VerticalAlignment.Top, Padding = new(2, 7, 2, 0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Focusable = false }; b.Click += (_, _) => act(); row.Children.Add(b);
        }
        Big(Tr("Entrada"), Tr("Toca a entrada do título. Clicar de novo para."), PlayI, () => Preview("TransitionIn")); Big(Tr("Saída"), Tr("Toca a saída do título. Clicar de novo para."), OutI, () => Preview("TransitionOut")); Big(Tr("Entrada e saída"), Tr("Toca a entrada, espera um segundo e toca a saída"), BothI, () => PreviewBoth());
        Big(Tr("Troca de dados"), Tr("Toca a troca de texto ou imagem no ar: o antigo sai e o novo entra"), ChangeI, () => PreviewBoth(Swap1));
        props.Children.Add(row);
    }

    /// <summary>Lista de camadas escura, com a linha escolhida em verde.</summary>
    static readonly string LayerXaml = """
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TreeViewItem'>
  <Setter Property='Foreground' Value='#E8EBEE'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TreeViewItem'><StackPanel>
    <Border x:Name='b' Background='Transparent' Padding='4,3' SnapsToDevicePixels='True'><DockPanel>
      <ToggleButton x:Name='e' Width='14' Focusable='False' ClickMode='Press' IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'><Path x:Name='a' HorizontalAlignment='Center' VerticalAlignment='Center' Fill='#98A3AD' Data='M0,0 L5,4 L0,8 Z'/></Border>
        <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='a' Property='Data' Value='M0,0 L8,0 L4,5 Z'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
      <ContentPresenter x:Name='PART_Header' ContentSource='Header'/></DockPanel></Border>
    <ItemsPresenter x:Name='i' Margin='14,0,0,0'/></StackPanel>
    <ControlTemplate.Triggers><Trigger Property='HasItems' Value='False'><Setter TargetName='e' Property='Visibility' Value='Hidden'/></Trigger><Trigger Property='IsExpanded' Value='False'><Setter TargetName='i' Property='Visibility' Value='Collapsed'/></Trigger>
      <Trigger SourceName='b' Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#2C3238'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#24803F'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
</Style>
""";
}