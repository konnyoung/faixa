using System.Windows;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>
/// Vínculos entre objetos da mesma composição. O resultado é gravado em Location e Dimensions,
/// então palco, ao vivo e exportação usam a mesma posição sem saber que existe um vínculo.
/// </summary>
public static class Follow
{
    static string A(string n) => "{" + Ed.NamespaceName + "}" + n;
    /// <summary>Nome do objeto seguido. Com vários, é o principal: só o movimento dele é acompanhado.</summary>
    public static readonly string Of = A("Follow");
    /// <summary>Como segue em cada eixo: Size, Left/Top, Center, Right/Bottom, After, Before ou None.</summary>
    public static readonly string H = A("FollowH"), V = A("FollowV");
    /// <summary>Folga para fora do alvo: esquerda, cima, direita, baixo.</summary>
    public static readonly string Pad = A("Pad");
    /// <summary>Mínimo e máximo; zero é sem limite.</summary>
    public static readonly string LimW = A("LimitW"), LimH = A("LimitH");
    /// <summary>Acompanha também a animação do alvo.</summary>
    public static readonly string Motion = A("Motion");
    /// <summary>Ao seguir um texto, usa a caixa dele em vez do que está escrito.</summary>
    public static readonly string ByBox = A("FollowBox");
    /// <summary>Largura que o texto pode ocupar, calculada a partir do máximo de quem o segue.</summary>
    public static readonly string Cap = A("Cap");

    public static readonly (string Id, string Label)[] ModesH = { ("None", Tr("Não seguir")), ("Size", Tr("Mesma largura")), ("Left", Tr("Borda esquerda")), ("Center", Tr("Centro")), ("Right", Tr("Borda direita")), ("After", Tr("Depois dele")), ("Before", Tr("Antes dele")) };
    public static readonly (string Id, string Label)[] ModesV = { ("None", Tr("Não seguir")), ("Size", Tr("Mesma altura")), ("Left", Tr("Borda de cima")), ("Center", Tr("Centro")), ("Right", Tr("Borda de baixo")), ("After", Tr("Abaixo dele")), ("Before", Tr("Acima dele")) };

    /// <summary>Um alvo a mais, gravado dentro de quem segue: Name e Box.</summary>
    static readonly XName Also = Ed + "Also";
    /// <summary>Um objeto seguido. Box usa a caixa do texto em vez do que está escrito.</summary>
    public readonly record struct Link(XElement To, bool Box) { public string Name => Str(To, "Name"); }

    /// <summary>Todos os objetos seguidos que existem na composição, com o principal primeiro.</summary>
    public static List<Link> Links(XElement o)
    {
        var r = new List<Link>(); if (o.Parent == null || (o.Attribute(Of) == null && o.Element(Also) == null)) return r; var near = Objects(o.Parent).Where(x => x != o).ToList();
        void One(string n, bool box) { if (n != "" && near.FirstOrDefault(x => Str(x, "Name") == n) is { } t && r.All(l => l.To != t)) r.Add(new(t, box)); }
        One(Str(o, Of), Str(o, ByBox) == "True"); foreach (var e in o.Elements(Also)) One(Str(e, "Name"), Str(e, "Box") == "True"); return r;
    }
    static void SetLinks(XElement o, List<Link> all)
    {
        if (all.Count == 0) { Stop(o); return; } o.Elements(Also).Remove(); Put(o, Of, all[0].Name); Put(o, ByBox, all[0].Box && all[0].To.Name == "TextBlock" ? "True" : null);
        foreach (var l in all.Skip(1)) o.Add(new XElement(Also, new XAttribute("Name", l.Name), l.Box && l.To.Name == "TextBlock" ? new XAttribute("Box", "True") : null));
    }
    /// <summary>Passa a seguir mais um, sem mexer nas folgas.</summary>
    public static void Add(XElement o, XElement t) { var all = Links(o); if (all.Count == 0) Start(o, t); else if (all.All(l => l.To != t)) { all.Add(new(t, false)); SetLinks(o, all); } }
    /// <summary>Deixa de seguir este. Saindo o principal, o próximo assume.</summary>
    public static void Drop(XElement o, string name) { var all = Links(o); if (all.RemoveAll(l => l.Name == name) > 0 || Follows(o, name)) SetLinks(o, all); }
    static bool Follows(XElement o, string name) => Str(o, Of) == name || o.Elements(Also).Any(e => Str(e, "Name") == name);
    /// <summary>Solta os alvos que não existem mais na composição.</summary>
    public static void Loose(XElement o) { if (o.Attribute(Of) != null || o.Element(Also) != null) SetLinks(o, Links(o)); }
    public static void SetMain(XElement o, XElement t) => SetLinks(o, Links(o).OrderBy(l => l.To == t ? 0 : 1).ToList());
    public static void SetBox(XElement o, XElement t, bool box) => SetLinks(o, Links(o).Select(l => l.To == t ? l with { Box = box } : l).ToList());
    public static void Renamed(XElement o, string old, string name) { if (Str(o, Of) == old) o.SetAttributeValue(Of, name); foreach (var e in o.Elements(Also)) if (Str(e, "Name") == old) e.SetAttributeValue("Name", name); }

