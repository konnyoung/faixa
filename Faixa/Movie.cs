using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace Faixa;

/// <summary>Bytes de um vídeo: na memória, quando está dentro do título, ou lidos do disco conforme a necessidade.</summary>
public sealed class Blob : IDisposable
{
    readonly byte[] mem; readonly SafeFileHandle file; public readonly long Length; public readonly string Disk;
    public Blob(byte[] m) { mem = m; Length = m.LongLength; }
    public Blob(string path) { Disk = path; file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Length = RandomAccess.GetLength(file); }
    public byte[] Get(long at, int size)
    {
        if (at < 0 || size < 0 || at + size > Length) throw new InvalidDataException(Tr("O vídeo está incompleto."));
        var b = new byte[size]; if (mem != null) { Array.Copy(mem, at, b, 0, size); return b; }
        int got = 0; while (got < size) { int n = RandomAccess.Read(file, b.AsSpan(got), at + got); if (n <= 0) throw new InvalidDataException(Tr("O vídeo está incompleto.")); got += n; } return b;
    }
    /// <summary>Caminho no disco, para programas de fora. O vídeo embutido é copiado para a pasta temporária.</summary>
    public string Path(string key)
    {
        if (Disk != null) return Disk; Directory.CreateDirectory(Temp); var p = System.IO.Path.Combine(Temp, key + ".mov"); if (File.Exists(p) && new FileInfo(p).Length == Length) return p;
        var part = p + "." + Guid.NewGuid().ToString("N"); File.WriteAllBytes(part, mem); try { File.Move(part, p, true); } catch (IOException) when (File.Exists(p)) { File.Delete(part); } return p;
    }
    static readonly string Temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Faixa", "video");
    /// <summary>Apaga cópias que sobraram de outros dias. As que estão em uso ficam.</summary>
    public static void Sweep()
    {
        try { if (Directory.Exists(Temp)) foreach (var f in new DirectoryInfo(Temp).GetFiles()) if (f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-2)) try { f.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    public void Dispose() => file?.Dispose();
}

/// <summary>O índice de um arquivo .mov: formato, tamanho, ritmo e onde está cada quadro.</summary>
public sealed class MovInfo
{
    public string Codec; public int W, H, Depth, Matrix; public double Fps; public (long At, int Size)[] Samples; public HashSet<int> Keys;

    public static MovInfo Read(Blob b)
    {
        byte[] moov = null; long at = 0;
        while (at + 8 <= b.Length)
        {
            var h = b.Get(at, (int)Math.Min(16, b.Length - at)); long size = U32(h, 0); string type = Tag(h, 4); if (size == 1 && h.Length == 16) size = (long)BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(8)); else if (size == 0) size = b.Length - at;
            if (size < 8) break; if (type == "moov") { if (size > 256 << 20 || at + size > b.Length) break; moov = b.Get(at, (int)size); break; } at += size;
        }
        if (moov == null) throw new InvalidDataException(Tr("O arquivo não é um .mov completo."));
        foreach (var (type, from, to) in Boxes(moov, 8, moov.Length)) if (type == "trak" && Track(moov, from, to) is { } m) return m;
        throw new InvalidDataException(Tr("O arquivo não tem vídeo."));
    }

    static MovInfo Track(byte[] d, int from, int to)
    {
        if (Find(d, from, to, "mdia") is not { } mdia || Find(d, mdia.From, mdia.To, "hdlr") is not { } hd || Tag(d, hd.From + 8) != "vide" || Find(d, mdia.From, mdia.To, "mdhd") is not { } mh || Find(d, mdia.From, mdia.To, "minf") is not { } minf || Find(d, minf.From, minf.To, "stbl") is not { } st) return null;
        double scale = U32(d, mh.From + (d[mh.From] == 1 ? 20 : 12)); var m = new MovInfo();
        (int From, int To) Need(string n) => Find(d, st.From, st.To, n) ?? throw new InvalidDataException(Tr("O vídeo está incompleto."));
        var sd = Need("stsd"); int e = sd.From + 8, end = e + (int)U32(d, e); m.Codec = Tag(d, e + 4); m.W = U16(d, e + 32); m.H = U16(d, e + 34); m.Depth = U16(d, e + 82);
        foreach (var (type, a, _) in Boxes(d, e + 86, Math.Min(end, sd.To))) if (type == "colr" && a + 10 <= d.Length) m.Matrix = U16(d, a + 8);
        var sz = Need("stsz"); int same = (int)U32(d, sz.From + 4), count = (int)U32(d, sz.From + 8); if (count <= 0 || count > 5_000_000 || m.W <= 0 || m.H <= 0 || m.W > 8192 || m.H > 8192) throw new InvalidDataException(Tr("O arquivo não tem vídeo."));
        m.Samples = new (long, int)[count]; for (int i = 0; i < count; i++) m.Samples[i].Size = same > 0 ? same : (int)U32(d, sz.From + 12 + i * 4);
        bool wide = Find(d, st.From, st.To, "co64") != null; var co = Need(wide ? "co64" : "stco"); int chunks = (int)U32(d, co.From + 4); var sc = Need("stsc"); int runs = (int)U32(d, sc.From + 4), n = 0;
        for (int c = 0, r = 0; c < chunks && n < count; c++)
        {
            while (r + 1 < runs && U32(d, sc.From + 8 + (r + 1) * 12) <= c + 1) r++; int per = (int)U32(d, sc.From + 12 + r * 12);
            long at = wide ? (long)BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(co.From + 8 + c * 8)) : U32(d, co.From + 8 + c * 4); for (int i = 0; i < per && n < count; i++) { m.Samples[n].At = at; at += m.Samples[n++].Size; }
        }
        if (n < count) throw new InvalidDataException(Tr("O vídeo está incompleto."));
        var tt = Need("stts"); long ticks = 0, frames = 0; for (int i = 0, k = (int)U32(d, tt.From + 4); i < k; i++) { long c = U32(d, tt.From + 8 + i * 8); frames += c; ticks += c * U32(d, tt.From + 12 + i * 8); }
        m.Fps = ticks > 0 && scale > 0 ? Math.Clamp(frames * scale / ticks, .01, 1000) : 30;
        if (Find(d, st.From, st.To, "stss") is { } ss) { m.Keys = new(); for (int i = 0, k = (int)U32(d, ss.From + 4); i < k; i++) m.Keys.Add((int)U32(d, ss.From + 8 + i * 4) - 1); }
        return m;
    }

