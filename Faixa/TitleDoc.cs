using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Faixa;

/// <summary>Um arquivo embutido no título (imagem). Pode ter mais de uma parte.</summary>
public class Res
{
    public string FileName;
    public List<(string Guid, string Name, byte[] Data)> Parts = new();
    /// <summary>Vídeo tocado direto do disco, sem entrar no título.</summary>
    public string Disk;
}

/// <summary>Um keyframe de uma trilha. B só é usado em posição e escala. Ease é a chegada neste keyframe.</summary>
public record TrackKey(double T, double A, double B, string Ease);
/// <summary>W e H: parte da caixa à mostra. CL e CR: chanfro das bordas esquerda e direita, em pixels.</summary>
public record Pose(double X, double Y, double SX, double SY, double Rot, double Op, double W = 1, double H = 1, double CL = 0, double CR = 0, double Line = 1, double Turn = 0);

/// <summary>
/// O documento é o próprio XML do título. O que o editor não conhece fica intacto.
/// Recursos exclusivos do Faixa usam o namespace Ed e só existem no projeto .faixa.
/// </summary>
public partial class TitleDoc
{
    public static readonly XNamespace Ed = "urn:faixa-editor";
    public static readonly string[] ObjectTypes =
        { "Layer", "Rectangle", "Ellipse", "Triangle", "RightTriangle", "TextBlock", "Image", "Ticker", "QRCode" };

    public XElement Root;
    public List<Res> Resources = new();