    /// <summary>O principal.</summary>
    public static XElement Target(XElement o) => Links(o) is { Count: > 0 } all ? all[0].To : null;
    /// <summary>Os que contam agora: texto vazio e objeto oculto não ocupam lugar. Se nenhum contar, vale o principal.</summary>
    static List<Link> Counted(XElement o)
    {
        var all = Links(o); if (all.Count < 2) return all; var on = all.Where(l => Str(l.To, "Visible") != "False" && (l.Box || l.To.Name != "TextBlock" || Str(l.To, "Text").Trim() != "")).ToList(); return on.Count > 0 ? on : all.Take(1).ToList();
    }
    /// <summary>Quem serve de referência no formato do vMix, que só conhece um: o principal, ou o próximo se ele não ocupa lugar.</summary>
    public static XElement Lead(XElement o) => Counted(o) is { Count: > 0 } on ? on[0].To : null;
    /// <summary>Área que envolve todos os seguidos.</summary>
    static (Rect Area, XElement Lead) Frame(XElement o) { var on = Counted(o); if (on.Count == 0) return (default, null); var r = Seen(on[0]); foreach (var l in on.Skip(1)) r.Union(Seen(l)); return (r, on[0].To); }
    public static bool Moves(XElement o) => Str(o, Motion) == "True";
    /// <summary>Quem este objeto pode seguir sem formar um círculo.</summary>
    public static IEnumerable<XElement> Choices(XElement o) => o.Parent == null ? Enumerable.Empty<XElement>() : Objects(o.Parent).Where(x => x != o && !Chain(x).Contains(o));
    static HashSet<XElement> Chain(XElement o) { var seen = new HashSet<XElement>(); void Go(XElement x) { foreach (var l in Links(x)) if (seen.Add(l.To)) Go(l.To); } Go(o); return seen; }

    /// <summary>Área que os outros enxergam, como fica no ar: em texto, o que está escrito; no resto, a caixa. Já com a escala e a posição em que a animação termina.</summary>
    public static Rect Area(XElement o) => OnAir(o, Ink(o));
    /// <summary>Leva uma área da caixa para a pose em que o objeto fica no ar. A rotação não conta.</summary>
    static Rect OnAir(XElement o, Rect r)
    {
        var k = PoseAt(o, null, 0); if (k is { X: 0, Y: 0, SX: 1, SY: 1, W: 1, H: 1 }) return r; var b = Renderer.Box(o); var a = AnchorOf(o);
        if ((k.W != 1 || k.H != 1) && Renderer.IsShape(o)) { r = Renderer.Shown(o, null, 0); r.Offset(b.X, b.Y); }
        double sx = Math.Max(0, k.SX), sy = Math.Max(0, k.SY), ax = b.X + a.X * b.Width, ay = b.Y + a.Y * b.Height; return new Rect(ax + (r.X - ax) * sx + k.X, ay + (r.Y - ay) * sy + k.Y, r.Width * sx, r.Height * sy);
    }
    /// <summary>Projetos de antes de a escala contar: refaz as folgas para tudo abrir onde estava.</summary>
    public static void Upgrade(XElement root)
    {
        if (root.Attribute(Mark) != null) return; root.SetAttributeValue(Mark, "1"); if (!Has(root)) return;
        foreach (var o in root.Descendants().Where(e => IsObject(e) && e.Parent.Name == "Composition").ToList()) if (Links(o).Any(l => OnAir(l.To, Renderer.Box(l.To)) != Renderer.Box(l.To))) Absorb(o);
    }
    public static readonly string Mark = A("FollowPose");

