using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

// ---------- o que é salvo em .faixashow ----------
public class Show
{
    public List<ShowTitle> Titles { get; set; } = new();
    public List<string> Pages { get; set; } = new() { Tr("Página 1") };
    public List<Widget> Widgets { get; set; } = new();
    public string NdiName { get; set; } = "Faixa GC";
    /// <summary>Era "Fps", com padrão 30. O nome novo faz os painéis antigos abrirem em 60.</summary>
    public int NdiFps { get; set; } = 60;
    /// <summary>Textos digitados no painel que diferem do arquivo do título.</summary>
    public Dictionary<string, SavedText> Texts { get; set; } = new();
    public string VmixUrl { get; set; } = "http://127.0.0.1:8088";
    /// <summary>Saída por monitor: um dos modos de HdmiOut e o encaixe de cada cabo.</summary>
    public string Hdmi { get; set; } = HdmiOut.Off;
    public string HdmiFill { get; set; } = "";
    public string HdmiKey { get; set; } = "";
    public int HdmiShift { get; set; }
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    internal static string Snap(object o) => JsonSerializer.Serialize(o);
    public string Json() => JsonSerializer.Serialize(this, Opt);
    public static Show Parse(string s) => JsonSerializer.Deserialize<Show>(s) ?? throw new InvalidDataException(Tr("Painel vazio."));
}
/// <summary>File guarda o texto do arquivo na hora de salvar: se o arquivo mudar depois, ele vence.</summary>
public class SavedText { public string Now { get; set; } public string File { get; set; } }
/// <summary>Um passo da sequência de um botão.</summary>
public class Cmd { public string Do { get; set; } = ""; public string On { get; set; } = ""; public string Value { get; set; } = ""; }
/// <summary>End vale para um .mov: "Segurar", "Repetir" ou vazio, que tira o vídeo do ar quando ele termina.</summary>
public class ShowTitle { public string Name { get; set; } public string Path { get; set; } public string End { get; set; } = ""; }
public class Widget
{
    public string Type { get; set; }
    public string Name { get; set; }
    public string Color { get; set; } = "#FF2A7F86";
    public int Page { get; set; }
    public double X { get; set; } = 20;
    public double Y { get; set; } = 20;
    public double W { get; set; } = 260;
    public double H { get; set; } = 150;
    public string Hotkey { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Campos ligados, no formato "Título/Objeto".</summary>
    public List<string> Links { get; set; } = new();
    /// <summary>Título: nomes dos textos na ordem em que aparecem. Os que não estão aqui vêm depois, na ordem do arquivo.</summary>
    public List<string> Order { get; set; } = new();
    /// <summary>Título: os outros títulos que saem do ar quando este entra.</summary>
    public List<string> Offs { get; set; } = new();
    public string Action { get; set; } = "Alternar";
    public string Text { get; set; } = "";
    public string Mode { get; set; } = "Regressivo";
    public int Seconds { get; set; } = 600;
    public string Format { get; set; } = "mm:ss";
    public string Steps { get; set; } = "1";
    public bool Locked { get; set; }
    /// <summary>Quando o texto digitado vai ao ar: "Digitando", "Enter" (ou ao sair do campo) ou "Segurar" (só no botão Enviar).</summary>
    public string Send { get; set; } = "Enter";
    /// <summary>Teclas das outras ações do controle: ação e tecla.</summary>
    public Dictionary<string, string> Keys { get; set; } = new();
    /// <summary>Lista: "" aberta ou "Suspensa". Texto: "Dividir". Dados: "" uma linha ou "Tudo".</summary>
    public string View { get; set; } = "";
    public List<string> Saved { get; set; } = new();
    public List<Cmd> Script { get; set; } = new();
    public string EndAction { get; set; } = "Nada";
    public bool TwoDigits { get; set; }
    public string File { get; set; } = "";
    public double Every { get; set; } = 1;
    public bool Header { get; set; } = true;
    public bool On { get; set; } = true;
    public int Row { get; set; }
}

public record Field(string Name, string Kind, string Value);

/// <summary>Título carregado no ar. Doc nunca é alterado: cada mudança troca por uma cópia, e quem está desenhando segue com a anterior.</summary>
public class LiveTitle
{
    public string Name, Path; public volatile TitleDoc Doc; public List<Field> Fields;
    public volatile string Phase = "off"; // off, in, on, out
    /// <summary>Troca de dados no ar: 0 nenhuma, 1 saindo o conteúdo antigo (Doc), 2 entrando o novo. Next é o que espera a vez.</summary>
    internal int Swap; internal double SwapAt, SwapLen; internal TitleDoc Next; TitleDoc bare; readonly HashSet<string> touched = new();
    /// <summary>O documento com tudo o que já foi pedido, mesmo o que ainda não apareceu.</summary>
    internal TitleDoc Latest => Next ?? bare ?? Doc;
    internal readonly ConcurrentDictionary<string, BitmapSource> Images = new(); internal double Start, InLen, OutLen; internal bool Moves, Clocks;
    /// <summary>Quando entrou no ar, e quantos segundos depois termina a última sequência ou vídeo da entrada.</summary>
    internal double Since, SeqEnd; internal bool Leaves;

