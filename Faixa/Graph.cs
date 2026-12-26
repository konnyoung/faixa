using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    GraphView graph; bool graphOn, graphSpeed; string graphProp; ToggleButton graphBtn, valueBtn, speedBtn;
    double TimelineHeight => graphOn ? 340 : 260;

    void ShowGraph(bool on)
    {
        graphOn = on; graphBtn.IsChecked = on; graph.Visibility = valueBtn.Visibility = speedBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (tabs.SelectedIndex == 3) editor.RowDefinitions[3].Height = new(TimelineHeight); line.InvalidateVisual(); graph.InvalidateVisual();
    }
    void GraphKind(bool speed) { graphSpeed = speed; valueBtn.IsChecked = !speed; speedBtn.IsChecked = speed; graph.InvalidateVisual(); }

    /// <summary>Botões da barra e o gráfico, que cobre a área dos keyframes e deixa a lista de propriedades à vista.</summary>
    void BuildGraph(Panel bar)
    {
        ToggleButton Add(string t, string tip, double left, Action<bool> act) { var b = new ToggleButton { Content = t, Padding = new(10, 4, 10, 4), Margin = new(left, 0, 0, 0), BorderBrush = Line, ToolTip = tip }; b.Click += (_, _) => act(b.IsChecked == true); bar.Children.Add(b); return b; }
        graphBtn = Add(Tr("Gráfico"), Tr("Edita as curvas do movimento (Shift+F3)"), 6, ShowGraph); valueBtn = Add(Tr("Valor"), Tr("Como o valor muda ao longo do tempo"), 14, _ => GraphKind(false)); speedBtn = Add(Tr("Velocidade"), Tr("Quão rápido o valor muda"), 3, _ => GraphKind(true));
        graph = new GraphView(this) { Margin = new(TimelineView.GraphLeft, 0, 18, 0), Visibility = Visibility.Collapsed }; valueBtn.IsChecked = true; valueBtn.Visibility = speedBtn.Visibility = Visibility.Collapsed;
    }

    /// <summary>Gráfico de uma propriedade do objeto selecionado: valor ou velocidade no tempo, com alças em cada trecho.</summary>
    partial class GraphView : FrameworkElement
    {
        const double Ruler = 24, Grip = 9, Low = -1, High = 2, Thin = .02; static readonly Brush Second = B("#7A5BA8");
        readonly MainWindow m; string mode, tip; Point start, tipAt; bool changed; int seg, side, part; double t0, v0, frozenPx; (double Lo, double Hi)? frozen;
        List<TrackKey> from = new(); HashSet<double> picked = new(); Rect box; HashSet<double> before = new();
        public GraphView(MainWindow w) { m = w; Focusable = true; ClipToBounds = true; ToolTipService.SetInitialShowDelay(this, 900); }

        // ---------- dados ----------
        /// <summary>Propriedade mostrada: a escolhida na lista ou, se ela não tiver keyframes, a primeira que tiver.</summary>
        public string Prop
        {
            get
            {
                if (m.doc == null || m.sel == null) return null; if (m.LiveBar() is { } live) m.graphProp = m.BarId(m.sel, live); // a barra selecionada manda, e continua valendo depois de desfazer
                if (IsBar(m.graphProp) ? m.BarsOf(m.sel).Contains(m.graphProp) : m.KeyBoard && m.graphProp != null && Track(m.sel, m.storyboard, m.graphProp).Count > 0) return m.graphProp;
                return (m.KeyBoard ? PropsOf(m.sel).Select(x => x.Id).FirstOrDefault(x => Track(m.sel, m.storyboard, x).Count > 0) : null) ?? m.BarsOf(m.sel).FirstOrDefault();
            }
        }
        List<TrackKey> Keys => heldKeys ?? KeysNow; List<TrackKey> KeysNow => Prop is not { } p ? new() : IsBar(p) ? m.BarKeys(m.sel, p) : Track(m.sel, m.storyboard, p);
        bool Turns(string p) => IsBar(p) && m.BarOf(m.sel, p)?.Name == "Rotate";
        static int Parts(string p) => p is "Rot" or "Op" || IsBar(p) ? 1 : 2;
        static string[] Names(string p) => p switch { "Pos" => new[] { "X", "Y" }, "Scale" or "Size" => new[] { "H", "V" }, "Cut" => new[] { Tr("Esquerda"), Tr("Direita") }, "Trim" => new[] { Tr("Desenhado"), Tr("Giro") }, _ => new[] { "" } };
        string Unit(string p, int i = 0) => p switch { "Trim" when i == 1 => "°", "Pos" or "Cut" => " px", "Rot" => "°", _ => Turns(p) ? "°" : "%" };
        /// <summary>Do número guardado para o que a tela mostra, o mesmo da lista ao lado.</summary>
        (double Off, double K) Scale(string p, int i) { if (held <= 0) return ScaleNow(p, i); if (!heldScale.TryGetValue((p, i), out var had)) heldScale[(p, i)] = had = ScaleNow(p, i); return had; }
        (double Off, double K) ScaleNow(string p, int i) { if (IsBar(p)) return Turns(p) ? (360, -360) : (0, 100); var b = Renderer.Box(m.sel); return p switch { "Pos" => (i == 0 ? b.X : b.Y, 1), "Cut" => (0, 1), "Trim" => (0, i == 0 ? 100 : 1), "Rot" => (BaseRot(m.sel), 1), "Op" => (0, 100 * BaseOp(m.sel)), _ => (0, 100) }; }
        static double Raw(TrackKey k, int i) => i == 0 ? k.A : k.B;
        double Val(string p, int i, double raw) { var (o, k) = Scale(p, i); return o + raw * k; }
        static double[] Bend(TrackKey k) => Curve(CurveView.From(k.Ease));
        static string Text(double[] c) => string.Join(",", c.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture)));
        /// <summary>Componente que mais muda no trecho. As duas usam a mesma curva, então as alças ficam nela.</summary>
        int Main(string p, TrackKey a, TrackKey b) => Parts(p) == 2 && Math.Abs(b.B - a.B) > Math.Abs(b.A - a.A) + 1e-9 ? 1 : 0;
        /// <summary>Velocidade média do trecho, por segundo. Em pares, ao longo do caminho.</summary>
        double Pace(string p, TrackKey a, TrackKey b)
        {
            double dt = Math.Max(1e-6, b.T - a.T), da = (b.A - a.A) * Scale(p, 0).K; if (Parts(p) == 1) return da / dt; double db = (b.B - a.B) * Scale(p, 1).K; return Math.Sqrt(da * da + db * db) / dt;
        }
        static double Slope(string e, double u) { const double h = .004; double lo = Math.Max(0, u - h), hi = Math.Min(1, u + h); return (Easing(e, hi) - Easing(e, lo)) / (hi - lo); }

        // ---------- escala da tela ----------
        double Px => frozenPx > 0 ? frozenPx : held > 0 ? held : m.line.GraphPx; double held; List<TrackKey> heldKeys; readonly Dictionary<(string, int), (double, double)> heldScale = new(); // valem só durante um desenho
        double X(double t) => TimelineView.GraphPad + t * Px; double Time(double x) => (x - TimelineView.GraphPad) / Px;
        double Tall => Math.Max(20, ActualHeight - Ruler - 46);
        double Y(double v) { var (lo, hi) = Range(); return Ruler + 32 + (hi - v) / (hi - lo) * Tall; }
        double Value(double y) { var (lo, hi) = Range(); return hi - (y - Ruler - 32) / Tall * (hi - lo); }
        (double Lo, double Hi)? cache;
        (double Lo, double Hi) Range()
        {
            if (frozen is { } f) return f; if (cache is { } c0) return c0; var p = Prop; var all = new List<double>(); if (p == null) return (0, 1); var ks = Keys; if (ks.Count == 0) return (0, 1);
            if (m.graphSpeed) all.Add(0); else foreach (var k in ks) for (int i = 0; i < Parts(p); i++) all.Add(Val(p, i, Raw(k, i)));
            for (int j = 1; j < ks.Count; j++)
            {
                var (a, b) = (ks[j - 1], ks[j]); double pace = Pace(p, a, b); var c = Bend(b);
                for (int n = 0; n <= 24; n++) if (m.graphSpeed) all.Add(pace * Slope(b.Ease, n / 24.0)); else { double e = Easing(b.Ease, n / 24.0); for (int i = 0; i < Parts(p); i++) all.Add(Val(p, i, Raw(a, i) + (Raw(b, i) - Raw(a, i)) * e)); }
                if (!m.graphSpeed) { int i = Main(p, a, b); foreach (var y in new[] { c[1], c[3] }) all.Add(Val(p, i, Raw(a, i) + (Raw(b, i) - Raw(a, i)) * y)); }
            }
            double lo = all.Min(), hi = all.Max(), least = m.graphSpeed ? 10 : p is "Rot" ? 5 : 10; if (hi - lo < least) { double mid = (lo + hi) / 2; lo = mid - least / 2; hi = mid + least / 2; }
            cache = (lo, hi); return cache.Value;
        }

        // ---------- pontos ----------
        IEnumerable<(int Key, int Part, Point At)> Dots()
        {
            var p = Prop; if (p == null) yield break; var ks = Keys;
            for (int j = 0; j < ks.Count; j++)
                if (!m.graphSpeed) for (int i = 0; i < Parts(p); i++) yield return (j, i, new(X(ks[j].T), Y(Val(p, i, Raw(ks[j], i)))));
                else
                {
                    double into = j > 0 ? Pace(p, ks[j - 1], ks[j]) * Ends(ks[j]).Out : 0, off = j + 1 < ks.Count ? Pace(p, ks[j], ks[j + 1]) * Ends(ks[j + 1]).In : 0;
                    if (j > 0 || ks.Count == 1) yield return (j, 0, new(X(ks[j].T), Y(into))); if (j + 1 < ks.Count && (j == 0 || Math.Abs(Y(into) - Y(off)) > 1)) yield return (j, 0, new(X(ks[j].T), Y(off)));
                }
        }
        /// <summary>Inclinação da curva na partida e na chegada do trecho.</summary>
        static (double In, double Out) Ends(TrackKey k) { var c = Bend(k); return (c[1] / Math.Max(Thin, c[0]), (1 - c[3]) / Math.Max(Thin, 1 - c[2])); }
        IEnumerable<(int Seg, int Side, Point From, Point At)> Grips()
        {
            var p = Prop; if (p == null) yield break; var ks = Keys; const double Off = 16; // nunca fica escondida atrás do keyframe
            for (int j = 1; j < ks.Count; j++)
            {
                var (a, b) = (ks[j - 1], ks[j]); double wide = (b.T - a.T) * Px; var c = Bend(b); int i = Main(p, a, b); if (Math.Abs(Raw(b, i) - Raw(a, i)) < 1e-6 || wide < 24) continue; double off = Math.Min(Off, wide / 3);
                double x1 = X(a.T) + Math.Max(off, c[0] * wide), x2 = X(b.T) - Math.Max(off, (1 - c[2]) * wide);
                if (m.graphSpeed) { double pace = Pace(p, a, b); var (s, e) = Ends(b); yield return (j, 0, new(X(a.T), Y(pace * s)), new(x1, Y(pace * s))); yield return (j, 1, new(X(b.T), Y(pace * e)), new(x2, Y(pace * e))); }
                else { double V(double y) => Y(Val(p, i, Raw(a, i) + (Raw(b, i) - Raw(a, i)) * y)); yield return (j, 0, new(X(a.T), V(0)), new(x1, V(c[1]))); yield return (j, 1, new(X(b.T), V(1)), new(x2, V(c[3]))); }
            }
        }

        // ---------- desenho ----------
        static FormattedText T(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, 1);
        static double Nice(double x) { double e = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-9, x)))), f = x / e; return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * e; }
        protected override void OnRender(DrawingContext dc)
        {
            if (m.doc != null) { held = Px; heldKeys = KeysNow; } try { Paint(dc); } finally { held = 0; heldKeys = null; heldScale.Clear(); }
        }
        void Paint(DrawingContext dc)
        {
            cache = null; dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); if (m.doc == null || ActualWidth < 40) return; double step = Px > 260 ? .1 : Px > 90 ? .25 : .5; var p = Prop;
            for (int n = 0; X(n * step) < ActualWidth; n++) { double t = n * step, x = X(t); bool whole = Math.Abs(t - Math.Round(t)) < .001; dc.DrawLine(new Pen(whole ? Line : Paper, 1), new(x, whole ? 0 : 16), new(x, ActualHeight)); if (whole) dc.DrawText(T($"{t:0} s", 11, Soft), new(x + 4, 3)); }
            if (p == null || Keys.Count < 2) dc.DrawText(T(m.sel == null ? Tr("Selecione um objeto animado.") : IsBar(p) ? NoCurve(m.BarOf(m.sel, p)) : Tr("O gráfico aparece quando a propriedade tem dois keyframes ou mais. Ligue o cronômetro, mude o tempo e mude o valor."), 12, Soft), new(24, Ruler + 24));
            if (p != null && Keys.Count > 0)
            {
                var ks = Keys; var (lo, hi) = Range(); double grid = Nice((hi - lo) / Math.Max(2, Tall / 38)), end = ActualWidth; var unit = Unit(p) + (m.graphSpeed ? "/s" : "");
                for (double v = Math.Ceiling(Value(ActualHeight) / grid) * grid; v <= Value(Ruler + 4); v += grid) { double y = Y(v); dc.DrawLine(new Pen(Math.Abs(v) < grid / 100 ? Line : Paper, 1), new(0, y), new(end, y)); var l = T($"{(Math.Abs(v) < grid / 100 ? 0 : v):0.##}{unit}", 10, Soft); dc.DrawText(l, new(end - l.Width - 6, y - 13)); }
                DrawEchoes(dc, p, ks); foreach (var g in Grips()) { dc.DrawLine(new Pen(Soft, 1), g.From, g.At); }
                for (int i = m.graphSpeed ? 0 : Parts(p) - 1; i >= 0; i--)
                {
                    var pts = new List<Point>(); double Of(TrackKey k) => m.graphSpeed ? 0 : Val(p, i, Raw(k, i)); pts.Add(new(X(0), Y(Of(ks[0])))); pts.Add(new(X(ks[0].T), Y(Of(ks[0]))));
                    for (int j = 1; j < ks.Count; j++) { var (a, b) = (ks[j - 1], ks[j]); double pace = Pace(p, a, b); int n = (int)Math.Clamp((b.T - a.T) * Px / 3, 8, 200); for (int q = 0; q <= n; q++) { double u = q / (double)n; pts.Add(new(X(a.T + (b.T - a.T) * u), Y(m.graphSpeed ? pace * Slope(b.Ease, u) : Val(p, i, Raw(a, i) + (Raw(b, i) - Raw(a, i)) * Easing(b.Ease, u))))); } }
                    pts.Add(new(X(ks[^1].T), Y(Of(ks[^1])))); pts.Add(new(end, Y(Of(ks[^1])))); var s = new StreamGeometry(); using (var c = s.Open()) { c.BeginFigure(pts[0], false, false); c.PolyLineTo(pts.Skip(1).ToList(), true, true); } dc.DrawGeometry(null, new Pen(i == 0 ? Teal : Second, 2.2), s);
                }
                foreach (var g in Grips()) dc.DrawEllipse(Brushes.White, new Pen(Soft, 1.6), g.At, 4.5, 4.5);
                foreach (var d in Dots().Reverse()) { bool on = m.keySel.Contains(new(m.sel, p, ks[d.Key].T)); dc.DrawRectangle(on ? Accent : d.Part == 0 ? Teal : Second, new Pen(Brushes.White, 1.4), new Rect(d.At.X - 5, d.At.Y - 5, 10, 10)); }
                double lx = 10; var name = T((IsBar(p) ? m.BarTitle(p) : KeyProps.First(x => x.Id == p).Label) + (m.graphSpeed ? Tr(", velocidade") : ""), 12, Ink); dc.DrawRectangle(B("#E6FFFFFF"), null, new Rect(4, Ruler + 1, name.Width + (m.graphSpeed || Parts(p) == 1 ? 12 : 130), 17)); dc.DrawText(name, new(lx, Ruler + 1)); lx += name.Width + 14;
                if (!m.graphSpeed && Parts(p) == 2) for (int i = 0; i < 2; i++) { dc.DrawLine(new Pen(i == 0 ? Teal : Second, 3), new(lx, Ruler + 10), new(lx + 12, Ruler + 10)); var l = T(Names(p)[i], 11, Soft); dc.DrawText(l, new(lx + 16, Ruler + 2)); lx += l.Width + 28; }
            }
            double tx = X(m.time); dc.DrawLine(new Pen(Accent, 1.5), new(tx, 0), new(tx, ActualHeight)); dc.DrawRoundedRectangle(Accent, null, new Rect(tx - 6, 2, 12, 9), 2, 2);
            if (mode == "marquee") dc.DrawRectangle(B("#301D6FB5"), new Pen(Teal, 1), box);
            if (tip != null) { var l = T(tip, 11, Brushes.White); double x = Math.Clamp(tipAt.X + 12, 2, Math.Max(2, ActualWidth - l.Width - 14)), y = Math.Clamp(tipAt.Y - 26, Ruler, Math.Max(Ruler, ActualHeight - 22)); dc.DrawRoundedRectangle(StageBg, null, new Rect(x, y, l.Width + 10, l.Height + 4), 3, 3); dc.DrawText(l, new(x + 5, y + 2)); }
        }

        // ---------- mouse ----------
        (int Key, int Part)? DotAt(Point q) => Dots().Select(d => (d.Key, d.Part, L: (d.At - q).Length)).Where(d => d.L < Grip).OrderBy(d => d.L).Select(d => ((int, int)?)(d.Key, d.Part)).FirstOrDefault();
        (int Seg, int Side)? GripAt(Point q) => Grips().Select(g => (g.Seg, g.Side, L: (g.At - q).Length)).Where(g => g.L < Grip).OrderBy(g => g.L).Select(g => ((int, int)?)(g.Seg, g.Side)).FirstOrDefault();
        protected override HitTestResult HitTestCore(PointHitTestParameters q) => new PointHitTestResult(this, q.HitPoint);

        void Down(Point q, int clicks, bool shift, bool right = false)
        {
            m.Stop(); cache = null; mode = null; changed = false; start = q; tip = null; if (q.Y < Ruler) { if (!right) { mode = "seek"; m.line.SeekGraph(Time(q.X)); } return; }
            var p = Prop; if (p == null) return; var ks = Keys; if (IsBar(p)) { DownBar(p, ks, q, clicks, right); return; } var dot = DotAt(q); var grip = dot == null ? GripAt(q) : null;
            if (dot is { } d)
            {
                var id = new KeyId(m.sel, p, ks[d.Key].T); m.animSel = null; if (!m.keySel.Contains(id)) { if (!shift) m.keySel.Clear(); m.keySel.Add(id); } m.BuildProps();
                if (!right) { mode = "key"; part = d.Part; t0 = ks[d.Key].T; v0 = m.graphSpeed ? 0 : Val(p, part, Raw(ks[d.Key], part)); Grab(ks, p); }
            }
            else if (grip is { } g && !right) { mode = "grip"; (seg, side) = g; m.animSel = null; m.keySel.Clear(); m.keySel.Add(new(m.sel, p, ks[seg].T)); Grab(ks, p); }
            else if (!right && clicks == 2) AddKey(q);
            else if (!right) { mode = "marquee"; before = shift ? m.LiveSel().Where(k => k.O == m.sel && k.P == p).Select(k => k.T).ToHashSet() : new(); m.keySel.Clear(); foreach (var t in before) m.keySel.Add(new(m.sel, p, t)); box = new Rect(q, q); }
            InvalidateVisual();
        }
        void Grab(List<TrackKey> ks, string p) { from = ks; picked = m.LiveSel().Where(k => k.O == m.sel && k.P == p).Select(k => k.T).ToHashSet(); frozen = Range(); frozenPx = m.line.GraphPx; }

        void Drag(Point q, bool shift, bool ctrl, bool alt)
        {
            if (mode == "seek") { m.line.SeekGraph(Time(q.X)); return; } var p = Prop; if (p == null) return;
            if (mode == "marquee")
            {
                box = new Rect(start, q); var ks = Keys; m.keySel.Clear(); foreach (var t in before) m.keySel.Add(new(m.sel, p, t)); foreach (var d in Dots()) if (box.Contains(d.At)) m.keySel.Add(new(m.sel, p, ks[d.Key].T)); InvalidateVisual(); return;
            }
            if (!changed) { if ((q - start).Length < 3) return; m.PushUndo(); changed = true; }
            if (mode == "key") MoveKey(p, q, shift, alt); else if (mode == "grip") MoveGrip(p, q, shift, ctrl);
            tipAt = q; m.dirty = true; m.stage.Refresh(); m.line.InvalidateVisual(); InvalidateVisual();
        }

        void MoveKey(string p, Point q, bool shift, bool alt)
        {
            var d = q - start; if (shift) { if (Math.Abs(d.X) > Math.Abs(d.Y)) d.Y = 0; else d.X = 0; } bool snap = m.snap && !alt;
            double dt = d.X / Px; if (snap && d.X != 0 && Math.Abs(X(t0 + dt) - X(m.time)) < 6) dt = m.time - t0;
            // não passa por cima dos vizinhos que ficaram parados
            double min = -picked.Min(), max = double.MaxValue; for (int j = 0; j < from.Count; j++) if (picked.Contains(from[j].T)) { if (j > 0 && !picked.Contains(from[j - 1].T)) min = Math.Max(min, from[j - 1].T + .01 - from[j].T); if (j + 1 < from.Count && !picked.Contains(from[j + 1].T)) max = Math.Min(max, from[j + 1].T - .01 - from[j].T); }
            dt = Math.Round(Math.Clamp(dt, Math.Min(0, min), Math.Max(0, max)), 2); double k = Scale(p, part).K, v = v0;
            if (!m.graphSpeed && d.Y != 0 && !IsBar(p)) // o começo e o fim das prontas têm valor fixo
            {
                v = Math.Round(Value(Y(v0) + d.Y), 1); if (snap) foreach (var o in from.Where(x => !picked.Contains(x.T))) for (int i = 0; i < Parts(p); i++) if (Math.Abs(Y(Val(p, i, Raw(o, i))) - Y(v)) < 5) v = Val(p, i, Raw(o, i)); // gruda no valor dos outros
            }
            double dv = Math.Abs(k) < 1e-9 ? 0 : (v - v0) / k; double Fit(double r) => p == "Op" ? Math.Clamp(r, 0, 1) : p is "Scale" or "Size" ? Math.Clamp(r, 0, Cap(m.sel, p)) : r; m.keySel.Clear();
            var list = from.Select(x =>
            {
                if (!picked.Contains(x.T)) return x; double a = x.A, b = x.B; if (part == 0) a = Fit(a + dv); else b = Fit(b + dv);
                if (p == "Scale" && m.scaleLink && dv != 0) { double was = Raw(x, part), now = part == 0 ? a : b, other = Raw(x, 1 - part); other = was > .0001 ? other * now / was : now; if (part == 0) b = other; else a = other; } // cadeado fechado
                var n = x with { T = Math.Round(x.T + dt, 2), A = a, B = b }; if (!IsBar(p)) m.keySel.Add(new(m.sel, p, n.T)); return n;
            }).ToList();
            Put(p, list); var me = list[from.FindIndex(x => x.T == t0)]; tip = $"{me.T:0.00} s" + (m.graphSpeed ? "" : $"   {Val(p, part, Raw(me, part)):0.#}{Unit(p, part)}");
        }

        void MoveGrip(string p, Point q, bool shift, bool ctrl)
        {
            var (a, b) = (from[seg - 1], from[seg]); var c = (double[])Bend(b).Clone(); double dt = b.T - a.T, x = Math.Clamp((Time(q.X) - a.T) / dt, 0, 1), v = Value(q.Y); int i = Main(p, a, b);
            if (!m.graphSpeed)
            {
                double y = (v - Val(p, i, Raw(a, i))) / (Val(p, i, Raw(b, i)) - Val(p, i, Raw(a, i))); if (shift) y = side; c[side * 2] = x; c[side * 2 + 1] = Math.Clamp(y, Low, High);
            }
            else
            {
                double pace = Pace(p, a, b), s = shift || Math.Abs(Y(v) - Y(0)) < 4 ? 0 : v / pace; // perto de zero, para de vez
                if (side == 0) { x = Math.Max(Thin, x); c[0] = x; c[1] = Math.Clamp(s * x, Low, High); } else { x = Math.Min(1 - Thin, x); c[2] = x; c[3] = Math.Clamp(1 - s * (1 - x), Low, High); }
            }
            var list = from.ToList(); list[seg] = b with { Ease = Text(c) };
            int next = side == 0 ? seg - 1 : seg + 1; // Ctrl: o outro lado do keyframe acompanha, sem quina
            if (ctrl && next >= 1 && next < from.Count)
            {
                var (na, nb) = (from[next - 1], from[next]); var n = (double[])Bend(nb).Clone(); double nd = Raw(nb, i) - Raw(na, i), ndt = nb.T - na.T, d = Raw(b, i) - Raw(a, i);
                double rate = (side == 0 ? c[1] / Math.Max(Thin, c[0]) : (1 - c[3]) / Math.Max(Thin, 1 - c[2])) * d / dt; if (Math.Abs(nd) > 1e-6) { double s = rate * ndt / nd; if (side == 0) n[3] = Math.Clamp(1 - s * (1 - n[2]), Low, High); else n[1] = Math.Clamp(s * n[0], Low, High); list[next] = nb with { Ease = Text(n) }; }
            }
            Put(p, list); var (si, so) = Ends(list[seg]); tip = TrF($"{(side == 0 ? Tr("Saída") : Tr("Chegada"))}: {(side == 0 ? c[0] : 1 - c[2]) * 100:0}% do trecho   {Pace(p, a, b) * (side == 0 ? si : so):0.#}{Unit(p)}/s");
        }

        /// <summary>Dois cliques na curva: divide o trecho em dois sem mudar o desenho dela.</summary>
        void AddKey(Point q)
        {
            var p = Prop; var ks = Keys; double t = Math.Round(Time(q.X), 2); if (t < 0 || ks.Any(k => Math.Abs(k.T - t) < .01)) return; int j = ks.FindIndex(k => k.T > t);
            if (j <= 0) { var near = j == 0 ? ks[0] : ks[^1]; m.Edit(() => PutKey(m.sel, m.storyboard, p, t, near.A, near.B), true); Pick(p, t); return; }
            var (a, b) = (ks[j - 1], ks[j]); double u = (t - a.T) / (b.T - a.T), e = Easing(b.Ease, u); string left = b.Ease, right = b.Ease;
            if (b.Ease != "Linear")
            {
                var c = Bend(b); Point[] w = { new(0, 0), new(c[0], c[1]), new(c[2], c[3]), new(1, 1) }; Point L(Point g, Point h, double s) => g + (h - g) * s; double lo = 0, hi = 1, z = .5;
                for (int n = 0; n < 30; n++) { z = (lo + hi) / 2; double x = 3 * w[1].X * z * (1 - z) * (1 - z) + 3 * w[2].X * z * z * (1 - z) + z * z * z; if (x < u) lo = z; else hi = z; }
                Point q0 = L(w[0], w[1], z), q1 = L(w[1], w[2], z), q2 = L(w[2], w[3], z), r0 = L(q0, q1, z), r1 = L(q1, q2, z), k = L(r0, r1, z);
                string Part(Point g, Point h, Point o, Vector size) => Math.Abs(size.X) < 1e-4 || Math.Abs(size.Y) < 1e-4 ? "Linear" : Text(new[] { (g.X - o.X) / size.X, (g.Y - o.Y) / size.Y, (h.X - o.X) / size.X, (h.Y - o.Y) / size.Y });
                left = Part(q0, r0, w[0], k - w[0]); right = Part(r1, q2, k, w[3] - k); if (Curve(b.Ease) != null) e = k.Y;
            }
            m.Edit(() => { var list = ks.ToList(); list[j] = b with { Ease = right }; list.Insert(j, new TrackKey(t, a.A + (b.A - a.A) * e, a.B + (b.B - a.B) * e, left)); SetTrack(m.sel, m.storyboard, p, list); }, true); Pick(p, t);
        }
        void Pick(string p, double t) { m.keySel.Clear(); m.keySel.Add(new(m.sel, p, t)); m.BuildProps(); m.line.InvalidateVisual(); InvalidateVisual(); }
        void Up() { bool did = changed; var was = mode; mode = null; changed = false; tip = null; frozen = null; frozenPx = 0; cache = null; if (did) m.Changed(true, false); else if (was != null) m.BuildProps(); InvalidateVisual(); }

        static bool Has(ModifierKeys k) => Keyboard.Modifiers.HasFlag(k);
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus(); e.Handled = true; if (e.ChangedButton == MouseButton.Middle) return; bool right = e.ChangedButton == MouseButton.Right; Down(e.GetPosition(this), e.ClickCount, Has(ModifierKeys.Shift), right);
            if (right) { if (IsBar(Prop) && e.GetPosition(this).Y > Ruler) m.line.AnimMenu(m.BarOf(m.sel, Prop), new Rect(e.GetPosition(m.line), new Size(1, 1))); else if (DotAt(e.GetPosition(this)) != null) m.line.Menu(); mode = null; } else if (mode != null) CaptureMouse();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var q = e.GetPosition(this); if (mode != null && IsMouseCaptured) { Drag(q, Has(ModifierKeys.Shift), Has(ModifierKeys.Control), Has(ModifierKeys.Alt)); return; }
            bool dot = DotAt(q) != null, grip = !dot && GripAt(q) != null; Cursor = dot ? Cursors.SizeAll : grip ? Cursors.Hand : Cursors.Arrow;
            if (IsBar(Prop)) { ToolTip = dot ? Tr("Arraste para mudar o tempo deste ponto.") : grip ? Tr("Arraste para mudar a curva. Shift: para suave.") : null; return; }
            ToolTip = dot ? Tr("Arraste para mudar o tempo e o valor. Shift trava um eixo.") : grip ? Tr("Arraste para mudar a curva. Shift: para suave. Ctrl: alinha com o outro lado do keyframe.") : q.Y > Ruler && Prop != null ? Tr("Dois cliques criam um keyframe na curva.") : null;
        }
        protected override void OnMouseUp(MouseButtonEventArgs e) { if (mode == null) return; ReleaseMouseCapture(); Up(); }

        // ---------- testes ----------
        public Point TestDot(int key, int part = 0) { cache = null; return Dots().First(d => d.Key == key && d.Part == part).At; }
        public Point TestGrip(int seg, int side) { cache = null; return Grips().First(g => g.Seg == seg && g.Side == side).At; }
        public Point TestSpot(double t, double v) { cache = null; return new(X(t), Y(v)); }
        public string TestDrag(Point a, Vector by, bool shift = false, bool ctrl = false) { Down(a, 1, shift && false); var was = mode; Drag(a + by / 2, shift, ctrl, true); Drag(a + by, shift, ctrl, true); Up(); return was; }
        public void TestDouble(Point a) { Down(a, 2, false); if (mode != null) Up(); }
        public void TestHold(Point a, Vector by) { Down(a, 1, false); Drag(a + by, false, false, true); }
        public void TestMore(Vector by) => Drag(start + by, false, false, true);
        public void TestDrop() => Up();
    }
}