    static uint U32(byte[] d, int at) => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at)); static int U16(byte[] d, int at) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(at)); static string Tag(byte[] d, int at) => Encoding.Latin1.GetString(d, at, 4);
    static (int From, int To)? Find(byte[] d, int from, int to, string type) { foreach (var (t, a, b) in Boxes(d, from, to)) if (t == type) return (a, b); return null; }
    static IEnumerable<(string Type, int From, int To)> Boxes(byte[] d, int from, int to)
    {
        while (from + 8 <= to) { long size = U32(d, from); if (size < 8 || from + size > to) yield break; yield return (Tag(d, from + 4), from + 8, (int)(from + size)); from += (int)size; }
    }
}

/// <summary>Uma imagem pronta para desenhar. At diz onde ela cai no quadro inteiro, porque as bordas vazias ficam de fora.</summary>
public sealed record Shot(BitmapSource Bmp, Int32Rect At, int W, int H) { public bool Empty => Bmp == null; public long Bytes => Bmp == null ? 0 : 4L * Bmp.PixelWidth * Bmp.PixelHeight; }

/// <summary>De onde vêm as imagens de uma sequência.</summary>
public abstract class Feed : IDisposable
{
    public int Count, W, H; public double Fps = 30; protected bool pre;
    /// <summary>Qualquer quadro, em qualquer ordem e em várias threads. Os outros leem um depois do outro.</summary>
    public virtual bool Free => true;
    /// <summary>Cor direta em BGRA, no tamanho do quadro.</summary>
    protected abstract void Read(int n, byte[] px);
    public virtual void Rest() { }
    public virtual void Dispose() { }
    readonly System.Collections.Concurrent.ConcurrentBag<byte[]> spare = new();

    public virtual Shot Make(int n) { if (!spare.TryTake(out var px)) px = new byte[W * H * 4]; try { Read(n, px); return Pack(px); } finally { if (spare.Count < 6) spare.Add(px); } }