    public static LiveTitle Load(string name, string path, string end = "")
    {
        bool movie = IsMovie(path); var d = movie ? Movie(path, end) : TitleDoc.Load(path); NowText.Write(d.Root, DateTime.Now); Follow.Apply(d.Root);
        var t = new LiveTitle { Name = name, Path = path, Doc = d };
        t.Fields = d.AllObjects().Where(o => o.Name.LocalName is "TextBlock" or "Ticker" or "Image" or "QRCode" && Str(o, "DataFlags") != "Hidden" && !NowText.On(o) && SameText.Source(o) == null)
            .Select(o => new Field(Str(o, "Name"), o.Name == "Image" ? "Imagem" : "Texto", Str(o, "Text"))).ToList();
        t.Take(d);
        t.Leaves = movie && end is not ("Segurar" or "Repetir"); t.SeqEnd = Anims(d.Root, "TransitionIn").Where(a => a.Name == Seq).Select(a => Num(a, "Delay") + Num(a, "Duration", 1) + .05).DefaultIfEmpty(0).Max();
        t.Moves = Anims(d.Root, "Continuous").Any() || Anims(d.Root, "TransitionIn").Any(a => a.Name == SeqLoop) || d.AllObjects().Any(o => o.Name == "Ticker");
        t.Clocks = NowText.In(d.Root).Any();
        new Renderer(d, t.Images).Build(null, 0); // decodifica as imagens antes de ir ao ar
        foreach (var o in d.AllObjects()) d.ClipOf(o)?.Get(0, 5000); // e o começo dos vídeos
        return t;
    }
    void Take(TitleDoc d) { InLen = Renderer.Length(d, "TransitionIn", false); OutLen = Renderer.Length(d, "TransitionOut"); Doc = d; }
    static TitleDoc With(TitleDoc from, Action<TitleDoc> a) { var d = new TitleDoc { Root = new XElement(from.Root), Resources = new(from.Resources) }; a(d); Follow.Apply(d.Root); return d; }
    /// <summary>Muda na hora, inclusive o que estiver esperando a vez.</summary>
    internal void Change(Action<TitleDoc> a) { if (bare != null) bare = With(bare, a); if (Next != null) Next = With(Next, a); Take(With(Doc, a)); }

