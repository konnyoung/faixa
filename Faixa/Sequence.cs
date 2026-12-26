using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>
/// Sequência de imagens, no formato do GT: vários arquivos em um recurso só, e as animações ImageSequence e ImageSequenceLoop.
/// Um .mov é uma sequência cujas imagens saem do vídeo; no GTZIP ele vira arquivos PNG.
/// </summary>
public partial class TitleDoc
{
    /// <summary>O Loop do GT mostra uma imagem por quadro da saída. O Faixa conta sempre 60 por segundo.</summary>
    public const double LoopRate = 60;
    public const string Seq = "ImageSequence", SeqLoop = "ImageSequenceLoop";
    /// <summary>"Hidden" esconde o objeto antes de a sequência começar, ou depois de terminar.</summary>
    public static readonly string Before = "{urn:faixa-editor}Before", After = "{urn:faixa-editor}After";
    /// <summary>Transparência do vídeo: "Straight", "Premul" ou vazio para descobrir.</summary>
    public static readonly string AlphaMode = "{urn:faixa-editor}Alpha";
    public const long MaxMovie = 700L << 20;

    public static bool IsSeq(XElement a) => a?.Name.LocalName is Seq or SeqLoop;
    public static bool IsMovie(string file) => file?.EndsWith(".mov", StringComparison.OrdinalIgnoreCase) == true;
    public static XElement BitmapOf(XElement o) => Prop(o, "Bitmap")?.Element("Bitmap");
    static readonly ConditionalWeakTable<Res, Dictionary<string, (Clip Clip, string Error)>> clips = new();

    /// <summary>A sequência ou o vídeo do objeto. Nulo se ele tem uma imagem só ou se o vídeo não abre; error diz por quê.</summary>
    public Clip ClipOf(XElement o, out string error) { error = null; var b = o.Name == "Image" ? BitmapOf(o) : null; string src = Str(b, "Source"); return src == "" ? null : ClipOf(Resources.FirstOrDefault(r => r.FileName == src), Str(b, AlphaMode), out error); }
    public Clip ClipOf(XElement o) => ClipOf(o, out _);
    static Clip ClipOf(Res r, string alpha, out string error)
    {
        error = null; bool movie = r != null && IsMovie(r.FileName); if (r == null || !movie && r.Parts.Count < 2) return null; if (!movie) alpha = "";
        var mine = clips.GetOrCreateValue(r); lock (mine)
        {
            if (!mine.TryGetValue(alpha, out var c))
            {
                try { var data = r.Parts.FirstOrDefault().Data; c = (movie ? Clip.Movie(() => r.Disk != null ? new Blob(r.Disk) : new Blob(data ?? Array.Empty<byte>()), r.Parts.FirstOrDefault().Guid, alpha) : Clip.Stills(r.Parts.Select(p => p.Data).ToList()), null); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or ArgumentException or OverflowException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException) { c = (null, ex.Message); }
                mine[alpha] = c;
            }
            error = c.Error; return c.Clip;
        }
    }

    /// <summary>Os arquivos numerados a partir deste, como o GT acha: o mesmo nome, com o número seguinte e a mesma quantidade de dígitos, até faltar um.</summary>
    public static List<string> Run(string file)
    {
        var all = new List<string> { file }; string dir = Path.GetDirectoryName(file), ext = Path.GetExtension(file); var m = Regex.Match(Path.GetFileNameWithoutExtension(file), @"^(.*?)([0-9]{1,9})$"); if (IsMovie(file) || !m.Success) return all;
        for (int n = int.Parse(m.Groups[2].Value) + 1; n < int.MaxValue; n++) { var next = Path.Combine(dir, m.Groups[1].Value + n.ToString("D" + m.Groups[2].Length) + ext); if (!File.Exists(next)) break; all.Add(next); }
        return all;
    }
    public string AddRun(IReadOnlyList<string> files)
    {
        string id = Guid.NewGuid() + "\\"; var r = new Res { FileName = id + Path.GetFileName(files[0]) }; foreach (var f in files) r.Parts.Add((Guid.NewGuid().ToString(), id + Path.GetFileName(f), File.ReadAllBytes(f))); Resources.Add(r); return r.FileName;
    }
    /// <summary>Guarda o vídeo dentro do título. Dá erro, sem mudar nada, se ele não abrir.</summary>
    public string AddMovie(string file)
    {
        if (new FileInfo(file).Length > MaxMovie) throw new InvalidDataException(TrF($"O vídeo passa de {MaxMovie >> 20} MB. Vídeos grandes vão direto no painel ao vivo, sem entrar no título."));
        var name = Guid.NewGuid() + "\\" + Path.ChangeExtension(Path.GetFileName(file), ".mov"); var r = new Res { FileName = name }; r.Parts.Add((Guid.NewGuid().ToString(), name, File.ReadAllBytes(file)));
        if (ClipOf(r, "", out var error) == null) throw new InvalidDataException(error); Resources.Add(r); return name;
    }
    /// <summary>O tempo em que cada imagem aparece uma vez, no ritmo original.</summary>
    public static double Natural(Clip c) => Math.Max(.01, (c.Count - 1) / c.Fps);
    public static IEnumerable<XElement> AnimsOf(XElement o, string board) { string n = Str(o, "Name"); return Anims(CompOf(o), board).Where(a => Str(a, "Object") == n); }

