using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Desenha o título em um instante. É uma prévia: no ar, quem renderiza é o vMix.</summary>
public partial class Renderer
{
    public const double DefaultFont = 32;
    readonly TitleDoc doc;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, BitmapSource> images;
    /// <summary>Tempo no ar, em segundos. Faz o ticker rolar. Nulo durante a edição.</summary>
    public double? Clock;
    /// <summary>Relógio das animações contínuas durante a troca de dados.</summary>
    [ThreadStatic] static double? steady;
    /// <param name="shared">Imagens já decodificadas, para vários renderizadores do mesmo título.</param>
    public Renderer(TitleDoc d, System.Collections.Concurrent.ConcurrentDictionary<string, BitmapSource> shared = null) { doc = d; images = shared ?? new(); keep = shared != null; }
    readonly bool keep; const string ShadowKey = "sombra|";

    /// <summary>Sombra já desfocada, guardada enquanto o objeto não muda. Desfocar a cada quadro era a maior parte do custo ao vivo.</summary>
    BitmapSource Shadow(XElement o, double w, double h, Brush solid, double radius, int pad, double cl, double cr, Picture pic)
    {
        var key = ShadowKey + $"{w:0.#}x{h:0.#}|{cl:0.#}|{cr:0.#}|" + o.Name.LocalName + "|" + radius + "|" + solid + "|" + Clear(o) + "|" + string.Join("|", o.Attributes().Where(a => a.Name.LocalName is not ("Location" or "Opacity" or "Name" or "DataFlags" or "Visible" or "Locked")).Select(a => a.Name.LocalName + "=" + a.Value)) + "|" + Str(Prop(o, "Bitmap")?.Element("Bitmap"), "Source") + "|" + pic?.N;
        if (images.TryGetValue(key, out var b)) return b;
        int pw = (int)Math.Ceiling(w) + pad * 2, ph = (int)Math.Ceiling(h) + pad * 2; if (pw > 4000 || ph > 4000) return null;
        var v = new DrawingVisual { Transform = new TranslateTransform(pad, pad), Effect = new BlurEffect { Radius = radius, RenderingBias = RenderingBias.Performance } };
        using (var dc = v.RenderOpen()) Paint(dc, o, w, h, solid, cl, cr, pic: pic);
        var host = new ContainerVisual(); host.Children.Add(v); var rt = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32); rt.Render(host); rt.Freeze();
        var old = images.Keys.Where(k => k.StartsWith(ShadowKey)).ToList(); if (old.Count > 60) foreach (var k in old) images.TryRemove(k, out _); // textos que trocam sempre, como relógio
        return images[key] = rt;
    }

    // ---------- montagem ----------
    /// <param name="type">Storyboard em prévia, ou null para mostrar o título parado.</param>
    public ContainerVisual Build(string type, double t)
    {
        var v = new ContainerVisual(); steady = Clock;
        try { Compose(v, doc.Root, type, t); } finally { steady = null; }
        v.Clip = new RectangleGeometry(new Rect(0, 0, Num(doc.Root, "Width", 1920), Num(doc.Root, "Height", 1080)));
        return v;
    }

    void Compose(ContainerVisual into, XElement comp, string type, double t)
    {
        foreach (var o in Objects(comp))
        {
            if (Str(o, "Visible") == "False" || Str(o, Matte) == "True") continue;
            into.Children.Add(DrawObject(o, comp, type, t));
        }
    }

    public static Rect Box(XElement o)
    {
        var l = Vec(o, "Location", 0, 0, 0); var d = Vec(o, "Dimensions", 100, 100, 0);
        return new Rect(l[0], l[1], Math.Max(0, d[0]), Math.Max(0, d[1]));
    }

    public static bool IsShape(XElement o) => o.Name.LocalName is "Rectangle" or "Ellipse" or "Triangle" or "RightTriangle";
    /// <summary>Tipos em que a borda inclinada faz sentido. Fora do retângulo, ela recorta o conteúdo.</summary>
    public static bool CanCut(XElement o) => o.Name.LocalName is "Rectangle" or "Layer" or "Image" or "TextBlock";

    /// <summary>Parte da caixa à mostra neste instante, em coordenadas do objeto. Cresce a partir da âncora.</summary>
    public static Rect Shown(XElement o, string type, double t, int depth = 0)
    {
        var b = Box(o); var k = PoseAt(o, type, t); var (raw, a) = Grip(o, type); double x = (a.X - raw.X * k.W) * b.Width, y = (a.Y - raw.Y * k.H) * b.Height, r = x + b.Width * k.W, d = y + b.Height * k.H;
        if (type != null && depth < 8 && Follow.Moves(o) && Follow.Target(o) is { } lead)
        {
            // Mesmo tamanho e mesmo movimento: abre junto com o alvo.
            Rect e0 = Shown(lead, null, 0, depth + 1), e1 = Shown(lead, type, t, depth + 1);
            if (Str(o, Follow.H) == "Size") { x += e1.Left - e0.Left; r += e1.Right - e0.Right; } if (Str(o, Follow.V) == "Size") { y += e1.Top - e0.Top; d += e1.Bottom - e0.Bottom; }
        }
        return new Rect(x, y, Math.Max(0, r - x), Math.Max(0, d - y));
    }

    /// <summary>Movimento herdado do objeto seguido: identidade quando ele está na pose final.</summary>
    public static Matrix Carried(XElement o, XElement comp, string type, double t, bool ready = true, int depth = 0)
    {
        if (type == null || depth > 8 || !Follow.Moves(o) || Follow.Target(o) is not { } lead) return Matrix.Identity;
        var m = Local(lead, comp, null, 0, null, ready, depth + 1); if (!m.HasInverse) return Matrix.Identity; m.Invert(); Rect e0 = Shown(lead, null, 0), e1 = Shown(lead, type, t);
        double By(string mode, double lo, double hi) => mode switch { "Left" or "Before" => lo, "Right" or "After" => hi, "Center" => (lo + hi) / 2, _ => 0 };
        m.Translate(By(Str(o, Follow.H), e1.Left - e0.Left, e1.Right - e0.Right), By(Str(o, Follow.V), e1.Top - e0.Top, e1.Bottom - e0.Bottom));
        m.Append(Local(lead, comp, type, t, null, ready, depth + 1)); return m;
    }

    /// <summary>Do espaço do objeto para o da composição, com animação e movimento herdado.</summary>
    /// <param name="v">Recebe a opacidade e o recorte das animações prontas.</param>
    static Matrix Local(XElement o, XElement comp, string type, double t, ContainerVisual v = null, bool ready = true, int depth = 0)
    {
        var box = Box(o); var tg = BaseTransform(o, box.Width, box.Height); Animate(o, comp, type, t, box, v ?? new ContainerVisual(), tg, ready);
        tg.Children.Add(new TranslateTransform(box.X, box.Y)); var m = tg.Value; m.Append(Carried(o, comp, type, t, ready, depth)); return m;
    }

    /// <summary>Do espaço do objeto para o da composição, com o título pronto.</summary>
    public static Matrix ToComp(XElement o, XElement comp) => Local(o, comp, null, 0);

    ContainerVisual DrawObject(XElement o, XElement comp, string type, double t)
    {
        var box = Box(o); double w = box.Width, h = box.Height; var k = PoseAt(o, type, t); var see = Shown(o, type, t); bool shape = IsShape(o), part = Math.Abs(see.X) > .001 || Math.Abs(see.Y) > .001 || Math.Abs(see.Width - w) > .001 || Math.Abs(see.Height - h) > .001;
        double cl = CanCut(o) ? k.CL : 0, cr = CanCut(o) ? k.CR : 0; var line = shape ? (k.Line, k.Turn) : (1, 0); if (!shape) see = new Rect(0, 0, w, h); var origin = new TranslateTransform(see.X, see.Y);
        var pic = PictureOf(o, type, t); var outer = new ContainerVisual { Opacity = Math.Clamp(Num(o, "Opacity", 1), 0, 1) };
        var body = new ContainerVisual(); bool leaving = Leaving(type); var split = type == null ? null : TextAnim.Of(o, type); if (split != null && !leaving && t >= TextAnim.End(o, type)) split = null; // terminou: volta ao texto inteiro
        Pen Edge(Brush b) => Num(o, "StrokeThickness") is > 0 and var st ? new Pen(b ?? MakeBrush(Prop(o, "Stroke")?.Element("Brush")), st) { LineJoin = PenLineJoin.Round } : null;

        foreach (var fx in Prop(o, "Effects")?.Elements("Effect").Where(e => Str(e, "Type") == "Shadow") ?? Enumerable.Empty<XElement>())
        {
            var off = Vec(fx, "Offset", 0, 0); var c = Col(Str(fx, "Color", "#FF000000"));
            var sh = new DrawingVisual { Opacity = c.A / 255.0, Transform = new TranslateTransform(off[0] + see.X, off[1] + see.Y) };
            var solid = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            // O formato guarda o desvio padrão; o raio do WPF equivale a cerca de 3 vezes isso.
            double blur = Num(fx, "BlurAmount", 3); int pad = (int)Math.Ceiling(blur * 3 + Num(o, "StrokeThickness")) + 2;
            // Texto que passa da caixa não caberia na imagem guardada; o ticker muda a cada quadro.
            bool fits = o.Name.LocalName is not ("Layer" or "Ticker") && (o.Name != "TextBlock" || Str(o, Fit) == "Squeeze" || Str(o, "AutoSize") == "Shrink");
            // Enquanto a forma muda de tamanho ou de chanfro, cada quadro teria uma imagem própria.
            bool still = !(shape && part) && (type == null || (cl == 0 && cr == 0) || PoseAt(o, null, 0) is var end && end.CL == cl && end.CR == cr); if (line.Item1 < 1) still = false; // traço pela metade
            if (split != null)
            {
                var group = new ContainerVisual { Opacity = sh.Opacity, Transform = sh.Transform }; var inside = new ContainerVisual(); TextAnim.Draw(inside, o, split, leaving, t, solid, Edge(solid)); group.Children.Add(inside);
                if (blur > 0) group.Effect = new BlurEffect { Radius = blur * 3, RenderingBias = RenderingBias.Performance }; body.Children.Add(group); continue;
            }
            var ready = keep && fits && still && blur > 0 && w >= 1 && h >= 1 ? Shadow(o, w, h, solid, blur * 3, pad, cl, cr, pic) : null;
            using (var dc = sh.RenderOpen()) if (ready != null) dc.DrawImage(ready, new Rect(-pad, -pad, ready.PixelWidth, ready.PixelHeight)); else Paint(dc, o, see.Width, see.Height, solid, cl, cr, line, pic);
            if (blur > 0 && ready == null) sh.Effect = new BlurEffect { Radius = blur * 3, RenderingBias = RenderingBias.Performance };
            body.Children.Add(sh);
        }

        if (o.Name == "Layer" && Inner(o) is { } inner)
        {
            var lv = new ContainerVisual();
            Compose(lv, inner, type, t);
            double iw = Num(inner, "Width", w), ih = Num(inner, "Height", h);
            if (iw > 0 && ih > 0) lv.Transform = new ScaleTransform(w / iw, h / ih);
            lv.Clip = new RectangleGeometry(new Rect(0, 0, iw, ih));
            body.Children.Add(lv);
        }
        else if (split != null) { var tv = new ContainerVisual(); TextAnim.Draw(tv, o, split, leaving, t, MakeBrush(Prop(o, "Fill")?.Element("Brush")), Edge(null)); body.Children.Add(tv); }
        else
        {
            var dv = new DrawingVisual { Transform = origin };
            using (var dc = dv.RenderOpen()) Paint(dc, o, see.Width, see.Height, null, cl, cr, line, pic);
            body.Children.Add(dv);
        }

        // recorte e máscara
        void Clip(Geometry g) => body.Clip = body.Clip == null ? g : new CombinedGeometry(GeometryCombineMode.Intersect, body.Clip, g);
        if (!shape && (part || cl != 0 || cr != 0))
        {
            var r = Shown(o, type, t); bool slant = cl != 0 || cr != 0; const double Out = 300; // borda parada não corta sombra nem texto que passa da caixa
            if (!slant && r.Height >= h - .001) { r.Y -= Out; r.Height += Out * 2; } if (!slant && r.Width >= w - .001) { r.X -= Out; r.Width += Out * 2; }
            var g = Slanted(r.Width, r.Height, cl, cr, Num(o, CutTall, 1)); g.Transform = new TranslateTransform(r.X, r.Y); Clip(g);
        }
        if (Prop(o, "Crop")?.Element("Crop") is { } crop)
        {
            var r = Vec(crop, "Range", 0, 0, 1, 1);
            Clip(new RectangleGeometry(new Rect(new Point(r[0] * w, r[1] * h), new Point(Math.Max(r[0], r[2]) * w, Math.Max(r[1], r[3]) * h))));
        }
        var m = Local(o, comp, type, t, outer);
        if (Prop(o, "Mask")?.Element("Mask") is { } mask && Objects(comp).FirstOrDefault(x => x != o && Str(x, "Name") == Str(mask, "Object")) is { } mo && m.HasInverse)
        {
            // A máscara vale como está neste instante, com a animação dela.
            var mk = PoseAt(mo, type, t); var ms = Shown(mo, type, t); var seen = new ContainerVisual(); var to = Local(mo, comp, type, t, seen); var back = m; back.Invert(); to.Append(back);
            Geometry g; if (mo.Name == "TextBlock") g = TextShape(mo).Clone(); else { g = Shape(mo, ms.Width, ms.Height, mk.CL, mk.CR).Clone(); to.TranslatePrepend(ms.X, ms.Y); }
            if (seen.Clip != null) { var sc = seen.Clip.Clone(); sc.Transform = new TranslateTransform(-ms.X, -ms.Y); g = new CombinedGeometry(GeometryCombineMode.Intersect, g, sc); }
            g.Transform = new MatrixTransform(to); Clip(g);
        }

        if (Fast && comp == doc.Root && pic is { N: >= 0 } && body.Children.Count == 1 && body.Clip == null && outer.Clip == null && Math.Abs(m.M12) < 1e-9 && Math.Abs(m.M21) < 1e-9 && m.M11 > 0 && m.M22 > 0)
        {
            var to = Rect.Transform(pic.Fit(w, h, Str(o, "SizeMode") == "Stretch"), m); if (to.Width >= pic.At.Width * .5 && to.Height >= pic.At.Height * .5) outer = new RawVisual { Opacity = outer.Opacity, Bmp = pic.Bmp, To = to };
        }
        outer.Transform = new MatrixTransform(m);
        outer.Children.Add(body);
        return outer;
    }
    /// <summary>Efeitos geométricos e transformação própria do objeto, sempre pelo centro, como no vMix.</summary>
    static TransformGroup BaseTransform(XElement o, double w, double h)
    {
        var tg = new TransformGroup();
        var tr = Prop(o, "Transform")?.Element("Transform");
        foreach (var fx in Prop(o, "Effects")?.Elements("Effect") ?? Enumerable.Empty<XElement>())
        {
            var ang = Vec(fx, "Angle", 0, 0);
            if (Str(fx, "Type") == "Skew") tg.Children.Add(new SkewTransform(ang[0], ang[1], w / 2, h / 2));
            if (Str(fx, "Type") == "FlipX") tg.Children.Add(new ScaleTransform(-1, 1, w / 2, h / 2));
            if (Str(fx, "Type") == "FlipY") tg.Children.Add(new ScaleTransform(1, -1, w / 2, h / 2));
        }
        if (tr != null)
        {
            var sc = Vec(tr, "Scale", 1, 1, 1); var ro = Vec(tr, "Rotate", 0, 0, 0); var pan = Vec(tr, "Pan", 0, 0, 0);
            tg.Children.Add(new ScaleTransform(sc[0], sc[1], w / 2, h / 2));
            tg.Children.Add(new RotateTransform(ro[2] * 180 / Math.PI, w / 2, h / 2));
            tg.Children.Add(new TranslateTransform(pan[0], pan[1]));
        }

        return tg;
    }

    // ---------- animação ----------
    static (double, double) DirVec(string d) => (d.Contains("Left") ? -1 : d.Contains("Right") ? 1 : 0, d.Contains("Top") ? -1 : d.Contains("Bottom") ? 1 : 0);

    /// <summary>Âncora desta etapa: a fração escolhida e onde ela cai na caixa inteira. As duas só diferem na saída de um objeto que fica no ar revelado em parte.</summary>
    static (Point Raw, Point At) Grip(XElement o, string type, Point? anchor = null)
    {
        var raw = anchor ?? AnchorOf(o, type); if (type != "TransitionOut") return (raw, raw);
        var a = AnchorOf(o); if (raw == a) return (raw, raw); var end = PoseAt(o, null, 0); return (raw, new(a.X + (raw.X - a.X) * end.W, a.Y + (raw.Y - a.Y) * end.H));
    }
    static (Point Center, Point Anchor) Spot((Point Raw, Point At) g, Pose k, double w, double h, Matrix bt)
    {
        var a = new Point(g.At.X * w, g.At.Y * h); var pivot = bt.Transform(a); var c = bt.Transform(new Point(a.X + (.5 - g.Raw.X) * w * k.W * k.SX, a.Y + (.5 - g.Raw.Y) * h * k.H * k.SY));
        return (new RotateTransform(k.Rot, pivot.X, pivot.Y).Transform(c), pivot);
    }
    /// <summary>Quanto a saída precisa andar para começar na mesma pose em que a entrada terminou, já que cada uma tem a sua âncora.</summary>
    static Vector Join(XElement o, string type, (Point Raw, Point At) g, double w, double h, Matrix bt)
    {
        if (type != "TransitionOut" || AnchorOf(o) is var a && a == g.Raw) return new(); var end = PoseAt(o, null, 0); return Spot((a, a), end, w, h, bt).Center - Spot(g, end, w, h, bt).Center;
    }

    /// <summary>Onde ficam o centro e a âncora do objeto em uma pose, nas coordenadas da composição dele.</summary>
    public static (Point Center, Point Anchor) Place(XElement o, Pose k, string type = null, Point? anchor = null)
    {
        var box = Box(o); double w = box.Width, h = box.Height; var g = Grip(o, type, anchor); var bt = BaseTransform(o, w, h).Value;
        var (c, pivot) = Spot(g, k, w, h, bt); var by = new Vector(box.X + k.X, box.Y + k.Y) + Join(o, type, g, w, h, bt); return (c + by, pivot + by);
    }

    static void Animate(XElement o, XElement comp, string type, double t, Rect box, ContainerVisual v, TransformGroup tg, bool ready)
    {
        double w = box.Width, h = box.Height;
        var k = PoseAt(o, type, t);
        if (k.Op != 1) v.Opacity *= k.Op;
        var grip = Grip(o, type); var by = Join(o, type, grip, w, h, tg.Value); var a0 = new Point(grip.At.X * w, grip.At.Y * h); var pivot = tg.Value.Transform(a0); // a âncora acompanha a transformação própria do objeto
        if (k.SX != 1 || k.SY != 1) tg.Children.Insert(0, new ScaleTransform(k.SX, k.SY, a0.X, a0.Y));
        if (k.Rot != 0) tg.Children.Add(new RotateTransform(k.Rot, pivot.X, pivot.Y));
        by += new Vector(k.X, k.Y); if (by.X != 0 || by.Y != 0) tg.Children.Add(new TranslateTransform(by.X, by.Y));
        if (type == null || !ready) return;
        if (IsSwap(type) && steady is { } go) Ready(o, comp, "Continuous", go, box, v, tg); // o que gira sem parar não para durante a troca
        if (!Animated(o, type)) Ready(o, comp, type, t, box, v, tg);
    }
    /// <summary>Animações prontas de uma etapa.</summary>
    static void Ready(XElement o, XElement comp, string type, double t, Rect box, ContainerVisual v, TransformGroup tg)
    {
        double w = box.Width, h = box.Height, cx = w / 2, cy = h / 2; bool isOut = Leaving(type);
        double W = Num(comp, "Width", 1920), H = Num(comp, "Height", 1080);
        foreach (var a in Anims(comp, type).Where(a => Str(a, "Object") == Str(o, "Name")))
        {
            double dur = Num(a, "Duration", 1), delay = Num(a, "Delay");
            double u = dur <= 0 ? (t >= delay ? 1 : 0) : Math.Clamp((t - delay) / dur, 0, 1);
            u = Easing(EaseOf(a), u);
            double p = isOut ? 1 - u : u; // p = quanto do objeto já está em cena
            if (Str(a, "Reverse") == "True") p = 1 - p;
            if (a.Name.LocalName is not ("Fly" or "Rotate")) p = Math.Max(0, p); // uma curva que passa do ponto não vira tamanho negativo
            var (dx, dy) = DirVec(Str(a, "Direction", "Left"));
            switch (a.Name.LocalName)
            {
                case "Fade": v.Opacity *= p; break;
                case "Hidden": v.Opacity = 0; break;
                case "Fly":
                    double fx = dx < 0 ? -(box.X + w) : dx > 0 ? W - box.X : 0, fy = dy < 0 ? -(box.Y + h) : dy > 0 ? H - box.Y : 0;
                    tg.Children.Add(new TranslateTransform(fx * (1 - p), fy * (1 - p))); break;
                case "ZoomFade": v.Opacity *= p; goto case "Zoom";
                case "Zoom": case "Bounce": tg.Children.Add(new ScaleTransform(p, p, cx, cy)); break;
                case "Expand":
                    tg.Children.Add(new ScaleTransform(dx != 0 || dy == 0 ? p : 1, dy != 0 || dx == 0 ? p : 1, dx < 0 ? 0 : dx > 0 ? w : cx, dy < 0 ? 0 : dy > 0 ? h : cy)); break;
                case "Rotate": tg.Children.Add(new RotateTransform(360 * (1 - p), cx, cy)); break;
                case "RotateContinuous": tg.Children.Add(new RotateTransform(360 * t * Num(a, "Speed", 1), cx, cy)); break;
                case "Reveal":
                    double rw = dx != 0 || dy == 0 ? w * p : w, rh = dy != 0 ? h * p : h;
                    v.Clip = new RectangleGeometry(new Rect(dx > 0 ? w - rw : dx == 0 ? (w - rw) / 2 : 0, dy > 0 ? h - rh : 0, rw, rh)); break;
            }
        }
    }

    /// <param name="seq">Conta também as sequências de imagens e os vídeos.</param>
    public static double Length(TitleDoc d, string type, bool seq = true)
    {
        double m = 0;
        foreach (var a in Anims(d.Root, type)) if (seq || !IsSeq(a)) m = Math.Max(m, Num(a, "Delay") + Num(a, "Duration", 1));
        foreach (var o in d.AllObjects()) { foreach (var k in KeyTimes(o, type)) m = Math.Max(m, k); m = Math.Max(m, TextAnim.End(o, type)); }
        return m;
    }

    // ---------- pintura ----------
    static Geometry Poly(params Point[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p.Skip(1).ToList(), true, false); }
        return g;
    }
    /// <summary>Retângulo de bordas inclinadas. Valor positivo inclina como uma barra "/"; negativo, ao contrário.</summary>
    static Geometry Slanted(double w, double h, double cl, double cr, double tall)
    {
        if (cl == 0 && cr == 0) return new RectangleGeometry(new Rect(0, 0, w, h)); double q = h * Math.Clamp(tall, .01, 1); var p = new List<Point>();
        if (cl > 0) { p.Add(new(0, h)); p.Add(new(0, q)); p.Add(new(cl, 0)); } else { p.Add(new(-cl, h)); p.Add(new(0, h - q)); p.Add(new(0, 0)); }
        if (cr > 0) { p.Add(new(w, 0)); p.Add(new(w, h - q)); p.Add(new(w - cr, h)); } else { p.Add(new(w + cr, 0)); p.Add(new(w, q)); p.Add(new(w, h)); }
        var g = Poly(p.ToArray()); if (Math.Abs(cl) + Math.Abs(cr) <= w) return g;
        // Estreito demais para o chanfro inteiro: mantém o ângulo e corta no que existe.
        Geometry Half(params Point[] x) => Poly(x); const double Far = 1e5; Geometry left = cl > 0 ? Half(new(0, h + 1), new(0, q), new(cl, 0), new(cl, -1), new(Far, -1), new(Far, h + 1)) : Half(new(0, -1), new(0, h - q), new(-cl, h), new(-cl, h + 1), new(Far, h + 1), new(Far, -1));
        Geometry right = cr > 0 ? Half(new(w, -1), new(w, h - q), new(w - cr, h), new(w - cr, h + 1), new(-Far, h + 1), new(-Far, -1)) : Half(new(w, h + 1), new(w, q), new(w + cr, 0), new(w + cr, -1), new(-Far, -1), new(-Far, h + 1));
        return Geometry.Combine(Geometry.Combine(left, right, GeometryCombineMode.Intersect, null), new RectangleGeometry(new Rect(0, 0, w, h)), GeometryCombineMode.Intersect, null);
    }
    static Geometry Shape(XElement o, double w, double h, double cl = 0, double cr = 0)
    {
        if ((cl != 0 || cr != 0) && CanCut(o)) return Slanted(w, h, cl, cr, Num(o, CutTall, 1));
        switch (o.Name.LocalName)
        {
            case "Ellipse": return new EllipseGeometry(new Rect(0, 0, w, h));
            case "Triangle": return Poly(new(w / 2, 0), new(w, h), new(0, h));
            case "RightTriangle": return Poly(new(0, 0), new(w, h), new(0, h));
            default: var (rx, ry) = Corner(o, w, h); return new RectangleGeometry(new Rect(0, 0, w, h), rx, ry);
        }
    }

    /// <param name="flat">Pincel único da sombra, ou null para as cores do objeto.</param>
    void Paint(DrawingContext dc, XElement o, double w, double h, Brush flat, double cl = 0, double cr = 0, (double Part, double Turn)? line = null, Picture pic = null)
    {
        double st = Num(o, "StrokeThickness");
        Brush Fill() => flat ?? MakeBrush(Prop(o, "Fill")?.Element("Brush"));
        Pen Pen() => st > 0 ? new Pen(flat ?? MakeBrush(Prop(o, "Stroke")?.Element("Brush")), st) { LineJoin = PenLineJoin.Round } : null;
        var rect = new Rect(0, 0, w, h);
        switch (o.Name.LocalName)
        {
            case "Layer": break;
            case "Image":
                if (pic == null || w <= 0 || h <= 0) break;
                var r = pic.Fit(w, h, Str(o, "SizeMode") == "Stretch");
                if (flat != null) { dc.PushOpacityMask(new ImageBrush(pic.Bmp)); dc.DrawRectangle(flat, null, r); dc.Pop(); }
                else dc.DrawImage(pic.Bmp, r);
                break;
            case "Ticker" when Clock is { } now: PaintTicker(dc, o, w, h, Fill(), Pen(), now); break;
            case "TextBlock": case "Ticker": PaintText(dc, o, w, h, Fill(), Pen()); break;
            case "QRCode":
                QrCode.Draw(dc, o, w, h, flat); break;
            default:
                var g = Shape(o, w, h, cl, cr); var fill = flat != null && Clear(o) ? null : Fill(); // forma só de contorno faz sombra só do contorno
                if (line is not { Part: < 1 } some) { dc.DrawGeometry(fill, Pen(), g); break; }
                dc.DrawGeometry(fill, null, g); if (some.Part > 0 && Pen() is { } pen) dc.DrawGeometry(null, pen, Trimmed(g, w, some.Part, some.Turn)); break;
        }
    }

    static bool Clear(XElement o) => Prop(o, "Fill")?.Element("Brush") is { } b && (Str(b, "Type", "Color") == "Transparent" || Str(b, "Type", "Color") == "Color" && Col(Str(b, "Color", "#FFFFFFFF")).A == 0);

    /// <summary>Trecho do contorno, contado a partir do alto, no meio, no sentido do relógio.</summary>
    static Geometry Trimmed(Geometry g, double w, double part, double turn)
    {
        var made = new StreamGeometry(); using (var dc = made.Open())
            foreach (var f in g.GetFlattenedPathGeometry(.02, ToleranceType.Absolute).Figures)
            {
                var p = new List<Point> { f.StartPoint }; foreach (var s in f.Segments) if (s is PolyLineSegment many) p.AddRange(many.Points); else if (s is LineSegment one) p.Add(one.Point);
                if ((p[^1] - p[0]).Length > 1e-6) p.Add(p[0]); double area = 0; for (int i = 1; i < p.Count; i++) area += p[i - 1].X * p[i].Y - p[i].X * p[i - 1].Y; if (area < 0) p.Reverse();
                var at = new double[p.Count]; for (int i = 1; i < p.Count; i++) at[i] = at[i - 1] + (p[i] - p[i - 1]).Length; double all = at[^1]; if (all < .01) continue;
                // O ponto do contorno logo acima do centro.
                double top = 0, high = double.MaxValue; for (int i = 1; i < p.Count; i++) { Point a = p[i - 1], b = p[i]; if (Math.Min(a.X, b.X) > w / 2 || Math.Max(a.X, b.X) < w / 2) continue; double u = Math.Abs(b.X - a.X) < 1e-9 ? 0 : (w / 2 - a.X) / (b.X - a.X), y = a.Y + (b.Y - a.Y) * u; if (y < high - 1e-9) { high = y; top = at[i - 1] + (at[i] - at[i - 1]) * u; } }
                double from = ((top + turn / 360 * all) % all + all) % all, to = from + part * all; int k = 1; while (k < p.Count - 1 && at[k] <= from) k++;
                Point On(int i, double d) => at[i] - at[i - 1] < 1e-9 ? p[i] : p[i - 1] + (p[i] - p[i - 1]) * ((d - at[i - 1]) / (at[i] - at[i - 1]));
                dc.BeginFigure(On(k, from), false, false); double lap = 0;
                while (true) { if (at[k] + lap >= to) { dc.LineTo(On(k, to - lap), true, true); break; } dc.LineTo(p[k], true, true); if (++k == p.Count) { k = 1; lap += all; } }
            }
        made.Freeze(); return made;
    }

    // ---------- texto ----------
    /// <summary>O que se lê.</summary>
    internal static string Real(XElement o)
    {
        var s = Str(o, "Text");
        return Str(o, "TextEffect") == "Uppercase" ? s.ToUpper() : s;
    }
    /// <summary>O que se mede. Na hora automática, todo número ocupa o lugar do mais largo da fonte, para nada balançar a cada segundo.</summary>
    static string Content(XElement o)
    {
        var s = Real(o); if (!NowText.On(o)) return s; char wide = Widest(o); return string.Concat(s.Select(c => char.IsAsciiDigit(c) ? wide : c));
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, char> widest = new();
    static XElement Bare(XElement o, string text) { var one = new XElement(o.Name, o.Attributes()); one.SetAttributeValue("Text", text); one.SetAttributeValue(NowText.Format, null); return one; }
    static char Widest(XElement o) => widest.GetOrAdd(string.Join("|", Str(o, "FontFamily", "Arial"), Str(o, "FontWeight"), Str(o, "FontStyle"), Str(o, "FontStretch")), _ => "0123456789".OrderByDescending(c => Math.Round(Format(Bare(o, c.ToString()), 200, null).Width, 2)).First());

    static FormattedText Format(XElement o, double size, Brush b) => new(Content(o), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, FaceOf(o), Math.Clamp(size, 1, 3000), b ?? Brushes.Black, 1);
    /// <summary>O espaço entre as letras veio da tabela antiga da fonte.</summary>
    public static bool OldFont(XElement o) => Pick(o, Kerning.IsOld);
    public static Typeface FaceOf(XElement o) => Pick(o, Kerning.Face);
    static T Pick<T>(XElement o, Func<string, FontStyle, FontWeight, FontStretch, T> f)
    {
        var weight = Str(o, "FontWeight", "Regular") switch
        {
            "Thin" => FontWeights.Thin, "ExtraLight" => FontWeights.ExtraLight, "Light" => FontWeights.Light, "SemiLight" => FontWeights.Light,
            "Medium" => FontWeights.Medium, "DemiBold" => FontWeights.DemiBold, "Bold" => FontWeights.Bold, "ExtraBold" => FontWeights.ExtraBold,
            "Black" => FontWeights.Black, "ExtraBlack" => FontWeights.ExtraBlack, _ => FontWeights.Normal
        };
        var style = Str(o, "FontStyle") == "Italic" ? FontStyles.Italic : FontStyles.Normal;
        var stretch = Str(o, "FontStretch") == "Condensed" ? FontStretches.Condensed : FontStretches.Normal;
        return f(Str(o, "FontFamily", "Arial"), style, weight, stretch);
    }

    /// <summary>Escala horizontal e fonte para o texto caber. Abaixo do limite, a fonte também diminui.</summary>
    public static (double ScaleX, double Font) Squeeze(XElement o)
    {
        double size = Num(o, "FontSize", DefaultFont), w = Str(o, Fit) == "Squeeze" ? Box(o).Width : double.MaxValue; if (o.Attribute(Follow.Cap) != null) w = Math.Min(w, Num(o, Follow.Cap));
        double tw = Format(o, size, null).WidthIncludingTrailingWhitespace + 2;
        double sx = tw <= w || tw <= 0 ? 1 : Math.Max(.01, w / tw), min = Math.Clamp(Num(o, MinSqueeze, .5), .1, 1);
        return sx >= min ? (sx, size) : (min, size * sx / min);
    }

    /// <summary>
    /// Desenha as letras pelo contorno da fonte. O DrawText do Windows só suaviza na horizontal e encaixa a linha de base
    /// no pixel: curvas e acentos saem serrilhados, e o texto treme ao andar devagar.
    /// </summary>
    /// <param name="whole">Área do texto todo, para o degradê de um trecho continuar o do vizinho.</param>
    internal static void Letters(DrawingContext dc, XElement o, FormattedText ft, Point at, Brush fill, Pen pen, Rect? whole = null, string real = null)
    {
        var g = Outline(o, ft, real ?? (NowText.On(o) ? Real(o) : ft.Text)); if (g.IsEmpty()) return; if (whole is { } w) { w.Offset(-at.X, -at.Y); whole = w; } dc.PushTransform(new TranslateTransform(at.X, at.Y));
        if (pen != null) dc.DrawGeometry(null, whole is { } a && Spread(pen.Brush, a) is var pb && pb != pen.Brush ? new Pen(pb, pen.Thickness) { LineJoin = pen.LineJoin } : pen, g); dc.DrawGeometry(whole is { } b ? Spread(fill, b) : fill, null, g); dc.Pop();
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Geometry> outlines = new();
    /// <summary>Contorno das letras a partir do zero, guardado para não ser refeito a cada quadro. A linha de base faz as vezes do tamanho.</summary>
    static Geometry Outline(XElement o, FormattedText ft, string real)
    {
        var key = string.Join("|", Str(o, "FontFamily", "Arial"), Str(o, "FontWeight"), Str(o, "FontStyle"), Str(o, "FontStretch"), ft.Baseline.ToString("R"), ft.MaxTextWidth.ToString("R"), ft.TextAlignment, ft.Text, real == ft.Text ? "" : real); if (outlines.TryGetValue(key, out var g)) return g;
        g = PathGeometry.CreateFromGeometry((real == ft.Text || real.Length != ft.Text.Length ? ft.BuildGeometry(new Point()) : Cells(o, ft, real)) ?? Geometry.Empty); g.Freeze(); if (outlines.Count > 400) outlines.Clear(); return outlines[key] = g; // relógios trocam de texto o tempo todo
    }
    /// <summary>Cada letra de "real" no centro do lugar que a medida reservou.</summary>
    static Geometry Cells(XElement o, FormattedText ft, string real)
    {
        var all = new GeometryGroup { FillRule = FillRule.Nonzero }; double size = FontOf(o);
        for (int i = 0; i < real.Length; i++)
        {
            if (char.IsWhiteSpace(real[i]) || ft.BuildHighlightGeometry(new Point(), i, 1) is not { } cell || cell.Bounds.IsEmpty) continue; var c = Format(Bare(o, real[i].ToString()), size, null); var b = cell.Bounds;
            if (c.BuildGeometry(new Point(char.IsAsciiDigit(real[i]) ? b.X + (b.Width - c.Width) / 2 : b.X, b.Y)) is { } g) all.Children.Add(g);
        }
        return all;
    }
    static Brush Spread(Brush b, Rect r)
    {
        if (b is not (GradientBrush or TileBrush) || r.Width <= 0 || r.Height <= 0) return b; var c = b.Clone(); Point P(Point p) => new(r.X + p.X * r.Width, r.Y + p.Y * r.Height);
        if (c is LinearGradientBrush l) { l.MappingMode = BrushMappingMode.Absolute; l.StartPoint = P(l.StartPoint); l.EndPoint = P(l.EndPoint); } else if (c is RadialGradientBrush o) { o.MappingMode = BrushMappingMode.Absolute; o.Center = P(o.Center); o.GradientOrigin = P(o.GradientOrigin); o.RadiusX *= r.Width; o.RadiusY *= r.Height; } else if (c is TileBrush t) { t.ViewportUnits = BrushMappingMode.Absolute; t.Viewport = r; }
        return c;
    }

    static void PaintTicker(DrawingContext dc, XElement o, double w, double h, Brush fill, Pen pen, double now)
    {
        if (w < 1 || h < 1 || Content(o).Trim() == "") return;
        string dir = Str(o, "Direction", "Left"); bool vert = dir is "Top" or "Bottom"; double size = Num(o, "FontSize", DefaultFont);
        var src = vert ? o : new XElement(o); if (!vert) src.SetAttributeValue("Text", Str(o, "Text").Replace("\r", "").Replace("\n", "     •     "));
        var ft = Format(src, size, fill); if (vert) ft.MaxTextWidth = w;
        double view = vert ? h : w, len = vert ? ft.Height : ft.WidthIncludingTrailingWhitespace, period = len + size * 2;
        // Velocidade em pixels por quadro, considerando 60 quadros por segundo. Começa fora da caixa.
        double run = Num(o, "Speed", 3) * 60 * now - view, va = Str(o, "VerticalAlign", "Top") switch { "Center" => (h - ft.Height) / 2, "Bottom" => h - ft.Height, _ => 0 };
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        for (double d = run < 0 ? -run : -(run % period); d < view; d += period)
        {
            double at = dir is "Right" or "Bottom" ? view - d - len : d; var pt = vert ? new Point(0, at) : new Point(at, va);
            Letters(dc, src, ft, pt, fill, pen);
        }
        dc.Pop();
    }

    static void PaintText(DrawingContext dc, XElement o, double w, double h, Brush fill, Pen pen)
    {
        if (w < 1 || h < 1) return; var (ft, x, va, sx, _) = Lay(o, w, h, fill);
        if (sx != 1) dc.PushTransform(new ScaleTransform(sx, 1));
        Letters(dc, o, ft, new Point(x, va), fill, pen);
        if (sx != 1) dc.Pop();
    }

    /// <summary>Onde o texto fica de fato dentro da caixa, já espremido.</summary>
    public static Rect TextRect(XElement o)
    {
        var b = Box(o); var (_, x, y, sx, size) = Lay(o, Math.Max(1, b.Width), Math.Max(1, b.Height), null, false); if (x == 0 && size.Width < b.Width) x = Str(o, "TextAlign") switch { "Center" => (b.Width / sx - size.Width) / 2, "Right" => b.Width / sx - size.Width, _ => 0 };
        return new Rect(x * sx, y, size.Width * sx, size.Height);
    }
    static Geometry TextShape(XElement o)
    {
        var b = Box(o); var (ft, x, y, sx, _) = Lay(o, Math.Max(1, b.Width), Math.Max(1, b.Height), null); Geometry g; if (!NowText.On(o)) g = ft.BuildGeometry(new Point(x, y)); else { g = Outline(o, ft, Real(o)).Clone(); g.Transform = new TranslateTransform(x, y); } return sx == 1 ? g : new GeometryGroup { Children = { g }, Transform = new ScaleTransform(sx, 1) }.GetFlattenedPathGeometry();
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (double Up, double Down)> marks = new();
    /// <summary>Quanto o acento passa da altura das maiúsculas e quanto a cedilha passa da linha de base, para fonte de tamanho 1.</summary>
    static (double Up, double Down) MarkOf(XElement o, string letter) => marks.GetOrAdd(string.Join("|", Str(o, "FontFamily", "Arial"), Str(o, "FontWeight"), Str(o, "FontStyle"), Str(o, "FontStretch"), letter), _ =>
    {
        const double S = 200; (double Top, double Low) Ink(string c) { var one = new XElement(o.Name, o.Attributes()); one.SetAttributeValue("Text", c); var f = Format(one, S, null); var g = f.BuildGeometry(new Point()).Bounds; return g.IsEmpty ? (0, 0) : (f.Baseline - g.Top, g.Bottom - f.Baseline); }
        var full = Ink(letter); var bare = Ink(letter.Normalize(System.Text.NormalizationForm.FormD)[..1]); double up = full.Top - Math.Max(bare.Top, Ink("H").Top), down = full.Low - Math.Max(bare.Low, 0);
        return (up > S * .03 ? up / S : 0, down > S * .03 ? down / S : 0);
    });
    /// <summary>Ajuste de altura pelos acentos: desce com acento em cima, sobe com cedilha, fica no meio com os dois.</summary>
    static double Nudge(XElement o, FormattedText ft, double size)
    {
        var s = ft.Text; if (Str(o, Accents) != "True" || !s.Any(c => c > 127)) return 0; double up = 0, down = 0, line = 0; var at = StringInfo.ParseCombiningCharacters(s);
        for (int i = 0; i < at.Length; i++)
        {
            int a = at[i], n = (i + 1 < at.Length ? at[i + 1] : s.Length) - a; var c = s.Substring(a, n); if (!c.Normalize(System.Text.NormalizationForm.FormD).Skip(1).Any(x => char.GetUnicodeCategory(x) == UnicodeCategory.NonSpacingMark)) continue;
            var k = MarkOf(o, c); if (k.Up == 0 && k.Down == 0) continue; if (line == 0) { var one = new XElement(o.Name, o.Attributes()); one.SetAttributeValue("Text", "H"); line = Format(one, size, null).Height; }
            if (ft.Height > line * 1.5) // em várias linhas, contam o acento da primeira e a cedilha da última
            {
                var g = ft.BuildHighlightGeometry(new Point(), a, n); if (g == null || g.Bounds.IsEmpty) continue; if (g.Bounds.Top > line * .5) k.Up = 0; if (g.Bounds.Bottom < ft.Height - line * .5) k.Down = 0;
            }
            up = Math.Max(up, k.Up); down = Math.Max(down, k.Down);
        }
        return (up - down) * size / 2;
    }
    public static double NudgeOf(XElement o) { if (o.Name != "TextBlock" || Str(o, Accents) != "True") return 0; var b = Box(o); double w = Math.Max(1, b.Width), h = Math.Max(1, b.Height); return Lay(o, w, h, null).Y - Lay(o, w, h, null, false).Y; }

    /// <summary>Texto pronto para desenhar em X e Y, antes da compressão ScaleX. Size é a área escrita.</summary>
    static (FormattedText Text, double X, double Y, double ScaleX, Size Size) Lay(XElement o, double w, double h, Brush fill, bool lift = true)
    {
        double size = Num(o, "FontSize", DefaultFont), sx = 1;
        bool wrap = Str(o, "TextWordWrapping", "Wrap") != "NoWrap" && o.Name != "Ticker";
        if (Str(o, Fit) == "Squeeze" || o.Attribute(Follow.Cap) != null) { (sx, size) = Squeeze(o); wrap = false; }
        FormattedText Make(double s)
        {
            var f = Format(o, s, fill);
            if (wrap) f.MaxTextWidth = w;
            f.TextAlignment = TextAlignment.Left;
            return f;
        }
        var ft = Make(size);
        if (Str(o, "AutoSize") == "Shrink" && Str(o, Fit) != "Squeeze")
            while (size > 4 && (ft.Height > h + 1 || (!wrap && ft.WidthIncludingTrailingWhitespace > w))) ft = Make(size *= .96);

        double va = Str(o, "VerticalAlign", "Top") switch { "Center" => (h - ft.Height) / 2, "Bottom" => h - ft.Height, _ => 0 }; if (lift) va += Nudge(o, ft, size);
        string al = Str(o, "TextAlign", "Left"); double x = 0, W = w / sx;
        double block = ft.WidthIncludingTrailingWhitespace;
        if (!wrap && (al is "Center" or "Right") && ft.Text.Contains((char)10)) { block += 1; ft.MaxTextWidth = block; ft.TextAlignment = al == "Center" ? TextAlignment.Center : TextAlignment.Right; } // alinha cada linha, não só o bloco
        if (wrap) ft.TextAlignment = al switch { "Center" => TextAlignment.Center, "Right" => TextAlignment.Right, "Justified" => TextAlignment.Justify, _ => TextAlignment.Left };
        else x = al switch { "Center" => (W - block) / 2, "Right" => W - block, _ => 0 };
        double seen = wrap ? ft.Width : block; if (wrap) return (ft, 0, va, sx, new Size(al == "Justified" ? w : seen, ft.Height));
        return (ft, x, va, sx, new Size(seen, ft.Height));
    }

    public static (FormattedText Text, double X, double Y, double ScaleX, Size Size) LayOf(XElement o, Brush fill) { var b = Box(o); return Lay(o, Math.Max(1, b.Width), Math.Max(1, b.Height), fill); }
    /// <summary>Um trecho com a mesma fonte do texto todo, inclusive quando ela foi reduzida para caber.</summary>
    public static FormattedText Piece(XElement o, string text, FormattedText whole, Brush fill)
    {
        var one = new XElement(o.Name, o.Attributes()); one.SetAttributeValue("Text", text); return Format(one, FontOf(o), fill);
    }
    static double FontOf(XElement o)
    {
        if (Str(o, Fit) == "Squeeze" || o.Attribute(Follow.Cap) != null) return Squeeze(o).Font; double size = Num(o, "FontSize", DefaultFont); if (Str(o, "AutoSize") != "Shrink") return size;
        var b = Box(o); bool wrap = Str(o, "TextWordWrapping", "Wrap") != "NoWrap"; for (; size > 4; size *= .96) { var f = Format(o, size, null); if (wrap) f.MaxTextWidth = Math.Max(1, b.Width); if (f.Height <= b.Height + 1 && (wrap || f.WidthIncludingTrailingWhitespace <= b.Width)) break; } return size;
    }

    // ---------- pincéis ----------
    public static Color Col(string s)
    {
        try { return (Color)ColorConverter.ConvertFromString(s); } catch { return Colors.Transparent; }
    }

    BitmapSource Image(string src)
    {
        if (string.IsNullOrEmpty(src)) return null;
        if (images.TryGetValue(src, out var b)) return b;
        var data = doc.ImageData(src);
        if (data is { Length: > 0 })
            try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = new MemoryStream(data); bi.EndInit(); bi.Freeze(); b = bi;
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException) { }
        return images[src] = b;
    }

    Brush MakeBrush(XElement b)
    {
        if (b == null) return Brushes.White;
        switch (Str(b, "Type", "Color"))
        {
            case "Transparent": return Brushes.Transparent;
            case "Bitmap":
                var img = Image(Str(b.Element("Brush.Bitmap")?.Element("Bitmap"), "Source"));
                return img == null ? Brushes.Transparent : new ImageBrush(img) { Stretch = Stretch.Fill };
            case "LinearGradient": case "RadialGradient":
                var stops = new GradientStopCollection((b.Element("Brush.Stops")?.Elements("GradientStop") ?? Enumerable.Empty<XElement>())
                    .Select(s => new GradientStop(Col(Str(s, "Color", "#FFFFFFFF")), Num(s, "Position"))));
                if (Str(b, "Type") == "RadialGradient") return new RadialGradientBrush(stops);
                var p = Vec(b, "StartPoint", 0, 0); var q = Vec(b, "EndPoint", 1, 1);
                return new LinearGradientBrush(stops, new Point(p[0], p[1]), new Point(q[0], q[1]));
            default: return new SolidColorBrush(Col(Str(b, "Color", "#FFFFFFFF")));
        }
    }

    // ---------- PNG ----------
    public byte[] Png(string type, double t, double scale = 1)
    {
        double w = Num(doc.Root, "Width", 1920), h = Num(doc.Root, "Height", 1080);
        var host = new ContainerVisual { Transform = new ScaleTransform(scale, scale) };
        host.Children.Add(Build(type, t));
        var rt = new RenderTargetBitmap(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)), 96, 96, PixelFormats.Pbgra32);
        rt.Render(host);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt));
        using var m = new MemoryStream(); enc.Save(m); return m.ToArray();
    }
}
