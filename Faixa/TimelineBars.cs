using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Animações prontas e de texto na linha do tempo: uma linha para cada, com barra, tempos e opções.</summary>
public partial class MainWindow
{
    const string TextBar = "BarText"; static bool IsBar(string p) => p?.StartsWith("Bar") == true;
    IEnumerable<XElement> ReadyOf(XElement o) => Anims(doc.Root, storyboard).Where(a => Str(a, "Object") == Str(o, "Name"));
    /// <summary>Linhas de barra do objeto: Bar0, Bar1... para as prontas e BarText para a do texto.</summary>
    IEnumerable<string> BarsOf(XElement o) => ReadyOf(o).Select((_, i) => "Bar" + i).Concat(TextAnim.Of(o, storyboard) == null ? Array.Empty<string>() : new[] { TextBar });
    XElement BarOf(XElement o, string p) => p == TextBar ? TextAnim.Of(o, storyboard) : ReadyOf(o).ElementAtOrDefault(int.Parse(p[3..]));
    static bool IsText(XElement a) => a.Name.Namespace == Ed;
    /// <summary>Começo e duração. Na de texto, a duração vai da primeira à última letra.</summary>
    (double At, double Len) SpanOf(XElement o, XElement a) => IsText(a) ? (Num(a, "Start"), Math.Max(0, TextAnim.End(o, storyboard) - Num(a, "Start"))) : (Num(a, "Delay"), Num(a, "Duration", 1));
    void PutSpan(XElement o, XElement a, double? at, double? len)
    {
        if (at is { } t) a.SetAttributeValue(IsText(a) ? "Start" : "Delay", F(Math.Max(0, t)));
        if (len is { } l) { if (IsText(a)) TextAnim.Fit(o, storyboard, Math.Max(.05, l)); else a.SetAttributeValue("Duration", F(Math.Max(.01, l))); }
    }
    static string BarName(XElement a) => IsText(a) ? TextAnim.Parts.First(x => x.Item1 == Str(a, "By", "Letter")).Item2 : a.Name.LocalName;
    /// <summary>A barra selecionada, pronta ou de texto.</summary>
    XElement LiveBar() => LiveAnim() ?? (animSel != null && sel != null && animSel == TextAnim.Of(sel, storyboard) ? animSel : null);
    void RemoveBar(XElement a)
    {
        if (!IsText(a)) { DeleteAnims(a); return; } Edit(() => { a.Remove(); animSel = null; }, true); status.Text = Tr("Animação do texto removida. Ctrl+Z desfaz.");
    }
    void AddLetters(Action set) { Edit(set); keySel.Clear(); animSel = TextAnim.Of(sel, storyboard); BuildProps(); RefreshAll(); } // já fica selecionada

    static string BarCurve(XElement a) => EaseOf(a) is { Length: > 0 } e ? e : "Linear";
    void OverlapRow(XElement o, XElement a, Action<Action> edit)
    {
        NumRow(Tr("Sobreposição"), TextAnim.Overlap(a), v => edit(() => TextAnim.SetOverlap(o, storyboard, v))); ((FrameworkElement)props.Children[^1]).ToolTip = TrF($"Quantos {TextAnim.Unit(a)} ficam em transição ao mesmo tempo. Com 1, um só começa quando o anterior termina; quanto maior, mais suave.\nO tempo total não muda.");
    }

