using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Edição de keyframes: gravação automática, seleção e linha do tempo com uma trilha por propriedade.</summary>
public partial class MainWindow
{
    static readonly (string Id, string Label)[] KeyProps = { ("Pos", Tr("Posição")), ("Scale", Tr("Escala")), ("Rot", Tr("Rotação")), ("Op", Tr("Opacidade")), ("Size", Tr("Revelar")), ("Cut", Tr("Chanfro")), ("Trim", Tr("Traço")) };
    static IEnumerable<(string Id, string Label)> PropsOf(XElement o) => KeyProps.Where(p => p.Id switch { "Cut" => Renderer.CanCut(o), "Trim" => Renderer.IsShape(o), _ => true });
    record struct KeyId(XElement O, string P, double T);
    readonly HashSet<KeyId> keySel = new(); List<(string P, TrackKey K)> keyClip = new();
    bool scaleLink = true; double playFrom;

    bool KeyBoard => KeyBoards.Contains(storyboard);
    bool Animating => tabs.SelectedIndex == 3 && KeyBoard;
    Pose PoseNow(XElement o) => PoseAt(o, showStatic ? null : storyboard, time);
    static (double A, double B) Part(Pose k, string p) => p switch { "Pos" => (k.X, k.Y), "Scale" => (k.SX, k.SY), "Rot" => (k.Rot, 0), "Size" => (k.W, k.H), "Cut" => (k.CL, k.CR), "Trim" => (k.Line, k.Turn), _ => (k.Op, 0) };

    /// <summary>Mudar um valor só grava keyframe se a propriedade já tiver algum. Nas outras etapas, vale também ter na entrada, senão a mudança não teria onde ficar.</summary>
    bool Records(XElement o, string p) => Animating && (Track(o, storyboard, p).Count > 0 || (storyboard != "TransitionIn" && Track(o, "TransitionIn", p).Count > 0));

    void WriteKey(XElement o, string p, double a, double b)
    {
        double t = Math.Round(time, 2);
        if (t > 0 && storyboard != Swap2 && Track(o, storyboard, p).Count == 0) { var (oa, ob) = Part(PoseNow(o), p); PutKey(o, storyboard, p, 0, oa, ob); } // a saída parte de como a entrada terminou
        PutKey(o, storyboard, p, t, a, b); time = t; showStatic = false; if (!IsSwap(storyboard)) return;
        // Na troca, o título continua no ar: o primeiro keyframe já ganha o par na pose normal, de onde ele sai ou aonde ele chega.
        var (ra, rb) = Part(PoseAt(o, null, 0), p); if (Track(o, storyboard, p).Count > 1 || Same(a, ra) && Same(b, rb)) return;
        if (storyboard == Swap2) PutKey(o, storyboard, p, Math.Round(t + SwapStep, 2), ra, rb); else if (t > 0) PutKey(o, storyboard, p, 0, ra, rb);
    }
    const double SwapStep = .3; static bool Same(double a, double b) => Math.Abs(a - b) < .001;
    /// <summary>Propriedades que fazem o objeto pular: a troca não começa, ou não termina, na pose em que o título fica no ar.</summary>
    List<string> Jumps(XElement o)
    {
        if (!IsSwap(storyboard)) return new(); var end = PoseAt(o, null, 0);
        return PropsOf(o).Where(p => Track(o, storyboard, p.Id) is { Count: > 0 } tr && (storyboard == Swap1 ? tr[0] : tr[^1]) is var k && Part(end, p.Id) is var (a, b) && !(Same(k.A, a) && Same(k.B, b))).Select(p => p.Label.ToLower()).ToList();
    }

    static double BaseOp(XElement o) => Num(o, "Opacity", 1);
    static void SetBaseOp(XElement o, double v) { v = Math.Clamp(v, 0, 1); o.SetAttributeValue("Opacity", v >= 1 ? null : F(v)); }
    static bool NoTurn(XElement o) => o.Name.LocalName is "Layer" or "QRCode"; // sem rotação própria no formato
    string hint; // aviso de que o valor valeu para a animação toda
    void PutScale(XElement o, double a, double b) => PutPair(o, "Scale", a, b);
    /// <summary>Escala, Revelar e Chanfro: grava keyframe se a propriedade já tiver; senão, muda o valor fixo.</summary>
    void PutPair(XElement o, string p, double a, double b)
    {
        if (Records(o, p)) { WriteKey(o, p, a, b); return; }
        Pinned(o, () => SetStill(o, p, a, b)); Still(KeyProps.First(x => x.Id == p).Label);
    }
    static void SetStill(XElement o, string p, double a, double b) { o.SetAttributeValue(StillOf(p), a == Rest(p) && b == RestB(p) ? null : $"{F(a)},{F(b)}"); }
    /// <summary>Etapa cuja âncora o palco mostra. Fora das animações, vale a do título pronto.</summary>
    string AnchorBoard => Animating ? AnchorOwner : null;
    /// <summary>A troca de dados usa a âncora da entrada, que é a do título no ar.</summary>
    string AnchorOwner => storyboard == "TransitionOut" ? storyboard : "TransitionIn";
    /// <summary>O valor fixo parte da âncora da entrada. Mexendo nele pela saída, a âncora dela é que fica parada.</summary>
    void Pinned(XElement o, Action change)
    {
        if (AnchorBoard != "TransitionOut") { change(); return; }
        Point At() => Renderer.Place(o, PoseAt(o, null, 0), "TransitionOut").Anchor; var was = At(); change(); Shift(o, was - At());
    }
    void Still(string what) { if (Animating) hint = TrF($"{what} mudou na animação inteira. Para animar, ligue o cronômetro ao lado."); }

    /// <summary>Põe um keyframe com o valor atual, abrindo a trilha se preciso.</summary>
    void KeyNow(XElement o, string p)
    {
        var (a, b) = Part(PoseNow(o), p);
        if (p == "Op" && storyboard == "TransitionIn" && Track(o, storyboard, p).Count == 0 && BaseOp(o) is var v and < 1)
        {
            // A opacidade fixa passa para os keyframes, para as duas não se multiplicarem.
            a *= v; SetBaseOp(o, 1); foreach (var bd in LaterBoards) SetTrack(o, bd, p, Track(o, bd, p).Select(k => k with { A = k.A * v }).ToList());
        }
        PutKey(o, storyboard, p, Math.Round(time, 2), a, b); showStatic = false;
    }
    /// <summary>A trilha da entrada acabou: o último valor continua valendo, agora fixo, e a saída não sai do lugar.</summary>
    void CloseTrack(XElement o, string p, double a, double b)
    {
        SetTrack(o, storyboard, p, new()); if (storyboard != "TransitionIn") return;
        void Out(Func<TrackKey, TrackKey> f) { foreach (var bd in LaterBoards) SetTrack(o, bd, p, Track(o, bd, p).Select(f).ToList()); }
        switch (p)
        {
            case "Pos": Shift(o, new(a, b)); Out(k => k with { A = k.A - a, B = k.B - b }); break;
            case "Scale": case "Size": case "Cut": case "Trim": SetStill(o, p, a, b); break;
            case "Rot": if (NoTurn(o)) o.SetAttributeValue(StillRot, a == 0 ? null : F(a)); else if (a != 0) { TurnBase(o, BaseRot(o) + a); Out(k => k with { A = k.A - a }); } break;
            default: SetBaseOp(o, BaseOp(o) * a); if (a > 0) Out(k => k with { A = k.A / a }); break;
        }
    }