    /// <summary>Descobre se a cor já vem multiplicada pela transparência, como o After grava por padrão. Sem isso, a borda sairia escura.</summary>
    /// <param name="mode">"Straight", "Premul" ou vazio para descobrir.</param>
    public void Alpha(string mode, int tries)
    {
        if (mode is "Straight" or "Premul") { pre = mode == "Premul"; return; } var px = new byte[W * H * 4];
        foreach (int n in new[] { Count / 2, Count / 4, Count * 3 / 4, Count / 8, Count - 1 }.Distinct().Take(tries))
        {
            Read(n, px); int half = 0; bool over = false; var p = MemoryMarshal.Cast<byte, uint>(px);
            foreach (uint c in p) { uint a = c >> 24; if (a is 0 or 255) continue; half++; if ((c & 255) > a + 1 || (c >> 8 & 255) > a + 1 || (c >> 16 & 255) > a + 1) { over = true; break; } }
            if (over) { pre = false; return; } if (half > 100) { pre = true; return; }
        }
    }

    unsafe Shot Pack(byte[] px)
    {
        int left = W, right = -1, top = -1, bottom = -1;
        fixed (byte* b0 = px)
        {
            for (int y = 0; y < H; y++)
            {
                uint* p = (uint*)(b0 + (long)y * W * 4); int l = -1, r = -1;
                for (int x = 0; x < W; x++)
                {
                    uint c = p[x], a = c >> 24; if (a == 0) { p[x] = 0; continue; } if (l < 0) l = x; r = x; if (a == 255) continue;
                    if (pre) { uint cr = c >> 16 & 255, cg = c >> 8 & 255, cb = c & 255; if (cr > a || cg > a || cb > a) p[x] = a << 24 | Math.Min(cr, a) << 16 | Math.Min(cg, a) << 8 | Math.Min(cb, a); continue; }
                    uint rb = (c & 0xFF00FF) * a + 0x800080, g = (c >> 8 & 255) * a + 128; rb = rb + (rb >> 8 & 0xFF00FF) >> 8 & 0xFF00FF; g = g + (g >> 8) >> 8; p[x] = a << 24 | rb | g << 8;
                }
                if (l < 0) continue; if (top < 0) top = y; bottom = y; if (l < left) left = l; if (r > right) right = r;
            }
            if (top < 0) return new(null, default, W, H); int w = right - left + 1, h = bottom - top + 1;
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, (IntPtr)(b0 + ((long)top * W + left) * 4), (int)Math.Min(int.MaxValue, ((long)(h - 1) * W + w) * 4), W * 4); bmp.Freeze(); return new(bmp, new(left, top, w, h), W, H);
        }
    }
    protected static BitmapSource Open(byte[] file)
    {
        var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = new MemoryStream(file); bi.EndInit(); return bi;
    }
}

/// <summary>Arquivos de imagem numerados.</summary>
public sealed class StillFeed : Feed
{
    readonly List<byte[]> files; public StillFeed(List<byte[]> f) { files = f; Count = f.Count; Fps = 30; var one = Make(0); W = one.W; H = one.H; }
    protected override void Read(int n, byte[] px) => throw new NotSupportedException();
    public override Shot Make(int n) { var b = new WriteableBitmap(new FormatConvertedBitmap(Open(files[n]), PixelFormats.Pbgra32, null, 0)); b.Freeze(); return new(b, new(0, 0, b.PixelWidth, b.PixelHeight), b.PixelWidth, b.PixelHeight); }
}

/// <summary>.mov no formato Animation do After (qtrle), PNG ou JPEG. Não depende de nenhum programa.</summary>
public sealed class OwnFeed : Feed
{
    readonly Blob data; readonly MovInfo mov; readonly bool free; readonly bool[] whole; readonly object gate = new(); byte[] state; int at = -1;
    public static bool Can(MovInfo m) => m.Codec == "rle " && m.Depth is (16 or 24 or 32) || m.Codec is "png " or "jpeg";
    public OwnFeed(Blob b, MovInfo m)
    {
        data = b; mov = m; Count = m.Samples.Length; W = m.W; H = m.H; Fps = m.Fps; if (m.Codec != "rle ") { free = true; return; }
        whole = new bool[Count]; Parallel.For(0, Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { var s = m.Samples[i]; whole[i] = s.Size >= 8 && Whole(b.Get(s.At, s.Size)); }); free = whole.All(x => x);
    }
    public override bool Free => free;
    int Bpp => mov.Depth / 8;