    /// <summary>Muda um campo. No ar, com a etapa Troca de dados programada, o antigo sai, o conteúdo muda e o novo entra. Mudanças próximas viram uma troca só.</summary>
    internal void Put(string field, Action<TitleDoc> a, double now)
    {
        if (Phase != "on" || !Swaps) { Change(a); return; }
        if (Swap == 2 && Next == null && now - SwapAt < .05) { Change(a); return; } // vários campos do mesmo pedido, quando não há o que esperar sair
        Next = With(Latest, a); touched.Add(field); if (Swap == 0) { Swap = 1; Leave(now); }
    }
    bool Swaps => Doc.Root.Elements("Storyboard").Any(s => IsSwap(Str(s, "Type")) && s.Descendants().Any(a => a.Attribute("Object") != null)) || Doc.AllObjects().Any(o => KeyTimes(o, Swap1).Any() || KeyTimes(o, Swap2).Any() || TextAnim.Of(o, Swap1) != null || TextAnim.Of(o, Swap2) != null);
    void Leave(double now) { bare = Doc; Take(Only(Doc)); SwapAt = now; SwapLen = Renderer.Length(Doc, Swap1); }
    /// <summary>Avança a troca. Uma mudança que chega enquanto o novo entra espera ele terminar.</summary>
    internal void Step(double now)
    {
        while (Swap != 0 && now - SwapAt >= SwapLen)
        {
            if (Swap == 1) { bare = Next; Next = null; Take(Only(bare)); touched.Clear(); Swap = 2; SwapAt = now; SwapLen = Renderer.Length(Doc, Swap2); if (SwapLen > 0) return; }
            else if (Next == null) { Settle(); return; }
            else { Take(bare); Swap = 1; Leave(now); if (SwapLen > 0) return; }
        }
    }
    /// <summary>Encerra a troca no ponto em que estiver, já com o conteúdo final.</summary>
    internal void Settle() { if (Swap == 0) return; var d = Next ?? bare; Swap = 0; Next = bare = null; touched.Clear(); Take(d); }
    /// <summary>Como no vMix, uma etapa com DataName só toca quando aquele campo muda. As outras tocam se algum campo mudado não tiver a sua.</summary>
    TitleDoc Only(TitleDoc d)
    {
        if (!d.Root.Elements("Storyboard").Any(s => IsSwap(Str(s, "Type")) && Str(s, "DataName") != "")) return d;
        var c = new TitleDoc { Root = new XElement(d.Root), Resources = d.Resources };
        foreach (var type in new[] { Swap1, Swap2 })
        {
            string Of(XElement s) { var n = Str(s, "DataName"); int i = n.LastIndexOf('.'); return i < 0 ? n : n[..i]; }
            var all = c.Root.Elements("Storyboard").Where(s => Str(s, "Type") == type).ToList(); var own = all.Select(Of).Where(n => n != "").ToHashSet(); bool rest = touched.Any(f => !own.Contains(f));
            var play = all.Where(s => Of(s) is var n && (n == "" ? rest : touched.Contains(n))).SelectMany(s => s.Descendants("Storyboard.Animations").Elements()).Select(a => new XElement(a)).ToList();
            foreach (var s in all) s.Remove(); if (play.Count > 0) Storyboard(c.Root, type, true).Element("Storyboard.Animations").Add(play);
        }
        return c;
    }
}

/// <summary>
/// Motor ao vivo. Uma thread marca o ritmo, guarda o estado e entrega os quadros em ordem; outras desenham vários quadros ao mesmo tempo.
/// Cada quadro sai Delay quadros depois de pedido, o que dá folga para o desenho sem perder o ritmo.
/// </summary>
public sealed class LiveEngine : IDisposable
{
    public const int W = 1920, H = 1080, MonW = 640, MonH = 360; const int Delay = 3;
    const double FallbackFade = .3; // saída de títulos sem animação de saída
    record Part(TitleDoc Doc, ConcurrentDictionary<string, BitmapSource> Images, string Type, double S, double Opacity, double? Air = null, double? Clock = null);
    sealed class Frame
    {
        public readonly byte[] Px = GC.AllocateArray<byte>(W * H * 4, pinned: true), Mon = new byte[MonW * MonH * 4];
        public readonly ManualResetEventSlim Done = new(true); public long Tick; public List<Part> Parts; public List<Action<byte[]>> Taps; public bool Ok; public double Cost;
        public HdmiOut To; public HdmiOut.Pair Out;
    }