    /// <summary>A mesma área, sem a pose.</summary>
    public static Rect Ink(XElement o)
    {
        var b = Renderer.Box(o); if (o.Name != "TextBlock") return b; var r = Renderer.TextRect(o); r.Offset(b.X, b.Y); return r;
    }

    public static bool UsesBox(XElement o) => Str(o, ByBox) == "True";
    /// <summary>A medida do alvo muda quando o texto dele muda. A caixa só muda junto se for automática.</summary>
    public static bool Tracks(XElement o) => Counted(o) is { Count: > 0 } on && Tracks(on[0]);
    static bool Tracks(Link l) => l.To.Name == "TextBlock" && (!l.Box || Str(l.To, "AutoSize") == "WidthAndHeight");
    /// <summary>Textos que também mudam a medida, mas que o formato do vMix não acompanha.</summary>
    public static List<string> Unheard(XElement o) { var lead = Lead(o); return Links(o).Where(l => l.To != lead && Tracks(l)).Select(l => l.Name).ToList(); }
    static Rect Seen(Link l) => l.Box ? OnAir(l.To, Renderer.Box(l.To)) : Area(l.To);

    static bool Has(XElement root) => root.Descendants().Any(e => e.Attribute(Of) != null || e.Attribute(Cap) != null);

    /// <summary>Recalcula todos os vínculos. Chamar depois de qualquer mudança no documento.</summary>
    public static void Apply(XElement root)
    {
        SameText.Apply(root); if (!Has(root)) return; var all = root.Descendants().Where(e => IsObject(e) && e.Parent.Name == "Composition").ToList(); bool many = all.Any(o => o.Element(Also) != null);
        // com vários alvos o limite depende de onde cada texto começa, e um texto pode seguir outro objeto: a segunda volta usa os lugares já certos
        for (int turn = 0; turn < (many ? 2 : 1); turn++)
        {
            var caps = new Dictionary<XElement, double>(); foreach (var o in all) if (Str(o, H, "None") == "Size" && Vec(o, LimW, 0, 0)[1] is > 0 and var max) Limit(o, max, caps);
            foreach (var o in all) Put(o, Cap, caps.TryGetValue(o, out var c) ? F(c) : null);
            var done = new HashSet<XElement>(); foreach (var o in all) Solve(o, done);
        }
    }
    /// <summary>Quanto cada texto seguido pode ocupar para que todos juntos caibam na largura máxima.</summary>
    static void Limit(XElement o, double max, Dictionary<XElement, double> caps)
    {
        var on = Counted(o); var texts = on.Where(l => !l.Box && l.To.Name == "TextBlock").Select(l => { var b = OnAir(l.To, Renderer.Box(l.To)); double a = AlignOf(l.To); return (T: l.To, At: a, X: b.X + b.Width * a, K: Math.Max(.01, PoseAt(l.To, null, 0).SX)); }).ToList(); if (texts.Count == 0) return;
        var p = Vec(o, Pad, 0, 0, 0, 0); double c = Math.Max(1, max - p[0] - p[2]), at = texts[0].At; var same = texts.Where(t => t.At == at).Select(t => t.X); var still = on.Where(l => l.Box || l.To.Name != "TextBlock").Select(Seen).ToList();
        double lo = at == 0 ? same.Concat(still.Select(r => r.Left)).Min() : at == 1 ? same.Concat(still.Select(r => r.Right)).Max() - c : same.Average() - c / 2;
        foreach (var t in texts)
        {
            double room = t.At == 0 ? lo + c - t.X : t.At == 1 ? t.X - lo : 2 * Math.Min(t.X - lo, lo + c - t.X); if (room <= 1 || room > c) room = c; room /= t.K; // fora da área possível: vale o limite inteiro. O texto se espreme antes da escala dele
            caps[t.T] = caps.TryGetValue(t.T, out var was) ? Math.Min(was, room) : room;
        }
    }
    static double AlignOf(XElement t) => Str(t, "TextAlign") switch { "Center" => .5, "Right" => 1, _ => 0 };
    static void Put(XElement o, string a, string v) { if ((string)o.Attribute(a) != v) o.SetAttributeValue(a, v); }