    protected override void Read(int n, byte[] px)
    {
        var s = mov.Samples[n];
        if (mov.Codec != "rle ") { var c = new FormatConvertedBitmap(Open(data.Get(s.At, s.Size)), PixelFormats.Bgra32, null, 0); if (c.PixelWidth != W || c.PixelHeight != H) throw new InvalidDataException(Tr("O vídeo está incompleto.")); c.CopyPixels(px, W * 4, 0); return; }
        if (whole[n]) { Unpack(data.Get(s.At, s.Size), px); return; }
        lock (gate) // quadro que só traz o que mudou: monta desde o último inteiro
        {
            state ??= new byte[W * H * 4]; int from = n; while (from > 0 && !whole[from]) from--; if (at < from || at > n) { Array.Clear(state); at = from - 1; }
            while (at < n) { var q = mov.Samples[++at]; if (q.Size >= 8) Unpack(data.Get(q.At, q.Size), state); } Buffer.BlockCopy(state, 0, px, 0, px.Length);
        }
    }

    (int Pos, int First, int Lines) Head(byte[] d)
    {
        int head = d[4] << 8 | d[5]; if ((head & 8) == 0) return (6, 0, H); if (d.Length < 14) return (d.Length, 0, 0);
        return (14, d[6] << 8 | d[7], d[10] << 8 | d[11]);
    }
    /// <summary>O quadro traz todos os pixels, sem depender do anterior?</summary>
    bool Whole(byte[] d)
    {
        var (p, first, lines) = Head(d); if (first != 0 || lines < H) return false; int bpp = Bpp;
        for (int y = 0; y < H; y++)
        {
            if (p >= d.Length || d[p++] != 1) return false; int x = 0;
            while (true) { if (p >= d.Length) return false; int c = (sbyte)d[p++]; if (c == -1) break; if (c == 0) return false; if (c < 0) { x -= c; p += bpp; } else { x += c; p += c * bpp; } }
            if (x < W) return false;
        }
        return true;
    }
    unsafe void Unpack(byte[] d, byte[] px)
    {
        var (p, first, lines) = Head(d); int bpp = Bpp, len = d.Length;
        fixed (byte* s = d) fixed (byte* o0 = px)
        {
            uint Px(int q) => bpp switch { 4 => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(q)), 3 => 0xFF000000u | (uint)d[q] << 16 | (uint)d[q + 1] << 8 | d[q + 2], _ => Five((uint)(d[q] << 8 | d[q + 1])) };
            for (int y = first; y < Math.Min(H, first + lines) && p < len; y++)
            {
                uint* row = (uint*)(o0 + (long)y * W * 4); int skip = s[p++]; if (skip == 0) break; int x = skip - 1;
                while (p < len)
                {
                    int c = (sbyte)s[p++]; if (c == -1) break; if (c == 0) { if (p >= len) break; x += s[p++] - 1; continue; }
                    if (c < 0) { c = -c; if (p + bpp > len) return; uint v = Px(p); p += bpp; int to = Math.Min(W, x + c); for (; x < to; x++) row[x] = v; continue; }
                    if (p + c * bpp > len) return; int n = Math.Min(c, W - x); if (bpp == 4) for (int i = 0; i < n; i++) row[x + i] = BinaryPrimitives.ReverseEndianness(*(uint*)(s + p + i * 4)); else for (int i = 0; i < n; i++) row[x + i] = Px(p + i * bpp); x += Math.Max(0, n); p += c * bpp;
                }
            }
        }
    }
    static uint Five(uint v) { uint r = v >> 10 & 31, g = v >> 5 & 31, b = v & 31; return 0xFF000000u | (r << 3 | r >> 2) << 16 | (g << 3 | g >> 2) << 8 | b << 3 | b >> 2; }
    public override void Dispose() => data.Dispose();
}