    /// <summary>Um .mov sozinho no painel ao vivo: ocupa a tela inteira, sem distorcer.</summary>
    /// <param name="end">"Repetir", "Segurar" ou o padrão, em que o vídeo sai do ar quando termina.</param>
    public static TitleDoc Movie(string path, string end)
    {
        var r = new Res { FileName = "video\\" + Path.GetFileName(path), Disk = path }; r.Parts.Add((Guid.NewGuid().ToString(), r.FileName, null)); if (ClipOf(r, "", out var error) is not { } c) throw new InvalidDataException(error ?? Tr("O arquivo não tem vídeo."));
        var o = new XElement("Image", new XAttribute("Name", "Video"), new XAttribute("Dimensions", "1920,1080,0"), new XAttribute("Location", "0,0,0"), new XAttribute("DataFlags", "Hidden"), new XElement("Image.Bitmap", new XElement("Bitmap", new XAttribute("Source", r.FileName))));
        var d = Blank(); d.Resources.Add(r); d.Root.Add(o); bool loop = end == "Repetir";
        Storyboard(d.Root, loop ? "Continuous" : "TransitionIn", true).Element("Storyboard.Animations").Add(loop ? new XElement(SeqLoop, new XAttribute("Object", "Video"), new XAttribute("Speed", F(c.Fps / LoopRate))) : new XElement(Seq, new XAttribute("Object", "Video"), new XAttribute("Duration", F(Natural(c)))));
        return d;
    }

    // ---------- qual imagem aparece ----------
    /// <summary>Quando a sequência da entrada termina.</summary>
    static double EndOf(XElement a) => Num(a, "Delay") + Num(a, "Duration", 1);
    /// <summary>A imagem deste instante e se o objeto está à mostra.</summary>
    /// <param name="air">Segundos desde que o título entrou no ar. Sem ele, cada etapa é vista sozinha, como no editor.</param>
    public static (int N, bool Show) FrameAt(XElement o, string type, double t, double? air, int count)
    {
        XElement One(string b) => AnimsOf(o, b).LastOrDefault(a => a.Name == Seq); var enter = One("TransitionIn");
        if (type != null && type != "TransitionIn" && One(type) is { } own) return Play(o, own, type, t, count);
        var loop = AnimsOf(o, "Continuous").Concat(type is null or "Continuous" ? Enumerable.Empty<XElement>() : AnimsOf(o, type)).LastOrDefault(a => a.Name == SeqLoop); double? at = air ?? (type == "TransitionIn" ? t : null);
        if (enter != null && at is { } a1 && (loop == null || a1 < EndOf(enter))) return Play(o, enter, "TransitionIn", a1, count);
        if (loop != null && (at ?? (type == null ? null : t)) is { } s) { double n = Math.Floor((s - (enter != null && at != null ? EndOf(enter) : 0)) * LoopRate * Num(loop, "Speed", 1) + 1e-6) % count; return ((int)(n < 0 ? n + count : n), true); }
        return enter == null ? (0, true) : (Play(o, enter, "TransitionIn", 1e9, count).N, true);
    }
    static (int N, bool Show) Play(XElement o, XElement a, string type, double t, int count)
    {
        double at = Num(a, "Delay"), len = Num(a, "Duration", 1); bool show = !(Str(a, Before) == "Hidden" && t < at - 1e-6) && !(Str(a, After) == "Hidden" && t >= at + len + len / Math.Max(1, count - 1) * .95);
        string mode = Str(BitmapOf(o), "PositionMode"); if (mode is "Looped" or "Once") { int k = (int)Math.Floor(Math.Clamp(t - at, 0, len) * LoopRate + 1e-6); return (mode == "Once" ? Math.Min(k, count - 1) : k % count, show); }
        double p = Easing(EaseOf(a), len <= 0 ? (t >= at ? 1 : 0) : Math.Clamp((t - at) / len, 0, 1)); if (Leaving(type)) p = 1 - p; if (Str(a, "Reverse") == "True") p = 1 - p; // no GT, a saída volta do fim para o começo
        return ((int)Math.Round((count - 1) * Math.Clamp(p, 0, 1)), show);
    }