    readonly ConcurrentQueue<Action> queue = new(); readonly BlockingCollection<Action<RenderTargetBitmap, byte[]>> jobs = new();
    readonly List<LiveTitle> titles = new(); List<Action<byte[]>> taps = new(); double now; // só a thread do ritmo
    readonly Thread thread; readonly List<Thread> painters = new(); volatile bool run = true;
    Ndi.Sender ndi; volatile HdmiOut hdmi; int fps = 60; int monitorBusy; volatile bool monitorLate;

    /// <summary>Eventos chegam nas threads do motor.</summary>
    public event Action<BitmapSource> Program, Cue; public event Action StateChanged; public event Action<string> Error;
    /// <summary>Late conta os quadros que não ficaram prontos a tempo.</summary>
    public volatile int Connections, Late; public volatile bool NdiOn; public double LastRenderMs;

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    public LiveEngine()
    {
        for (int i = 0; i < Math.Clamp(Environment.ProcessorCount / 3, 2, 5); i++)
        { var p = new Thread(Paint) { IsBackground = true, Name = "Faixa desenho " + i, Priority = ThreadPriority.AboveNormal }; p.SetApartmentState(ApartmentState.STA); p.Start(); painters.Add(p); }
        thread = new Thread(Loop) { IsBackground = true, Name = "Faixa ao vivo", Priority = ThreadPriority.AboveNormal }; thread.Start();
    }
    void Post(Action a) => queue.Enqueue(a);
    LiveTitle Find(string n) => titles.FirstOrDefault(t => t.Name == n);

    public void Add(LiveTitle t) => Post(() =>
    {
        int i = titles.FindIndex(x => x.Name == t.Name);
        if (i < 0) { titles.Add(t); return; }
        // Recarregar no ar não repete a entrada.
        if (titles[i].Phase is "in" or "on") { t.Phase = "on"; t.Start = now; t.Since = titles[i].Since; }
        titles[i] = t; StateChanged?.Invoke();
    });
    public void Remove(string n) => Post(() => titles.RemoveAll(t => t.Name == n));
    public void Clear() => Post(titles.Clear);
    /// <summary>Ordem de desenho, do fundo para a frente. Vale na hora, mesmo com títulos no ar.</summary>
    public void Order(List<string> names) => Post(() => { var l = titles.OrderBy(t => names.IndexOf(t.Name) is var i and >= 0 ? i : int.MaxValue).ToList(); titles.Clear(); titles.AddRange(l); });
    /// <param name="offs">Títulos que saem do ar no mesmo instante, se este de fato entrar.</param>
    public void In(string n, IReadOnlyCollection<string> offs = null) => Post(() => { if (Find(n) is { } t) GoIn(t, offs); });
    public void Out(string n) => Post(() => { if (Find(n) is { } t) GoOut(t); });
    public void Toggle(string n, IReadOnlyCollection<string> offs = null) => Post(() => { var t = Find(n); if (t == null) return; if (t.Phase is "in" or "on") GoOut(t); else GoIn(t, offs); });
    public void OutAll() => Post(() => { foreach (var t in titles) GoOut(t); });
    void GoIn(LiveTitle t, IReadOnlyCollection<string> offs = null) { if (t.Phase is "in" or "on") return; if (offs != null) foreach (var o in titles) if (o != t && offs.Contains(o.Name)) GoOut(o); t.Phase = "in"; t.Start = t.Since = now; StateChanged?.Invoke(); }
    void GoOut(LiveTitle t) { if (t.Phase is "off" or "out") return; t.Settle(); t.Phase = "out"; t.Start = now; StateChanged?.Invoke(); }