/// <summary>Os outros formatos, como ProRes, abertos pelo ffmpeg que estiver no computador. O vMix instala um.</summary>
public sealed class FfmpegFeed : Feed
{
    readonly string exe, file; readonly MovInfo mov; readonly Blob data; readonly object gate = new(); Process proc; Stream pipe; int next = -1; string said = "";
    public override bool Free => false;
    public FfmpegFeed(string ffmpeg, Blob b, MovInfo m, string key) { exe = ffmpeg; data = b; mov = m; file = b.Path(key); Count = m.Samples.Length; W = m.W; H = m.H; Fps = m.Fps; }

    static string found; static bool looked;
    /// <summary>Os testes trocam a busca.</summary>
    internal static Func<string> Look;
    public static string Exe
    {
        get
        {
            if (Look != null) return Look(); if (looked) return found; var all = new List<string> { Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe") };
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }) all.Add(Path.Combine(Environment.GetFolderPath(f), "vMix", "streaming", "ffmpeg6.exe"));
            all.Add(@"C:\ffmpeg\bin\ffmpeg.exe"); foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) if (Path.IsPathFullyQualified(d.Trim())) all.Add(Path.Combine(d.Trim(), "ffmpeg.exe"));
            found = all.FirstOrDefault(File.Exists); looked = found != null; return found;
        }
    }

    void Start(int n)
    {
        Stop(); string F(double v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture); var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = false };
        var a = new List<string> { "-v", "error", "-nostdin", "-noautorotate" }; if (n > 0) a.AddRange(new[] { "-ss", F((n - .3) / Fps) }); a.AddRange(new[] { "-i", file, "-map", "0:v:0", "-an", "-sn", "-dn" });
        // Sem marcação no arquivo, vídeo HD usa a cor 709; o ffmpeg suporia a dos vídeos antigos.
        string color = mov.Matrix is 0 or 2 && H >= 720 ? ":in_color_matrix=bt709" : ""; a.AddRange(new[] { "-vf", $"scale={W}:{H}{color}", "-r", F(Fps), "-f", "rawvideo", "-pix_fmt", "bgra", "pipe:1" }); foreach (var x in a) i.ArgumentList.Add(x);
        said = ""; proc = Process.Start(i); try { proc.PriorityClass = ProcessPriorityClass.AboveNormal; } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null && said.Length < 400) said += e.Data + " "; }; proc.BeginErrorReadLine(); pipe = proc.StandardOutput.BaseStream; next = n;
    }
    void Stop() { var p = proc; proc = null; pipe = null; next = -1; if (p == null) return; try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } p.Dispose(); }

    protected override void Read(int n, byte[] px)
    {
        lock (gate)
        {
            if (pipe == null || n < next || n > next + 12) Start(n);
            while (next <= n)
            {
                int got = 0; while (got < px.Length) { int r = pipe.Read(px, got, px.Length - got); if (r <= 0) break; got += r; }
                if (got == px.Length) { next++; continue; }
                int at = next; Thread.Sleep(20); var why = said.Trim(); Stop(); if (at > 0 && at >= Count - 3) throw new EndOfStreamException(); throw new InvalidDataException(Tr("O ffmpeg não conseguiu ler o vídeo. ") + why);
            }
        }
    }
    public override void Rest() { lock (gate) Stop(); }
    public override void Dispose() { Rest(); data.Dispose(); }
}

/// <summary>
/// Sequência de imagens tocável: arquivos numerados ou um .mov. Decodifica adiante do ponto que está tocando e guarda só o necessário.
/// </summary>
public sealed class Clip
{
    readonly Feed feed; readonly Func<Feed> again; readonly object gate = new(); readonly Dictionary<int, Shot> cache = new(); readonly HashSet<int> busy = new(); readonly Dictionary<int, Shot> held = new();
    int head, workers; double trend = 1; long own, used; readonly int pin, ahead, hands; readonly Func<string> codec; public string Codec => codec();
    const int Behind = 4; const long Mine = 400L << 20; static long total; static readonly List<WeakReference<Clip>> all = new();
    static readonly long Global = Math.Clamp(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 6, 500L << 20, 2L << 30);

    public int Count => feed.Count; public int W => feed.W; public int H => feed.H; public double Fps => feed.Fps; public bool Video { get; }
    /// <summary>Quantas vezes o quadro certo não ficou pronto a tempo.</summary>
    public int Late; public string Problem { get; private set; }