    // ---------- números e atributos ----------
    public static string F(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
    public static double D(string s, double def = 0) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
    public static double Num(XElement e, string a, double def = 0) => D((string)e?.Attribute(a), def);
    public static string Str(XElement e, string a, string def = "") => (string)e?.Attribute(a) ?? def;
    public static double[] Vec(XElement e, string a, params double[] def)
    {
        var r = (double[])def.Clone();
        var s = (string)e?.Attribute(a);
        if (s == null) return r;
        var p = s.Split(',');
        for (int i = 0; i < r.Length && i < p.Length; i++) r[i] = D(p[i], r[i]);
        return r;
    }

    public static bool IsObject(XElement e) => ObjectTypes.Contains(e.Name.LocalName);
    public static IEnumerable<XElement> Objects(XElement comp) => comp.Elements().Where(IsObject);
    public static XElement Inner(XElement layer) => layer.Element("Layer.Composition")?.Element("Composition");
    /// <summary>Composição que contém o objeto.</summary>
    public static XElement CompOf(XElement obj) => obj.Ancestors("Composition").First();
    public IEnumerable<XElement> AllObjects() => Root.Descendants().Where(e => IsObject(e) && e.Parent.Name == "Composition");
    public static XElement Prop(XElement obj, string name, bool create = false)
    {
        var n = obj.Name.LocalName + "." + name;
        var p = obj.Element(n);
        if (p == null && create) obj.Add(p = new XElement(n));
        return p;
    }

    // ---------- keyframes ----------
    // <Keyframes [For="TransitionOut"]><Track P="Pos|Scale|Rot|Op|Size|Cut|Trim"><K T A B Ease/></Track></Keyframes>
    /// <summary>Etapas que aceitam keyframes. Na troca de dados, como no vMix, DataChangeIn tira o conteúdo antigo e DataChangeOut traz o novo.</summary>
    public const string Swap1 = "DataChangeIn", Swap2 = "DataChangeOut";
    public static readonly string[] KeyBoards = { "TransitionIn", "TransitionOut", Swap1, Swap2 };
    /// <summary>Etapas que partem da pose em que a entrada termina.</summary>
    public static readonly string[] LaterBoards = { "TransitionOut", Swap1, Swap2 };
    public static bool IsSwap(string board) => board is Swap1 or Swap2;
    /// <summary>A etapa termina com o objeto fora de cena?</summary>
    public static bool Leaving(string board) => board is "TransitionOut" or Swap1;
    static XElement KeyRoot(XElement o, string board) => o.Elements(Ed + "Keyframes").FirstOrDefault(k => Str(k, "For", "TransitionIn") == board);
    public static double Rest(string p) => p is "Scale" or "Op" or "Size" or "Trim" ? 1 : 0;
    public static double RestB(string p) => p is "Scale" or "Size" ? 1 : 0;
    /// <summary>Revelar só estica formas. Em texto, imagem, QR e camada ele recorta: passar de 100% não mostra nada a mais, só incharia a caixa.</summary>
    public static double Cap(XElement o, string p) => p == "Size" && !Renderer.IsShape(o) ? 1 : double.MaxValue;

    public static List<TrackKey> Track(XElement o, string board, string p) { var r = Saved(o, board, p); double c = Cap(o, p); return c > 1 || !r.Any(k => k.A > c || k.B > c) ? r : r.Select(k => k with { A = Math.Min(c, k.A), B = Math.Min(c, k.B) }).ToList(); }
    static List<TrackKey> Saved(XElement o, string board, string p) =>
        KeyRoot(o, board)?.Elements(Ed + "Track").FirstOrDefault(t => Str(t, "P") == p)?.Elements(Ed + "K")
            .Select(k => new TrackKey(Math.Round(Num(k, "T"), 3), Num(k, "A", Rest(p)), Num(k, "B", RestB(p)), Str(k, "Ease", "Suave"))).OrderBy(k => k.T).ToList() ?? new();

    public static void SetTrack(XElement o, string board, string p, List<TrackKey> keys)
    {
        double cap = Cap(o, p); keys = keys.Select(k => k.A > cap || k.B > cap ? k with { A = Math.Min(cap, k.A), B = Math.Min(cap, k.B) } : k).ToList();
        var root = KeyRoot(o, board); root?.Elements(Ed + "Track").Where(t => Str(t, "P") == p).Remove();
        if (keys.Count > 0)
        {
            if (root == null) { o.Add(root = new XElement(Ed + "Keyframes")); if (board != "TransitionIn") root.SetAttributeValue("For", board); }
            root.Add(new XElement(Ed + "Track", new XAttribute("P", p), keys.OrderBy(k => k.T).Select(k => new XElement(Ed + "K",
                new XAttribute("T", F(k.T)), new XAttribute("A", F(k.A)), new XAttribute("B", F(k.B)), new XAttribute("Ease", k.Ease)))));
        }
        else if (root is { HasElements: false }) root.Remove();
    }

    public static void PutKey(XElement o, string board, string p, double t, double a, double b, string ease = null)
    {
        var tr = Track(o, board, p); var old = tr.FirstOrDefault(k => Math.Abs(k.T - t) < .005); if (old != null) tr.Remove(old);
        tr.Add(new TrackKey(old?.T ?? t, a, b, ease ?? old?.Ease ?? "Suave")); SetTrack(o, board, p, tr);
    }
    public static bool HasKeys(XElement o, string board) => KeyRoot(o, board) != null;
    /// <summary>Há movimento por keyframes? Se sim, ele substitui as animações prontas da etapa.</summary>
    public static bool Animated(XElement o, string board) => KeyRoot(o, board)?.Elements(Ed + "Track").Any(t => t.Elements(Ed + "K").Count() > 1) == true;
    public static IEnumerable<double> KeyTimes(XElement o, string board) => (KeyRoot(o, board)?.Descendants(Ed + "K").Select(k => Math.Round(Num(k, "T"), 3)) ?? Enumerable.Empty<double>()).Distinct().OrderBy(t => t).ToList();

    static (double A, double B) At(List<TrackKey> ks, string p, double t)
    {
        if (ks.Count == 0) return (Rest(p), RestB(p));
        if (t <= ks[0].T) return (ks[0].A, ks[0].B);
        for (int i = 1; i < ks.Count; i++)
            if (t < ks[i].T) { TrackKey a = ks[i - 1], b = ks[i]; double u = Easing(b.Ease, (t - a.T) / Math.Max(1e-6, b.T - a.T)); return (a.A + (b.A - a.A) * u, a.B + (b.B - a.B) * u); }
        return (ks[^1].A, ks[^1].B);
    }

    /// <summary>Escala (e giro, em camadas) de uma propriedade sem keyframes: valem para a animação inteira.</summary>
    public static readonly string StillScale = "{" + "urn:faixa-editor" + "}Scale", StillRot = "{" + "urn:faixa-editor" + "}Rot", StillSize = "{" + "urn:faixa-editor" + "}Size", StillCut = "{" + "urn:faixa-editor" + "}Cut";
    /// <summary>Quanto do contorno está desenhado, de 0 a 1, e de onde ele começa, em graus a partir do alto, no sentido do relógio.</summary>
    public static readonly string StillTrim = "{" + "urn:faixa-editor" + "}Trim";
    /// <summary>Altura do chanfro, em fração da caixa. 1 inclina a borda toda; menos corta só o canto.</summary>
    public static readonly string CutTall = "{" + "urn:faixa-editor" + "}CutTall";
    /// <summary>Cantos redondos. Um número é a porcentagem do arredondamento máximo, e 100 deixa as pontas em meia-lua em qualquer tamanho; "Raio" vale o Radius, em pixels. Sem isto, vale o Radius do arquivo, como no vMix.</summary>
    public static readonly string Round = "{" + "urn:faixa-editor" + "}Round";
    /// <summary>Raio de cada canto em uma forma de w por h. O canto fica sempre circular, sem virar uma ponta oval, a não ser que o arquivo do vMix peça.</summary>
    public static (double X, double Y) Corner(XElement o, double w, double h)
    {
        var r = Vec(o, "Radius", 0, 0); var b = Renderer.Box(o); double half = Math.Max(0, Math.Min(w, h) / 2), full = Math.Min(b.Width, b.Height) / 2; var how = Str(o, Round); double v = r[0];
        if (how != "" && how != "Raio") v = Math.Clamp(Num(o, Round), 0, 100) / 100 * Math.Max(full, half); else if (how == "" && (r[0] != r[1] || r[0] > full + .01)) return (r[0], r[1]);
        v = Math.Clamp(v, 0, half); return (v, v);
    }
    /// <summary>Raio em pixels. Passando do máximo, fica no máximo e acompanha o tamanho da forma.</summary>
    public static void SetRadius(XElement o, double v)
    {
        var b = Renderer.Box(o); if (v >= Math.Min(b.Width, b.Height) / 2 - .001 && v > 0) { SetRound(o, 100); return; }
        o.SetAttributeValue(Round, v <= 0 ? null : "Raio"); o.SetAttributeValue("Radius", v <= 0 ? null : $"{F(v)},{F(v)}");
    }
    /// <summary>Arredondamento de 0 a 100% do máximo.</summary>
    public static void SetRound(XElement o, double pct)
    {
        o.SetAttributeValue(Round, pct <= 0 ? null : F(Math.Min(100, pct))); if (pct <= 0) { o.SetAttributeValue("Radius", null); return; }
        var b = Renderer.Box(o); var (x, y) = Corner(o, b.Width, b.Height); o.SetAttributeValue("Radius", $"{F(x)},{F(y)}");
    }
    public static string StillOf(string p) => p switch { "Scale" => StillScale, "Size" => StillSize, "Cut" => StillCut, "Trim" => StillTrim, _ => null };
    public static bool HasPose(XElement o) => o.Elements(Ed + "Keyframes").Any() || o.Attribute(StillScale) != null || o.Attribute(StillRot) != null || o.Attribute(StillSize) != null || o.Attribute(StillCut) != null || o.Attribute(StillTrim) != null;

    /// <summary>Pose no instante. Fora da entrada, vale o fim dela, salvo o que a própria etapa animar.</summary>
    public static Pose PoseAt(XElement o, string board, double t)
    {
        if (!HasPose(o)) return new Pose(0, 0, 1, 1, 0, 1);
        (double A, double B) V(string p)
        {
            if (board is not (null or "TransitionIn") && Track(o, board, p) is { Count: > 0 } outs) return At(outs, p, t);
            if (Track(o, "TransitionIn", p) is { Count: > 0 } ins) return At(ins, p, board == "TransitionIn" ? t : double.MaxValue);
            if (StillOf(p) is { } still) { var f = Vec(o, still, Rest(p), RestB(p)); return (f[0], f[1]); }
            return p == "Rot" ? (Num(o, StillRot), 0) : At(new(), p, t);
        }
        var (x, y) = V("Pos"); var (sx, sy) = V("Scale"); var (w, h) = V("Size"); var (cl, cr) = V("Cut"); var (line, turn) = V("Trim"); double cap = Cap(o, "Size"); w = Math.Min(cap, w); h = Math.Min(cap, h); return new Pose(x, y, sx, sy, V("Rot").A, Math.Clamp(V("Op").A, 0, 1), Math.Max(0, w), Math.Max(0, h), cl, cr, Math.Clamp(line, 0, 1), turn);
    }

    /// <summary>Projetos antigos guardavam a pose inteira em cada keyframe. Separa em trilhas, sem as que nunca mudam.</summary>
    static void UpgradeKeys(XElement root)
    {
        foreach (var kr in root.Descendants(Ed + "Keyframes").Where(k => k.Elements(Ed + "Key").Any()).ToList())
        {
            var o = kr.Parent; var ks = kr.Elements(Ed + "Key").ToList(); kr.Remove();
            void Go(string p, Func<XElement, double> a, Func<XElement, double> b)
            {
                var tr = ks.Select(k => new TrackKey(Num(k, "T"), a(k), b(k), Str(k, "Ease", "Suave"))).ToList(); double rb = p == "Scale" ? 1 : 0;
                if (tr.Any(k => k.A != Rest(p) || k.B != rb)) SetTrack(o, "TransitionIn", p, tr);
            }
            Go("Pos", k => Num(k, "X"), k => Num(k, "Y")); Go("Scale", k => Num(k, "Scale", 1), k => Num(k, "Scale", 1)); Go("Rot", k => Num(k, "Rot"), _ => 0); Go("Op", k => Num(k, "Op", 1), _ => 0);
        }
    }
    public static readonly string[] Eases = { "Linear", "Suave", "Acelera", "Desacelera", "Elástico" };
    public static double Easing(string e, double u)
    {
        u = Math.Clamp(u, 0, 1);
        switch (e)
        {
            case "Suave": case "CubicEasingInOut": return u < .5 ? 4 * u * u * u : 1 - Math.Pow(-2 * u + 2, 3) / 2;
            // No vMix os nomes são invertidos: CubicEasingIn desacelera e CubicEasingOut acelera.
            case "Acelera": case "CubicEasingOut": return u * u * u;
            case "Desacelera": case "CubicEasingIn": return 1 - Math.Pow(1 - u, 3);
            case "Elástico": return u is 0 or 1 ? u : Math.Pow(2, -10 * u) * Math.Sin((u * 10 - .75) * 2 * Math.PI / 3) + 1;
            default: return Curve(e) is { } c ? Bezier(c, u) : u;
        }
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double[]> curves = new();
    /// <summary>Curva personalizada, no formato "x1,y1,x2,y2", como em cubic-bezier. Nulo se não for uma.</summary>
    public static double[] Curve(string e) => e == null || !e.Contains((char)44) ? null : curves.GetOrAdd(e, s => { var p = s.Split((char)44); return p.Length == 4 ? new[] { Math.Clamp(D(p[0]), 0, 1), D(p[1]), Math.Clamp(D(p[2]), 0, 1), D(p[3]) } : null; });
    static double Bezier(double[] c, double x)
    {
        if (x <= 0) return 0; if (x >= 1) return 1; double P(double a, double b, double s) => 3 * a * s * (1 - s) * (1 - s) + 3 * b * s * s * (1 - s) + s * s * s;
        double lo = 0, hi = 1; for (int i = 0; i < 26; i++) { double m = (lo + hi) / 2; if (P(c[0], c[2], m) < x) lo = m; else hi = m; } return P(c[1], c[3], (lo + hi) / 2);
    }
    /// <summary>A curva do vMix que mais se parece com a personalizada.</summary>
    static string Nearest(string e) => new[] { null, "CubicEasingIn", "CubicEasingOut", "CubicEasingInOut" }.OrderBy(n => Enumerable.Range(1, 9).Sum(i => Math.Pow(Easing(n, i / 10.0) - Easing(e, i / 10.0), 2))).First();

    /// <summary>Curva de uma animação pronta: a personalizada do editor ou a do vMix.</summary>
    public static string EaseOf(XElement a) => a.Attribute(Ed + "Ease")?.Value ?? Str(a, "Interpolation");
    /// <summary>A personalizada fica só no editor; ao lado dela vai a do vMix que mais se parece.</summary>
    public static void SetEase(XElement a, string e) { bool own = Curve(e) != null; a.SetAttributeValue(Ed + "Ease", own ? e : null); a.SetAttributeValue("Interpolation", own ? Nearest(e) : e is "Linear" or "" ? null : e); }

    // ---------- storyboards ----------
    /// <summary>No vMix as animações ficam só na raiz e citam objetos de qualquer camada pelo nome.</summary>
    public static XElement RootOf(XElement e) => e.AncestorsAndSelf("Composition").Last();

    public static XElement Storyboard(XElement comp, string type, bool create = false)
    {
        comp = RootOf(comp);
        var sb = comp.Elements("Storyboard").Where(s => Str(s, "Type", "TransitionIn") == type).OrderBy(s => Str(s, "DataName") == "" ? 0 : 1).FirstOrDefault(); // com DataName, só vale para um campo
        if (sb == null && create)
        {
            sb = new XElement("Storyboard", new XElement("Storyboard.Animations"));
            if (type != "TransitionIn") sb.SetAttributeValue("Type", type);
            comp.Add(sb);
        }
        return sb;
    }

    public static IEnumerable<XElement> Anims(XElement comp, string type) =>
        Storyboard(comp, type)?.Element("Storyboard.Animations")?.Elements() ?? Enumerable.Empty<XElement>();

    // ---------- abrir ----------
    public static TitleDoc Load(string path)
    {
        var doc = new TitleDoc();
        using var fs = File.OpenRead(path);
        int b0 = fs.ReadByte(), b1 = fs.ReadByte();
        fs.Position = 0;
        if (b0 != 'P' || b1 != 'K')
        {
            doc.Root = Parse(new StreamReader(fs, true).ReadToEnd());
            return doc;
        }
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
        byte[] Read(string n)
        {
            var e = zip.GetEntry(n);
            if (e == null) return null;
            using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
        }
        string Text(string n) { var b = Read(n); return b == null ? null : new StreamReader(new MemoryStream(b), true).ReadToEnd(); }
        doc.Root = Parse(Text("document.xml") ?? throw new InvalidDataException(Tr("O arquivo não contém document.xml.")));
        var rx = Text("resources.xml");
        if (rx != null)
            foreach (var r in XElement.Parse(rx).Elements("resource"))
            {
                var res = new Res { FileName = Str(r, "filename") };
                foreach (var s in r.Elements("source")) res.Parts.Add((Str(s, "guid"), s.Value, Read(Str(s, "guid")) ?? Array.Empty<byte>()));
                doc.Resources.Add(res);
            }
        // Projetos do Faixa de antes do ajuste de acentos já abrem com ele ligado. Títulos do vMix ficam como vieram.
        if (path.EndsWith(".faixa", StringComparison.OrdinalIgnoreCase)) foreach (var t in doc.Root.Descendants("TextBlock").Where(t => IsObject(t) && t.Attribute(Accents) == null)) t.SetAttributeValue(Accents, "True");
        return doc;
    }

    /// <summary>Declara o namespace do editor na raiz. BuildExport o retira.</summary>
    static void Declare(XElement root) => root.SetAttributeValue(XNamespace.Xmlns + "faixa", Ed.NamespaceName);

    static XElement Parse(string xml)
    {
        var root = XDocument.Parse(xml.TrimStart('\uFEFF')).Root;
        if (root.Name != "Composition") throw new InvalidDataException(Tr("Este XML não é um título do GT (falta Composition)."));
        Declare(root);
        UpgradeKeys(root); Follow.Upgrade(root);
        // Projetos antigos do Faixa guardavam animações dentro das camadas.
        foreach (var sb in root.Descendants("Storyboard").Where(s => s.Parent != root).ToList())
        {
            var items = sb.Elements("Storyboard.Animations").Elements().ToList();
            Storyboard(root, Str(sb, "Type", "TransitionIn"), true).Element("Storyboard.Animations").Add(items);
            sb.Remove();
        }
        return root;
    }

    public byte[] ImageData(string source) => Resources.FirstOrDefault(r => r.FileName == source)?.Parts.FirstOrDefault().Data;

    public string AddImage(string file)
    {
        var name = Guid.NewGuid() + "\\" + Path.GetFileName(file);
        var r = new Res { FileName = name };
        r.Parts.Add((Guid.NewGuid().ToString(), name, File.ReadAllBytes(file)));
        Resources.Add(r);
        return name;
    }

    // ---------- salvar ----------
    public static string ToXml(XElement root) => "<?xml version=\"1.0\" encoding=\"utf-16\"?>\r\n" + root;

    public void SaveProject(string path, byte[] thumb) { Root.SetAttributeValue(Follow.Mark, "1"); WriteZip(path, Root, thumb); }
    public void ExportGtzip(string path, byte[] thumb) => WriteZip(path, BuildExport(), thumb, UnrollFiles());
    // Em um XML avulso os bytes precisam mesmo ser UTF-16, como a declaração diz.
    public void ExportXml(string path) => File.WriteAllText(path, ToXml(BuildExport()), Encoding.Unicode);

    void WriteZip(string path, XElement root, byte[] thumb, List<Res> more = null)
    {
        var used = root.DescendantsAndSelf().Attributes("Source").Select(a => a.Value).ToHashSet();
        var res = Resources.Concat(more ?? new()).Where(r => used.Contains(r.FileName)).ToList();
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            void Put(string n, byte[] b, CompressionLevel how = CompressionLevel.Optimal) { using var s = zip.CreateEntry(n, how).Open(); s.Write(b); }
            var utf8 = new UTF8Encoding(false);
            XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
            var types = new XElement(ct + "Types",
                new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "text/xml")),
                new XElement(ct + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")));
            foreach (var p in res.SelectMany(r => r.Parts))
            {
                Put(p.Guid, p.Data, IsMovie(p.Name) ? CompressionLevel.Fastest : more?.Count > 0 && p.Name.EndsWith(".png") ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                types.Add(new XElement(ct + "Override", new XAttribute("PartName", "/" + p.Guid), new XAttribute("ContentType", "application/octet-stream")));
            }
            Put("resources.xml", utf8.GetBytes(new XElement("resources", res.Select(r => new XElement("resource",
                new XAttribute("filename", r.FileName),
                r.Parts.Select(p => new XElement("source", new XAttribute("guid", p.Guid), p.Name))))).ToString(SaveOptions.DisableFormatting)));
            Put("document.xml", utf8.GetBytes(ToXml(root)));
            Put("thumbnail.png", thumb);
            Put("[Content_Types].xml", utf8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>" + types.ToString(SaveOptions.DisableFormatting)));
        }
        File.Move(tmp, path, true);
    }

    /// <summary>O que o formato do vMix não consegue repetir neste título, em frases para o usuário.</summary>
    public List<string> Losses()
    {
        var r = new List<string>();
        foreach (var o in AllObjects())
        {
            string n = "\"" + Str(o, "Name") + "\": "; bool text = Follow.Tracks(o); string h = Str(o, Follow.H, "None"), v = Str(o, Follow.V, "None");
            if (text && h == "Size" && Vec(o, Follow.LimW, 0, 0) is var lim && (lim[0] > 0 || lim[1] > 0)) r.Add(n + Tr("a largura mínima e a máxima não são aplicadas pelo vMix quando o texto muda."));
            if (text && h != "Size" && (h != "None" || v != "None")) r.Add(n + Tr("fica na posição do texto exportado; no vMix, só mesma largura acompanha a troca de texto."));
            if (text && h == "Size" && Follow.Lead(o) is { } t && ((Str(t, "TextWordWrapping") != "NoWrap" && Str(t, Fit) != "Squeeze") || Renderer.Squeeze(t).ScaleX < .9999)) r.Add(n + Tr("não acompanha a troca de texto, porque o texto seguido quebra linha ou está espremido."));
            if ((h != "None" || v != "None") && Follow.Unheard(o) is { Count: > 0 } deaf) r.Add(n + TrF($"o vMix só acompanha um objeto{(text && h == "Size" ? TrF($", que será \"{Str(Follow.Lead(o), "Name")}\"") : "")}. Trocar {string.Join(Tr(" ou "), deaf.Select(x => "\"" + x + "\""))} por lá não muda o tamanho nem o lugar."));
            foreach (var b in KeyBoards)
            {
                if (TextAnim.Of(o, b) != null) r.Add(n + Tr("a animação por letra, palavra ou linha vira um aparecer simples."));
                if (Track(o, b, "Cut").Select(k => (k.A, k.B)).Distinct().Count() > 1) r.Add(n + Tr("o chanfro animado não existe no formato; fica só a forma final."));
                if (Renderer.IsShape(o) && Num(o, "StrokeThickness") > 0 && (Track(o, b, "Trim").Any(k => k.A < 1) || PoseAt(o, null, 0).Line < 1)) r.Add(n + Tr("o traço que se desenha não existe no formato; o contorno aparece inteiro."));
                foreach (var (p, label) in new[] { ("Pos", Tr("posição")), ("Scale", Tr("escala")), ("Rot", Tr("rotação")), ("Op", Tr("opacidade")), ("Size", Tr("revelar")) }) if (Track(o, b, p) is { Count: > 2 } ks && ks.Select(k => (k.A, k.B)).Distinct().Count() > 2) r.Add(n + TrF($"os keyframes do meio de {label} viram um movimento só."));
            }
            if (Root.Elements("Storyboard").Descendants().Any(a => Str(a, "Object") == Str(o, "Name") && a.Attribute(Ed + "Ease") != null)) r.Add(n + Tr("a curva personalizada da animação pronta vira a mais parecida do vMix."));
            if (o.Name.LocalName is "TextBlock" or "Ticker" && Renderer.OldFont(o)) r.Add(n + Tr("o espaço entre as letras desta fonte pode sair um pouco mais aberto no vMix."));
            if (Renderer.NudgeOf(o) != 0) r.Add(n + Tr("a altura ajustada pelos acentos vale para o texto exportado; no vMix ela não se refaz na troca. Para trocar por lá, exporte com um texto sem acento."));
            if (SameText.Source(o) is { } from) r.Add(n + TrF($"copia o texto de \"{Str(from, "Name")}\" só no Faixa. No GTZIP, troque os dois."));
            if (NowText.On(o)) r.Add(n + Tr("a hora fica parada no GTZIP. Para ela andar, leve ao vivo e use a saída NDI do Faixa."));
            if (o.Name == "QRCode" && QrCode.Styled(o)) r.Add(n + Tr("as margens, os cantos e as cores do QR Code não existem no formato; o vMix desenha o dele, preto no branco."));
            if (Follow.Moves(o)) r.Add(n + Tr("acompanhar a animação sai só como deslocamento.")); SeqLosses(r, o, n);
        }
        return r.Distinct().ToList();
    }

    /// <summary>Versão só com o que o formato do vMix entende.</summary>
    public XElement BuildExport()
    {
        var root = new XElement(Root); Follow.Apply(root); var all = root.Descendants().Where(e => IsObject(e) && e.Parent.Name == "Composition").ToList();
        foreach (var o in all) if (Follow.Moves(o) && Follow.Target(o) is { } lead) CopyMotion(o, lead);
        var written = new Dictionary<XElement, System.Windows.Rect>(); var cuts = new List<(XElement O, Pose K)>();
        foreach (var o in all)
        {
            bool text = o.Name == "TextBlock", free = text && (Str(o, Fit) == "Squeeze" || Str(o, "TextWordWrapping") == "NoWrap") && Renderer.Squeeze(o).ScaleX >= .9999; var area = free ? Follow.Ink(o) : default; var was = Renderer.Box(o);
            double lift = Renderer.NudgeOf(o); var by = lift == 0 ? default : Renderer.ToComp(o, o.Parent).Transform(new System.Windows.Vector(0, lift)); o.SetAttributeValue(Accents, null);
            if (text && (Str(o, Fit) == "Squeeze" || o.Attribute(Follow.Cap) != null)) BakeSqueeze(o);
            if (text) TextAnim.Bake(o);
            if (HasPose(o)) { var k = PoseAt(o, null, 0); BakeKeys(o); if (o.Name == "Rectangle" && (k.CL != 0 || k.CR != 0)) cuts.Add((o, k)); }
            if (lift != 0) { var l = Vec(o, "Location", 0, 0, 0); o.SetAttributeValue("Location", $"{F(l[0] + by.X)},{F(l[1] + by.Y)},0"); }
            if (free) { var now = Renderer.Box(o); area.Offset(now.X - was.X, now.Y - was.Y); written[o] = area; }
        }
        foreach (var o in all) if (Str(o, Matte) == "True") o.SetAttributeValue("Opacity", "0"); // como os títulos do próprio vMix escondem a máscara
        Follow.Bake(root, written); foreach (var o in all) if (o.Name == "Rectangle" && o.Attribute(Round) != null) { var d = Vec(o, "Dimensions", 100, 100, 0); var (x, y) = Corner(o, d[0], d[1]); o.SetAttributeValue("Radius", x <= 0 ? null : $"{F(x)},{F(y)}"); }
        foreach (var (o, k) in cuts) BakeCut(o, k.CL, k.CR);
        UnrollXml(root);
        WrapRoot(root);
        foreach (var e in root.Descendants().Where(e => e.Name.Namespace == Ed).ToList()) e.Remove();
        foreach (var a in root.DescendantsAndSelf().Attributes().Where(a => a.Name.Namespace == Ed || (a.IsNamespaceDeclaration && a.Value == Ed.NamespaceName)).ToList()) a.Remove();
        return root;
    }

    /// <summary>O vMix só oferece para edição o que está dentro de camadas. Agrupa os objetos soltos, sem mudar a ordem.</summary>
    static void WrapRoot(XElement root)
    {
        var names = root.Descendants().Attributes("Name").Select(a => a.Value).ToHashSet();
        XElement inner = null; int n = 1;
        foreach (var o in Objects(root).ToList())
        {
            if (o.Name == "Layer") { inner = null; continue; }
            if (inner == null)
            {
                while (!names.Add("Base " + n)) n++;
                double w = Num(root, "Width", 1920), h = Num(root, "Height", 1080);
                inner = new XElement("Composition", new XAttribute("Width", F(w)), new XAttribute("Height", F(h)));
                o.AddBeforeSelf(new XElement("Layer", new XAttribute("Name", "Base " + n), new XAttribute("Dimensions", $"{F(w)},{F(h)},0"),
                    new XAttribute("Locked", "False"), new XElement("Layer.Composition", inner)));
            }
            o.Remove(); inner.Add(o);
        }
    }

    /// <summary>Camada que só serve de máscara: recorta as outras e não aparece.</summary>
    public static readonly string Matte = "{" + "urn:faixa-editor" + "}Matte";
    /// <summary>Altura do texto ajustada pelos acentos dele.</summary>
    public static readonly string Accents = "{" + "urn:faixa-editor" + "}Accents";
    public static readonly string Fit = "{" + "urn:faixa-editor" + "}Fit";
    /// <summary>Ponto de ancoragem, em fração da caixa. Sem o atributo, é o centro.</summary>
    public static readonly string AnchorName = "{" + "urn:faixa-editor" + "}Anchor";
    /// <summary>Âncora só da saída. Sem o atributo, a saída usa a mesma da entrada.</summary>
    public static readonly string AnchorOut = "{" + "urn:faixa-editor" + "}AnchorOut";
    public static System.Windows.Point AnchorOf(XElement o, string board = null) { var a = Vec(o, board == "TransitionOut" && o.Attribute(AnchorOut) != null ? AnchorOut : AnchorName, .5, .5); return new(a[0], a[1]); }
    public static readonly string MinSqueeze = "{" + "urn:faixa-editor" + "}Min";

    /// <summary>Alarga a caixa até o texto caber e comprime tudo de volta em torno do centro.</summary>
    static void BakeSqueeze(XElement o)
    {
        var (sx, font) = Renderer.Squeeze(o);
        o.SetAttributeValue("AutoSize", null);
        o.SetAttributeValue("TextWordWrapping", "NoWrap");
        o.SetAttributeValue("FontSize", F(font));
        if (sx >= .9999) return;
        var d = Vec(o, "Dimensions", 100, 50, 0);
        var l = Vec(o, "Location", 0, 0, 0);
        double w = d[0] / sx;
        o.SetAttributeValue("Dimensions", $"{F(w)},{F(d[1])},0");
        o.SetAttributeValue("Location", $"{F(l[0] + d[0] / 2 - w / 2)},{F(l[1])},0");
        var tp = Prop(o, "Transform", true);
        var tr = tp.Element("Transform");
        if (tr == null) tp.Add(tr = new XElement("Transform"));
        tr.SetAttributeValue("Scale", $"{sx.ToString("0.######", CultureInfo.InvariantCulture)},1,1");
    }

    /// <summary>Quem acompanha o movimento de outro repete a posição animada dele, se não tiver animação própria.</summary>
    static void CopyMotion(XElement o, XElement lead)
    {
        foreach (var board in KeyBoards)
        {
            var mine = Anims(CompOf(o), board).Where(a => Str(a, "Object") == Str(o, "Name")); if (Animated(o, board) || mine.Any()) continue;
            if (Track(lead, board, "Pos") is { Count: > 1 } tr) { SetTrack(o, board, "Pos", tr.Select(k => k with { A = k.A - tr[Leaving(board) ? 0 : ^1].A, B = k.B - tr[Leaving(board) ? 0 : ^1].B }).ToList()); continue; }
            foreach (var a in Anims(CompOf(o), board).Where(a => a.Name == "Fly" && Str(a, "Object") == Str(lead, "Name")).ToList()) { var c = new XElement(a); c.SetAttributeValue("Object", Str(o, "Name")); a.AddAfterSelf(c); }
        }
    }

    /// <summary>O formato não tem borda inclinada: monta a forma com retângulos e triângulos dentro de uma camada de mesmo nome.</summary>
    static void BakeCut(XElement o, double cl, double cr)
    {
        var d = Vec(o, "Dimensions", 100, 100, 0); double w = d[0], h = d[1], l = Math.Abs(cl), r = Math.Abs(cr), q = h * Math.Clamp(Num(o, CutTall, 1), .01, 1); if (l + r > w) { double z = w / (l + r); l *= z; r *= z; }
        string name = Str(o, "Name"); int n = 0; var inner = new XElement("Composition", new XAttribute("Width", F(w)), new XAttribute("Height", F(h))); var fill = Prop(o, "Fill");
        void Piece(string type, double x, double y, double pw, double ph, bool flip = false, bool half = false)
        {
            if (pw < .01 || ph < .01) return; var e = new XElement(type, new XAttribute("Name", $"{name} parte {++n}"), new XAttribute("Dimensions", $"{F(pw)},{F(ph)},0"), new XAttribute("Location", $"{F(x)},{F(y)},0"));
            if (flip) e.Add(new XElement(type + ".Effects", new XElement("Effect", new XAttribute("Type", "FlipX")))); if (half) e.Add(new XElement(type + ".Transform", new XElement("Transform", new XAttribute("Rotate", "0,0,3.141593"))));
            if (fill != null) e.Add(new XElement(type + ".Fill", fill.Elements())); inner.Add(e);
        }
        Piece("Rectangle", l, 0, w - l - r, h);
        Piece("Rectangle", 0, cl > 0 ? q : 0, l, h - q); Piece("RightTriangle", 0, cl > 0 ? 0 : h - q, l, q, cl > 0, cl < 0);
        Piece("Rectangle", w - r, cr > 0 ? 0 : q, r, h - q); Piece("RightTriangle", w - r, cr > 0 ? h - q : 0, r, q, cr > 0, cr > 0);
        var layer = new XElement("Layer", new XAttribute("Name", name), new XAttribute("Dimensions", $"{F(w)},{F(h)},0"), new XAttribute("Location", Str(o, "Location", "0,0,0")), new XAttribute("Locked", "False"));
        foreach (var a in new[] { "Opacity", "Visible" }) if (o.Attribute(a) is { } v) layer.SetAttributeValue(a, v.Value);
        foreach (var x in new[] { "Transform", "Effects", "Mask" }) if (Prop(o, x) is { } e) layer.Add(new XElement("Layer." + x, e.Elements()));
        layer.Add(new XElement("Layer.Composition", inner)); o.ReplaceWith(layer);
    }

    /// <summary>Aproxima keyframes com as animações nativas de entrada.</summary>
    static void BakeKeys(XElement o)
    {
        string name = Str(o, "Name");
        foreach (var board in KeyBoards)
        {
            var made = new List<XElement>();
            foreach (var (p, kind) in new[] { ("Pos", "Fly"), ("Scale", "Zoom"), ("Rot", "Rotate"), ("Op", "Fade"), ("Size", Renderer.IsShape(o) ? "Expand" : "Reveal") })
            {
                var ks = Track(o, board, p); if (ks.Count < 2) continue;
                bool Eq(TrackKey a, TrackKey b) => Math.Abs(a.A - b.A) < .001 && Math.Abs(a.B - b.B) < .001;
                if (Eq(ks[0], ks[^1])) continue; // vai e volta: não há equivalente nativo
                // Só o trecho em que o valor de fato muda.
                int i = 0, j = ks.Count - 1; while (Eq(ks[i + 1], ks[0])) i++; while (Eq(ks[j - 1], ks[^1])) j--;
                var e = new XElement(kind, new XAttribute("Object", name)); if (ks[i].T > 0) e.SetAttributeValue("Delay", F(ks[i].T)); e.SetAttributeValue("Duration", F(ks[j].T - ks[i].T));
                var interp = ks[j].Ease switch { "Suave" => "CubicEasingInOut", "Acelera" => "CubicEasingOut", "Desacelera" or "Elástico" => "CubicEasingIn", var c when Curve(c) != null => Nearest(c), _ => null };
                if (interp != null) e.SetAttributeValue("Interpolation", interp);
                if (p == "Pos")
                {
                    // Na entrada, a direção é de onde vem; na saída, para onde vai.
                    double s = Leaving(board) ? -1 : 1, dx = s * (ks[0].A - ks[^1].A), dy = s * (ks[0].B - ks[^1].B);
                    string dir = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? "Left" : "Right") : (dy < 0 ? "Top" : "Bottom"); if (dir != "Left") e.SetAttributeValue("Direction", dir);
                }
                if (p == "Size")
                {
                    // Só há equivalente para abrir do zero em um eixo.
                    var (gone, full) = Leaving(board) ? (ks[^1], ks[0]) : (ks[0], ks[^1]); var an = AnchorOf(o, board); bool h = gone.A < .02 && Math.Abs(gone.B - full.B) < .001, v = gone.B < .02 && Math.Abs(gone.A - full.A) < .001;
                    double at = h ? an.X : an.Y; if (h == v || (v && at is > .02 and < .98)) continue;
                    var side = at < .02 ? (h ? "Left" : "Top") : at > .98 ? (h ? "Right" : "Bottom") : "Center"; if (side != "Left") e.SetAttributeValue("Direction", side);
                }
                if (p == "Scale")
                {
                    // Crescer do zero em um só eixo a partir da borda é o Expand nativo. O Zoom sempre usa o centro.
                    var (gone, full) = Leaving(board) ? (ks[^1], ks[0]) : (ks[0], ks[^1]); var an = AnchorOf(o, board);
                    bool h = gone.A < .02 && Math.Abs(gone.B - full.B) < .001, v = gone.B < .02 && Math.Abs(gone.A - full.A) < .001; double at = h ? an.X : an.Y;
                    if (h != v && (at < .02 || at > .98)) { e.Name = "Expand"; var side = h ? (at < .5 ? "Left" : "Right") : at < .5 ? "Top" : "Bottom"; if (side != "Left") e.SetAttributeValue("Direction", side); }
                }
                made.Add(e);
            }
            if (made.Count == 0) continue;
            var anims = Storyboard(CompOf(o), board, true).Element("Storyboard.Animations");
            foreach (var a in anims.Elements().Where(a => Str(a, "Object") == name && !IsSeq(a)).ToList()) a.Remove();
            anims.Add(made);
        }
        // A pose em que a entrada termina vira o estado normal do objeto.
        var k = PoseAt(o, null, 0); var l = Vec(o, "Location", 0, 0, 0);
        if ((k.W != 1 || k.H != 1) && !Renderer.IsShape(o))
        {
            var an = AnchorOf(o); double x0 = an.X * (1 - k.W), y0 = an.Y * (1 - k.H); var cp = Prop(o, "Crop", true); cp.RemoveAll();
            cp.Add(new XElement("Crop", new XAttribute("Range", $"{F(x0)},{F(y0)},{F(x0 + k.W)},{F(y0 + k.H)}"), new XAttribute("Feather", "0,0,0,0"))); k = k with { W = 1, H = 1 };
        }
        // O vMix gira e escala pelo centro: a diferença até a âncora entra na posição.
        var mv = Renderer.Place(o, k).Center - Renderer.Place(o, new Pose(0, 0, 1, 1, 0, 1)).Center;
        if (mv.Length > .0001) o.SetAttributeValue("Location", $"{F(l[0] + mv.X)},{F(l[1] + mv.Y)},0");
        if (k.Op != 1) o.SetAttributeValue("Opacity", F(Num(o, "Opacity", 1) * k.Op));
        if (k.W != 1 || k.H != 1 || (o.Name == "Layer" && (k.SX != 1 || k.SY != 1)))
        {
            bool lay = o.Name == "Layer"; double fx = k.W * (lay ? k.SX : 1), fy = k.H * (lay ? k.SY : 1);
            // Camada estica o conteúdo pelo próprio tamanho, sem depender de Transform.
            var d = Vec(o, "Dimensions", 100, 100, 0); var at = Vec(o, "Location", 0, 0, 0); double nw = d[0] * fx, nh = d[1] * fy;
            o.SetAttributeValue("Dimensions", $"{F(nw)},{F(nh)},0"); o.SetAttributeValue("Location", $"{F(at[0] + (d[0] - nw) / 2)},{F(at[1] + (d[1] - nh) / 2)},0"); if (lay) k = k with { SX = 1, SY = 1 };
        }
        if (k.SX == 1 && k.SY == 1 && k.Rot == 0) return;
        var tp = Prop(o, "Transform", true); var tr = tp.Element("Transform"); if (tr == null) tp.Add(tr = new XElement("Transform"));
        string G(double v) => v.ToString("0.######", CultureInfo.InvariantCulture); var sc = Vec(tr, "Scale", 1, 1, 1); var ro = Vec(tr, "Rotate", 0, 0, 0);
        if (k.SX != 1 || k.SY != 1) tr.SetAttributeValue("Scale", $"{G(sc[0] * k.SX)},{G(sc[1] * k.SY)},1");
        if (k.Rot != 0) tr.SetAttributeValue("Rotate", $"{G(ro[0])},{G(ro[1])},{G(ro[2] + k.Rot * Math.PI / 180)}");
    }
    /// <summary>Projeto novo: só o tamanho, sem nenhum objeto.</summary>
    public static TitleDoc Blank(int w = 1920, int h = 1080)
    {
        var root = new XElement("Composition", new XAttribute("Width", w), new XAttribute("Height", h)); Declare(root); return new() { Root = root };
    }
    // ---------- título de exemplo, original (usado nos testes) ----------
    public static TitleDoc New(int w = 1920, int h = 1080)
    {
        double s = h / 1080.0;
        string V(double x, double y) => $"{F(x * s)},{F(y * s)},0";
        XElement Fill(string type, string c) => new(type + ".Fill", new XElement("Brush", new XAttribute("Color", c)));
        XElement Shape(string name, double x, double y, double cw, double ch, string c) => new("Rectangle",
            new XAttribute("Name", name), new XAttribute("Dimensions", V(cw, ch)), new XAttribute("Location", V(x, y)),
            Fill("Rectangle", c), new XElement("Rectangle.Stroke", new XElement("Brush", new XAttribute("Color", "#FFFFFFFF"))));
        XElement Text(string name, string t, double x, double y, double cw, double ch, double size, string c, string weight) => new("TextBlock",
            new XAttribute("Name", name), new XAttribute("Dimensions", V(cw, ch)), new XAttribute("Location", V(x, y)),
            new XAttribute("Text", t), new XAttribute("FontFamily", "Segoe UI"), new XAttribute("FontSize", F(size * s)),
            new XAttribute("FontWeight", weight), new XAttribute("VerticalAlign", "Center"), new XAttribute("TextWordWrapping", "NoWrap"),
            new XAttribute(XName.Get(Fit), "Squeeze"), new XAttribute(XName.Get(Accents), "True"),
            Fill("TextBlock", c), new XElement("TextBlock.Stroke", new XElement("Brush", new XAttribute("Color", "#FF000000"))));
        var painel = Shape("Painel", 120, 850, 860, 130, "#F2F4EFE6");
        painel.AddFirst(new XElement("Rectangle.Effects", new XElement("Effect", new XAttribute("Type", "Shadow"),
            new XAttribute("Mode", "Shadow"), new XAttribute("Color", "#80000000"), new XAttribute("Offset", "0,8"), new XAttribute("BlurAmount", "9"))));
        var root = new XElement("Composition", new XAttribute("Width", w), new XAttribute("Height", h),
            painel, Shape("Marca", 120, 850, 14, 130, "#FFE4572E"),
            Text("Nome", "Nome do convidado", 164, 858, 790, 68, 54, "#FF1F2A30", "Bold"),
            Text("Cargo", "Cargo ou assunto da entrevista", 164, 922, 790, 46, 30, "#FF4C5B61", "Regular"));
        Declare(root);
        var d = new TitleDoc { Root = root };
        XElement O(string n) => d.AllObjects().First(e => Str(e, "Name") == n);
        void Enter(string n, double t0, double t1, double x, double y)
        {
            SetTrack(O(n), "TransitionIn", "Pos", new() { new(t0, x * s, y * s, "Linear"), new(t1, 0, 0, "Desacelera") });
            SetTrack(O(n), "TransitionIn", "Op", new() { new(t0, 0, 0, "Linear"), new(t1, 1, 0, "Desacelera") });
        }
        Enter("Marca", 0, .4, 0, 200); Enter("Painel", .2, .8, -160, 0); Enter("Nome", .5, 1, -50, 0); Enter("Cargo", .65, 1.15, -50, 0);
        Storyboard(root, "TransitionOut", true).Element("Storyboard.Animations").Add(
            new[] { "Painel", "Marca", "Nome", "Cargo" }.Select(n => new XElement("Fade", new XAttribute("Object", n), new XAttribute("Duration", "0.3"))));
        Lang.Example(root); return d;
    }
}