    static XElement Obj(TitleDoc d, string o) => d.AllObjects().FirstOrDefault(x => Str(x, "Name") == o);
    /// <param name="cut">Troca na hora, sem a animação de troca: digitação ao vivo, cronômetro, relógio.</param>
    public void Set(string title, string obj, string value, bool cut = false) => Post(() =>
    {
        if (Find(title) is not { } t || Obj(t.Latest, obj) is not { } o || Str(o, "Text") == value) return;
        void Write(TitleDoc d) { var x = Obj(d, obj); x.SetAttributeValue("Text", value); Follow.TextChanged(x); }
        if (cut) t.Change(Write); else t.Put(obj, Write, now);
    });
    public void SetImage(string title, string obj, string file) => Post(() =>
    {
        if (Find(title) is not { } t || Obj(t.Doc, obj) == null) return;
        t.Put(obj, d => { var p = Prop(Obj(d, obj), "Bitmap", true); p.RemoveAll(); p.Add(new XElement("Bitmap", new XAttribute("Source", d.AddImage(file)))); }, now);
    });
    public void SetCue(string n) => Post(() =>
    {
        cued = n; if (Find(n) is not { } t) return; var part = new Part(t.Latest, t.Images, null, 0, 1); long id = ++cueAsked;
        jobs.Add((_, _) => { var rt = new RenderTargetBitmap(MonW, MonH, 96, 96, PixelFormats.Pbgra32); rt.Render(Fit(part, MonW, MonH, false)); rt.Freeze(); lock (cueLock) { if (id < cueShown) return; cueShown = id; Cue?.Invoke(rt); } });
    });
    string cued; // título na prévia: o relógio dele também anda
    long cueAsked, cueShown; readonly object cueLock = new(); // vários desenhistas: um desenho antigo não cobre um mais novo

    public void StartNdi(string name, int rate) => Post(() =>
    {
        ndi?.Dispose(); ndi = null; NdiOn = false; fps = rate;
        ndi = new Ndi.Sender(name); NdiOn = true; StateChanged?.Invoke();
    });
    public void StopNdi() => Post(() => { ndi?.Dispose(); ndi = null; NdiOn = false; Connections = 0; StateChanged?.Invoke(); });
    public bool HdmiOn => hdmi != null; public string HdmiMissing => hdmi?.Missing ?? "";
    /// <param name="pattern">Imagem de teste, feita por quem chama.</param>
    public void StartHdmi(string mode, string fill, string key, int shift, byte[] pattern) => Post(() =>
    {
        hdmi?.Stop(); var h = new HdmiOut(mode, fill, key, shift, pattern) { Redraw = () => Post(() => { }) };
        h.Changed += () => StateChanged?.Invoke(); h.Error += m => Error?.Invoke(m); hdmi = h; h.Start(); StateChanged?.Invoke();
    });
    public void StopHdmi() => Post(() => { hdmi?.Stop(); hdmi = null; StateChanged?.Invoke(); });
    internal HdmiOut TestHdmi => hdmi;
    public void HdmiShift(int n) { if (hdmi is { } h) h.Shift = n; }
    public void HdmiTest(bool on) { if (hdmi is { } h) h.Testing = on; }
    /// <summary>Cópia do quadro que reflete tudo o que foi pedido até aqui, com cor sem pré-multiplicar, como vai para o NDI.</summary>
    public byte[] Grab() { byte[] r = null; using var e = new ManualResetEventSlim(); Post(() => taps.Add(px => { r = (byte[])px.Clone(); e.Set(); })); e.Wait(5000); return r; }

