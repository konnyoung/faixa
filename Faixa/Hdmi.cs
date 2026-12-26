using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Faixa;

/// <summary>
/// Saída por monitor, para mesas de corte sem placa própria. Com dois cabos, um leva a imagem em fundo preto e o outro o recorte em tons de cinza;
/// com um cabo, os títulos vão em fundo verde ou azul. Uma thread só entrega os dois, sempre do mesmo quadro.
/// </summary>
public sealed class HdmiOut : IDisposable
{
    public const string Off = "Desligada", Two = "Dois cabos: imagem e recorte", Green = "Um cabo: fundo verde", Blue = "Um cabo: fundo azul";
    public static readonly string[] Modes = { Off, Two, Green, Blue }; const int W = LiveEngine.W, H = LiveEngine.H; public const int MaxShift = 2;

    /// <summary>Imagem e recorte de um mesmo quadro.</summary>
    public sealed class Pair { internal readonly byte[] Fill = new byte[W * H * 4], Key = new byte[W * H * 4]; }
    sealed class Side { public string Id; public bool Key; public ScreenWindow Win; public Pair Shown; public string Failed; public bool Fresh; }

    readonly Side[] sides; readonly Thread thread; readonly ConcurrentBag<Pair> pool = new(); readonly ConcurrentQueue<Pair> next = new(); volatile bool run = true; readonly byte[] pattern;
    /// <summary>Quadros a segurar em um dos cabos: positivo atrasa o recorte, negativo atrasa a imagem.</summary>
    public volatile int Shift; public volatile bool Testing;
    public readonly string Mode; public readonly AutoResetEvent Beat = new(false);
    /// <summary>Varreduras por segundo do monitor que dá o ritmo; zero sem monitor ou fora da faixa de vídeo.</summary>
    public double Rate { get; private set; }
    /// <summary>O que falta, ou vazio se está tudo no ar.</summary>
    public volatile string Missing = ""; public event Action Changed; public event Action<string> Error;

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);

    /// <param name="pattern">Imagem de teste, com a cor já multiplicada pela transparência.</param>
    public HdmiOut(string mode, string fill, string key, int shift, byte[] pattern = null)
    {
        Mode = mode; Shift = shift; this.pattern = pattern; sides = mode == Two ? new[] { new Side { Id = fill }, new Side { Id = key, Key = true } } : new[] { new Side { Id = fill } };
        thread = new Thread(Loop) { IsBackground = true, Name = "Faixa HDMI", Priority = ThreadPriority.Highest };
    }
    public void Start() => thread.Start();
    /// <summary>Manda parar sem esperar: quem chama pode ser o ritmo do ar.</summary>
    public void Stop() => run = false;
    public void Dispose() { run = false; if (thread.IsAlive && Thread.CurrentThread != thread) thread.Join(3000); }

    // ---------- quadros ----------
    internal static readonly byte[] Empty = new byte[W * H * 4];
    internal Pair Take() => pool.TryTake(out var p) ? p : new Pair();
    /// <summary>Entra na fila do monitor, um por varredura. A folga de dois quadros absorve a diferença de ritmo quando quem marca o tempo é o NDI.</summary>
    internal void Push(Pair p) { next.Enqueue(p); while (next.Count > 2 && next.TryDequeue(out var late)) { Dropped++; pool.Add(late); } }
    /// <param name="pre">Quadro com a cor multiplicada pela transparência, como o WPF entrega.</param>
    internal void Compose(byte[] pre, Pair to) => Compose(pre, to.Fill, to.Key, Mode, 0, H);
    internal static void Compose(byte[] pre, byte[] fill, byte[] key, string mode, int y0, int y1)
    {
        uint back = mode == Green ? 0xFF00FF00 : mode == Blue ? 0xFF0000FF : 0xFF000000; bool two = mode == Two;
        Parallel.For(y0, y1, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(pre.AsSpan(y * W * 4, W * 4)); var f = MemoryMarshal.Cast<byte, uint>(fill.AsSpan(y * W * 4, W * 4)); var k = MemoryMarshal.Cast<byte, uint>(key.AsSpan(y * W * 4, W * 4));
            for (int x = 0; x < W; x++)
            {
                uint c = s[x], a = c >> 24; if (two) { f[x] = c | 0xFF000000; k[x] = 0xFF000000 | a * 0x010101; continue; }
                if (a == 0) f[x] = back; else if (a == 255) f[x] = c;
                else { uint n = 255 - a, r = 0xFF000000; for (int b = 0; b < 24; b += 8) r |= Math.Min(255, (c >> b & 255) + ((back >> b & 255) * n + 127) / 255) << b; f[x] = r; }
            }
        });
    }

    // ---------- imagem de teste ----------
    const int BarTop = 700, BarH = 180, BarW = 200, BarStep = 16;
    /// <summary>Degraus de transparência e nomes dos cabos. A barra que anda é desenhada a cada quadro: com os cabos fora de passo, ela ganha uma faixa preta de um lado.</summary>
    public static byte[] Pattern(string mode)
    {
        var v = new DrawingVisual(); using (var dc = v.RenderOpen())
        {
            FormattedText T(string t, double size, Brush b) => new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, b, 1);
            for (int i = 0; i < 5; i++) { dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * (i + 1) / 5.0), 255, 255, 255)), null, new(160 + i * 320, 360, 320, 220)); dc.DrawText(T($"{(i + 1) * 20}%", 44, Brushes.Black), new(180 + i * 320, 500)); }
            dc.DrawText(T(Tr("Faixa: imagem de teste"), 60, Brushes.White), new(160, 170));
        }
        var rt = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); rt.Render(v); var px = new byte[W * H * 4]; rt.CopyPixels(px, W * 4, 0); return px;
    }
    /// <summary>Monta o quadro n da imagem de teste.</summary>
    internal void PatternFrame(Pair p, long n, bool first)
    {
        if (first) Compose(pattern, p); Compose(Empty, p.Fill, p.Key, Mode, BarTop, BarTop + BarH);
        int x = (int)(n * BarStep % (W - BarW)); for (int y = BarTop; y < BarTop + BarH; y++) { p.Fill.AsSpan((y * W + x) * 4, BarW * 4).Fill(255); if (Mode == Two) p.Key.AsSpan((y * W + x) * 4, BarW * 4).Fill(255); }
    }

    // ---------- entrega ----------
    void Loop()
    {
        Screen.SetThreadDpiAwarenessContext(Screen.RealPixels); SetThreadExecutionState(0x80000003); // sem descanso de tela enquanto estiver ligado
        var past = new Pair[MaxShift + 1]; ScreenWindow pace = null; long n = 0, look = 0; Pair[] tests = null; int drawn = 0;
        try
        {
            while (run)
            {
                try
                {
                    ScreenWindow.Pump(); long t = Environment.TickCount64;
                    if (ScreenWindow.Changed || recheck || (t >= look && sides.Any(s => s.Win == null))) { ScreenWindow.Changed = recheck = false; look = t + 1000; Find(); pace = Pick(); }
                    if (pace == null) { while (next.TryDequeue(out var p)) pool.Add(p); Thread.Sleep(15); Beat.Set(); continue; }
                    // O quadro já está copiado nas duas placas desde a volta anterior: os pedidos saem colados, no meio do intervalo entre as varreduras. Perto de uma delas, um cabo poderia mudar antes do outro.
                    long blank = Blank(pace), half = (long)(room / 2 * Stopwatch.Frequency);
                    if (sides.Any(s => s.Fresh))
                    {
                        while (sides.Any(s => s.Fresh && !s.Win.Copied()) && Stopwatch.GetTimestamp() < blank + Stopwatch.Frequency / 20) Thread.SpinWait(50);
                        for (int i = 0; i < 4; i++) { Hold(blank + half); if (Stopwatch.GetTimestamp() <= blank + half * 3 / 2) break; Waited++; blank = Blank(pace); }
                        foreach (var s in sides) if (s.Fresh) { s.Win.Present(); s.Fresh = false; }
                    }
                    Ticks++; Beat.Set();

                    Pair now;
                    if (Testing && pattern != null) { tests ??= Enumerable.Range(0, past.Length + 1).Select(_ => new Pair()).ToArray(); now = tests[n % tests.Length]; PatternFrame(now, n, drawn++ < tests.Length); }
                    else { if (next.TryDequeue(out now)) Fresh++; now ??= tests == null ? past[0] : null; if (tests != null) { tests = null; drawn = 0; Array.Clear(past); Redraw?.Invoke(); } }
                    n++; var old = past[^1]; Array.Copy(past, 0, past, 1, past.Length - 1); past[0] = now;
                    if (old != null && tests == null && Array.IndexOf(past, old) < 0) pool.Add(old);

                    int shift = Shift;
                    foreach (var s in sides)
                    {
                        var f = past[s.Key ? Math.Max(0, shift) : Math.Max(0, -shift)]; s.Fresh = s.Win != null && f != null && (f != s.Shown || tests != null);
                        if (s.Fresh) s.Shown = f;
                    }
                    if (sides.All(s => s.Fresh) && sides.Length > 1) Parallel.Invoke(() => Load(sides[0]), () => Load(sides[1])); else foreach (var s in sides) if (s.Fresh) Load(s);
                    Spy?.Invoke(sides[0].Shown, sides[^1].Shown);
                }
                catch (Exception x) when ((x is AggregateException g ? g.InnerException : x) is InvalidOperationException) { var e = x is AggregateException ? x.InnerException : x; Close(); pace = null; look = Environment.TickCount64 + 1000; Changed?.Invoke(); Error?.Invoke(e.Message); }
            }
        }
        finally { Close(); SetThreadExecutionState(0x80000000); Beat.Set(); }
    }
    /// <summary>Pede ao motor um quadro novo do que está no ar.</summary>
    public Action Redraw;
    static void Load(Side s) => s.Win.Load(s.Key ? s.Shown.Key : s.Shown.Fill);
    void Close() { foreach (var s in sides) { s.Win?.Dispose(); s.Win = null; s.Shown = null; s.Fresh = false; } }

    /// <summary>Fecha a saída de monitores que sumiram ou mudaram e abre a dos que voltaram.</summary>
    void Find()
    {
        var all = Screen.All(); var bad = new List<string>();
        foreach (var s in sides)
        {
            var at = all.FirstOrDefault(m => m.Id == s.Id); if (s.Win != null && s.Win.At != at) { s.Win.Dispose(); s.Win = null; s.Shown = null; s.Fresh = false; }
            if (s.Win != null || at == null) continue;
            try { s.Win = new ScreenWindow(at, W, H); s.Win.Load(Black(s.Key)); s.Win.Present(); s.Failed = null; }
            catch (InvalidOperationException e) { if (s.Failed != e.Message) bad.Add(e.Message); s.Failed = e.Message; }
        }
        Missing = string.Join(", ", sides.Where(s => s.Win == null).Select(s => s.Key ? Tr("falta o monitor do recorte") : Tr("falta o monitor da imagem")));
        Redraw?.Invoke(); Changed?.Invoke(); foreach (var e in bad) Error?.Invoke(e);
    }
    byte[] Black(bool key) { var p = Take(); Compose(Empty, p); pool.Add(p); return key ? p.Key : p.Fill; }

    /// <summary>
    /// Escolhe qual monitor dá o ritmo. Dois monitores varrem em momentos diferentes: a entrega fica no meio do maior intervalo entre as duas varreduras,
    /// e assim os dois mostram sempre o mesmo quadro, sem alternar por causa de um atraso pequeno.
    /// </summary>
    ScreenWindow Pick()
    {
        var on = sides.Where(s => s.Win != null).Select(s => s.Win).ToList(); if (on.Count == 0) { Rate = 0; return null; }
        var p = on[0]; room = on[0].At.Hz > 1 ? 1 / on[0].At.Hz : 1 / 60.0;
        if (on.Count == 2 && on[0].At.Hz > 1)
        {
            double period = room; var gaps = new List<double>();
            for (int i = 0; i < 5; i++) { on[0].WaitBlank(); long a = Stopwatch.GetTimestamp(); on[1].WaitBlank(); gaps.Add(Stopwatch.GetElapsedTime(a).TotalSeconds); }
            (int i0, room) = Pacer(gaps, period); p = on[i0];
        }
        Rate = p.At.Hz is > 20 and < 61 ? p.At.Hz : 0; return p;
    }
    /// <param name="gaps">Tempos da varredura do primeiro até a do segundo.</param>
    internal static (int Who, double Room) Pacer(List<double> gaps, double period) { var g = gaps.OrderBy(x => x).ElementAt(gaps.Count / 2) % period; return g >= period / 2 ? (0, g) : (1, period - g); }
    double room; // do ritmo até a próxima varredura do outro, em segundos
    static void Hold(long until) { long t; while ((t = Stopwatch.GetTimestamp()) < until) if (until - t > Stopwatch.Frequency / 400) Thread.Sleep(1); else Thread.SpinWait(50); }

    // ---------- para o teste ----------
    internal static double FakeHz; internal Action<Pair, Pair> Spy; internal long Ticks, Fresh, Dropped, Waited; volatile bool recheck; internal void Recheck() => recheck = true;
    long fakeAt, lastBlank;
    /// <summary>Espera a próxima varredura e diz quando foi. Se ela acabou de passar, por um atraso pequeno, segue sem perder uma volta.</summary>
    long Blank(ScreenWindow w)
    {
        if (FakeHz > 0) { long step = (long)(Stopwatch.Frequency / FakeHz), t = Stopwatch.GetTimestamp(); if (fakeAt < t - step * 4) fakeAt = t; Hold(fakeAt += step); return fakeAt; }
        long period = w.At.Hz > 1 ? (long)(Stopwatch.Frequency / w.At.Hz) : 0, late = Stopwatch.GetTimestamp() - lastBlank; if (late > period && late < period * 5 / 4) return lastBlank += period;
        if (!w.WaitBlank()) Thread.Sleep(10); return lastBlank = Stopwatch.GetTimestamp();
    }
}