    static void Solve(XElement o, HashSet<XElement> done)
    {
        if (!done.Add(o) || Links(o) is not { Count: > 0 } links) return; foreach (var l in links) Solve(l.To, done);
        var b = Renderer.Box(o); var (a, t) = Frame(o); var p = Vec(o, Pad, 0, 0, 0, 0); double at = AlignOf(t);
        var (x, w) = Axis(Str(o, H, "None"), a.X, a.Width, b.X, b.Width, p[0], p[2], Vec(o, LimW, 0, 0), at);
        var (y, h) = Axis(Str(o, V, "None"), a.Y, a.Height, b.Y, b.Height, p[1], p[3], Vec(o, LimH, 0, 0), .5);
        if (o.Name == "Layer" && Inner(o) is { } c && b.Width > 0 && b.Height > 0 && (Math.Abs(w - b.Width) > .001 || Math.Abs(h - b.Height) > .001))
        { Put(c, "Width", F(Num(c, "Width", b.Width) * w / b.Width)); Put(c, "Height", F(Num(c, "Height", b.Height) * h / b.Height)); } // a camada muda de tamanho sem esticar o conteúdo
        Put(o, "Location", $"{F(x)},{F(y)},0"); Put(o, "Dimensions", $"{F(w)},{F(h)},0");
    }

    static (double Pos, double Size) Axis(string mode, double tp, double ts, double p, double s, double a, double b, double[] lim, double at)
    {
        switch (mode)
        {
            case "Size":
                double want = ts + a + b, size = Math.Max(1, want); size = Math.Max(size, lim[0]); if (lim[1] > 0) size = Math.Min(size, lim[1]); // em conflito, o máximo vence
                return (tp - a + (want - size) * at, size);
            case "Left": return (tp - a, s);
            case "Right": return (tp + ts + b - s, s);
            case "Center": return (tp + (ts - s) / 2 - a, s);
            case "After": return (tp + ts + a, s);
            case "Before": return (tp - s - a, s);
            default: return (p, s);
        }
    }

    /// <summary>O usuário moveu ou redimensionou um objeto vinculado: a diferença vira folga.</summary>
    public static void Absorb(XElement o)
    {
        var (r, t) = Frame(o); if (t == null) return; var b = Renderer.Box(o); var p = Vec(o, Pad, 0, 0, 0, 0);
        void One(string mode, double tp, double ts, double pos, double s, int i, int j)
        {
            if (mode == "Size")
            {
                // Só mudou de lugar: desloca as folgas sem mexer na soma, para a sobra do mínimo não virar folga.
                var (was, len) = Axis(mode, tp, ts, pos, s, p[i], p[j], Vec(o, i == 0 ? LimW : LimH, 0, 0), i == 0 ? AlignOf(t) : .5);
                if (Math.Abs(len - s) < .1) { p[i] += was - pos; p[j] -= was - pos; return; }
            }
            switch (mode)
            {
                case "Size": p[i] = tp - pos; p[j] = pos + s - tp - ts; break;
                case "Left": p[i] = tp - pos; break;
                case "Right": p[j] = pos + s - tp - ts; break;
                case "Center": p[i] = tp + (ts - s) / 2 - pos; break;
                case "After": p[i] = pos - tp - ts; break;
                case "Before": p[i] = tp - s - pos; break;
            }
        }
        One(Str(o, H, "None"), r.X, r.Width, b.X, b.Width, 0, 2); One(Str(o, V, "None"), r.Y, r.Height, b.Y, b.Height, 1, 3); SetPad(o, p);
    }
    public static void SetPad(XElement o, double[] p) => Put(o, Pad, p.All(v => Math.Abs(v) < .005) ? null : string.Join(",", p.Select(F)));