    // ---------- opções da barra ----------
    static readonly (string, string)[] Curves = { ("Linear", Tr("Linear (sem suavizar)")), ("CubicEasingIn", Tr("Desacelera ao chegar")), ("CubicEasingOut", Tr("Acelera ao sair")), ("CubicEasingInOut", Tr("Suave nas duas pontas")), ("BounceIn", Tr("Quique 1")), ("BounceOut", Tr("Quique 2")) };
    static readonly (string Id, string Face, string Tip)[] Ways = { ("TopLeft", "↖", Tr("Em cima, à esquerda")), ("Top", "↑", Tr("Em cima")), ("TopRight", "↗", Tr("Em cima, à direita")), ("Left", "←", Tr("Esquerda")), ("Center", "•", Tr("Centro")), ("Right", "→", Tr("Direita")), ("BottomLeft", "↙", Tr("Embaixo, à esquerda")), ("Bottom", "↓", Tr("Embaixo")), ("BottomRight", "↘", Tr("Embaixo, à direita")) };
    Popup barPop;
    Popup OpenBar(XElement o, XElement a, FrameworkElement at, Rect near)
    {
        if (barPop != null) barPop.IsOpen = false; var frame = new Border { Background = Brushes.White, BorderBrush = Line, BorderThickness = new(1), CornerRadius = new(4), Padding = new(12, 10, 12, 8), Resources = Theme.Styles() }; Popup pop = null;
        System.Windows.Documents.TextElement.SetFontFamily(frame, new("Segoe UI")); System.Windows.Documents.TextElement.SetFontSize(frame, 13);
        bool Live() => a.Parent != null && o.AncestorsAndSelf().Last() == doc.Root && sel == o;
        void Fill() => frame.Child = BarOptions(o, a, act => { if (!Live()) { pop.IsOpen = false; return; } Edit(act, true); if (Live()) Fill(); else pop.IsOpen = false; }, () => { pop.IsOpen = false; if (Live()) RemoveBar(a); });
        Fill(); barPop = pop = new Popup { PlacementTarget = at, PlacementRectangle = near, Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true, Child = frame };
        // se outra janela já abriu, os campos são dela
        frame.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && e.OriginalSource is not TextBox) { pop.IsOpen = false; e.Handled = true; } }; pop.Closed += (_, _) => { if (barPop != pop) return; barPop = null; typing?.Invoke(); BuildProps(); }; pop.IsOpen = true; return pop;
    }
    FrameworkElement BarOptions(XElement o, XElement a, Action<Action> edit, Action remove)
    {
        // as linhas usam os mesmos campos da faixa, montados aqui dentro
        var keep = (props, group, rowW, rowL); var s = new StackPanel { Width = 386 };
        try
        {
            var into = props = new WrapPanel { Orientation = Orientation.Vertical }; group = Tr("Opções da barra"); rowW = 372; rowL = 84; bool text = IsText(a);
            void Chips(string label, string now, int columns, IEnumerable<(string Id, object Face, string Tip)> all, Action<string> set)
            {
                var g = new UniformGrid { Columns = columns };
                foreach (var (id, face, tip) in all) { var b = new ToggleButton { Content = face, ToolTip = tip, IsChecked = id == now, MinHeight = 25, FontSize = 12, Padding = new(2, 0, 2, 0), Margin = new(0, 0, 3, 3), BorderBrush = Line, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip ?? face as string); b.Click += (_, _) => { if (id == now) b.IsChecked = true; else set(id); }; g.Children.Add(b); }
                Row(label, g);
            }
            void Put(string n, string v) => edit(() => a.SetAttributeValue(n, v)); void N(string label, double v, Action<double> set) => NumRow(label, v, x => edit(() => set(x)));
            s.Children.Add(new TextBlock { Text = text ? Tr("Animação do texto") : Tr("Animação pronta"), FontWeight = FontWeights.SemiBold, Foreground = Ink, Margin = new(0, 0, 0, 6) }); s.Children.Add(into);
            if (text)
            {
                Chips(Tr("Animar por"), Str(a, "By", "Letter"), 3, TextAnim.Parts.Skip(1).Select(x => (x.Item1, (object)x.Item2, (string)null)), v => edit(() => TextAnim.Set(o, storyboard, v)));
                Chips(Tr("Efeito"), Str(a, "Fx", "Rise"), 2, TextAnim.Effects.Select(x => (x.Item1, (object)x.Item2, (string)null)), v => Put("Fx", v)); Chips(Tr("Ordem"), Str(a, "Order"), 2, TextAnim.Orders.Select(x => (x.Item1, (object)x.Item2, (string)null)), v => Put("Order", v == "" ? null : v));
                if (Str(a, "Fx") != "Type") { var now = Str(a, "Ease", "Desacelera"); Chips(Tr("Curva"), now, 2, WithOwn(TextCurves, now).Select(x => (x.Item1, (object)x.Item2, (string)null)), v => Put("Ease", v)); OverlapRow(o, a, edit); }
                N(Tr("Início s"), Num(a, "Start"), v => PutSpan(o, a, v, null)); N(Tr("Intervalo s"), Num(a, "Step", .05), v => a.SetAttributeValue("Step", F(Math.Max(0, v)))); if (Str(a, "Fx") != "Type") N(Str(a, "By") switch { "Word" => Tr("Cada palavra s"), "Line" => Tr("Cada linha s"), _ => Tr("Cada letra s") }, Num(a, "Dur", .4), v => a.SetAttributeValue("Dur", F(Math.Max(0, v))));
            }
            else
            {
                if (IsSeq(a)) SeqRows(o, a, edit);
                if (!IsSeq(a) && Animated(o, storyboard)) into.Children.Add(Note(Tr("Este objeto tem keyframes nesta etapa. Eles valem no lugar desta animação.")));
                if (!IsSeq(a)) Chips(Tr("Animação"), a.Name.LocalName, 5, Gallery.Skip(1).Select(x => (x.Id, (object)new StackPanel { Margin = new(0, 3, 0, 2), Children = { Theme.Icon(x.Icon, Ink, 16), new TextBlock { Text = x.Id == "RotateContinuous" ? "RotateCont." : x.Id, FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Center } } }, x.Tip)), v => edit(() => a.Name = v));
                if (a.Name != SeqLoop) N(Tr("Início s"), Num(a, "Delay"), v => PutSpan(o, a, v, null)); if (a.Name != SeqLoop) N(Tr("Duração s"), Num(a, "Duration", 1), v => PutSpan(o, a, null, v));
                if (a.Name != SeqLoop) Chips(Tr("Curva"), BarCurve(a), 2, WithOwn(Curves, BarCurve(a)).Select(x => (x.Item1, (object)x.Item2, (string)null)), v => edit(() => SetEase(a, v))); if (!IsSeq(a)) Chips(Tr("Direção"), Str(a, "Direction", "Left"), 3, Ways.Select(x => (x.Id, (object)x.Face, x.Tip)), v => Put("Direction", v == "Left" ? null : v));
            }
            var del = Btn(Tr("Remover"), remove, Tr("Apaga esta animação (Delete)")); del.HorizontalAlignment = HorizontalAlignment.Left; del.Padding = new(12, 0, 12, 0); del.Height = 25;
            var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { del } }; if (!Curveless(a)) { var see = Btn(Tr("Editar no gráfico"), () => SeeGraph(a), Tr("Mostra a curva desta animação no gráfico de valor e velocidade")); see.Padding = new(12, 0, 12, 0); see.Height = 25; see.Margin = new(6, 0, 0, 0); both.Children.Add(see); }
            Row("", both);
        }
        finally { (props, group, rowW, rowL) = keep; }
        return s;
    }

    partial class TimelineView
    {
        static readonly string BarTip = Tr("Arraste para mudar o começo; puxe uma ponta para mudar a duração.\nDois cliques abrem as opções. Delete apaga.");
        int edge; double at0, len0; XElement keptOn; List<XAttribute> kept; Rect optAt;
        static (string P, int I)[] FieldsOf(string p) => IsBar(p) ? new[] { (p, 0), (p, 1) } : Fields.Where(f => f.P == p).ToArray();
        Rect BarRect(XElement o, XElement a, int row) { var (at, len) = m.SpanOf(o, a); return new(X(at), Ruler + row * RowH + 3, Math.Max(6, len * Px), RowH - 6); }
        /// <summary>Barra sob o ponto, na linha do objeto ou na dela.</summary>
        XElement AnimAt(Point p, List<(XElement O, string P)> rows)
        {
            int i = (int)Math.Floor((p.Y - Ruler) / RowH); if (p.Y < Ruler || i >= rows.Count || p.X < Label - 4) return null; var (o, pr) = rows[i]; if (pr != null && !IsBar(pr)) return null;
            return (pr == null ? m.BarsOf(o) : new[] { pr }).Select(b => m.BarOf(o, b)).LastOrDefault(a => { if (a == null) return false; var r = BarRect(o, a, i); r.Inflate(4, 0); return r.Contains(p); });
        }
        /// <summary>-1 é a ponta esquerda, 1 a direita e 0 o meio.</summary>
        static int EdgeAt(Rect r, double x) => r.Right - x < 7 ? 1 : x - r.Left < 7 && r.Width > 20 ? -1 : 0;
        /// <summary>Guarda os valores do começo do arraste: ir e voltar não acumula arredondamento.</summary>
        void Keep(XElement a) { keptOn = a; kept = a?.Attributes().Select(x => new XAttribute(x)).ToList(); }
        void Reset() { if (keptOn != null) keptOn.ReplaceAttributes(kept.Select(x => new XAttribute(x))); }

        void GrabBar(XElement o, XElement a, int row, double x) { bar = a; edge = EdgeAt(BarRect(o, a, row), x); (at0, len0) = m.SpanOf(o, a); Keep(a); mode = "bar"; }
        /// <summary>Gruda no cursor de tempo, no zero, nos keyframes e nas outras barras do objeto.</summary>
        double Snap(double t)
        {
            var near = new List<double> { 0, m.time }; near.AddRange(KeyTimes(m.sel, m.storyboard)); foreach (var b in m.BarsOf(m.sel).Select(b => m.BarOf(m.sel, b)).Where(b => b != bar)) { var (at, len) = m.SpanOf(m.sel, b); near.Add(at); near.Add(at + len); }
            var best = near.OrderBy(n => Math.Abs(n - t)).First(); return Math.Abs(best - t) * Px < 6 ? best : Math.Round(t, 2);
        }
        void DragBar(double dt)
        {
            Reset(); double end = at0 + len0, min = IsText(bar) ? .05 : .01;
            if (edge == 1) m.PutSpan(m.sel, bar, null, Math.Max(min, Snap(end + dt) - at0));
            else if (edge == -1) { double at = Math.Clamp(Snap(at0 + dt), 0, Math.Max(0, end - min)); m.PutSpan(m.sel, bar, at, end - at); }
            else { double at = Snap(at0 + dt); if (Math.Abs(at - Math.Round(at0 + dt, 2)) < .0001 && Snap(end + dt) is var e && Math.Abs(e - Math.Round(end + dt, 2)) > .0001) at = e - len0; m.PutSpan(m.sel, bar, Math.Max(0, at), null); }
        }

        void DrawBar(DrawingContext dc, XElement o, XElement a, int row, bool own)
        {
            var r = BarRect(o, a, row); bool text = IsText(a), dim = !text && !IsSeq(a) && Animated(o, m.storyboard); dc.PushOpacity(dim ? .35 : 1); dc.DrawRoundedRectangle(text ? B("#A9CDEF") : AnimColor(a.Name.LocalName), null, r, 4, 4); dc.Pop();
            if (r.Width > 48) dc.DrawText(T(BarName(a), 11, Ink, Math.Max(10, r.Width - 16)), new(r.X + 9, r.Y + 1));
            if (own && r.Width > 24) foreach (double x in new[] { r.Left + 3.5, r.Right - 3.5 }) dc.DrawLine(new Pen(B("#80000000"), 1.2), new(x, r.Top + 5), new(x, r.Bottom - 5));
            if (a == m.LiveBar()) dc.DrawRoundedRectangle(null, new Pen(Accent, 2), r, 4, 4);
        }
        const double OptX = Label - 44, OffX = Label - 18;
        void DrawBarRow(DrawingContext dc, XElement o, string p, int row)
        {
            var a = m.BarOf(o, p); if (a == null) return; double y = Ruler + row * RowH, cy = y + RowH / 2; dc.DrawRoundedRectangle(IsText(a) ? B("#A9CDEF") : AnimColor(a.Name.LocalName), new Pen(a == m.LiveBar() ? Accent : Soft, 1), new Rect(17, cy - 4, 14, 8), 2, 2); dc.DrawText(T(BarName(a), 12, Ink, 64), new(40, y + 4));
            for (int i = -1; i < 2; i++) dc.DrawEllipse(Teal, null, new(OptX + i * 5, cy), 1.7, 1.7); var pen = new Pen(Soft, 1.4); dc.DrawLine(pen, new(OffX - 3.5, cy - 3.5), new(OffX + 3.5, cy + 3.5)); dc.DrawLine(pen, new(OffX - 3.5, cy + 3.5), new(OffX + 3.5, cy - 3.5));
            DrawBar(dc, o, a, row, true);
        }
        /// <summary>Clique na parte dos nomes, em uma linha de barra.</summary>
        void PressBarLabel(Point p, XElement o, string pr, int row)
        {
            if (m.BarOf(o, pr) is not { } a) return; if (Math.Abs(p.X - OffX) < 11) { m.RemoveBar(a); return; }
            if (FieldAt(p) is { } fd) { m.animSel = a; field = fd; orig = m.ValueOf(o, fd.P, fd.I); pose0 = m.PoseNow(o); Keep(a); mode = "value"; CaptureMouse(); return; }
            PickAnim(a, o); if (Math.Abs(p.X - OptX) < 13) AskOptions(a, new Rect(OptX - 10, Ruler + row * RowH, 20, RowH));
        }
        void AskOptions(XElement a, Rect at) { bar = a; optAt = at; mode = "options"; CaptureMouse(); } // abre ao soltar o botão, para o clique não fechar em seguida
        string BarHint(Point p)
        {
            var rows = Rows(); int i = (int)Math.Floor((p.Y - Ruler) / RowH); if (p.Y < Ruler || i < 0 || i >= rows.Count) return null; var (o, pr) = rows[i];
            if (p.X < Label - 4) { if (!IsBar(pr)) return null; Cursor = Math.Abs(p.X - OptX) < 13 || Math.Abs(p.X - OffX) < 11 ? Cursors.Hand : FieldAt(p) != null ? Cursors.SizeWE : Cursors.Arrow; return Math.Abs(p.X - OptX) < 13 ? Tr("Opções desta animação") : Math.Abs(p.X - OffX) < 11 ? Tr("Remover esta animação") : FieldAt(p) is { } f ? (f.I == 0 ? Tr("Começo, em segundos") : pr == TextBar ? Tr("Duração total, da primeira à última letra. Mantém o ritmo em proporção.") : Tr("Duração, em segundos")) + Tr("\nClique para digitar ou arraste para os lados") : null; }
            if (Hit(p, rows).Count > 0 || AnimAt(p, rows) is not { } a) return null; Cursor = EdgeAt(BarRect(o, a, i), p.X) != 0 ? Cursors.SizeWE : Cursors.Hand; return !IsText(a) && Animated(o, m.storyboard) ? Tr("Os keyframes deste objeto valem no lugar desta animação.\n") + BarTip : BarTip;
        }

        // ---- testes: o mesmo caminho do mouse
        int RowOf(XElement o, string p) => Rows().FindIndex(r => r.O == o && r.P == p);
        public bool TestPick(XElement a, XElement o) { var rows = Rows(); int i = RowOf(o, null); var b = BarRect(o, a, i); if (AnimAt(new(b.X + b.Width / 2, b.Y + b.Height / 2), rows) != a) return false; PickAnim(a, o); return true; }
        public bool TestBar(XElement o, string row, XElement a, int side, double seconds, int clicks = 1)
        {
            int i = RowOf(o, row); if (i < 0) return false; var r = BarRect(o, a, i); double x = side == 0 ? r.X + r.Width / 2 : side < 0 ? r.X + 2 : r.Right - 2; var at = new Point(x, r.Y + 3); if (AnimAt(at, Rows()) != a) return false; double px = Fit;
            Press(at, MouseButton.Left, false, clicks); if (seconds != 0) { DragTo(new(x + seconds * px / 2, at.Y)); DragTo(new(x + seconds * px, at.Y)); } Release(); return true;
        }
        public bool TestLabel(XElement o, string row, string part) { int i = RowOf(o, row); if (i < 0) return false; Press(new(part == "options" ? OptX : part == "remove" ? OffX : 60, Ruler + (i + .5) * RowH), MouseButton.Left, false, 1); Release(); return true; }
        public string TestTip(XElement o, XElement a) { int i = RowOf(o, "Bar0"); var r = BarRect(o, a, i); return BarHint(new(r.X + r.Width * .6, r.Y + 2)); }
        public int TestRows(XElement o) => Rows().Count(r => r.O == o && IsBar(r.P));
    }
}