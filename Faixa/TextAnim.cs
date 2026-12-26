using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Animação do texto por letra, palavra ou linha. Uma por etapa: TextAnim [For] By Fx Start Step Dur Order Ease.</summary>
public static class TextAnim
{
    public static readonly (string, string)[] Parts = { ("", Tr("Texto inteiro")), ("Letter", Tr("Letras")), ("Word", Tr("Palavras")), ("Line", Tr("Linhas")) };
    public static readonly (string, string)[] Effects = { ("Fade", Tr("Surgir com fade")), ("Rise", Tr("Subir")), ("Drop", Tr("Descer")), ("Slide", Tr("Deslizar")), ("Zoom", Tr("Crescer")), ("Type", Tr("Surgir sem fade")) };
    public static readonly (string, string)[] Orders = { ("", Tr("Do começo ao fim")), ("Back", Tr("Do fim ao começo")), ("Center", Tr("Do meio para fora")), ("Mix", Tr("Embaralhada")) };

    public static XElement Of(XElement o, string board) => o.Name != "TextBlock" ? null : o.Elements(Ed + "TextAnim").FirstOrDefault(e => Str(e, "For", "TransitionIn") == board);
    public static void Set(XElement o, string board, string by)
    {
        var e = Of(o, board); if (by == "") { e?.Remove(); return; }
        if (e == null) { o.Add(e = new XElement(Ed + "TextAnim", new XAttribute("Fx", "Rise"), new XAttribute("Start", "0"), new XAttribute("Dur", "0.4"))); if (board != "TransitionIn") e.SetAttributeValue("For", board); }
        e.SetAttributeValue("By", by); e.SetAttributeValue("Step", by == "Letter" ? "0.03" : "0.12");
    }

    /// <summary>As duas prontas: cada letra aparece de uma vez, ou surge aos poucos.</summary>
    public static readonly (string Fx, string Name, string Tip)[] Quick = { ("Type", Tr("Letra por letra"), Tr("Cada letra aparece de uma vez, uma depois da outra")), ("Fade", Tr("Letra por letra com fade"), Tr("Cada letra surge aos poucos, uma depois da outra")) };
    public static bool IsQuick(XElement o, string board, string fx) => Of(o, board) is { } a && Str(a, "By") == "Letter" && Str(a, "Fx", "Rise") == fx;
    public static void SetQuick(XElement o, string board, string fx)
    {
        Set(o, board, "Letter"); var a = Of(o, board); a.SetAttributeValue("Fx", fx); a.SetAttributeValue("Step", fx == "Type" ? "0.05" : "0.04"); a.SetAttributeValue("Dur", "0.3");
    }