    // ---------- escala de quem segue ----------
    /// <summary>Quanto a pose final estica a caixa. Seguindo o tamanho de alguém, isso multiplicaria a medida do alvo.</summary>
    static (double SX, double SY, double WX, double WY) Stretch(XElement o)
    {
        if (o.Name.LocalName is "TextBlock" or "QRCode") return (1, 1, 1, 1); double Ok(double v) => v > .001 ? v : 1; // sem escala, não há o que dividir
        var k = PoseAt(o, null, 0); bool s = Renderer.IsShape(o); return (Ok(k.SX), Ok(k.SY), s ? Ok(k.W) : 1, s ? Ok(k.H) : 1);
    }
    /// <summary>Por quanto a escala está multiplicando a medida seguida, em cada eixo.</summary>
    public static (double X, double Y) Excess(XElement o)
    {
        if (Target(o) == null) return (1, 1); var k = Stretch(o); return (Str(o, H) == "Size" ? k.SX * k.WX : 1, Str(o, V) == "Size" ? k.SY * k.WY : 1);
    }
    /// <summary>Faz a escala terminar em 100%, com a mesma animação em proporção. Com "box", a caixa assume o tamanho que se via e nada muda na tela.</summary>
    public static void Settle(XElement o, bool h, bool v, bool box)
    {
        var (sx, sy, wx, wy) = Stretch(o); if (!h) sx = wx = 1; if (!v) sy = wy = 1; if (new[] { sx, sy, wx, wy }.All(k => Math.Abs(k - 1) < .0001)) return;
        var c = Renderer.Place(o, PoseAt(o, null, 0)).Center;
        void One(string p, double x, double y)
        {
            if (x == 1 && y == 1) return; foreach (var b in KeyBoards) if (Track(o, b, p) is { Count: > 0 } tr) SetTrack(o, b, p, tr.Select(k => k with { A = k.A / x, B = k.B / y }).ToList());
            var s = Vec(o, StillOf(p), 1, 1); if (x != 1) s[0] = 1; if (y != 1) s[1] = 1; o.SetAttributeValue(StillOf(p), s[0] == 1 && s[1] == 1 ? null : $"{F(s[0])},{F(s[1])}");
        }
        One("Scale", sx, sy); One("Size", wx, wy); if (!box) return;
        var d = Vec(o, "Dimensions", 100, 100, 0); o.SetAttributeValue("Dimensions", $"{F(d[0] * sx * wx)},{F(d[1] * sy * wy)},0");
        var by = c - Renderer.Place(o, PoseAt(o, null, 0)).Center; var l = Vec(o, "Location", 0, 0, 0); o.SetAttributeValue("Location", $"{F(l[0] + by.X)},{F(l[1] + by.Y)},0");
    }

    /// <summary>Começa a seguir sem dar um salto: a folga nasce da posição atual, igual dos dois lados.</summary>
    public static void Start(XElement o, XElement t)
    {
        if (t == null) { Stop(o); return; }
        Prop(o, "Bounding")?.Remove(); o.Elements(Also).Remove(); o.SetAttributeValue(Of, Str(t, "Name")); if (o.Attribute(H) == null) o.SetAttributeValue(H, "Size"); if (t.Name != "TextBlock") o.SetAttributeValue(ByBox, null);
        Settle(o, Str(o, H) == "Size", Str(o, V) == "Size", true); var b = Renderer.Box(o); var r = Frame(o).Area; double l = r.X - b.X; if (l is < 0 or > 200) l = 24; SetPad(o, new[] { l, 0, l, 0 });
        if (Str(o, V, "None") is not "None") { double y = r.Y - b.Y; if (y is < 0 or > 200) y = 12; SetPad(o, new[] { l, y, l, y }); }
    }
    /// <summary>Troca o modo de um eixo. Prender em uma borda mantém o lugar; mesmo tamanho começa com folgas iguais.</summary>
    public static void SetMode(XElement o, string axis, string mode)
    {
        if (Target(o) == null) return; if (mode == "Size" && Str(o, axis) != "Size") Settle(o, axis == H, axis == V, true); o.SetAttributeValue(axis, mode == "None" ? null : mode); int i = axis == H ? 0 : 1; var p = Vec(o, Pad, 0, 0, 0, 0); if (mode != "Size") { p[i] = p[i + 2] = 0; SetPad(o, p); Absorb(o); return; }
        var b = Renderer.Box(o); var r = Frame(o).Area; double d = i == 0 ? r.X - b.X : r.Y - b.Y; if (d is < 0 or > 200) d = i == 0 ? 24 : 12; p[i] = p[i + 2] = d; SetPad(o, p);
    }
    public static void Stop(XElement o) { o.Elements(Also).Remove(); foreach (var a in new[] { Of, H, V, Pad, LimW, LimH, Motion, ByBox }) o.SetAttributeValue(a, null); }