    // ---------- exportar ----------
    static string Unrolled(string src, int n = 0) => src[..^4] + "_" + n.ToString("D5") + ".png";
    IEnumerable<(XElement O, Clip C, string Src)> Movies() => AllObjects().Where(o => o.Name == "Image" && IsMovie(Str(BitmapOf(o), "Source"))).Select(o => (o, ClipOf(o), Str(BitmapOf(o), "Source"))).Where(x => x.Item2 != null);
    /// <summary>Quantas imagens os vídeos viram no GTZIP.</summary>
    public int Unrolling() => Movies().GroupBy(m => m.Src).Sum(g => g.First().C.Count);
    public double UnrollGb() => Movies().GroupBy(m => m.Src).Sum(g => g.First().C is var c ? c.Count * 4.0 * c.W * c.H / (1 << 30) : 0);
    static void UnrollXml(XElement root)
    {
        foreach (var o in root.Descendants("Image").Where(o => IsObject(o) && o.Parent.Name == "Composition"))
        {
            if (BitmapOf(o) is { } b && IsMovie(Str(b, "Source"))) b.SetAttributeValue("Source", Unrolled(Str(b, "Source")));
            // Aparecer só quando começa: um Fade instantâneo faz o mesmo no vMix.
            if (AnimsOf(o, "TransitionIn").ToList() is var l && l.FirstOrDefault(a => a.Name == Seq && Str(a, Before) == "Hidden" && Num(a, "Delay") > 0) is { } a && !l.Any(x => !IsSeq(x))) a.AddAfterSelf(new XElement("Fade", new XAttribute("Object", Str(o, "Name")), new XAttribute("Delay", Str(a, "Delay")), new XAttribute("Duration", "0.01")));
        }
    }
    List<Res> UnrollFiles() => Movies().GroupBy(m => m.Src).Select(g =>
    {
        var c = g.First().C; var r = new Res { FileName = Unrolled(g.Key) }; var files = c.Files(); for (int i = 0; i < files.Length; i++) r.Parts.Add((Guid.NewGuid().ToString(), Unrolled(g.Key, i), files[i])); return r;
    }).ToList();
    void SeqLosses(List<string> r, XElement o, string n)
    {
        if (o.Name != "Image") return; var c = ClipOf(o); if (c == null) return; double gb = c.Count * 4.0 * c.W * c.H / (1 << 30);
        if (c.Video) r.Add(n + TrF($"o vídeo vai como {c.Count} imagens, que o vMix carrega de uma vez na placa de vídeo (cerca de {gb:0.0} GB)."));
        if (AnimsOf(o, "TransitionIn").Any(a => a.Name == Seq && Str(a, After) == "Hidden")) r.Add(n + Tr("no vMix, a última imagem continua à mostra quando a sequência termina."));
        if (AnimsOf(o, "TransitionIn").ToList() is var l && l.Any(a => a.Name == Seq && Str(a, Before) == "Hidden" && Num(a, "Delay") > 0) && (l.Any(a => !IsSeq(a)) || Animated(o, "TransitionIn"))) r.Add(n + Tr("no vMix, a primeira imagem pode aparecer antes de a sequência começar."));
    }
}

public partial class Renderer
{
    /// <summary>Segundos desde que o título entrou no ar: a sequência segue tocando de uma etapa para outra. Nulo no editor.</summary>
    public double? Air;
    /// <summary>Quanto esperar por uma imagem que ainda não ficou pronta, em milissegundos.</summary>
    public int Patience = 5000;

    /// <summary>A imagem de um objeto neste instante. N distingue as imagens de uma sequência.</summary>
    /// <summary>Entrega os quadros de vídeo à parte, para o Mixer juntar. Só no ao vivo.</summary>
    public bool Fast;
    sealed record Picture(BitmapSource Bmp, Int32Rect At, double W, double H, int N)
    {
        /// <summary>Onde o desenho cai na caixa do objeto.</summary>
        public Rect Fit(double w, double h, bool stretch)
        {
            double k = Math.Min(w / W, h / H); var r = stretch ? new Rect(0, 0, w, h) : new Rect((w - W * k) / 2, (h - H * k) / 2, W * k, H * k); double x = r.Width / W, y = r.Height / H;
            return new Rect(r.X + At.X * x, r.Y + At.Y * y, At.Width * x, At.Height * y);
        }
    }
    Picture PictureOf(XElement o, string type, double t)
    {
        if (o.Name != "Image") return null; var clip = doc.ClipOf(o);
        if (clip == null) { var b = Image(Str(BitmapOf(o), "Source")); return b == null ? null : new(b, new(0, 0, b.PixelWidth, b.PixelHeight), b.PixelWidth, b.PixelHeight, -1); }
        var (n, show) = FrameAt(o, type, t, Air, clip.Count); if (!show) return null; Shot s;
        if (type == null && Air == null) { s = clip.Still(n); if (s.Empty) s = clip.Still(n = clip.Count / 2); } // parado, um vídeo que termina vazio mostra o meio dele
        else s = clip.Get(n, Patience);
        return s == null || s.Empty ? null : new(s.Bmp, s.At, s.W, s.H, n);
    }
}