    Clip(Func<Feed> open, bool video, Func<string> name, string alpha)
    {
        again = () => { var f = open(); if (video) f.Alpha(alpha, 1); return f; }; feed = open(); Video = video; codec = name; bool free = feed.Free; if (video) feed.Alpha(alpha, feed is FfmpegFeed ? 2 : 5);
        pin = Math.Min(Count, free ? 8 : 24); ahead = Math.Min(Count - 1, free ? 10 : 24); hands = free ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4) : 1; lock (all) { all.RemoveAll(r => !r.TryGetTarget(out _)); all.Add(new(this)); }
    }
    ~Clip() { Interlocked.Add(ref total, -own); feed?.Dispose(); }

    public static Clip Stills(List<byte[]> files) => new(() => new StillFeed(files), false, () => "", null);
    public static Clip Movie(Func<Blob> open, string key, string alpha)
    {
        string codec = ""; return new(() =>
        {
            var b = open(); try
            {
                var m = MovInfo.Read(b); codec = m.Codec; if (OwnFeed.Can(m)) return new OwnFeed(b, m);
                if (FfmpegFeed.Exe is not { } exe) throw new InvalidDataException(TrF($"O vídeo usa o formato {CodecName(m.Codec)}, e este computador não tem o ffmpeg para abrir. Instale o vMix, coloque o ffmpeg.exe na pasta do Faixa ou exporte o vídeo no formato Animation."));
                return new FfmpegFeed(exe, b, m, key);
            }
            catch (Exception ex) { b.Dispose(); if (ex is ArgumentException or OverflowException or IndexOutOfRangeException) throw new InvalidDataException(Tr("O vídeo está incompleto.")); throw; }
        }, true, () => codec, alpha);
    }
    public static string CodecName(string c) => c switch { "rle " => "Animation", "png " => "PNG", "jpeg" => "JPEG", "ap4h" or "ap4x" => "ProRes 4444", "apcn" or "apch" or "apcs" or "apco" => "ProRes 422", "avc1" => "H.264", "hvc1" or "hev1" => "H.265", "SHQ7" => "SpeedHQ", _ => c.Trim() };

    /// <summary>O quadro n. Se não ficar pronto em wait milissegundos, devolve o mais próximo que houver.</summary>
    public Shot Get(int n, int wait)
    {
        n = Math.Clamp(n, 0, Count - 1); long until = Environment.TickCount64 + wait;
        lock (gate)
        {
            if (n != head) { trend = trend * .7 + Math.Sign(n - head) * .3; head = n; } used = Environment.TickCount64; Kick();
            while (true) { if (cache.TryGetValue(n, out var s)) return s; long left = until - Environment.TickCount64; if (left <= 0) break; Kick(); Monitor.Wait(gate, (int)left); }
            Late++; int best = -1; foreach (int k in cache.Keys) if (best < 0 || Far(k) < Far(best)) best = k; return best < 0 ? null : cache[best];
            int Far(int k) => Math.Min(Math.Abs(k - n), Count - Math.Abs(k - n));
        }
    }
    /// <summary>Um quadro parado, para o título pronto e a prévia. Não tira do lugar quem está tocando.</summary>
    public Shot Still(int n)
    {
        n = Math.Clamp(n, 0, Count - 1); lock (gate) if (cache.TryGetValue(n, out var c) || held.TryGetValue(n, out c)) return c;
        Shot s; try { if (feed.Free) s = feed.Make(n); else { using var f = again(); s = Try(f, n); } } catch (Exception ex) when (Known(ex)) { Problem = ex.Message; s = new(null, default, W, H); }
        lock (gate) { if (held.Count >= 4) held.Remove(held.Keys.First()); held[n] = s; } return s;
    }
    static Shot Try(Feed f, int n) { while (true) try { return f.Make(n); } catch (EndOfStreamException) when (n > 0) { n--; } }
    static bool Known(Exception ex) => ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or ArgumentException or OverflowException or IndexOutOfRangeException or InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception or COMException;

    bool Back => trend < -.4;
    /// <summary>O próximo a decodificar: o pedido, os da frente, os de trás e o começo, que fica sempre pronto para entrar na hora.</summary>
    int Missing()
    {
        int dir = Back ? -1 : 1; for (int i = 0; i <= ahead; i++) if (Lacks(head + dir * i) is >= 0 and var k) return k; for (int i = 1; i <= Behind; i++) if (feed.Free && Lacks(head - dir * i) is >= 0 and var k) return k;
        for (int i = 0; i < pin; i++) if (Lacks(i) is >= 0 and var k) return k; return -1;
        int Lacks(int k) { k = (k % Count + Count) % Count; return cache.ContainsKey(k) || busy.Contains(k) ? -1 : k; }
    }
    void Kick() { while (workers < hands && Missing() is >= 0 and var n) { workers++; busy.Add(n); int m = n; Task.Factory.StartNew(() => Work(m), TaskCreationOptions.LongRunning); } }
    void Work(int n)
    {
        while (n >= 0)
        {
            bool chunk; lock (gate) chunk = !feed.Free && Back;
            for (int k = chunk ? Math.Max(0, n - 15) : n; k <= n; k++) // de trás para a frente, um trecho por vez
            {
                Shot s = null; try { s = feed.Make(k); } catch (EndOfStreamException) { lock (gate) cache.TryGetValue(k - 1, out s); s ??= new(null, default, W, H); } catch (Exception ex) when (Known(ex)) { Problem = ex.Message; s = new(null, default, W, H); }
                lock (gate) { busy.Remove(k); if (cache.TryAdd(k, s)) { own += s.Bytes; Interlocked.Add(ref total, s.Bytes); } Trim(own > Mine || Interlocked.Read(ref total) > Global); Monitor.PulseAll(gate); }
            }
            if (Interlocked.Read(ref total) > Global) Squeeze(); lock (gate) { n = Missing(); if (n < 0) { workers--; if (!feed.Free) Idle(used); } else busy.Add(n); }
        }
    }
    /// <summary>Quem ficou parado solta o programa que lê o vídeo.</summary>
    void Idle(long at) => Task.Delay(6000).ContinueWith(_ => { bool rest; lock (gate) rest = used == at && workers == 0; if (rest) feed.Rest(); });
    void Trim(bool on, bool hard = false)
    {
        if (!on) return; int Far(int k) { int d = ((k - head) % Count + Count) % Count; return Back ? Count - 1 - d : d; }
        foreach (int k in cache.Keys.Where(k => k >= pin && (hard || Far(k) > ahead && Count - Far(k) > Behind)).OrderByDescending(Far).ToList())
        { if (!hard && own <= Mine && Interlocked.Read(ref total) <= Global) return; own -= cache[k].Bytes; Interlocked.Add(ref total, -cache[k].Bytes); cache.Remove(k); }
    }
    /// <summary>Memória cheia: os que não tocam há um tempo ficam só com o começo.</summary>
    void Squeeze()
    {
        List<Clip> l = new(); lock (all) foreach (var r in all) if (r.TryGetTarget(out var c) && c != this) l.Add(c);
        foreach (var c in l) if (Monitor.TryEnter(c.gate)) try { if (Environment.TickCount64 - c.used > 3000) c.Trim(true, true); } finally { Monitor.Exit(c.gate); }
    }
    /// <summary>Todas as imagens em PNG, no tamanho inteiro, para o GTZIP.</summary>
    public byte[][] Files()
    {
        var all = new byte[Count][]; using var f = again(); var o = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8) };
        if (f.Free) Parallel.For(0, Count, o, i => all[i] = Png(f.Make(i)));
        else for (int at = 0; at < Count; at += 16) { var shots = Enumerable.Range(at, Math.Min(16, Count - at)).Select(i => Try(f, i)).ToList(); int from = at; Parallel.For(0, shots.Count, o, i => all[from + i] = Png(shots[i])); }
        return all;
    }
    static byte[] Png(Shot s)
    {
        var px = new byte[s.W * s.H * 4]; if (!s.Empty) s.Bmp.CopyPixels(px, s.W * 4, (s.At.Y * s.W + s.At.X) * 4); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(s.W, s.H, 96, 96, PixelFormats.Pbgra32, null, px, s.W * 4))); using var m = new MemoryStream(); e.Save(m); return m.ToArray();
    }
    internal (int Kept, long Bytes, int Workers) TestState { get { lock (gate) return (cache.Count, own, workers); } }
}
