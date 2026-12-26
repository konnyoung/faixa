using System.IO;
using System.Windows;
using System.Xml.Linq;
using System.Diagnostics;

namespace Faixa;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        Lang.Start(); Lang.Testing = args.Length > 0 && args[0].StartsWith("--");
        if (args.Length == 5 && args[0] == "--amostras") return Samples(args[1], args[2], int.Parse(args[3]), int.Parse(args[4]));
        if (args.Length == 2 && args[0] == "--teste-montagem") return RigTest(args[1]);
        if (args.Length == 1 && args[0] == "--fechar") { using (new LiveEngine()) System.Threading.Thread.Sleep(150); return 0; } // abre e fecha o motor, para repetir muitas vezes
        if (args.Length == 2 && args[0] == "--qr") { MainWindow.QrSamples(args[1]); return 0; }
        if (args.Length == 2 && args[0] == "--letras") { LetterCheck.Compare(args[1]); return 0; }
        if (args.Length == 2 && args[0] is "--teste-painel" or "--teste-editor" or "--teste-desativar" or "--teste-hdmi" or "--teste-sequencia" or "--teste-troca") return RigTest(args[1], args[0]);
        if (args.Length is 3 or 4 && args[0] == "--foto") return Photo(args[1], args[2], args.Length > 3 ? args[3] : null);
        if (args.Length >= 2 && args[0] == "--teste") return SelfTest(args[1], args.Length > 2 ? args[2] : null);
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // leituras em segundo plano voltam para a janela
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show(Tr("Algo deu errado: ") + e.Exception.Message, "Faixa", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        };
        _ = Task.Run(Blob.Sweep); return app.Run(new MainWindow(args.FirstOrDefault(File.Exists)));
    }

    /// <summary>Faixa.exe --amostras saida pasta parte total: confere uma parte dos títulos, para rodar várias em paralelo.</summary>
    static int Samples(string outDir, string samples, int part, int total)
    {
        Directory.CreateDirectory(outDir); ColorStore.File = Path.Combine(outDir, "cores.json"); var log = new List<string>(); int n = 0, same = 0; var tmp = Path.Combine(outDir, $"ida{part}.gtzip");
        foreach (var f in Directory.EnumerateFiles(samples, "*.gtzip", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Where((_, i) => i % total == part))
        {
            n++;
            try
            {
                var a = TitleDoc.Load(f); a.ExportGtzip(tmp, new Renderer(a).Png(null, 0, .1)); var b = TitleDoc.Load(tmp);
                var used = a.Root.Descendants().Attributes("Source").Select(x => x.Value).ToHashSet();
                if (XNode.DeepEquals(a.Root, b.Root) && used.All(u => (a.ImageData(u) ?? new byte[0]).SequenceEqual(b.ImageData(u) ?? new byte[0]))) same++; else log.Add("diferente: " + f);
            }
            catch (Exception ex) { log.Add($"erro: {f}: {ex.Message}"); }
            if (n % 50 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        }
        log.Insert(0, $"{same} de {n}"); File.WriteAllLines(Path.Combine(outDir, $"parte{part}.txt"), log); return n - same;
    }

    /// <summary>Quantos pixels mudam de forma visível entre dois PNGs do mesmo tamanho.</summary>
    public static int Diff(byte[] a, byte[] b, int over = 40)
    {
        byte[] Px(byte[] png) { var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png)), System.Windows.Media.PixelFormats.Pbgra32, null, 0); var x = new byte[f.PixelWidth * f.PixelHeight * 4]; f.CopyPixels(x, f.PixelWidth * 4, 0); return x; }
        byte[] p = Px(a), q = Px(b); int n = 0; for (int i = 0; i < p.Length; i += 4) if (Enumerable.Range(0, 4).Any(c => Math.Abs(p[i + c] - q[i + c]) > over)) n++; return n;
    }

    /// <summary>Quantos pixels de uma área passam no teste.</summary>
    public static int Count(byte[] png, Rect r, Func<System.Windows.Media.Color, bool> ok)
    {
        var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png)), System.Windows.Media.PixelFormats.Bgra32, null, 0); int w = (int)r.Width, h = (int)r.Height, n = 0; var x = new byte[w * h * 4]; f.CopyPixels(new Int32Rect((int)r.X, (int)r.Y, w, h), x, w * 4, 0);
        for (int i = 0; i < x.Length; i += 4) if (ok(System.Windows.Media.Color.FromArgb(x[i + 3], x[i + 2], x[i + 1], x[i]))) n++; return n;
    }

    /// <summary>Primeira e última coluna com tinta em uma faixa horizontal da imagem.</summary>
    public static (int A, int B) InkX(byte[] png, double top, double bottom)
    {
        var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png)), System.Windows.Media.PixelFormats.Pbgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var x = new byte[w * h * 4]; f.CopyPixels(x, w * 4, 0);
        int a = w, b = -1; for (int r = (int)(h * top); r < (int)(h * bottom); r++) for (int c = 0; c < w; c++) if (x[(r * w + c) * 4 + 3] > 60) { a = Math.Min(a, c); b = Math.Max(b, c); } return (a, b);
    }

    /// <summary>Imagem do título parado, com outro texto se for dado: --foto titulo saida.png [texto]</summary>
    static int Photo(string file, string png, string text)
    {
        var t = LiveTitle.Load("foto", file); if (text != null) t.Change(d => { var o = d.AllObjects().First(x => x.Name == "TextBlock"); o.SetAttributeValue("Text", text); Follow.TextChanged(o); });
        File.WriteAllBytes(png, new Renderer(t.Doc).Png(null, 0)); return 0;
    }

    /// <summary>Primeira e última linha com tinta entre duas colunas.</summary>
    public static (int A, int B) InkY(byte[] png)
    {
        var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png)), System.Windows.Media.PixelFormats.Pbgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var x = new byte[w * h * 4]; f.CopyPixels(x, w * 4, 0);
        int a = h, b = -1; for (int r = 0; r < h; r++) for (int c = 0; c < w; c++) if (x[(r * w + c) * 4 + 3] > 60) { a = Math.Min(a, r); b = r; break; } return (a, b);
    }

    static void LiveTest(string dir, Action<string, bool, string> check, List<string> log)
    {
        var file = Path.Combine(dir, "vivo.faixa"); var d = TitleDoc.New(); d.SaveProject(file, new Renderer(d).Png(null, 0, .1));
        string err = null; using var e = new LiveEngine(); e.Error += m => err = m;
        var t = LiveTitle.Load("gc", file); e.Add(t);
        int Alpha(byte[] f, int x, int y) => f == null ? -1 : f[(y * LiveEngine.W + x) * 4 + 3];
        int Ink(byte[] f, int x0, int x1) { int n = 0; for (int y = 862; y < 922; y++) for (int x = x0; x < x1; x++) { int i = (y * LiveEngine.W + x) * 4; if (f[i + 3] > 200 && f[i] < 90) n++; } return n; }
        check("ao vivo começa vazio", e.Grab().All(b => b == 0), "");
        e.Set("gc", "Nome", "Ana"); e.In("gc"); Thread.Sleep(2500); var a = e.Grab();
        check("título entra e fica no ar", t.Phase == "on" && Alpha(a, 500, 900) > 230 && Alpha(a, 1500, 300) == 0, $"alfa={Alpha(a, 500, 900)}");
        int shortEnd = Ink(a, 500, 954);
        e.Set("gc", "Nome", "Maria Aparecida dos Santos Albuquerque de Oliveira"); var b2 = e.Grab(); b2 = e.Grab();
        check("nome longo espremido cabe na caixa", Ink(b2, 700, 954) > 300 && Ink(b2, 956, 978) == 0, $"tinta={Ink(b2, 700, 954)}");
        e.Set("gc", "Nome", "Ana"); e.Grab(); check("nome curto volta ao normal", Ink(e.Grab(), 500, 954) == shortEnd && shortEnd == 0, "");
        try
        {
            e.StartNdi("Faixa Teste", 30); var px = Ndi.ReceiveOne("Faixa Teste", 5, out var w, out var h);
            check("NDI recebido de volta com transparência", px != null && w == 1920 && h == 1080 && Alpha(px, 500, 900) > 230 && Alpha(px, 1500, 300) == 0, px == null ? "nenhum quadro. " + err : $"{w}x{h} alfa dentro={Alpha(px, 500, 900)} fora={Alpha(px, 1500, 300)}");
        }
        catch (Exception ex) { check("NDI recebido de volta com transparência", false, ex.Message); }
        e.StopNdi(); e.Out("gc"); Thread.Sleep(900); e.Grab(); check("título sai e limpa a tela", t.Phase == "off" && e.Grab().All(b => b == 0), "");
        
        // Movimento contínuo de 5 s, medido do outro lado do NDI.
        var slow = Path.Combine(dir, "movimento.faixa"); foreach (var n in new[] { "Painel", "Nome" }) TitleDoc.SetTrack(d.AllObjects().First(o => TitleDoc.Str(o, "Name") == n), "TransitionIn", "Pos", new() { new(0, -300, 0, "Linear"), new(5, 700, 0, "Linear") });
        d.SaveProject(slow, new Renderer(d).Png(null, 0, .1)); e.Add(LiveTitle.Load("mov", slow)); check("painéis novos e antigos usam 60 fps", new Show().NdiFps == 60 && Show.Parse("{\"Fps\":30}").NdiFps == 60, "");
        try
        {
            e.StartNdi("Faixa Ritmo", new Show().NdiFps); int late0 = e.Late; var r = Ndi.Measure("Faixa Ritmo", 3, () => e.In("mov"));
            check("NDI entrega 60 quadros por segundo", r.PerSecond > 58.5 && r.PerSecond < 61.5, $"{r.PerSecond:0.0}/s"); check("movimento muda a cada quadro", r.Changed > 57, $"{r.Changed:0.0} quadros diferentes/s, maior intervalo {r.MaxGapMs:0} ms, atrasados {e.Late - late0}, desenho {e.LastRenderMs:0.0} ms");
        }
        catch (Exception ex) { check("NDI entrega 60 quadros por segundo", false, ex.Message); }
        e.StopNdi(); e.Remove("mov"); e.Grab();
        var fresh = TitleDoc.New(); var kept = new Renderer(fresh, new()); int df = 0; foreach (var at in new[] { .5, 2 }) { kept.Png("TransitionIn", at); df = Math.Max(df, Diff(new Renderer(fresh).Png("TransitionIn", at), kept.Png("TransitionIn", at), 12)); }
        check("sombra guardada fica igual à do editor", df < 200, $"pixels diferentes: {df}");
        check("sem erros no motor", err == null, err ?? "");
    }

    /// <summary>Faixa.exe --teste-montagem saida: vínculos, máscara, chanfro, camadas e o exemplo. Pode rodar junto com --teste.</summary>
    static int RigTest(string outDir, string which = null)
    {
        Directory.CreateDirectory(outDir); ColorStore.File = Path.Combine(outDir, "cores.json"); var log = new List<string>(); int fail = 0;
        if (which != null) System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try { var win = new MainWindow(null); foreach (var x in which == "--teste-hdmi" ? win.HdmiTest(outDir) : which == "--teste-sequencia" ? win.SequenceTest(outDir) : which == "--teste-troca" ? win.SwapTest(outDir) : which == "--teste-desativar" ? win.OffTest(outDir).Concat(win.StackTest(outDir)) : which == "--teste-painel" ? win.Live.NdiTest(outDir).Concat(win.PanelTest(outDir)) : which != null ? win.BlankTest(outDir).Concat(win.LangTest(outDir)).Concat(win.RibbonTest(outDir)).Concat(win.ColorTest(outDir)).Concat(win.FollowTest(outDir)).Concat(win.QrTest(outDir)).Concat(win.NowTest(outDir)).Concat(win.AnchorPairTest(outDir)).Concat(win.FollowScaleTest(outDir)).Concat(win.FollowPoseTest(outDir)).Concat(win.BarTest(outDir)).Concat(win.GraphBarTest(outDir)).Concat(win.SpeedTest(outDir)).Concat(win.RevealTest(outDir)).Concat(win.ImageSwapTest(outDir)).Concat(win.SameTextTest(outDir)).Concat(win.TopTest(outDir)) : win.RigTest(outDir)) { if (!x.Ok) fail++; log.Add($"{(x.Ok ? "OK   " : "FALHA")} {x.Name}"); } }
        catch (Exception ex) { fail++; log.Add("FALHA geral: " + ex); }
        File.WriteAllLines(Path.Combine(outDir, "resultado.txt"), log); return fail;
    }

    /// <summary>Faixa.exe --teste pasta-de-saida [pasta-com-gtzip]</summary>
    static int SelfTest(string outDir, string samples)
    {
        Directory.CreateDirectory(outDir);
        var log = new List<string>(); int fail = 0;
        void Check(string name, bool ok, string extra = "") { if (!ok) fail++; log.Add($"{(ok ? "OK   " : "FALHA")} {name} {extra}"); }
        try
        {
            var d = TitleDoc.New(); var r = new Renderer(d);
            XElement O(TitleDoc x, string n) => x.AllObjects().First(e => TitleDoc.Str(e, "Name") == n);
            O(d, "Nome").SetAttributeValue("Text", "Maria Aparecida dos Santos Albuquerque de Oliveira");
            foreach (var t in new[] { .3, .6, 2 }) File.WriteAllBytes(Path.Combine(outDir, $"inicial_{t * 10:00}.png"), r.Png("TransitionIn", t, .5));
            var (sx, font) = Renderer.Squeeze(O(d, "Nome"));
            Check("espremer reduz só a largura", sx < 1 && sx >= .5 && font == 54, $"escala={sx:0.###}");

            var proj = Path.Combine(outDir, "t.faixa"); d.SaveProject(proj, r.Png(null, 0, .2));
            Check("projeto reabre idêntico", XNode.DeepEquals(d.Root, TitleDoc.Load(proj).Root));
            var gt = Path.Combine(outDir, "t.gtzip"); d.ExportGtzip(gt, r.Png(null, 0, .2));
            var g = TitleDoc.Load(gt);
            Check("gtzip sem dados do editor", !d.BuildExport().ToString().Contains("faixa"));
            Check("gtzip com escala e animações", g.Root.ToString().Contains("Scale=") && TitleDoc.Anims(g.Root, "TransitionIn").Any());
            var xml = Path.Combine(outDir, "t.xml"); d.ExportXml(xml);
            Check("xml avulso reabre", XNode.DeepEquals(TitleDoc.Load(xml).Root, g.Root));

            Check("raiz só com camadas e animações", g.Root.Elements().All(e => e.Name == "Layer" || e.Name == "Storyboard"));
            Check("textos dentro de camada", g.Root.Elements("Layer").Descendants("TextBlock").Count() == 2);
            Check("entrada desacelera", TitleDoc.Anims(g.Root, "TransitionIn").All(a => TitleDoc.Str(a, "Interpolation") == "CubicEasingIn"));
            double[] at = { .1, .25, .5, .75, .9 };
            bool Curve(string n, params double[] v) => at.Select((u, i) => Math.Abs(TitleDoc.Easing(n, u) - v[i])).Max() < .001;
            Check("curvas iguais às medidas no vMix", Curve("CubicEasingIn", .271, .578, .875, .984, .999) && Curve("CubicEasingOut", .001, .016, .125, .422, .729) && Curve("CubicEasingInOut", .004, .063, .5, .938, .996));
            // Compara os pixels: total de cobertura e centro de cada desenho, além da maior diferença isolada.
            byte[] Px(byte[] png)
            {
                var fr = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png)); var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(fr, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var px = new byte[fr.PixelWidth * fr.PixelHeight * 4]; bgra.CopyPixels(px, fr.PixelWidth * 4, 0); return px;
            }
            byte[] p1 = Px(r.Png(null, 0)), p2 = Px(new Renderer(g).Png(null, 0));
            int big = 0, max = 0, x0 = 9999, x1 = -1, y0 = 9999, y1 = -1;
            for (int i = 0; i < p1.Length; i += 4)
            {
                int df = Enumerable.Range(0, 4).Max(c => Math.Abs(p1[i + c] - p2[i + c])); max = Math.Max(max, df);
                if (df > 40) { big++; int x = i / 4 % 1920, y = i / 4 / 1920; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            }
            Check("desenho igual depois de agrupar", big < 200, $"maior diferença={max}, pixels acima de 40={big}, região x {x0}-{x1} y {y0}-{y1}");

            var oldFile = Path.Combine(outDir, "antigo.xml");
            File.WriteAllText(oldFile, "<Composition Width=\"100\" Height=\"100\" xmlns:e=\"urn:faixa-editor\"><Rectangle Name=\"R\" Dimensions=\"10,10,0\"><e:Keyframes><e:Key T=\"0\" X=\"5\" Y=\"0\" Scale=\"1\" Rot=\"0\" Op=\"0\" Ease=\"Linear\"/><e:Key T=\"1\" X=\"0\" Y=\"0\" Scale=\"2\" Rot=\"0\" Op=\"1\" Ease=\"Suave\"/></e:Keyframes></Rectangle></Composition>");
            var od = TitleDoc.Load(oldFile); var oo = od.AllObjects().Single(); var op = TitleDoc.PoseAt(oo, "TransitionIn", .5);
            Check("projeto antigo convertido em trilhas", TitleDoc.Track(oo, "TransitionIn", "Rot").Count == 0 && op.X == 2.5 && op.SX == 1.5 && op.Op == .5);

            if (samples != null)
            {
                int n = 0, same = 0, drawn = 0; var tmp = Path.Combine(outDir, "ida.gtzip");
                foreach (var f in Directory.EnumerateFiles(samples, "*.gtzip", SearchOption.AllDirectories))
                {
                    n++;
                    try
                    {
                        var a = TitleDoc.Load(f); var ra = new Renderer(a);
                        a.ExportGtzip(tmp, ra.Png(null, 0, .1)); drawn++;
                        var b = TitleDoc.Load(tmp);
                        var used = a.Root.Descendants().Attributes("Source").Select(x => x.Value).ToHashSet();
                        if (XNode.DeepEquals(a.Root, b.Root) && used.All(u => (a.ImageData(u) ?? new byte[0]).SequenceEqual(b.ImageData(u) ?? new byte[0]))) same++;
                        else log.Add("diferente: " + f);
                    }
                    catch (Exception ex) { log.Add($"erro: {f}: {ex.Message}"); }
                    if (n % 50 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); }
                }
                Check("abrir, desenhar e regravar", same == n && drawn == n, $"{same} de {n}");
            }
            LiveTest(outDir, (n, ok, x) => Check(n, ok, x), log);
            var win = new MainWindow(null); win.Snapshot(Path.Combine(outDir, "janela.png"));
            log.AddRange(win.LiveUiTest(outDir, Path.Combine(outDir, "aovivo.png")).Select(x => { if (!x.Ok) fail++; return $"{(x.Ok ? "OK   " : "FALHA")} {x.Name}"; }).ToList());
            foreach (var x in win.KeyTest()) { if (!x.Ok) fail++; log.Add($"{(x.Ok ? "OK   " : "FALHA")} {x.Name}"); }
            win.SnapKeys(Path.Combine(outDir, "keyframes.png")); win.SnapAnim(Path.Combine(outDir, "animpronta.png"));
            log.AddRange(win.UiTest().Select(x => { if (!x.Ok) fail++; return $"{(x.Ok ? "OK   " : "FALHA")} {x.Name}"; }));
        }
        catch (Exception ex) { fail++; log.Add("FALHA geral: " + ex); }
        File.WriteAllLines(Path.Combine(outDir, "resultado.txt"), log);
        return fail;
    }
}