    // ---------- títulos do vMix com Bounding ----------
    /// <summary>Texto de caixa automática mudou: refaz a caixa dele e a de quem o acompanha pelo recurso do próprio formato.</summary>
    public static void TextChanged(XElement t)
    {
        if (t.Name != "TextBlock" || Str(t, "AutoSize") != "WidthAndHeight") return; var b = Renderer.Box(t); var r = Renderer.TextRect(t);
        t.SetAttributeValue("Location", $"{F(b.X + r.X)},{F(b.Y + r.Y)},0"); t.SetAttributeValue("Dimensions", $"{F(r.Width)},{F(r.Height)},0"); Native(t, 0);
    }
    static void Native(XElement t, int depth)
    {
        if (depth > 8 || t.Parent == null) return; var b = Renderer.Box(t);
        foreach (var o in Objects(t.Parent).Where(o => o != t && o.Attribute(Of) == null && Str(Prop(o, "Bounding")?.Element("Bounding"), "Object") == Str(t, "Name")).ToList())
        {
            var p = Vec(Prop(o, "Bounding").Element("Bounding"), "Padding", 0, 0, 0, 0);
            o.SetAttributeValue("Location", $"{F(b.X - p[0])},{F(b.Y - p[1])},0"); o.SetAttributeValue("Dimensions", $"{F(Math.Max(1, b.Width + p[0] + p[2]))},{F(Math.Max(1, b.Height + p[1] + p[3]))},0"); Native(o, depth + 1);
        }
    }

    /// <summary>Na exportação, "mesma largura" vira o Bounding do vMix, e o texto seguido ganha caixa automática.</summary>
    public static void Bake(XElement root, Dictionary<XElement, Rect> written)
    {
        // quem segue uma caixa fixa sai com o tamanho pronto; decide antes, porque o laço torna textos automáticos
        foreach (var o in root.Descendants().Where(e => IsObject(e) && e.Parent.Name == "Composition" && (Lead(e)?.Name != "TextBlock" || Tracks(e))).ToList())
        {
            if (o.Name == "Layer" || Str(o, H, "None") != "Size" || Lead(o) is not { } t) continue; Rect a;
            if (t.Name == "TextBlock")
            {
                if (!written.TryGetValue(t, out a)) continue; // texto espremido ou com quebra: fica no tamanho exportado
                // a caixa encolhe até as letras, e o vMix escala e gira pelo centro dela: compensa para as letras não saírem do lugar
                var still = new Pose(0, 0, 1, 1, 0, 1); var tb = Renderer.Box(t); var spot = Renderer.Place(t, still, null, new Point((a.X + a.Width / 2 - tb.X) / Math.Max(1, tb.Width), (a.Y + a.Height / 2 - tb.Y) / Math.Max(1, tb.Height))).Anchor;
                t.SetAttributeValue("Location", $"{F(a.X)},{F(a.Y)},0"); t.SetAttributeValue("Dimensions", $"{F(a.Width)},{F(a.Height)},0"); var by = spot - Renderer.Place(t, still, null, new Point(.5, .5)).Anchor; if (by.Length > .001) a.Offset(by);
                foreach (var (k, v) in new[] { ("AutoSize", "WidthAndHeight"), ("TextWordWrapping", "NoWrap"), ("Location", $"{F(a.X)},{F(a.Y)},0"), ("Dimensions", $"{F(a.Width)},{F(a.Height)},0") }) t.SetAttributeValue(k, v);
            }
            else a = Renderer.Box(t);
            var b = Renderer.Box(o); var p = Prop(o, "Bounding", true); p.RemoveAll();
            p.Add(new XElement("Bounding", new XAttribute("Object", Str(t, "Name")), new XAttribute("Padding", string.Join(",", new[] { a.X - b.X, a.Y - b.Y, b.Right - a.Right, b.Bottom - a.Bottom }.Select(F)))));
        }
    }
}