    /// <summary>Cascata: cada objeto animado desta etapa começa um passo depois do anterior.</summary>
    void Stagger(double step, bool fromTop)
    {
        double? First(XElement o) => KeyTimes(o, storyboard).Concat(Anims(doc.Root, storyboard).Where(a => Str(a, "Object") == Str(o, "Name")).Select(a => Num(a, "Delay"))).Concat(TextAnim.Of(o, storyboard) is { } x ? new[] { Num(x, "Start") } : new double[0]).Cast<double?>().Min();
        var list = doc.AllObjects().Where(o => First(o) != null).ToList(); if (list.Count < 2) { status.Text = Tr("Escalonar precisa de duas ou mais camadas animadas nesta etapa."); return; }
        if (fromTop) list.Reverse(); double t0 = list.Min(o => First(o).Value);
        Edit(() =>
        {
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i]; double dt = Math.Round(t0 + i * step - First(o).Value, 3);
                foreach (var (p, _) in KeyProps) if (Track(o, storyboard, p) is { Count: > 0 } tr) SetTrack(o, storyboard, p, tr.Select(k => k with { T = Math.Round(k.T + dt, 3) }).ToList());
                foreach (var a in Anims(doc.Root, storyboard).Where(a => Str(a, "Object") == Str(o, "Name"))) a.SetAttributeValue("Delay", F(Num(a, "Delay") + dt)); TextAnim.Of(o, storyboard)?.SetAttributeValue("Start", F(Num(TextAnim.Of(o, storyboard), "Start") + dt));
            }
            keySel.Clear();
        }, true); status.Text = TrF($"{list.Count} camadas em cascata, a cada {step:0.##} s.");
    }

    void AddKeys(string only = null)
    {
        if (sel == null || !KeyBoard) { status.Text = Tr("Keyframes: selecione um objeto e uma etapa que não seja Contínua nem Página."); return; }
        Edit(() => { foreach (var (p, _) in PropsOf(sel)) if (only == null || p == only) KeyNow(sel, p); }, true);
    }

    /// <summary>Cronômetro: liga a trilha com o valor atual, ou apaga os keyframes e mantém o valor atual.</summary>
    void ToggleTrack(XElement o, string p) => Edit(() =>
    {
        if (Track(o, storyboard, p).Count == 0) { KeyNow(o, p); return; }
        var (a, b) = Part(PoseNow(o), p); CloseTrack(o, p, a, b); keySel.RemoveWhere(k => k.O == o && k.P == p);
    }, true);

    void ToggleKey(XElement o, string p) => Edit(() =>
    {
        double t = Math.Round(time, 2); var tr = Track(o, storyboard, p); var gone = tr.FirstOrDefault(k => Math.Abs(k.T - t) < .005);
        if (gone == null) { KeyNow(o, p); return; }
        tr.Remove(gone); keySel.Clear(); if (tr.Count > 0) SetTrack(o, storyboard, p, tr); else CloseTrack(o, p, gone.A, gone.B);
    }, true);
    void JumpKey(int dir, IEnumerable<double> times)
    {
        var l = times.Distinct().OrderBy(x => x).ToList(); double? t = dir > 0 ? l.Where(x => x > time + .005).Cast<double?>().FirstOrDefault() : l.Where(x => x < time - .005).Cast<double?>().LastOrDefault();
        if (t is { } v) { Seek(v); BuildProps(); }
    }

    List<KeyId> LiveSel() { keySel.RemoveWhere(k => k.O.Document == null && !k.O.Ancestors().Contains(doc.Root) || !Track(k.O, storyboard, k.P).Any(x => x.T == k.T)); return keySel.ToList(); }

    XElement animSel;
    /// <summary>Animação pronta selecionada, se ainda existir nesta etapa e for do objeto selecionado.</summary>
    XElement LiveAnim() => animSel != null && sel != null && Str(animSel, "Object") == Str(sel, "Name") && Anims(doc.Root, storyboard).Contains(animSel) ? animSel : null;
    void DeleteAnims(params XElement[] list) { Edit(() => { foreach (var a in list) a.Remove(); animSel = null; }, true); status.Text = list.Length == 1 ? Tr("Animação removida. Ctrl+Z desfaz.") : TrF($"{list.Length} animações removidas. Ctrl+Z desfaz."); }

    /// <summary>Delete: primeiro o que estiver selecionado na linha do tempo; o objeto, só com o foco fora dela.</summary>
    void DeletePressed(bool inTimeline)
    {
        if (tabs.SelectedIndex == 3)
        {
            if (LiveBar() is { } a) { RemoveBar(a); return; }
            if (KeyBoard && LiveSel().Count > 0) { DeleteKeys(); return; }
            if (inTimeline) { status.Text = Tr("Clique em uma animação ou keyframe para apagar. Para apagar o objeto, use a lixeira em Camadas."); return; }
        }
        Delete();
    }

    void DeleteKeys() => Edit(() =>
    {
        foreach (var g in LiveSel().GroupBy(k => (k.O, k.P)))
        {
            var all = Track(g.Key.O, storyboard, g.Key.P); var left = all.Where(x => !g.Any(k => k.T == x.T)).ToList();
            if (left.Count > 0) SetTrack(g.Key.O, storyboard, g.Key.P, left); else CloseTrack(g.Key.O, g.Key.P, all[^1].A, all[^1].B);
        }
        keySel.Clear();
    }, true);
    void EaseKeys(string ease) => Edit(() =>
    {
        foreach (var g in LiveSel().GroupBy(k => (k.O, k.P))) SetTrack(g.Key.O, storyboard, g.Key.P, Track(g.Key.O, storyboard, g.Key.P).Select(x => g.Any(k => k.T == x.T) ? x with { Ease = ease } : x).ToList());
    }, true);
    void CopyKeys()
    {
        var l = LiveSel(); if (l.Count == 0) return; double t0 = l.Min(k => k.T);
        keyClip = l.Select(k => (k.P, Track(k.O, storyboard, k.P).First(x => x.T == k.T))).Select(x => (x.P, x.Item2 with { T = Math.Round(x.Item2.T - t0, 3) })).ToList(); status.Text = TrF($"{l.Count} keyframe(s) copiado(s).");
    }
    void PasteKeys()
    {
        if (sel == null || !KeyBoard || keyClip.Count == 0) return; double t = Math.Round(time, 2);
        Edit(() => { keySel.Clear(); foreach (var (p, k) in keyClip) { double at = Math.Round(t + k.T, 2); PutKey(sel, storyboard, p, at, k.A, k.B, k.Ease); keySel.Add(new(sel, p, at)); } }, true);
    }

    /// <summary>Move os keyframes selecionados a partir de uma cópia das trilhas, para o arraste não acumular erro.</summary>
    Dictionary<(XElement O, string P), (List<TrackKey> All, HashSet<double> Sel)> GrabKeys() =>
        LiveSel().GroupBy(k => (k.O, k.P)).ToDictionary(g => g.Key, g => (Track(g.Key.O, storyboard, g.Key.P), g.Select(k => k.T).ToHashSet()));
    void MoveKeys(Dictionary<(XElement O, string P), (List<TrackKey> All, HashSet<double> Sel)> from, double dt)
    {
        if (from.Count == 0) return;
        dt = Math.Max(dt, -from.Values.SelectMany(v => v.Sel).Min()); keySel.Clear();
        foreach (var (id, v) in from)
        {
            var moved = v.All.Where(k => v.Sel.Contains(k.T)).Select(k => k with { T = Math.Round(k.T + dt, 2) }).ToList();
            SetTrack(id.O, storyboard, id.P, v.All.Where(k => !v.Sel.Contains(k.T) && !moved.Any(n => Math.Abs(n.T - k.T) < .005)).Concat(moved).ToList());
            foreach (var k in moved) keySel.Add(new(id.O, id.P, k.T));
        }
    }

    // ---------- aba Animações ----------
    double propsKeyTime = -1;
    static double BaseRot(XElement o) => Vec(Prop(o, "Transform")?.Element("Transform"), "Rotate", 0, 0, 0)[2] * 180 / Math.PI;
    static void SetBaseRot(XElement o, double deg)
    {
        var tp = Prop(o, "Transform", true); var x = tp.Element("Transform"); if (x == null) tp.Add(x = new XElement("Transform"));
        x.SetAttributeValue("Rotate", $"0,0,{(deg * Math.PI / 180).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)}");
    }
    /// <summary>Gira o objeto em torno da âncora, corrigindo a posição, já que a rotação própria é pelo centro.</summary>
    static void TurnBase(XElement o, double deg, string board = null)
    {
        var still = new Pose(0, 0, 1, 1, 0, 1); var a = Renderer.Place(o, still, board).Anchor; SetBaseRot(o, deg); Shift(o, a - Renderer.Place(o, still, board).Anchor);
    }
    static void Shift(XElement o, Vector v) { if (v.Length < .0001) return; var l = Vec(o, "Location", 0, 0, 0); o.SetAttributeValue("Location", $"{F(l[0] + v.X)},{F(l[1] + v.Y)},0"); Follow.Absorb(o); }

    /// <summary>Troca a âncora sem tirar do lugar a pose em que o título fica no ar. Com a etapa, muda só a dela; sem, muda a do objeto, e a saída vai junto se ainda não tiver a sua.</summary>
    static void SetAnchor(XElement o, double fx, double fy, string board = null)
    {
        fx = Math.Round(fx, 4); fy = Math.Round(fy, 4); string Say(double x, double y) => $"{F(x)},{F(y)}";
        if (board == "TransitionOut") o.SetAttributeValue(AnchorOut, Say(fx, fy));
        else
        {
            var end = PoseAt(o, null, 0); var c = Renderer.Place(o, end).Center; var was = AnchorOf(o); if (board == "TransitionIn" && o.Attribute(AnchorOut) == null) o.SetAttributeValue(AnchorOut, Say(was.X, was.Y));
            o.SetAttributeValue(AnchorName, fx == .5 && fy == .5 ? null : Say(fx, fy)); Shift(o, c - Renderer.Place(o, end).Center);
        }
        if (AnchorOf(o, "TransitionOut") == AnchorOf(o)) o.SetAttributeValue(AnchorOut, null); // iguais: não precisa guardar duas
    }
    /// <summary>Qual âncora faz a mira cair neste ponto da composição? A relação é linear, então bastam três amostras.</summary>
    (double X, double Y, double LenX, double LenY)? AnchorFor(XElement o, Point at)
    {
        var end = PoseAt(o, null, 0); var now = PoseNow(o); var c = Renderer.Place(o, end).Center;
        Point H(double x, double y) { var a = new Point(x, y); return Renderer.Place(o, now, AnchorBoard, a).Anchor + (c - Renderer.Place(o, end, AnchorBoard, a).Center); }
        var h0 = H(0, 0); Vector hx = H(1, 0) - h0, hy = H(0, 1) - h0, d = at - h0; double det = Vector.CrossProduct(hx, hy); if (Math.Abs(det) < 1e-6) return null;
        return (Vector.CrossProduct(d, hy) / det, Vector.CrossProduct(hx, d) / det, hx.Length, hy.Length);
    }

    void AnchorRows(XElement o)
    {
        string on1 = AnchorOwner, on2 = on1 == "TransitionIn" ? "TransitionOut" : "TransitionIn"; Head(IsSwap(storyboard) ? Tr("Âncora da entrada e da troca") : on1 == "TransitionIn" ? Tr("Âncora da entrada") : Tr("Âncora da saída"), Tr("Animações")); var a = AnchorOf(o, on1); var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 3, Columns = 3, Width = 78, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 9; i++)
        {
            double x = i % 3 / 2.0, y = i / 3 / 2.0; bool on = Math.Abs(a.X - x) < .001 && Math.Abs(a.Y - y) < .001;
            var b = new System.Windows.Controls.Primitives.ToggleButton { IsChecked = on, Height = 17, Width = 25, Padding = new(0), Margin = new(0, 0, 1, 1), BorderBrush = Line, ToolTip = (new[] { Tr("Em cima"), Tr("No meio"), Tr("Embaixo") })[i / 3] + ", " + (new[] { Tr("à esquerda"), Tr("no centro"), Tr("à direita") })[i % 3], Content = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = on ? Teal : Soft } };
            b.Click += (_, _) => Edit(() => SetAnchor(o, x, y, on1), true); g.Children.Add(b);
        }
        Row(Tr("Ponto"), g); NumRow(Tr("Âncora X %"), a.X * 100, v => Edit(() => SetAnchor(o, v / 100, a.Y, on1), true)); NumRow(Tr("Âncora Y %"), a.Y * 100, v => Edit(() => SetAnchor(o, a.X, v / 100, on1), true));
        bool same = a == AnchorOf(o, on2); string to = on2 == "TransitionOut" ? Tr("saída") : Tr("entrada"); var copy = new System.Windows.Controls.Button { Content = same ? TrF($"Igual à {to}") : TrF($"Usar na {to}"), IsEnabled = !same, Height = 25, BorderBrush = Line, ToolTip = TrF($"Usa este mesmo ponto na {to}") }; copy.Click += (_, _) => Edit(() => SetAnchor(o, a.X, a.Y, on2), true); Row("", copy);
    }

    void MoveTo(double x, double y)
    {
        var b = Renderer.Box(sel); var k = PoseNow(sel);
        if (Records(sel, "Pos")) WriteKey(sel, "Pos", x - b.X, y - b.Y); else { sel.SetAttributeValue("Location", $"{F(x - k.X)},{F(y - k.Y)},0"); Follow.Absorb(sel); Still(Tr("Posição")); }
    }

    const string Pivot = "Anchor"; // linha da âncora na lista de baixo: tem valor, mas não keyframes
    double ValueOf(XElement o, string p, int i)
    {
        if (IsBar(p)) { if (BarOf(o, p) is not { } a) return 0; var (at, len) = SpanOf(o, a); return i == 0 ? at : len; } var k = PoseNow(o); var b = Renderer.Box(o);
        return p switch { "Pos" => i == 0 ? b.X + k.X : b.Y + k.Y, "Scale" => (i == 0 ? k.SX : k.SY) * 100, "Size" => (i == 0 ? k.W : k.H) * 100, "Cut" => i == 0 ? k.CL : k.CR, "Trim" => i == 0 ? k.Line * 100 : k.Turn, "Rot" => BaseRot(o) + k.Rot, Pivot => (i == 0 ? AnchorOf(o, storyboard).X : AnchorOf(o, storyboard).Y) * 100, _ => BaseOp(o) * k.Op * 100 };
    }
    /// <summary>Muda um valor do objeto selecionado, na unidade da tela. "from" é a pose de antes, para a proporção não se perder.</summary>
    void PutValue(string p, int i, double v, Pose from)
    {
        var o = sel; if (IsBar(p)) { if (BarOf(o, p) is { } bar) PutSpan(o, bar, i == 0 ? v : null, i == 1 ? v : null); return; }
        switch (p)
        {
            case "Pos": MoveTo(i == 0 ? v : ValueOf(o, p, 0), i == 1 ? v : ValueOf(o, p, 1)); break;
            case Pivot: var an = AnchorOf(o, storyboard); SetAnchor(o, i == 0 ? v / 100 : an.X, i == 1 ? v / 100 : an.Y, storyboard); break;
            case "Scale":
                v = Math.Max(0, v / 100); double me = i == 0 ? from.SX : from.SY, other = i == 0 ? from.SY : from.SX; if (scaleLink) other = me > .0001 ? other * v / me : v;
                PutScale(o, i == 0 ? v : other, i == 0 ? other : v); break;
            case "Size":
                double cap = Cap(o, p); bool over = v / 100 > cap; v = Math.Clamp(v / 100, 0, cap); PutPair(o, p, i == 0 ? v : from.W, i == 0 ? from.H : v);
                if (over) hint = Tr("Aqui o Revelar vai até 100%, que já mostra tudo. Para crescer, use a Escala ou a Largura."); break;
            case "Cut": PutPair(o, p, i == 0 ? v : from.CL, i == 0 ? from.CR : v); break;
            case "Trim": PutPair(o, p, i == 0 ? Math.Clamp(v / 100, 0, 1) : from.Line, i == 0 ? from.Turn : v); if (Num(o, "StrokeThickness") <= 0) hint = Tr("O traço é o contorno se desenhando. Dê uma espessura ao contorno, em Formato, para ele aparecer."); break;
            case "Rot":
                if (Records(o, p)) WriteKey(o, p, v - BaseRot(o), 0); else { if (NoTurn(o)) Pinned(o, () => o.SetAttributeValue(StillRot, v == 0 ? null : F(v))); else TurnBase(o, v - PoseNow(o).Rot, AnchorBoard); Still(Tr("Rotação")); } break;
            default:
                v = Math.Clamp(v / 100, 0, 1); if (!Records(o, p)) { SetBaseOp(o, v); Still(Tr("Opacidade")); break; }
                if (BaseOp(o) <= 0) SetBaseOp(o, 1); WriteKey(o, p, Math.Min(1, v / BaseOp(o)), 0); break;
        }
    }

    static readonly string LinkTip = Tr("Cadeado fechado: horizontal e vertical mudam juntas. Aberto: uma de cada vez. Nas alças do palco, Shift inverte.");
    void ToggleLink() { scaleLink = !scaleLink; BuildProps(); line.InvalidateVisual(); status.Text = scaleLink ? Tr("Escala travada: H e V mudam juntas.") : Tr("Escala livre: H e V mudam separadas."); }

    void KeyRows(XElement o)
    {
        propsKeyTime = time; if (!KeyBoard) return;
        Head(Tr("Transformação")); var k = PoseNow(o);
        void Val(string label, string p, int i) => NumRow(label, ValueOf(o, p, i), v => Edit(() => PutValue(p, i, v, k), true));
        Val(Tr("Posição X"), "Pos", 0); Val(Tr("Posição Y"), "Pos", 1); Val(Tr("Escala H %"), "Scale", 0); Val(Tr("Escala V %"), "Scale", 1); Val(Tr("Rotação °"), "Rot", 0); Val(Tr("Opacidade %"), "Op", 0); Val(Tr("Revelar H %"), "Size", 0); Val(Tr("Revelar V %"), "Size", 1); if (Renderer.CanCut(o)) { Val(Tr("Chanfro esq."), "Cut", 0); Val(Tr("Chanfro dir."), "Cut", 1); }
        void Tip(string s) => ((FrameworkElement)props.Children[^1]).ToolTip = s;
        if (Renderer.IsShape(o)) { Val(Tr("Traço %"), "Trim", 0); Tip(Tr("Quanto do contorno já está desenhado. De 0 a 100, a linha se desenha em volta da forma. O preenchimento não muda.")); Val(Tr("Traço giro °"), "Trim", 1); Tip(Tr("De onde a linha começa, a partir do alto e no sentido do relógio. Animado, o traço corre em volta da forma.")); }
        var link = new System.Windows.Controls.Primitives.ToggleButton { Content = scaleLink ? Tr("H e V juntas") : Tr("H e V separadas"), IsChecked = scaleLink, Height = 25, BorderBrush = Line, ToolTip = LinkTip }; link.Click += (_, _) => ToggleLink(); Row(Tr("Escala"), link);

        AnchorRows(o); if (Jumps(o) is { Count: > 0 } jump) props.Children.Add(Note(storyboard == Swap1 ? TrF($"A troca começa com um pulo em {string.Join(", ", jump)}: o primeiro keyframe está diferente do título no ar.") : TrF($"A troca termina com um pulo em {string.Join(", ", jump)}: o último keyframe está diferente do título no ar.")));
        Head("Keyframe"); var s = LiveSel();
        if (s.Count == 0) { props.Children.Add(Note(HasKeys(o, storyboard) ? Tr("Só as propriedades com o cronômetro ligado gravam keyframes ao mudar. Clique em um losango para ajustar a suavização.") : Tr("Ligue o cronômetro da propriedade que quer animar, na linha do tempo."))); return; }
        var first = Track(s[0].O, storyboard, s[0].P).First(x => x.T == s[0].T);
        bool free = Curve(first.Ease) != null; Combo(Tr("Chegada"), free ? "*" : first.Ease, Same(Eases).Append(("*", Tr("Personalizada"))).ToArray(), v => EaseKeys(v == "*" ? CurveView.From(first.Ease) : v));
        var pick = (FrameworkElement)props.Children[^1]; pick.ToolTip = Tr("Como o movimento chega neste keyframe. F9 aplica Suave.");
        if (s.Select(x => x.T).Distinct().Count() == 1) NumRow(Tr("Tempo s"), s[0].T, v => Edit(() => MoveKeys(GrabKeys(), Math.Max(0, v) - s[0].T), true));
        Row("", Btn(s.Count == 1 ? Tr("Remover") : TrF($"Remover {s.Count}"), DeleteKeys, "Delete")); if (free) props.Children.Add(curve = new CurveView(this, first.Ease));
    }

    CurveView curve;
    /// <summary>Curva do keyframe selecionado: arraste as duas alças.</summary>
    class CurveView : FrameworkElement
    {
        readonly MainWindow m; readonly double[] c; int grab = -1; bool changed;
        public CurveView(MainWindow w, string ease) { m = w; c = (double[])Curve(ease).Clone(); Width = 200; Height = 110; Margin = new(0, 0, 12, 0); ClipToBounds = true; Cursor = Cursors.Hand; ToolTip = Tr("Arraste as alças. Acima ou abaixo da caixa, o movimento passa do ponto e volta."); }
        /// <summary>Curva equivalente à pronta, para começar a ajustar dali.</summary>
        public static string From(string ease) => ease switch { "Linear" => "0.33,0.33,0.67,0.67", "Acelera" => "0.32,0,0.67,0", "Desacelera" => "0.33,1,0.68,1", "Elástico" => "0.34,1.56,0.64,1", _ when Curve(ease) != null => ease, _ => "0.65,0,0.35,1" };
        const double Pad = 24; Point At(double x, double y) => new(8 + x * (Width - 16), Height - Pad - y * (Height - Pad * 2));
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Brushes.White, new Pen(Line, 1), new Rect(0, 0, Width, Height), 3, 3); Point a = At(0, 0), b = At(1, 1), h1 = At(c[0], c[1]), h2 = At(c[2], c[3]); dc.DrawRectangle(null, new Pen(Line, 1) { DashStyle = DashStyles.Dash }, new Rect(a, b));
            dc.DrawLine(new Pen(Soft, 1), a, h1); dc.DrawLine(new Pen(Soft, 1), b, h2); var g = new PathGeometry(new[] { new PathFigure(a, new[] { new BezierSegment(h1, h2, b, true) }, false) }); dc.DrawGeometry(null, new Pen(Teal, 2.2), g);
            foreach (var p in new[] { h1, h2 }) dc.DrawEllipse(Accent, new Pen(Brushes.White, 1.5), p, 5.5, 5.5);
        }
        void Down(Point p) { grab = (At(c[0], c[1]) - p).Length <= (At(c[2], c[3]) - p).Length ? 0 : 1; changed = false; }
        void Move(Point p)
        {
            if (grab < 0) return; if (!changed) { m.PushUndo(); changed = true; } c[grab * 2] = Math.Round(Math.Clamp((p.X - 8) / (Width - 16), 0, 1), 2); c[grab * 2 + 1] = Math.Round(Math.Clamp((Height - Pad - p.Y) / (Height - Pad * 2), -.38, 1.38), 2);
            var e = string.Join(",", c.Select(F)); foreach (var k in m.LiveSel().GroupBy(k => (k.O, k.P))) SetTrack(k.Key.O, m.storyboard, k.Key.P, Track(k.Key.O, m.storyboard, k.Key.P).Select(x => k.Any(q => q.T == x.T) ? x with { Ease = e } : x).ToList());
            m.Changed(false, false); InvalidateVisual();
        }
        void Up() { grab = -1; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Down(e.GetPosition(this)); CaptureMouse(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Move(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Up(); ReleaseMouseCapture(); }
        public void TestDrag(int handle, double x, double y) { Down(At(c[handle * 2], c[handle * 2 + 1])); Move(At(x, y)); Up(); }
    }

    // ==================== linha do tempo ====================
    partial class TimelineView : FrameworkElement
    {
        readonly MainWindow m; const double Label = 276, RowH = 24, Ruler = 24;
        public const double GraphLeft = Label - 4, GraphPad = 4; public double GraphPx => Fit;
        public void SeekGraph(double t) => SeekTo(X(t));
        string mode; XElement bar; double grab, grabY, orig, grabT; bool changed; Rect marquee; double frozen; Dictionary<(XElement, string), (List<TrackKey>, HashSet<double>)> from; HashSet<KeyId> before;
        readonly TextBox box = new() { Visibility = Visibility.Collapsed, FontSize = 12, Padding = new(2, 0, 2, 0), VerticalContentAlignment = VerticalAlignment.Center }; (string P, int I) field; Rect boxAt; XElement boxObj; Pose pose0;
        public TimelineView(MainWindow w)
        {
            m = w; Focusable = true; AddVisualChild(box); AddLogicalChild(box); box.LostKeyboardFocus += (_, _) => EndType(true);
            int turned = 0; box.PreviewMouseWheel += (_, e) => { if (Notches(ref turned, e.Delta) is var n and not 0) StepType(n); e.Handled = true; }; box.PreviewKeyDown += (_, e) => { if (e.Key is Key.Up or Key.Down) { StepType(e.Key == Key.Up ? 1 : -1); e.Handled = true; } };
        box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Escape or Key.Tab)) return; e.Handled = true; var f = field; EndType(e.Key != Key.Escape);
                if (e.Key != Key.Tab) { Focus(); return; }
                var open = Open; int n = Array.IndexOf(open, f) + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? open.Length - 1 : 1); Type(open[n % open.Length]);
            };
        }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => box;
        protected override Size ArrangeOverride(Size s) { box.Arrange(boxAt); return s; }

        // ---- valores editáveis: clicar digita, arrastar para os lados ajusta
        static readonly (string P, int I)[] Fields = { (Pivot, 0), (Pivot, 1), ("Pos", 0), ("Pos", 1), ("Scale", 0), ("Scale", 1), ("Rot", 0), ("Op", 0), ("Size", 0), ("Size", 1), ("Cut", 0), ("Cut", 1), ("Trim", 0), ("Trim", 1) };
        (string P, int I)[] Open => Rows().Where(r => r.O == m.sel && r.P != null).SelectMany(r => FieldsOf(r.P)).ToArray();
        /// <summary>Rola até as linhas do objeto selecionado.</summary>
        public void ShowSelected() => Dispatcher.BeginInvoke(() => { if (m.doc == null || !IsVisible) return; var rows = Rows(); int i = rows.FindIndex(r => r.O == m.sel); if (i >= 0) BringIntoView(new Rect(0, i == 0 ? 0 : Ruler + i * RowH, 10, RowH * rows.Count(r => r.O == m.sel))); }, System.Windows.Threading.DispatcherPriority.Loaded);
        Rect FieldRect((string P, int I) f, List<(XElement O, string P)> rows) => new(106 + f.I * 54, Ruler + rows.FindIndex(r => r.O == m.sel && r.P == f.P) * RowH + 2, 52, RowH - 4);
        (string P, int I)? FieldAt(Point p)
        {
            var rows = Rows(); int i = (int)Math.Floor((p.Y - Ruler) / RowH); if (p.Y < Ruler || i >= rows.Count || rows[i].P == null) return null;
            foreach (var f in FieldsOf(rows[i].P)) if (FieldRect(f, rows).Contains(p)) return f;
            return null;
        }
        const double LockX = 91;
        bool OnLock(Point p) { var rows = Rows(); int i = (int)Math.Floor((p.Y - Ruler) / RowH); return p.Y >= Ruler && i < rows.Count && rows[i].P == "Scale" && Math.Abs(p.X - LockX) < 11; }
        bool OnPivot(Point p) { var rows = Rows(); int i = (int)Math.Floor((p.Y - Ruler) / RowH); return p.Y >= Ruler && p.X < 100 && i < rows.Count && rows[i].P == Pivot; }
        public bool TestLock() { var at = new Point(LockX, Ruler + (Rows().FindIndex(r => r.P == "Scale") + .5) * RowH); if (!OnLock(at) || FieldAt(at) != null) return false; m.ToggleLink(); return true; }
        static string Show(string p, double v, int i = 0) => IsBar(p) ? $"{v:0.##} s" : p switch { "Trim" when i == 1 => $"{v:0.#}°", "Rot" => $"{v:0.#}°", "Pos" or "Cut" => $"{v:0.#}", _ => $"{v:0.#}%" };
        void Type((string P, int I) f)
        {
            if (m.sel == null) return; field = f; boxObj = m.sel; boxAt = FieldRect(f, Rows()); box.Text = $"{m.ValueOf(m.sel, f.P, f.I):0.##}"; box.Visibility = Visibility.Visible; InvalidateMeasure(); InvalidateArrange(); UpdateLayout(); box.Focus(); box.SelectAll();
        }
        /// <summary>Com o número aberto, setas e rolagem ajustam e já mostram no palco.</summary>
        public void StepType(int by)
        {
            if (boxObj == null || boxObj != m.sel || !Read(box.Text, out var v)) return; var f = field; v = Math.Round(v + by * m.Pace * (IsBar(f.P) ? .1 : 1), 2);
            m.Burst("linha/" + f.P + f.I, () => m.Edit(() => m.PutValue(f.P, f.I, v, m.PoseNow(m.sel)), true)); box.Text = $"{m.ValueOf(m.sel, f.P, f.I):0.##}"; box.SelectAll();
        }
        public bool TestStep(string p, int i, params int[] by) { if (!Open.Contains((p, i))) return false; Type((p, i)); foreach (int n in by) StepType(n); EndType(true); return true; }
        void EndType(bool ok)
        {
            if (boxObj == null) return; var o = boxObj; boxObj = null; box.Visibility = Visibility.Collapsed;
            if (ok && o == m.sel && Read(box.Text, out var v) && Math.Abs(v - Math.Round(m.ValueOf(o, field.P, field.I), 2)) > .0001) m.Edit(() => m.PutValue(field.P, field.I, v, m.PoseNow(o)), true);
            InvalidateVisual();
        }
        public bool TestType(string p, int i, string text) { if (!Open.Contains((p, i))) return false; var r = FieldRect((p, i), Rows()); if (FieldAt(new(r.X + r.Width / 2, r.Y + r.Height / 2)) != (p, i)) return false; Type((p, i)); box.Text = text; EndType(true); return true; }
        public void TestScrub(string p, int i, double by) { field = (p, i); if (IsBar(p)) Keep(m.BarOf(m.sel, p)); orig = m.ValueOf(m.sel, p, i); pose0 = m.PoseNow(m.sel); m.PushUndo(); Scrub(by / 2, ModifierKeys.None); Scrub(by, ModifierKeys.None); m.Changed(true, false); } // sem depender das teclas que alguém esteja apertando
        void Scrub(double dx, ModifierKeys? keys = null) { var held = keys ?? Keyboard.Modifiers; double k = held.HasFlag(ModifierKeys.Shift) ? 10 : held.HasFlag(ModifierKeys.Control) ? .1 : 1; if (IsBar(field.P)) { Reset(); m.PutValue(field.P, field.I, Math.Round(Math.Max(0, orig + dx * k * .01), 2), pose0); } else m.PutValue(field.P, field.I, Math.Round(orig + dx * k, 1), pose0); }


        double held; // durante um desenho, a escala é calculada uma vez só
        double Fit => held > 0 ? held : Math.Max(4, (ActualWidth - Label - 24) / Math.Max(2, Math.Ceiling(Renderer.Length(m.doc, m.storyboard) + .5)));
        double Px => frozen > 0 ? frozen : Fit; // a escala não muda no meio de um arraste
        double X(double t) => Label + t * Px;
        IEnumerable<XElement> Of(XElement o) => Anims(m.doc.Root, m.storyboard).Where(a => Str(a, "Object") == Str(o, "Name"));

        /// <summary>P nulo é a linha do objeto; o selecionado abre uma linha por propriedade.</summary>
        List<(XElement O, string P)> Rows()
        {
            var r = new List<(XElement, string)>();
            foreach (var o in m.doc.AllObjects())
            {
                if (o != m.sel && !HasKeys(o, m.storyboard) && !Of(o).Any() && TextAnim.Of(o, m.storyboard) == null) continue;
                r.Add((o, null)); if (o == m.sel) foreach (var b in m.BarsOf(o)) r.Add((o, b)); if (o == m.sel && m.KeyBoard && !m.onlyKeyed) r.Add((o, Pivot)); if (o == m.sel && m.KeyBoard) foreach (var p in PropsOf(o)) if (!m.onlyKeyed || Track(o, m.storyboard, p.Id).Count > 0) r.Add((o, p.Id));
            }
            return r;
        }
        protected override Size MeasureOverride(Size s) { box.Measure(new Size(52, RowH - 4)); return Want(s); }
        Size Want(Size s) => new(double.IsInfinity(s.Width) ? 600 : s.Width, m.doc == null ? 50 : Ruler + RowH * Rows().Count + 10);
        static FormattedText T(string s, double size, Brush b, double max = 150) => new(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, 1) { MaxTextWidth = max, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        static Brush AnimColor(string n) => n switch { "Fade" or "ZoomFade" => B("#7FB3B7"), "Fly" => B("#F2B889"), "None" or "Hidden" => B("#CFCABD"), "ImageSequence" or "ImageSequenceLoop" => B("#C3B1E1"), _ => B("#B9C98F") };
        static Geometry Diamond(double x, double y, double r) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(x, y - r), true, true); c.PolyLineTo(new Point[] { new(x + r, y), new(x, y + r), new(x - r, y) }, true, false); } return g; }
        static Geometry Arrow(double x, double y, int d) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(x + 3 * d, y), true, true); c.PolyLineTo(new Point[] { new(x - 3 * d, y - 4), new(x - 3 * d, y + 4) }, true, false); } return g; }

        protected override void OnRender(DrawingContext dc) { if (m.doc != null) held = Fit; try { Paint(dc); } finally { held = 0; } }
        void Paint(DrawingContext dc)
        {
            if (m.graphOn) m.graph.InvalidateVisual(); dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); if (m.doc == null) return;
            double px = Px, step = px > 260 ? .1 : px > 90 ? .25 : .5; int n = (int)((ActualWidth - Label) / px / step) + 1; var rows = Rows();
            for (int s = 0; s <= n; s++) { double t = s * step, x = X(t); bool whole = Math.Abs(t - Math.Round(t)) < .001; dc.DrawLine(new Pen(whole ? Line : Paper, 1), new(x, whole ? 0 : 16), new(x, ActualHeight)); if (whole) dc.DrawText(T($"{t:0} s", 11, Soft), new(x + 4, 3)); }
            for (int i = 0; i < rows.Count; i++)
            {
                var (o, p) = rows[i]; double y = Ruler + i * RowH, cy = y + RowH / 2;
                if (m.graphOn && o == m.sel && p != null && p == m.graph.Prop) { dc.DrawRectangle(B("#261D6FB5"), null, new Rect(0, y, Label - 4, RowH)); dc.DrawRectangle(Teal, null, new Rect(0, y, 3, RowH)); }
                else if (o == m.sel) dc.DrawRectangle(B(p == null ? "#1CE4572E" : "#0AE4572E"), null, new Rect(0, y, ActualWidth, RowH));
                if (p == null)
                {
                    dc.DrawText(T(Str(o, "Name"), 13, Ink, Label - 30), new(12, y + 3)); foreach (var b in m.BarsOf(o)) DrawBar(dc, o, m.BarOf(o, b), i, false);
                    foreach (var t in KeyTimes(o, m.storyboard)) dc.DrawGeometry(m.keySel.Any(k => k.O == o && k.T == t) ? Accent : Soft, null, Diamond(X(t), cy, 4.5));
                    continue;
                }
                void Values() { foreach (var f in FieldsOf(p))
                {
                    var at = FieldRect(f, rows); var ft = T(Show(p, m.ValueOf(o, p, f.I), f.I), 12, Teal, 50); dc.DrawText(ft, new(at.X + 4, y + 3));
                    dc.DrawLine(new Pen(B("#8FB6DC"), 1) { DashStyle = DashStyles.Dot }, new(at.X + 4, y + 20.5), new(at.X + 4 + ft.Width, y + 20.5));
                } }
                if (IsBar(p)) { DrawBarRow(dc, o, p, i); Values(); continue; }
                if (p == Pivot)
                {
                    bool aim = m.tool == "Anchor"; var ap = new Pen(aim ? Accent : Teal, 1.5); dc.DrawEllipse(null, ap, new(24, cy), 4, 4); dc.DrawLine(ap, new(16.5, cy), new(31.5, cy)); dc.DrawLine(ap, new(24, cy - 7.5), new(24, cy + 7.5));
                    dc.DrawText(T(Tr("Âncora"), 12, Ink), new(40, y + 4)); Values(); continue;
                }
                var tr = Track(o, m.storyboard, p); bool on = tr.Count > 0;
                dc.DrawEllipse(on ? Teal : null, new Pen(on ? Teal : Soft, 1.4), new(24, cy + 1), 5.5, 5.5); dc.DrawLine(new Pen(on ? Brushes.White : Soft, 1.4), new(24, cy + 1), new(24, cy - 3)); dc.DrawLine(new Pen(on ? Teal : Soft, 2), new(22, cy - 7), new(26, cy - 7));
                dc.DrawText(T(KeyProps.First(k => k.Id == p).Label, 12, Ink), new(40, y + 4));
                if (p == "Scale")
                {
                    var lp = new Pen(m.scaleLink ? Teal : Soft, 1.5); double lx = LockX, lift = m.scaleLink ? 0 : 2.5; dc.DrawRoundedRectangle(m.scaleLink ? Teal : null, lp, new Rect(lx - 4.5, cy - .5, 9, 6.5), 1, 1);
                    var arc = new StreamGeometry(); using (var c = arc.Open()) { c.BeginFigure(new(lx - 3, cy - .5 - lift), false, false); c.LineTo(new(lx - 3, cy - 3 - lift), true, false); c.ArcTo(new(lx + 3, cy - 3 - lift), new(3, 3), 0, false, SweepDirection.Clockwise, true, false); if (m.scaleLink) c.LineTo(new(lx + 3, cy - .5), true, false); } dc.DrawGeometry(null, lp, arc);
                }
                Values();
                bool here = tr.Any(k => Math.Abs(k.T - m.time) < .006);
                if (on) { dc.DrawGeometry(tr.Any(k => k.T < m.time - .005) ? Ink : Line, null, Arrow(Label - 48, cy, -1)); dc.DrawGeometry(tr.Any(k => k.T > m.time + .005) ? Ink : Line, null, Arrow(Label - 16, cy, 1)); }
                dc.DrawGeometry(here ? Teal : Brushes.White, new Pen(on ? Teal : Line, 1.3), Diamond(Label - 32, cy, 5));
                for (int j = 1; j < tr.Count; j++) if (tr[j].A != tr[j - 1].A || tr[j].B != tr[j - 1].B) dc.DrawLine(new Pen(B("#8FB6DC"), 2), new(X(tr[j - 1].T), cy), new(X(tr[j].T), cy));
                foreach (var k in tr) { bool s = m.keySel.Contains(new(o, p, k.T)); if (k.Ease == "Linear") dc.DrawGeometry(s ? Accent : Teal, new Pen(Brushes.White, 1.3), Diamond(X(k.T), cy, 6.5)); else dc.DrawRoundedRectangle(s ? Accent : Teal, new Pen(Brushes.White, 1.3), new Rect(X(k.T) - 5.5, cy - 5.5, 11, 11), 4, 4); }
            }
            if (m.graphOn) dc.DrawRectangle(Brushes.White, null, new Rect(Label - 4, 0, Math.Max(0, ActualWidth - Label + 4), ActualHeight)); // o gráfico fica por cima
            dc.DrawLine(new Pen(Line, 1), new(Label - 4, 0), new(Label - 4, ActualHeight));
            double tx = X(m.time); dc.DrawLine(new Pen(Accent, 1.5), new(tx, 0), new(tx, ActualHeight)); dc.DrawRoundedRectangle(Accent, null, new Rect(tx - 6, 2, 12, 9), 2, 2); dc.DrawText(T($"{m.time:0.00} s", 12, Accent), new(12, 4));
            if (mode == "marquee") dc.DrawRectangle(B("#301D6FB5"), new Pen(Teal, 1), marquee);
        }

        /// <summary>Keyframes sob o ponto. Na linha do objeto, todos os daquele tempo.</summary>
        List<KeyId> Hit(Point p, List<(XElement O, string P)> rows)
        {
            int i = (int)Math.Floor((p.Y - Ruler) / RowH); if (p.Y < Ruler || i >= rows.Count || p.X < Label - 4) return new(); var (o, pr) = rows[i];
            var ids = KeyProps.Where(k => pr == null || k.Id == pr).SelectMany(k => Track(o, m.storyboard, k.Id).Select(x => new KeyId(o, k.Id, x.T))).Where(k => Math.Abs(X(k.T) - p.X) < 8).ToList();
            if (ids.Count == 0) return ids; double t = ids.OrderBy(k => Math.Abs(X(k.T) - p.X)).First().T; return ids.Where(k => k.T == t).ToList();
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.OriginalSource != this) return; // clique dentro do campo de texto
            Focus(); Press(e.GetPosition(this), e.ChangedButton, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), e.ClickCount);
        }
        void Press(Point p, MouseButton button, bool shift, int clicks)
        {
            m.Stop(); Keep(null); var rows = Rows(); int i = (int)Math.Floor((p.Y - Ruler) / RowH);
            changed = false; grab = p.X; grabY = p.Y; frozen = Fit; mode = null; var hit = Hit(p, rows);
            if (hit.Count > 0)
            {
                m.animSel = null; bool was = hit.All(m.keySel.Contains); var keep = was || shift ? m.keySel.ToList() : new(); if (hit[0].O != m.sel) m.Select(hit[0].O); m.keySel.Clear(); foreach (var k in keep) m.keySel.Add(k);
                if (shift && was) foreach (var k in hit) m.keySel.Remove(k); else foreach (var k in hit) m.keySel.Add(k);
                m.BuildProps(); InvalidateVisual();
                if (button == MouseButton.Right) { frozen = 0; Menu(); return; }
                grabT = hit[0].T; from = m.GrabKeys(); mode = "keys"; CaptureMouse(); return;
            }
            if (button == MouseButton.Right) { frozen = 0; if (AnimAt(p, rows) is { } ra) { PickAnim(ra, rows[i].O); AnimMenu(ra, new Rect(p, new Size(1, 1))); } return; }
            if (button != MouseButton.Left) { frozen = 0; return; }
            if (p.Y < Ruler) { mode = "seek"; CaptureMouse(); SeekTo(p.X); return; }
            if (i < rows.Count)
            {
                var (o, pr) = rows[i];
                if (p.X < Label - 4)
                {
                    frozen = 0;
                    if (pr == null) { m.Select(o); return; }
                    if (IsBar(pr)) { PressBarLabel(p, o, pr, i); return; }
                    if (pr != Pivot) { m.graphProp = pr; if (m.graphOn) { m.animSel = null; InvalidateVisual(); } } // o gráfico mostra a propriedade clicada
                    if (OnLock(p)) { m.ToggleLink(); return; }
                    if (FieldAt(p) is { } fd) { field = fd; orig = m.ValueOf(o, fd.P, fd.I); pose0 = m.PoseNow(o); mode = "value"; CaptureMouse(); return; }
                    if (pr == Pivot) { if (p.X < 100) m.PickTool(m.tool == "Anchor" ? null : "Anchor"); InvalidateVisual(); return; }
                    var times = Track(o, m.storyboard, pr).Select(k => k.T);
                    if (p.X < 36) m.ToggleTrack(o, pr); else if (p.X > Label - 24) m.JumpKey(1, times); else if (p.X > Label - 40) m.ToggleKey(o, pr); else if (p.X > Label - 58) m.JumpKey(-1, times);
                    return;
                }
                var a = AnimAt(p, rows);
                if (a != null)
                {
                    PickAnim(a, o); rows = Rows(); int now = rows.FindIndex(r => r.O == o && r.P == pr); if (clicks == 2) { AskOptions(a, new Rect(p.X, Ruler + now * RowH, 1, RowH)); return; } // escolher a camada abre as linhas dela e pode empurrar esta
                    GrabBar(o, a, now, p.X); CaptureMouse(); return;
                }
            }
            m.animSel = null; mode = "marquee"; before = shift ? m.keySel.ToHashSet() : new(); m.keySel.Clear(); foreach (var k in before) m.keySel.Add(k); marquee = new Rect(p, p); CaptureMouse(); InvalidateVisual();
        }

        void SeekTo(double x)
        {
            double t = (x - Label) / Px; // gruda nos keyframes do objeto selecionado
            if (m.sel != null) foreach (var k in KeyTimes(m.sel, m.storyboard)) if (Math.Abs(X(k) - x) < 6) { t = k; break; }
            m.Seek(t);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this); if (mode == null || !IsMouseCaptured) { bool lk = OnLock(p), pv = OnPivot(p); Cursor = lk || pv ? Cursors.Hand : FieldAt(p) != null ? Cursors.SizeWE : Cursors.Arrow; ToolTip = lk ? LinkTip : pv ? (m.storyboard == "TransitionOut" ? Tr("Âncora da saída") : Tr("Âncora da entrada")) + Tr(": cada etapa tem a sua. Para definir no palco (Y), clique ou arraste. Os números são a posição dentro do objeto: 0% é esquerda ou topo, 100% é direita ou base.") : BarHint(p); return; }
            DragTo(p);
        }
        void DragTo(Point p)
        {
            if (mode is null or "options") return; if (mode == "seek") { SeekTo(p.X); return; }
            if (mode == "marquee")
            {
                marquee = new Rect(new Point(grab, grabY), p); var rows = Rows(); m.keySel.Clear(); foreach (var k in before) m.keySel.Add(k);
                for (int i = 0; i < rows.Count; i++)
                {
                    double cy = Ruler + i * RowH + RowH / 2; if (cy < marquee.Top || cy > marquee.Bottom) continue; var (o, pr) = rows[i];
                    foreach (var q in KeyProps.Where(k => pr == null || k.Id == pr)) foreach (var k in Track(o, m.storyboard, q.Id)) if (X(k.T) >= marquee.Left && X(k.T) <= marquee.Right) m.keySel.Add(new(o, q.Id, k.T));
                }
                InvalidateVisual(); return;
            }
            if (!changed) { if (Math.Abs(p.X - grab) < 3) return; m.PushUndo(); changed = true; }
            if (mode == "value") Scrub(p.X - grab);
            else if (mode == "bar") DragBar((p.X - grab) / Px);
            else
            {
                double dt = (p.X - grab) / Px; if (Math.Abs(X(grabT + dt) - X(m.time)) < 6) dt = m.time - grabT; // gruda no cursor de tempo
                m.MoveKeys(from, Math.Round(dt, 2));
            }
            m.dirty = true; m.stage.Refresh(); InvalidateVisual();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e) => Release();
        void Release()
        {
            if (mode == null) return; string was = mode; mode = null; frozen = 0; ReleaseMouseCapture(); if (was == "options") { m.OpenBar(m.sel, bar, this, optAt); return; }
            if (changed) m.Changed(true, false); else if (was == "value") Type(field); else if (was is "marquee" or "keys" || Math.Abs(m.propsKeyTime - m.time) > .001) m.BuildProps();
            changed = false; InvalidateVisual();
        }

        void PickAnim(XElement a, XElement o) { if (o != m.sel) m.Select(o); m.keySel.Clear(); m.animSel = a; m.BuildProps(); InvalidateVisual(); }
        public void AnimMenu(XElement a, Rect at)
        {
            var c = new ContextMenu(); var all = Of(m.sel).ToArray();
            void Add(string t, string key, Action act) { var i = new MenuItem { Header = t, InputGestureText = key }; i.Click += (_, _) => act(); c.Items.Add(i); }
            Add(Tr("Opções..."), Tr("Dois cliques"), () => m.OpenBar(m.sel, a, this, at)); c.Items.Add(new Separator()); Add(Tr("Remover animação"), "Delete", () => m.RemoveBar(a)); if (!IsText(a) && all.Length > 1) Add(TrF($"Remover as {all.Length} deste objeto"), "", () => m.DeleteAnims(all)); c.IsOpen = true;
        }

        public void Menu()
        {
            var c = new ContextMenu();
            void Add(string t, string key, Action a) { var i = new MenuItem { Header = t, InputGestureText = key }; i.Click += (_, _) => a(); c.Items.Add(i); }
            foreach (var x in Eases) Add(Tr("Chegada: ") + Tr(x), x == "Suave" ? "F9" : "", () => m.EaseKeys(x));
            c.Items.Add(new Separator()); Add(Tr("Copiar"), "Ctrl+C", m.CopyKeys); Add(Tr("Remover"), "Delete", m.DeleteKeys); c.IsOpen = true;
        }
    }

    // ---------- testes ----------
    IEnumerable<(string Name, bool Ok)> StillTest()
    {
        int Export() => Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = doc.BuildExport(), Resources = doc.Resources }).Png(null, 0));
        SetDoc(TitleDoc.New(), null); var o = doc.AllObjects().First(x => Str(x, "Name") == "Painel"); foreach (var q in KeyProps) SetTrack(o, "TransitionIn", q.Id, new()); Select(o); Seek(.5); scaleLink = false; UpdateLayout();
        foreach (var (p, i, v) in new[] { ("Pos", 0, "200"), ("Scale", 0, "70"), ("Rot", 0, "12"), ("Op", 0, "60") }) line.TestType(p, i, v);
        yield return ("sem keyframes, digitar muda o valor fixo", !HasKeys(o, "TransitionIn") && Math.Abs(ValueOf(o, "Scale", 0) - 70) < .01 && Math.Abs(ValueOf(o, "Rot", 0) - 12) < .01 && Math.Abs(ValueOf(o, "Op", 0) - 60) < .01);
        int d = Export(); yield return ($"valores fixos saem no GTZIP (pixels diferentes: {d})", d < 300 && !doc.BuildExport().ToString().Contains("faixa"));
        var shot = ren.Png("TransitionIn", .5); foreach (var q in KeyProps) ToggleTrack(o, q.Id); int on = Program.Diff(shot, ren.Png("TransitionIn", .5)); bool one = KeyProps.All(q => Track(o, "TransitionIn", q.Id).Count == 1);
        Seek(1); line.TestType("Op", 0, "100"); line.TestType("Scale", 0, "120"); line.TestType("Pos", 0, "400"); line.TestType("Rot", 0, "-5"); yield return ("cronômetro ligado passa a gravar", one && on == 0 && KeyProps.Take(4).All(q => Track(o, "TransitionIn", q.Id).Count == 2) && Math.Abs(PoseAt(o, null, 0).Op - 1) < .001);
        Seek(.75); shot = ren.Png("TransitionIn", .75); foreach (var q in KeyProps) ToggleTrack(o, q.Id); d = Program.Diff(shot, ren.Png("TransitionIn", .75)); yield return ($"desligar o cronômetro mantém o valor atual (pixels diferentes: {d})", d < 300 && !HasKeys(o, "TransitionIn"));
        AddKeys("Scale"); keySel.Clear(); keySel.Add(new(o, "Scale", .75)); double sx = PoseNow(o).SX; DeleteKeys(); yield return ("apagar o último keyframe mantém o valor", !HasKeys(o, "TransitionIn") && Math.Abs(PoseNow(o).SX - sx) < .001 && sx != 1);
        SetDoc(new TitleDoc { Root = XElement.Parse("<Composition Width=\"600\" Height=\"400\" xmlns:faixa=\"urn:faixa-editor\"><Layer Name=\"C\" Location=\"100,100,0\" Dimensions=\"200,100,0\" faixa:Scale=\"1.5,0.8\" faixa:Anchor=\"0,1\"><Layer.Composition><Composition Width=\"200\" Height=\"100\"><Rectangle Name=\"R\" Location=\"20,10,0\" Dimensions=\"120,60,0\"><Rectangle.Fill><Brush Color=\"#FFFF0000\"/></Rectangle.Fill></Rectangle></Composition></Layer.Composition></Layer></Composition>") }, null);
        d = Export(); yield return ($"camada escalada sai igual no GTZIP (pixels diferentes: {d})", d < 300); scaleLink = true; SetDoc(TitleDoc.New(), null);
    }

    IEnumerable<(string Name, bool Ok)> AnchorTest()
    {
        bool Near(Point a, Point b, double tol = .3) => (a - b).Length < tol;
        XElement New() { SetDoc(TitleDoc.New(), null); var o = doc.AllObjects().First(x => Str(x, "Name") == "Marca"); foreach (var q in doc.AllObjects().ToList()) if (q != o) q.Remove(); foreach (var p in KeyProps) SetTrack(o, "TransitionIn", p.Id, new()); o.SetAttributeValue("Location", "400,300,0"); o.SetAttributeValue("Dimensions", "600,200,0"); Select(o); return o; }
        int Export() => Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = doc.BuildExport(), Resources = doc.Resources }).Png(null, 0));
        sbBox.SelectedIndex = 0; var o = New(); var full = ren.Png(null, 0);
        PickTool("Anchor"); var b = stage.TestBox; stage.TestDrag("anchor", new(-b.Width / 2 + 3, 3)); yield return ("arrastar a mira define a âncora e gruda na borda", Str(o, AnchorName) == "0,0.5" && Near(stage.TestAnchor, new(b.X, b.Y + b.Height / 2)) && Program.Diff(full, ren.Png(null, 0)) == 0); PickTool(null);
        PutKey(o, storyboard, "Scale", 0, 0, 1); PutKey(o, storyboard, "Scale", 1, 1, 1); Seek(.5); var half = stage.TestBox; yield return ("escala cresce a partir da âncora", Math.Abs(half.X - b.X) < .3 && Math.Abs(half.Width - b.Width / 2) < .3);
        yield return ("crescer da borda vira Expand no GTZIP", Anims(doc.BuildExport(), "TransitionIn").Single().Name == "Expand");
        Seek(1); stage.TestDrag("E", new(40, 0)); var big = stage.TestBox; yield return ("puxar a alça mantém a âncora parada", Math.Abs(big.X - b.X) < .3 && Math.Abs(big.Width - b.Width - 40) < 1.5);
        o = New(); SetAnchor(o, 0, 1); PutKey(o, storyboard, "Rot", 0, 0, 0); PutKey(o, storyboard, "Rot", 1, 20, 0); PutKey(o, storyboard, "Scale", 0, 1, 1); PutKey(o, storyboard, "Scale", 1, .7, 1.2); SetBaseRot(o, 10); Seek(0); var p0 = stage.TestAnchor; Seek(1); yield return ("rotação gira em torno da âncora", Near(p0, stage.TestAnchor));
        int d = Export(); yield return ($"GTZIP com âncora termina na mesma pose (pixels diferentes: {d})", d < 300);
        var final = ren.Png(null, 0); SetAnchor(o, .9, .2); d = Program.Diff(final, ren.Png(null, 0)); yield return ($"trocar a âncora não desloca o título no ar (pixels diferentes: {d})", d < 300);
        Seek(.4); PickTool("Anchor"); var want = stage.TestAnchor + new Vector(-37, 21); stage.TestDrag("anchor", new(-37, 21)); yield return ("mira segue o mouse no meio da animação", Near(want, stage.TestAnchor, .6)); PickTool(null);
        o = New(); tabs.SelectedIndex = 1; SetAnchor(o, 0, 0); stage.Refresh(); p0 = stage.TestAnchor; stage.TestDrag("rot", new(70, 30)); yield return ("girar sem animar também usa a âncora", Near(p0, stage.TestAnchor) && Math.Abs(BaseRot(o)) > 1 && !HasKeys(o, storyboard)); tabs.SelectedIndex = 3;
        o = New(); Seek(0); PickTool(null); stage.Refresh(); b = stage.TestBox; full = ren.Png(null, 0); int un = undo.Count; var loc = Str(o, "Location"); want = stage.TestAnchor + new Vector(60, -20); stage.TestDrag("anchor", new(60, -20)); yield return ("com a ferramenta normal, arrastar a mira muda só a âncora", Near(want, stage.TestAnchor, .6) && Str(o, "Location") == loc && Program.Diff(full, ren.Png(null, 0)) == 0 && undo.Count == un + 1 && Near(stage.TestBox.TopLeft, b.TopLeft));
        want = stage.TestAnchor; stage.TestDrag("move", new(40, 10)); yield return ("arrastar fora da mira move a camada com a âncora junto", Str(o, "Location") != loc && Near(want + (stage.TestBox.TopLeft - b.TopLeft), stage.TestAnchor));
        SetAnchor(o, 0, .5); stage.Refresh(); want = stage.TestAnchor + new Vector(50, 0); stage.TestDrag("anchor", new(50, 0)); yield return ("mira em cima de uma alça continua arrastável", Near(want, stage.TestAnchor, .6) && Math.Abs(PoseNow(o).SX - 1) < .001);
        full = ren.Png(null, 0); UpdateLayout(); bool typedOk = line.TestType("Anchor", 0, "25") && line.TestType("Anchor", 1, "100"); yield return ("âncora se digita na lista de baixo", typedOk && Str(o, AnchorName) == "0.25,1" && Program.Diff(full, ren.Png(null, 0)) == 0 && !HasKeys(o, storyboard)); line.TestScrub("Anchor", 0, 15); yield return ("e se ajusta arrastando o número", Str(o, AnchorName) == "0.4,1"); SnapWindow(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "faixa-ancora.png"));
        SetBaseRot(o, 30); stage.Refresh(); want = stage.TestAnchor + new Vector(-12, -28); stage.TestDrag("anchor", new(-12, -28)); yield return ("mira arrastável em objeto girado", Near(want, stage.TestAnchor, .6));
        o.SetAttributeValue("Dimensions", "110,110,0"); SetBaseRot(o, 0); SetAnchor(o, .5, .5); stage.Refresh(); loc = Str(o, "Location"); stage.TestDrag("move", new(30, 0)); yield return ("objeto pequeno continua fácil de mover", Str(o, "Location") != loc && o.Attribute(AnchorName) == null);
        SetDoc(TitleDoc.New(), null); Select(doc.AllObjects().First(x => Str(x, "Name") == "Painel")); Edit(() => SetAnchor(sel, 0, 0)); Undo(); yield return ("desfazer a âncora", sel.Attribute(AnchorName) == null);
    }

    public IEnumerable<(string Name, bool Ok)> KeyTest()
    {
        scaleLink = false; SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 3; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n);
        Select(O("Painel")); string loc = Str(sel, "Location"), dim = Str(sel, "Dimensions");
        Seek(1.2); stage.TestDrag("move", new(0, 0)); yield return ("clique simples seleciona o objeto de cima", sel != O("Painel")); Select(O("Painel"));
        Seek(.5); stage.TestDrag("move", new(60, -40)); var pos = Track(sel, storyboard, "Pos");
        yield return ("mover grava keyframe de posição", pos.Count == 3 && pos[1].T == .5 && Str(sel, "Location") == loc);
        yield return ("sem abrir outras trilhas", Track(sel, storyboard, "Scale").Count == 0);

        Seek(.8); stage.TestDrag("E", new(50, 0)); yield return ("sem keyframe de escala, escalar não cria nenhum", Track(sel, storyboard, "Scale").Count == 0 && PoseAt(sel, storyboard, 0).SX > 1.05 && Str(sel, "Dimensions") == dim && hint != null); Undo(); Seek(.5); ToggleTrack(sel, "Scale"); ToggleTrack(sel, "Rot");
        Seek(.8); stage.TestDrag("E", new(50, 0)); var sc = Track(sel, storyboard, "Scale");
        yield return ("escalar no palco grava keyframe de escala", sc.Count == 2 && sc[0].T == .5 && sc[0].A == 1 && sc[1].T == .8 && sc[1].A > 1.05 && sc[1].B == 1 && Str(sel, "Dimensions") == dim);
        double mid = PoseAt(sel, storyboard, .65).SX; yield return ("a escala varia entre os keyframes", mid > 1.01 && mid < sc[1].A - .01);
        yield return ("valor final permanece no ar", PoseAt(sel, null, 0).SX == sc[1].A);
        stage.TestDrag("rot", new(80, 30)); yield return ("girar no palco grava rotação", Track(sel, storyboard, "Rot").Count == 2 && Math.Abs(Track(sel, storyboard, "Rot")[1].A) > 1);
        keySel.Clear(); keySel.Add(new(sel, "Scale", .8)); MoveKeys(GrabKeys(), .4); yield return ("arrastar keyframe muda só o tempo dele", Track(sel, storyboard, "Scale")[1].T == 1.2 && Track(sel, storyboard, "Pos")[2].T == .8);
        CopyKeys(); Seek(1.6); PasteKeys(); yield return ("copiar e colar keyframe", Track(sel, storyboard, "Scale").Count == 3);
        EaseKeys("Linear"); yield return ("trocar suavização", Track(sel, storyboard, "Scale")[2].Ease == "Linear"); DeleteKeys(); yield return ("remover só o keyframe selecionado", Track(sel, storyboard, "Scale").Count == 2 && sel != null);
        Select(O("Marca")); int n = KeyTimes(sel, storyboard).Count(); Seek(.3); stage.TestDrag("SE", new(20, 20)); yield return ("ter outro keyframe não basta para gravar escala", KeyTimes(sel, storyboard).Count() == n && Track(sel, storyboard, "Scale").Count == 0 && PoseNow(sel).SY > 1);
        sbBox.SelectedIndex = 1; Select(O("Nome")); Seek(0); AddKeys(); Seek(.4); stage.TestDrag("move", new(90, 0)); yield return ("saída também tem keyframes", Track(sel, "TransitionOut", "Pos").Count == 2);
        int big = Program.Diff(ren.Png(null, 0), new Renderer(new TitleDoc { Root = doc.BuildExport(), Resources = doc.Resources }).Png(null, 0)); yield return ($"GTZIP termina na mesma pose do editor (pixels diferentes: {big})", big < 300);
        var ex = doc.BuildExport(); yield return ("escala e saída viram animações do vMix", Anims(ex, "TransitionIn").Any(a => a.Name == "Zoom" && Str(a, "Object") == "Painel") && Anims(ex, "TransitionOut").Any(a => a.Name == "Fly" && Str(a, "Object") == "Nome" && Str(a, "Direction") == "Right"));
        while (undo.Count > 0) Undo(); yield return ("desfazer tudo", !Track(O("Painel"), "TransitionIn", "Scale").Any() && Track(O("Painel"), "TransitionIn", "Pos").Count == 2);
        scaleLink = true; sbBox.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); Select(O("Painel")); Seek(.5); UpdateLayout(); bool hit = line.TestType("Pos", 0, "321,5"); yield return ("digitar na linha do tempo grava keyframe", hit && Math.Abs(ValueOf(sel, "Pos", 0) - 321.5) < .001 && Track(sel, storyboard, "Pos").Count == 3);
        line.TestType("Scale", 0, "150%"); yield return ("escala digitada mantém a proporção", PoseNow(sel) is { SX: 1.5, SY: 1.5 }); n = undo.Count; line.TestType("Op", 0, "abc"); line.TestType("Rot", 0, "0"); yield return ("texto inválido ou igual não muda nada", undo.Count == n);
        line.TestScrub("Rot", 0, 25); yield return ("arrastar o número ajusta o valor", Math.Abs(ValueOf(sel, "Rot", 0) - 25) < .001 && undo.Count == n + 1); Seek(0);
        SetDoc(TitleDoc.New(), null); int objs = doc.AllObjects().Count(); var nome = O("Nome"); Select(nome); foreach (var q in KeyProps) SetTrack(nome, storyboard, q.Id, new()); Seek(0); AddAnim("Fly"); Seek(1); AddAnim("Zoom"); UpdateLayout();
        var fly = Anims(doc.Root, storyboard).First(a => a.Name == "Fly" && Str(a, "Object") == "Nome"); Select(O("Cargo")); bool got = line.TestPick(fly, nome); DeletePressed(true);
        yield return ("Delete apaga só a animação clicada", got && fly.Parent == null && Anims(doc.Root, storyboard).Count(a => Str(a, "Object") == "Nome") == 1 && doc.AllObjects().Count() == objs);
        DeletePressed(true); yield return ("Delete repetido na linha do tempo não apaga o objeto", doc.AllObjects().Count() == objs); Undo(); yield return ("desfazer traz a animação de volta", Anims(doc.Root, storyboard).Count(a => Str(a, "Object") == "Nome") == 2);
        SetDoc(TitleDoc.New(), null); Select(O("Painel")); Seek(.8); UpdateLayout(); Pose P() => PoseNow(sel); bool Free(string h, bool x) { Seek(.8); stage.TestDrag(h, new(30, 12)); var r = P(); Undo(); return x ? r.SX > 1.02 && r.SY == 1 : r.SX == 1 && r.SY > 1.02; }
        scaleLink = false; yield return ("cadeado aberto: cada lado muda um eixo", Free("E", true) && Free("S", false)); line.TestType("Scale", 1, "80"); yield return ("cadeado aberto: digitar V não muda H", P() is { SX: 1, SY: .8 }); Undo();
        bool clicked = line.TestLock(); yield return ("clicar no cadeado trava", clicked && scaleLink); bool same = true; foreach (var h in new[] { "E", "S", "SE" }) { Seek(.8); stage.TestDrag(h, new(30, 12)); var r = P(); same &= r.SX > 1.02 && Math.Abs(r.SX - r.SY) < .002; Undo(); } yield return ("cadeado fechado: as alças mudam H e V juntas", same);
        foreach (var r in AnchorTest()) yield return r;
        foreach (var r in StillTest()) yield return r;
        foreach (var fit in new[] { "", "Squeeze" }) foreach (var al in new[] { "Left", "Center", "Right" })
        {
            var x = XElement.Parse("<Composition Width=\"600\" Height=\"200\"><TextBlock Name=\"T\" Dimensions=\"600,200,0\" Text=\"ii&#xA;MMMMMMMM\" FontFamily=\"Segoe UI\" FontSize=\"48\" VerticalAlign=\"Center\" TextWordWrapping=\"NoWrap\"><TextBlock.Fill><Brush Color=\"#FFFFFFFF\"/></TextBlock.Fill></TextBlock></Composition>");
            var tb = x.Elements().Single(); tb.SetAttributeValue("TextAlign", al); if (fit != "") tb.SetAttributeValue(Fit, fit);
            var (a1, b1) = Program.InkX(new Renderer(new TitleDoc { Root = x }).Png(null, 0), 0, .5); var (a2, b2) = Program.InkX(new Renderer(new TitleDoc { Root = x }).Png(null, 0), .5, 1);
            double off = al == "Left" ? a1 - a2 : al == "Right" ? b1 - b2 : (a1 + b1 - a2 - b2) / 2.0; yield return ($"duas linhas alinhadas entre si: {al} {fit} (diferença {off} px)", Math.Abs(off) <= 5 && b1 > a1 && b2 > a2);
        }
        sbBox.SelectedIndex = 0; dirty = false;
    }
}