    /// <summary>Trechos do texto já posicionados pela diagramação completa, para o fim da animação coincidir com o texto parado.</summary>
    public static List<(string Text, Rect At)> Split(FormattedText ft, double x, double y, string by, string real = null)
    {
        var r = new List<(string, Rect)>(); if (real?.Length != ft.Text.Length) real = ft.Text; var all = System.Globalization.StringInfo.ParseCombiningCharacters(ft.Text); int from = -1; Rect box = default;
        void Close(int to) { if (from >= 0) r.Add((real[from..to].TrimEnd(), box)); from = -1; }
        for (int i = 0; i < all.Length; i++)
        {
            int a = all[i], b = i + 1 < all.Length ? all[i + 1] : ft.Text.Length; bool space = char.IsWhiteSpace(ft.Text[a]);
            if (space) { if (by != "Line" || ft.Text[a] is '\n' or '\r') Close(a); continue; }
            var g = ft.BuildHighlightGeometry(new Point(x, y), a, b - a); if (g == null || g.Bounds.IsEmpty) continue; var at = g.Bounds;
            if (from >= 0 && Math.Abs(at.Top - box.Top) > 1) Close(a); // a quebra automática também separa
            if (from < 0) { from = a; box = at; } else box.Union(at); if (by == "Letter") Close(b);
        }
        Close(ft.Text.Length); return r;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<XElement, Tuple<string, int>> counts = new();
    /// <summary>Quantos trechos a animação tem. Medir letra por letra custa, então só refaz quando o texto muda.</summary>
    static int Count(XElement o, XElement a)
    {
        int Now() { var (ft, x, y, _, _) = Renderer.LayOf(o, null); return Split(ft, x, y, Str(a, "By", "Letter")).Count; } if (NowText.On(o)) return Now(); var b = Renderer.Box(o); var key = Str(a, "By", "Letter") + b.Width + "x" + b.Height + string.Join("\n", o.Attributes());
        if (counts.TryGetValue(a, out var had) && had.Item1 == key) return had.Item2; int n = Now(); counts.AddOrUpdate(a, Tuple.Create(key, n)); return n;
    }

    /// <summary>Quando cada trecho começa, em ordem, contado do início da animação.</summary>
    public static double[] Offsets(XElement o, XElement a) { double s = Num(a, "Start"); return Starts(a, Count(o, a)).Select(t => t - s).Distinct().OrderBy(t => t).ToArray(); }

    static double[] Starts(XElement a, int n)
    {
        double s = Num(a, "Start"), step = Math.Max(0, Num(a, "Step", .05)); var rank = Enumerable.Range(0, n);
        IEnumerable<double> order = Str(a, "Order") switch { "Back" => rank.Select(i => (double)(n - 1 - i)), "Center" => rank.Select(i => Math.Abs(i - (n - 1) / 2.0)), "Mix" => rank.Select(i => (double)((i * 7919L + 13) % Math.Max(1, n))), _ => rank.Select(i => (double)i) };
        return order.Select(i => s + i * step).ToArray();
    }
    public static double End(XElement o, string board)
    {
        var a = Of(o, board); if (a == null) return 0; var st = Starts(a, Count(o, a)); return st.Length == 0 ? 0 : st.Max() + (Str(a, "Fx") == "Type" ? 0 : Num(a, "Dur", .4));
    }

    /// <summary>Sobreposição: quantos trechos ficam em transição ao mesmo tempo. É a duração de cada um dividida pelo intervalo entre eles.</summary>
    public static double Overlap(XElement a) => Num(a, "Step", .05) is > .00001 and var step ? Num(a, "Dur", .4) / step : 0;
    /// <summary>Muda a sobreposição sem mudar o tempo total da animação.</summary>
    public static void SetOverlap(XElement o, string board, double many)
    {
        if (Of(o, board) is not { } a || Str(a, "Fx") == "Type") return; many = Math.Clamp(many, .1, 200); int n = Count(o, a); if (n < 2) return;
        double total = Math.Max(.05, End(o, board) - Num(a, "Start")); var one = new XElement(a); one.SetAttributeValue("Start", 0); one.SetAttributeValue("Step", 1); double last = Starts(one, n).Max(), step = total / (last + many);
        string G(double v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture); a.SetAttributeValue("Step", G(step)); a.SetAttributeValue("Dur", G(step * many));
    }
    public static string Unit(XElement a) => Str(a, "By") switch { "Word" => Tr("palavras"), "Line" => Tr("linhas"), _ => Tr("caracteres") };

    /// <summary>Estica ou encurta tudo em proporção, para a animação inteira durar o tempo pedido.</summary>
    public static void Fit(XElement o, string board, double total)
    {
        if (Of(o, board) is not { } a) return; double dur = Str(a, "Fx") == "Type" ? 0 : Num(a, "Dur", .4), now = End(o, board) - Num(a, "Start"); if (now < .0001) return; double k = total / now; string G(double v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        a.SetAttributeValue("Step", G(Num(a, "Step", .05) * k)); if (dur > 0) a.SetAttributeValue("Dur", G(dur * k));
    }

    /// <summary>Desenha o texto neste instante, um trecho de cada vez.</summary>
    public static void Draw(ContainerVisual into, XElement o, XElement a, bool leaving, double t, Brush fill, Pen pen)
    {
        var (ft, x, y, sx, _) = Renderer.LayOf(o, fill); var parts = Split(ft, x, y, Str(a, "By", "Letter"), Renderer.Real(o)); var st = Starts(a, parts.Count); double dur = Math.Max(.001, Num(a, "Dur", .4)), size = Num(o, "FontSize", Renderer.DefaultFont); string fx = Str(a, "Fx", "Rise"), ease = Str(a, "Ease", "Desacelera"); Rect? whole = fill is SolidColorBrush && pen?.Brush is null or SolidColorBrush ? null : ft.BuildGeometry(new Point(x, y)).Bounds;
        for (int i = 0; i < parts.Count; i++)
        {
            double u = fx == "Type" ? (t >= st[i] ? 1 : 0) : Easing(ease, (t - st[i]) / dur), p = leaving ? 1 - u : u; if (p <= .0001) continue; var at = parts[i].At; var v = new DrawingVisual { Opacity = Math.Clamp(p, 0, 1) };
            v.Transform = fx switch { "Rise" => new TranslateTransform(0, (1 - p) * size * .7), "Drop" => new TranslateTransform(0, (p - 1) * size * .7), "Slide" => new TranslateTransform((p - 1) * size * .9, 0), "Zoom" => new ScaleTransform(p, p, at.X + at.Width / 2, at.Y + at.Height / 2), _ => Transform.Identity };
            using (var dc = v.RenderOpen()) { var one = Renderer.Piece(o, parts[i].Text, ft, fill); Renderer.Letters(dc, o, one, at.TopLeft, fill, pen, whole, parts[i].Text); }
            into.Children.Add(v);
        }
        if (sx != 1) into.Transform = new ScaleTransform(sx, 1);
    }

    /// <summary>O vMix não anima trechos: a etapa vira um aparecer com a mesma duração.</summary>
    public static void Bake(XElement o)
    {
        foreach (var board in KeyBoards)
        {
            if (Of(o, board) is not { } a || Animated(o, board) || Anims(CompOf(o), board).Any(x => Str(x, "Object") == Str(o, "Name"))) continue;
            Storyboard(CompOf(o), board, true).Element("Storyboard.Animations").Add(new XElement("Fade", new XAttribute("Object", Str(o, "Name")), new XAttribute("Delay", F(Num(a, "Start"))), new XAttribute("Duration", F(Math.Max(.05, End(o, board) - Num(a, "Start"))))));
        }
    }
}