    // ---------- ritmo ----------
    void Loop()
    {
        var pending = new Queue<Frame>(); var pool = new Stack<Frame>(); var cur = new Frame(); var sw = Stopwatch.StartNew(); long tick = 0; bool dirty = true;
        timeBeginPeriod(1);
        try
        {
            while (run)
            {
                try
                {
                    // Sem NDI, quem marca o ritmo é o monitor: um quadro para cada varredura, sem repetir nem pular.
                    double lead = ndi == null ? hdmi?.Rate ?? 0 : 0, rate = lead > 0 ? lead : fps;
                    while (queue.TryDequeue(out var a)) { dirty = true; a(); }
                    var hour = DateTime.Now.AddSeconds(Delay / rate); // a hora de quando o quadro vai sair
                    foreach (var t in titles) if (t.Clocks && (t.Phase != "off" || t.Name == cued) && NowText.Stale(t.Doc.Root, hour)) { t.Change(d => NowText.Write(d.Root, hour)); if (t.Phase != "off") dirty = true; if (t.Name == cued) SetCue(cued); }
                    if (dirty || titles.Any(t => t.Phase is "in" or "out" || (t.Phase == "on" && (t.Moves || t.Swap != 0 || now - t.Since < t.SeqEnd + .1))))
                    {
                        dirty = false; var f = pool.Count > 0 ? pool.Pop() : new Frame(); f.Tick = tick; f.Parts = Step(); f.Taps = taps; taps = new(); f.Ok = false; f.To = hdmi; f.Done.Reset();
                        pending.Enqueue(f); jobs.Add((rt, pre) => Draw(f, rt, pre));
                    }
                    while (pending.Count > 0 && pending.Peek().Tick <= tick - Delay)
                    {
                        var f = pending.Dequeue(); if (!f.Done.IsSet) { Late++; f.Done.Wait(); }
                        if (f.Out != null) { if (f.Ok && f.To == hdmi) f.To.Push(f.Out); f.Out = null; } f.To = null;
                        if (f.Ok) { pool.Push(cur); cur = f; LastRenderMs = f.Cost; Monitor(cur); } else pool.Push(f);
                        foreach (var tap in f.Taps) tap(cur.Px);
                    }
                    if (monitorLate) Monitor(cur);
                    tick++; now += 1.0 / rate;
                    if (ndi != null)
                    {
                        ndi.Send(Marshal.UnsafeAddrOfPinnedArrayElement(cur.Px, 0), W, H, fps); // o NDI espera a hora certa
                        if (tick % fps == 0) { int c = ndi.Connections; if (c != Connections) { Connections = c; StateChanged?.Invoke(); } }
                    }
                    else if (lead > 0) hdmi?.Beat.WaitOne(100);
                    else { double wait = now - sw.Elapsed.TotalSeconds; if (wait > .001) Thread.Sleep((int)(wait * 1000)); }
                    // Passo fixo por quadro deixa o movimento uniforme. O relógio real só corrige o desvio.
                    double real = sw.Elapsed.TotalSeconds, off = real - now; now = Math.Abs(off) > .1 ? real : now + off * .01;
                }
                catch (Exception ex) { Error?.Invoke(ex.Message); Thread.Sleep(50); }
            }
        }
        finally { ndi?.Dispose(); hdmi?.Dispose(); timeEndPeriod(1); jobs.CompleteAdding(); }
    }

    /// <summary>Avança as etapas de cada título e devolve o que desenhar neste instante.</summary>
    List<Part> Step()
    {
        var parts = new List<Part>();
        foreach (var t in titles)
        {
            if (t.Leaves && t.Phase is ("in" or "on") && now - t.Since >= t.SeqEnd) GoOut(t); double s = now - t.Start;
            if (t.Phase == "in" && s >= t.InLen) { t.Phase = "on"; StateChanged?.Invoke(); }
            if (t.Phase == "out" && s >= (t.OutLen > 0 ? t.OutLen : FallbackFade)) { t.Phase = "off"; StateChanged?.Invoke(); }
            if (t.Phase == "off") continue; if (t.Phase == "on") t.Step(now);
            if (t.Swap != 0) { parts.Add(new(t.Doc, t.Images, t.Swap == 1 ? Swap1 : Swap2, now - t.SwapAt, 1, now - t.Since, s)); continue; }
            string type = t.Phase switch { "in" => "TransitionIn", "out" => t.OutLen > 0 ? "TransitionOut" : null, _ => t.Moves ? "Continuous" : null };
            parts.Add(new(t.Doc, t.Images, type, s, t.Phase == "out" && t.OutLen <= 0 ? Math.Clamp(1 - s / FallbackFade, 0, 1) : 1, now - t.Since));
        }
        return parts;
    }

