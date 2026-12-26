using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Animações prontas e de texto no gráfico: cada uma vira um trecho com começo, fim e curva.</summary>
public partial class MainWindow
{
    string BarId(XElement o, XElement a) => BarsOf(o).FirstOrDefault(b => BarOf(o, b) == a);
    static string EaseName(string e) => e switch { "CubicEasingIn" => "Desacelera", "CubicEasingOut" => "Acelera", "CubicEasingInOut" => "Suave", _ when Curve(e) != null || Eases.Contains(e) => e, _ => "Linear" };
    /// <summary>Sem trecho no gráfico: aparece de uma vez, some a etapa toda ou gira sem parar.</summary>
    static bool Curveless(XElement a) => IsText(a) ? Str(a, "Fx") == "Type" : a.Name.LocalName is "Hidden" or "RotateContinuous" or SeqLoop;

    (string Key, double[] At) offsets;
    /// <summary>Medir as letras custa; só refaz quando o texto ou a animação muda.</summary>
    double[] OffsetsOf(XElement o, XElement a) { var key = storyboard + o; if (offsets.Key != key) offsets = (key, TextAnim.Offsets(o, a)); return offsets.At; }

    /// <summary>Os dois pontos da animação, com 0 fora de cena e 1 em cena. Na de texto, são os do primeiro trecho.</summary>
    List<TrackKey> BarKeys(XElement o, string p)
    {
        if (BarOf(o, p) is not { } a || Curveless(a)) return new(); bool flip = storyboard.EndsWith("Out") ^ (!IsText(a) && Str(a, "Reverse") == "True"); double from = flip ? 1 : 0, at, len; string ease;
        if (IsText(a)) { var off = OffsetsOf(o, a); if (off.Length == 0) return new(); at = Num(a, "Start") + off[0]; len = Num(a, "Dur", .4); ease = Str(a, "Ease", "Desacelera"); } else { at = Num(a, "Delay"); len = Num(a, "Duration", 1); ease = EaseName(EaseOf(a)); }
        return new() { new(at, from, 0, "Linear"), new(at + Math.Max(.001, len), 1 - from, 0, ease) };
    }
    void PutBar(string p, List<TrackKey> k, bool curve)
    {
        if (BarOf(sel, p) is not { } a) return; if (curve) { if (IsText(a)) a.SetAttributeValue("Ease", k[1].Ease); else SetEase(a, k[1].Ease); return; }
        double len = Math.Max(.01, k[1].T - k[0].T); if (IsText(a)) { a.SetAttributeValue("Start", F(Math.Max(0, k[0].T - OffsetsOf(sel, a)[0]))); a.SetAttributeValue("Dur", F(len)); } else { a.SetAttributeValue("Delay", F(k[0].T)); a.SetAttributeValue("Duration", F(len)); }
    }
    /// <summary>Atraso dos outros trechos em relação ao primeiro. Textos longos mostram uma amostra.</summary>
    IEnumerable<double> Echoes(string p) { if (p != TextBar || BarOf(sel, p) is not { } a) return Array.Empty<double>(); var off = OffsetsOf(sel, a); int skip = Math.Max(1, off.Length / 60); return off.Where((_, i) => i > 0 && i % skip == 0).Select(t => t - off[0]); }

    string BarTitle(string p)
    {
        var a = BarOf(sel, p); if (IsText(a)) return BarName(a) + Tr(": curva de cada ") + (Str(a, "By") switch { "Word" => Tr("palavra"), "Line" => Tr("linha"), _ => Tr("letra") });
        return a.Name.LocalName + ": " + (a.Name.LocalName switch { "Fade" => Tr("opacidade"), "Fly" => Tr("percurso"), "Reveal" => Tr("revelar"), "Rotate" => Tr("giro"), Seq => Tr("imagem da sequência"), _ => Tr("escala") }) + (Animated(sel, storyboard) ? Tr(" (parada, os keyframes valem no lugar)") : "");
    }
    static string NoCurve(XElement a) => a.Name.LocalName switch { SeqLoop => Tr("ImageSequenceLoop repete sempre no mesmo ritmo: não tem curva."), "Hidden" => Tr("Hidden só esconde o objeto: não tem curva."), "RotateContinuous" => Tr("RotateContinuous gira sempre na mesma velocidade: não tem curva."), _ => Tr("Sem fade, cada letra aparece de uma vez: não tem curva. Escolha outro efeito nas opções da animação.") };

    /// <summary>Curvas prontas mais a personalizada, quando é a que está valendo.</summary>
    static (string, string)[] WithOwn((string, string)[] all, string now) => Curve(now) == null ? all : all.Append((now, Tr("Personalizada"))).ToArray();
    static readonly (string, string)[] TextCurves = { ("Linear", Tr("Linear (sem suavizar)")), ("Desacelera", Tr("Desacelera ao chegar")), ("Acelera", Tr("Acelera ao sair")), ("Suave", Tr("Suave nas duas pontas")), ("Elástico", Tr("Elástico")) };
    void SeeGraph(XElement a) { if (barPop != null) barPop.IsOpen = false; keySel.Clear(); animSel = a; graphProp = BarId(sel, a); ShowGraph(true); BuildProps(); }

    partial class GraphView
    {
        void DownBar(string p, List<TrackKey> ks, Point q, int clicks, bool right)
        {
            var a = m.BarOf(m.sel, p); m.keySel.Clear(); m.animSel = a; var dot = DotAt(q); var grip = dot == null ? GripAt(q) : null;
            if (!right && dot is { } d) { mode = "key"; part = 0; t0 = ks[d.Key].T; v0 = m.graphSpeed ? 0 : Val(p, 0, ks[d.Key].A); Grab(ks, p); picked = new() { t0 }; }
            else if (!right && grip is { } g) { mode = "grip"; (seg, side) = g; Grab(ks, p); }
            else if (!right && clicks == 2) m.status.Text = Tr("Animação pronta tem só o começo e o fim. Para mais pontos no caminho, use keyframes.");
            m.BuildProps(); m.line.InvalidateVisual(); InvalidateVisual();
        }
        void Put(string p, List<TrackKey> list) { if (IsBar(p)) m.PutBar(p, list, mode == "grip"); else SetTrack(m.sel, m.storyboard, p, list); }
        /// <summary>As outras letras, mais claras, atrás da primeira.</summary>
        void DrawEchoes(DrawingContext dc, string p, List<TrackKey> ks)
        {
            if (ks.Count < 2) return; var pen = new Pen(B("#9CC3E6"), 1.2); double pace = Pace(p, ks[0], ks[1]), len = ks[1].T - ks[0].T; int n = (int)Math.Clamp(len * Px / 5, 8, 60);
            var shape = Enumerable.Range(0, n + 1).Select(i => i / (double)n).Select(u => (T: ks[0].T + len * u, Y: Y(m.graphSpeed ? pace * Slope(ks[1].Ease, u) : Val(p, 0, ks[0].A + (ks[1].A - ks[0].A) * Easing(ks[1].Ease, u))))).ToArray();
            var all = new StreamGeometry(); using (var c = all.Open()) foreach (double by in m.Echoes(p)) { if (X(shape[0].T + by) > ActualWidth) break; c.BeginFigure(new(X(shape[0].T + by), shape[0].Y), false, false); c.PolyLineTo(shape.Skip(1).Select(k => new Point(X(k.T + by), k.Y)).ToList(), true, true); }
            all.Freeze(); pen.Freeze(); dc.DrawGeometry(null, pen, all); // tudo em um desenho só
        }
        public int TestEchoes => m.Echoes(Prop).Count();
    }
}