    // ---------- desenho ----------
    void Paint()
    {
        var rt = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); var pre = new byte[W * H * 4];
        foreach (var job in jobs.GetConsumingEnumerable())
        {
            try { job(rt, pre); } catch (Exception ex) { Error?.Invoke(ex.Message); }
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background); // libera recursos internos do WPF
        }
        Dispatcher.CurrentDispatcher.InvokeShutdown();
    }

    static ContainerVisual Fit(Part p, double w, double h, bool live = true)
    {
        double dw = Num(p.Doc.Root, "Width", W), dh = Num(p.Doc.Root, "Height", H), k = Math.Min(w / dw, h / dh);
        var v = new ContainerVisual { Opacity = p.Opacity, Transform = new MatrixTransform(k, 0, 0, k, (w - dw * k) / 2, (h - dh * k) / 2) };
        v.Children.Add(new Renderer(p.Doc, p.Images) { Clock = live ? p.Clock ?? p.S : null, Air = live ? p.Air : null, Patience = live ? 45 : 5000, Fast = live }.Build(p.Type, p.S)); return v;
    }

    static void Draw(Frame f, RenderTargetBitmap rt, byte[] pre)
    {
        try
        {
            long t0 = Stopwatch.GetTimestamp();
            if (f.Parts.Count == 0) { Array.Clear(f.Px); Array.Clear(f.Mon); if (f.To != null) f.To.Compose(HdmiOut.Empty, f.Out = f.To.Take()); }
            else
            {
                Mixer.Mine.Draw(f.Parts.Select(p => Fit(p, W, H)), rt, pre, W, H); Unpremultiply(pre, f.Px); if (f.To != null) f.To.Compose(pre, f.Out = f.To.Take());
                var from = MemoryMarshal.Cast<byte, uint>(pre); var to = MemoryMarshal.Cast<byte, uint>(f.Mon.AsSpan()); const int k = W / MonW;
                for (int y = 0; y < MonH; y++) for (int x = 0; x < MonW; x++) to[y * MonW + x] = from[y * k * W + x * k];
            }
            f.Cost = Stopwatch.GetElapsedTime(t0).TotalMilliseconds; f.Ok = true;
        }
        finally { f.Done.Set(); }
    }

    /// <summary>O WPF entrega cor multiplicada pela transparência; o NDI espera cor pura.</summary>
    static void Unpremultiply(byte[] pre, byte[] straight) => Parallel.For(0, H, y =>
    {
        for (int i = y * W * 4, e = i + W * 4; i < e; i += 4)
        {
            int a = pre[i + 3];
            if (a == 0) { straight[i] = straight[i + 1] = straight[i + 2] = straight[i + 3] = 0; continue; }
            if (a == 255) { straight[i] = pre[i]; straight[i + 1] = pre[i + 1]; straight[i + 2] = pre[i + 2]; }
            else for (int c = 0; c < 3; c++) straight[i + c] = (byte)Math.Min(255, (pre[i + c] * 255 + a / 2) / a);
            straight[i + 3] = (byte)a;
        }
    });

    /// <summary>Se a janela ainda não mostrou o quadro anterior, tenta de novo no próximo, para o monitor nunca parar em imagem velha.</summary>
    void Monitor(Frame f)
    {
        if (Program == null) return;
        if (Interlocked.CompareExchange(ref monitorBusy, 1, 0) != 0) { monitorLate = true; return; }
        monitorLate = false; var b = BitmapSource.Create(MonW, MonH, 96, 96, PixelFormats.Pbgra32, null, f.Mon, MonW * 4); b.Freeze(); Program.Invoke(b);
    }
    public void MonitorShown() => Interlocked.Exchange(ref monitorBusy, 0);

    public void Dispose() { run = false; if (Thread.CurrentThread != thread) thread.Join(3000);
        var sw = Stopwatch.StartNew(); foreach (var p in painters) if (p != Thread.CurrentThread) p.Join((int)Math.Max(1, 2000 - sw.ElapsedMilliseconds)); // sair com uma delas se desmontando derruba o programa
    }
}