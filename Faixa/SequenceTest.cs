using System.Buffers.Binary;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Sequências de imagens e .mov. Os números esperados saíram do motor do próprio GT, medido quadro a quadro.</summary>
public partial class MainWindow
{
    /// <summary>Escreve um .mov no formato Animation. Quadros com partial trazem só a faixa que mudou.</summary>
    static void WriteMov(string file, int w, int h, int fps, IReadOnlyList<Func<int, int, uint>> frames, Func<int, bool> partial = null, string codec = "rle ")
    {
        byte[] U(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; } byte[] S(int v) => new[] { (byte)(v >> 8), (byte)v }; byte[] Z(int n) => new byte[n];
        byte[] Cat(params byte[][] p) => p.SelectMany(x => x).ToArray(); byte[] Box(string t, params byte[][] p) { var c = Cat(p); return Cat(U((uint)c.Length + 8), System.Text.Encoding.Latin1.GetBytes(t), c); }
        byte[] Frame(int n)
        {
            bool part = partial?.Invoke(n) == true; int y0 = part ? h / 2 : 0, lines = part ? h / 4 : h; var m = new MemoryStream(); m.Write(Z(4)); m.Write(part ? Cat(S(8), S(y0), S(0), S(lines), S(0)) : S(0));
            for (int y = y0; y < y0 + lines; y++)
            {
                int x = 0; m.WriteByte(1);
                while (x < w)
                {
                    int run = 1; uint v = frames[n](x, y); while (x + run < w && run < 127 && frames[n](x + run, y) == v) run++;
                    if (run > 1) { m.WriteByte((byte)(sbyte)-run); m.Write(U(v)); x += run; } else { int k = 1; while (x + k < w && k < 20 && frames[n](x + k, y) != frames[n](x + k - 1, y)) k++; m.WriteByte((byte)k); for (int i = 0; i < k; i++) m.Write(U(frames[n](x + i, y))); x += k; }
                }
                m.WriteByte(255);
            }
            m.WriteByte(0); var b = m.ToArray(); BinaryPrimitives.WriteUInt32BigEndian(b, (uint)b.Length); return b;
        }
        var data = Enumerable.Range(0, frames.Count).Select(Frame).ToList(); var head = Box("ftyp", System.Text.Encoding.Latin1.GetBytes("qt  "), Z(4)); uint at = (uint)head.Length + 8, count = (uint)data.Count;
        var entry = Box(codec, Z(6), S(1), Z(16), S(w), S(h), U(72 << 16), U(72 << 16), U(0), S(1), Z(32), S(32), S(0xFFFF));
        var stbl = Box("stbl", Box("stsd", U(0), U(1), entry), Box("stts", U(0), U(1), U(count), U(1)), Box("stsc", U(0), U(1), U(1), U(count), U(1)), Box("stsz", U(0), U(0), U(count), data.SelectMany(d => U((uint)d.Length)).ToArray()), Box("stco", U(0), U(1), U(at)));
        var trak = Box("trak", Box("mdia", Box("mdhd", U(0), U(0), U(0), U((uint)fps), U(count), U(0)), Box("hdlr", U(0), U(0), System.Text.Encoding.Latin1.GetBytes("vide"), Z(12)), Box("minf", stbl)));
        File.WriteAllBytes(file, Cat(head, Box("mdat", data.ToArray()), Box("moov", trak)));
    }

    public IEnumerable<(string Name, bool Ok)> SequenceTest(string dir)
    {
        const string In = "TransitionIn", Out = "TransitionOut", On = "Continuous"; dir = Path.GetFullPath(dir); var sd = Path.Combine(dir, "seq"); Directory.CreateDirectory(sd); bool Is(double a, double b, double tol = .011) => Math.Abs(a - b) <= tol;
        void Gray(string f, int v, int w = 100, int h = 100) { var px = Enumerable.Repeat(0xFF000000u | (uint)v << 16 | (uint)v << 8 | (uint)v, w * h).ToArray(); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4))); using var s = File.Create(Path.Combine(sd, f)); e.Save(s); }
        bool Until(Func<bool> f, double max = 5) { var end = DateTime.Now.AddSeconds(max); while (!f() && DateTime.Now < end) { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } return f(); }
        uint At(byte[] png, int x, int y) { var b = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(png)), PixelFormats.Bgra32, null, 0); var p = new uint[1]; b.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0); return p[0]; }
        int Shade(string board, double t, int x = 960, int y = 540) => (int)(At(ren.Png(board, t), x, y) & 255);

        // ---- quais arquivos entram, conferido com o GT
        for (int i = 1; i <= 10; i++) Gray($"f{i}.png", i * 20); foreach (int i in new[] { 3, 4, 5, 7, 8 }) Gray($"a{i:00}.png", 90, 8, 8); foreach (int i in new[] { 98, 99, 100, 101 }) Gray($"n{i}.png", 90, 8, 8); foreach (var f in new[] { "z08", "z09", "z010", "z011", "y08", "y09", "y10", "y11", "c1 x", "c2 x", "so" }) Gray(f + ".png", 90, 8, 8);
        int R(string f) => TitleDoc.Run(Path.Combine(sd, f + ".png")).Count; yield return ("acha os arquivos numerados como o GT", R("f1") == 10 && R("f3") == 8 && R("f10") == 1 && R("a03") == 3 && R("a07") == 2 && R("n98") == 4 && R("z08") == 2 && R("z09") == 1 && R("y08") == 4 && R("c1 x") == 1 && R("so") == 1);

        // ---- pôr no título
        SetDoc(TitleDoc.Blank(), null); Mode(false); SnapWindow(Path.Combine(dir, "inicio.png")); tabs.SelectedIndex = 0; string first = Path.Combine(sd, "f1.png"); imageFrom = () => first; askRun = r => false; AddObject("Image"); yield return ("respondendo não, entra só a imagem escolhida", doc.ClipOf(sel) == null && doc.Resources[^1].Parts.Count == 1 && !Anims(doc.Root, In).Any());
        int asked = 0; askRun = r => { asked = r.Count; return true; }; SetDoc(TitleDoc.Blank(), null); AddObject("Image"); var img = sel; XElement A() => AnimsOf(sel, storyboard).FirstOrDefault(IsSeq); yield return ("respondendo sim, entram as dez e a animação que as toca", asked == 10 && doc.ClipOf(sel)?.Count == 10 && A()?.Name == Seq && Is(Num(A(), "Duration"), .3) && status.Text.Contains("10"));
        Undo(); bool empty = !doc.AllObjects().Any(); Redo(); Select(doc.AllObjects().Single()); yield return ("um desfazer tira tudo", empty && doc.ClipOf(sel)?.Count == 10);

        // ---- a mesma imagem que o GT, no mesmo quadro
        Edit(() => { A().SetAttributeValue("Delay", "0.05"); A().SetAttributeValue("Duration", "0.25"); }); int[] Walk(string b, int n = 12) => Enumerable.Range(0, n).Select(k => FrameAt(sel, b, 2 * k / 60.0, null, 10).N).ToArray();
        yield return ("ImageSequence passa as imagens no mesmo compasso do GT", Walk(In).SequenceEqual(new[] { 0, 0, 1, 2, 3, 4, 5, 7, 8, 9, 9, 9 })); A().SetAttributeValue("Reverse", "True"); var back = new[] { 9, 9, 8, 7, 6, 5, 4, 2, 1, 0, 0, 0 }; yield return ("de trás para a frente também", Walk(In).SequenceEqual(back)); A().SetAttributeValue("Reverse", null);
        var go = new XElement(A()); Storyboard(doc.Root, Out, true).Element("Storyboard.Animations").Add(go); yield return ("na saída, volta do fim para o começo, como no GT", Walk(Out).SequenceEqual(back)); go.Remove();
        yield return ("cada imagem aparece de fato no desenho", Shade(In, 0) == 20 && Shade(In, .05 + .25 * 4 / 9) == 100 && Shade(In, 1) == 200); yield return ("pronto, fica a última imagem", Shade(null, 0) == 200 && Shade(Out, .1) == 200);
        A().SetAttributeValue("Interpolation", "CubicEasingIn"); yield return ("a curva muda o compasso", FrameAt(sel, In, .05 + .125, null, 10).N == 8); A().SetAttributeValue("Interpolation", null);
        BitmapOf(sel).SetAttributeValue("PositionMode", "Once"); bool once = FrameAt(sel, In, .05 + 4 / 60.0, null, 10).N == 4 && FrameAt(sel, In, 5, null, 10).N == 9; BitmapOf(sel).SetAttributeValue("PositionMode", "Looped"); yield return ("ritmo de 60 por segundo, uma vez ou repetindo", once && FrameAt(sel, In, .05 + 13 / 60.0, null, 10).N == 3); BitmapOf(sel).SetAttributeValue("PositionMode", null);
        A().SetAttributeValue(Before, "Hidden"); A().SetAttributeValue(After, "Hidden"); yield return ("pode ficar escondida antes e depois", At(ren.Png(In, .02), 960, 540) == 0 && Shade(In, .06) == 20 && Shade(In, .3) == 200 && At(ren.Png(In, .5), 960, 540) == 0); A().SetAttributeValue(Before, null); A().SetAttributeValue(After, null);
        SetTrack(sel, In, "Pos", new() { new(0, -200, 0, "Linear"), new(.4, 0, 0, "Linear") }); yield return ("toca junto com keyframes do mesmo objeto", Shade(In, .4) == 200 && Shade(In, 0, 760) == 20 && At(ren.Png(In, 0), 1005, 540) == 0);
        var gx = doc.BuildExport(); yield return ("e os keyframes não apagam a sequência no GTZIP", Anims(gx, In).Any(a => a.Name == Seq && Is(Num(a, "Delay"), .05) && Is(Num(a, "Duration"), .25)) && Anims(gx, In).Any(a => a.Name == "Fly")); SetTrack(sel, In, "Pos", new());

        // ---- linha do tempo e ajustes
        tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; SnapWindow(Path.Combine(dir, "inicio.png")); Select(sel); Seek(0); UpdateLayout(); int tr = line.TestRows(sel); yield return ($"a barra da sequência se arrasta na linha do tempo {tr} {line.ActualWidth} {A()}", line.TestBar(sel, "Bar0", A(), 0, .4) && Is(Num(A(), "Delay"), .45) && Is(Num(A(), "Duration"), .25)); yield return ($"puxar a ponta muda a duração {A()}", line.TestBar(sel, "Bar0", A(), 1, .5) && Is(Num(A(), "Duration"), .75));
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        animSel = A(); BuildProps(); SnapWindow(Path.Combine(dir, "sequencia.png")); var tab = tabBody[Tr("Animações")]; var rev = All<System.Windows.Controls.CheckBox>(tab).First(c => c.Content as string == Tr("De trás para a frente")); rev.IsChecked = true; rev.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); yield return ("os ajustes da sequência aparecem e funcionam", Str(A(), "Reverse") == "True"); Undo(); Select(doc.AllObjects().Single());
        PickAnim(sel, A(), "Fade"); yield return ("outra animação pronta soma à sequência", AnimsOf(sel, In).Count() == 2 && A() != null); Undo(); Select(doc.AllObjects().Single());
        PickAnim(sel, A(), SeqLoop); yield return ("ImageSequenceLoop vai para a etapa contínua", storyboard == On && A()?.Name == SeqLoop && Is(Num(A(), "Speed"), .5) && status.Text != ""); SnapWindow(Path.Combine(dir, "sequencia-loop.png"));
        foreach (var a in AnimsOf(sel, In).ToList()) a.Remove(); A().SetAttributeValue("Speed", "1"); yield return ("com velocidade 1, uma imagem por quadro, recomeçando no fim", Enumerable.Range(0, 25).All(k => FrameAt(sel, On, k / 60.0, null, 10).N == k % 10)); A().SetAttributeValue("Speed", "0.5"); yield return ("com 0,5, metade", Enumerable.Range(0, 25).All(k => FrameAt(sel, On, k / 60.0, null, 10).N == k / 2 % 10));
        yield return ("no ar, a repetição não recomeça ao sair", FrameAt(sel, Out, .1, 7.1, 10).N == FrameAt(sel, On, 7.1, 7.1, 10).N);

        // ---- arquivos
        var file = Path.Combine(dir, "seq.faixa"); doc.SaveProject(file, Thumb()); var re = TitleDoc.Load(file); yield return ("salva e reabre com todas as imagens", re.ClipOf(re.AllObjects().Single())?.Count == 10 && Program.Diff(new Renderer(re).Png(On, .1), ren.Png(On, .1)) == 0);
        var gt = Path.Combine(dir, "seq.gtzip"); doc.ExportGtzip(gt, Thumb()); re = TitleDoc.Load(gt); var gi = re.AllObjects().First(o => o.Name == "Image"); yield return ("o GTZIP leva a sequência no formato do GT", re.Resources.Single().Parts.Count == 10 && re.Resources[0].Parts[4].Name.EndsWith("\\f5.png") && re.Resources[0].FileName == re.Resources[0].Parts[0].Name && Anims(re.Root, On).Single().Name == SeqLoop && !File.ReadAllText(gt).Contains("urn:faixa") && Program.Diff(new Renderer(re).Png(On, .1), ren.Png(On, .1)) == 0);
        var pack = @"C:\Program Files (x86)\vMix\titles\GT Ticker\Ticker 9- Super Mega News.gtzip"; if (File.Exists(pack)) { var t9 = TitleDoc.Load(pack); var cube = t9.AllObjects().First(o => Str(o, "Name") == "Rotating Logo"); yield return ("abre a sequência de um título do vMix", t9.ClipOf(cube)?.Count == 2); }

        // ---- .mov
        string mov = Path.Combine(dir, "teste.mov"); uint Solid(int n) => 0xFF000000u | (uint)(n * 8) << 16 | (uint)(n * 8) << 8 | (uint)(n * 8); const int MW = 320, MH = 180, MN = 30;
        WriteMov(mov, MW, MH, 30, Enumerable.Range(0, MN).Select(n => (Func<int, int, uint>)((x, y) => x < 40 ? 0 : y >= 90 && y < 135 ? Solid(n) : (uint)(0xFF000000 | (x * 3 & 255)))).ToList(), n => n % 10 != 0);
        SetDoc(TitleDoc.Blank(), null); imageFrom = () => mov; sbBox.SelectedIndex = 0; time = .5; showStatic = false; AddObject("Image"); var c = doc.ClipOf(sel); yield return (".mov entra no cursor da linha do tempo, com a duração dele", c is { Count: MN, W: MW, H: MH } && Is(c.Fps, 30) && Is(Num(A(), "Delay"), .5) && Is(Num(A(), "Duration"), 29 / 30.0) && animSel == A()); SnapWindow(Path.Combine(dir, "video.png"));
        var order = new[] { 7, 3, 29, 12, 0, 19, 20, 28 }; yield return ("quadros que só trazem o que mudou saem certos em qualquer ordem", order.All(n => { var s = c.Get(n, 5000); var p = new uint[1]; s.Bmp.CopyPixels(new Int32Rect(100 - s.At.X, 100 - s.At.Y, 1, 1), p, 4, 0); return p[0] == Solid(n); })); yield return ("as bordas vazias não ocupam memória", c.Get(3, 5000).At == new Int32Rect(40, 0, 280, 180));
        int VX = 960, VY = 540 + 10; yield return ("aparece só quando começa, e no tempo certo", At(ren.Png(In, .3), VX, VY) == 0 && Shade(In, .5 + 10 / 30.0, VX, VY) == 80 && Shade(In, .5 + 20 / 30.0, VX, VY) == 160 && Shade(null, 0, VX, VY) == 29 * 8);
        yield return ("a parte vazia continua transparente", At(ren.Png(In, 1), 820, VY) == 0 && doc.AllObjects().Single() is { } vo && Renderer.Box(vo).Width == MW); UpdateLayout(); yield return ("a barra do vídeo muda onde ele entra", line.TestBar(sel, "Bar0", A(), 0, .7) && Is(Num(A(), "Delay"), 1.2) && Is(Num(A(), "Duration"), 29 / 30.0));
        file = Path.Combine(dir, "video.faixa"); doc.SaveProject(file, Thumb()); re = TitleDoc.Load(file); yield return ("o vídeo vai dentro do .faixa", re.ClipOf(re.AllObjects().Single())?.Count == MN && Program.Diff(new Renderer(re).Png(In, 1.5), ren.Png(In, 1.5)) == 0);
        gt = Path.Combine(dir, "video.gtzip"); doc.ExportGtzip(gt, Thumb()); re = TitleDoc.Load(gt); yield return ("no GTZIP, o vídeo vira sequência de imagens com o mesmo resultado", re.Resources.Single() is { } rs && rs.Parts.Count == MN && rs.FileName.EndsWith("teste_00000.png") && Anims(re.Root, In).Any(a => a.Name == Seq) && Anims(re.Root, In).Any(a => a.Name == "Fade" && Is(Num(a, "Delay"), 1.2)) && new[] { .5, 1.5, 1.9, 5 }.All(t => Program.Diff(new Renderer(re).Png(In, t), ren.Png(In, t)) == 0)); yield return ("e o aviso conta quantas imagens são", doc.Losses().Any(l => l.Contains("30")) && doc.Unrolling() == MN);

        string soft = Path.Combine(dir, "suave.mov"); WriteMov(soft, 64, 64, 30, Enumerable.Range(0, 4).Select(_ => (Func<int, int, uint>)((x, y) => (uint)(x * 4) << 24 | 0xFFFFFF)).ToList()); var straight = Faixa.Clip.Movie(() => new Blob(soft), "a", ""); string soft2 = Path.Combine(dir, "suave2.mov"); WriteMov(soft2, 64, 64, 30, Enumerable.Range(0, 4).Select(_ => (Func<int, int, uint>)((x, y) => (uint)(x * 4) * 0x01010101u)).ToList()); var mult = Faixa.Clip.Movie(() => new Blob(soft2), "b", "");
        uint Mid(Faixa.Clip q) { var s = q.Get(1, 5000); var p = new uint[1]; s.Bmp.CopyPixels(new Int32Rect(32 - s.At.X, 5, 1, 1), p, 4, 0); return p[0]; } yield return ("a transparência direta e a pré-multiplicada dão a mesma imagem", Mid(straight) == 0x80808080 && Mid(mult) == 0x80808080);
        string bad = Path.Combine(dir, "quebrado.mov"); var raw = File.ReadAllBytes(mov); File.WriteAllBytes(bad, raw[..(raw.Length / 2)]); imageFrom = () => bad; var was = doc.Root.ToString(); int steps = undo.Count; AddObject("Image"); AskImage(sel); yield return ("vídeo quebrado avisa e não muda nada", doc.Root.ToString() == was && undo.Count == steps && status.Text.Contains("quebrado.mov"));
        string pro = Path.Combine(dir, "prores.mov"); WriteMov(pro, 64, 64, 30, new List<Func<int, int, uint>> { (_, _) => 0 }, null, "ap4h"); FfmpegFeed.Look = () => null; string why = ""; try { Faixa.Clip.Movie(() => new Blob(pro), "c", ""); } catch (InvalidDataException ex) { why = ex.Message; } FfmpegFeed.Look = null; yield return ("sem ffmpeg, explica o que falta", why.Contains("ProRes 4444") && why.Contains("ffmpeg"));
        Gray("so2.png", 50); imageFrom = () => Path.Combine(sd, "so2.png"); AskImage(sel); bool still = doc.ClipOf(sel) == null && Shade(null, 0, VX, VY) == 50; imageFrom = () => mov; AskImage(sel); yield return ("trocar entre imagem e vídeo mantém o objeto e a animação", still && doc.ClipOf(sel)?.Count == MN && Is(Num(A(), "Delay"), 1.2) && AnimsOf(sel, In).Count(IsSeq) == 1);

        // ---- ao vivo
        string Live1(string end) { var show = Path.Combine(dir, "v.faixashow"); Live.NewTest(); Mode(true); var n = Live.AddTitle(mov); Live.SetMovieEnd(n, end); return n; } int Px() { var g = Live.Engine.Grab(); return g[(560 * 1920 + 1000) * 4]; } string Ph(string n) => Live.Get(n).Phase; double Lap(Func<bool> f) { var w = System.Diagnostics.Stopwatch.StartNew(); Until(f); return w.Elapsed.TotalSeconds; }
        string v = Live1(""); yield return (".mov entra direto no painel ao vivo", v == "teste" && Live.Show.Widgets.Single().Type == "Título" && Live.MovieEnd(v) == ""); Live.Title("Entrar", v); Live.Engine.Grab(); var tones = new List<int>(); double secs = Lap(() => { if (Ph(v) is "in" or "on") tones.Add(Px()); return Ph(v) is "out" or "off"; });
        yield return ("toca do começo ao fim, em ordem " + string.Join(",", tones.Take(200)), tones.Count > 6 && tones.SequenceEqual(tones.OrderBy(x => x)) && tones[0] < 60 && tones[^1] >= 216); yield return ("e sai do ar sozinho quando termina", secs is > .8 and < 1.5 && Until(() => Ph(v) == "off") && Px() == 0);
        Live.Title("Entrar", v); Live.Engine.Grab(); int again = Px(); yield return ("entrando de novo, começa do começo", again < 60);
        v = Live1("Segurar"); Live.Title("Entrar", v); Live.Engine.Grab(); Until(() => false, 1.4); yield return ("segurar deixa a última imagem no ar", Ph(v) == "on" && Px() == 29 * 8); Live.Title("Sair", v); yield return ("até eu tirar", Until(() => Ph(v) == "off"));
        v = Live1("Repetir"); Live.Title("Entrar", v); Live.Engine.Grab(); tones.Clear(); Lap(() => { tones.Add(Px()); return tones.Count > 2 && tones.Zip(tones.Skip(1)).Count(p => p.Second < p.First) >= 2; }); yield return ("repetir recomeça sem parar", tones.Zip(tones.Skip(1)).Count(p => p.Second < p.First) >= 2 && Ph(v) == "on" && tones.Max() >= 216 && tones.Min() <= 16);
        var saved = Path.Combine(dir, "video.faixashow"); Live.SaveAs(saved); yield return ("o painel guarda o que fazer no fim", Faixa.Show.Parse(File.ReadAllText(saved)).Titles.Single() is { End: "Repetir" } st && st.Path == mov && Faixa.Show.Parse("{\"Titles\":[{\"Name\":\"a\",\"Path\":\"b\"}]}").Titles[0].End == "");
        Live.Title("Tirar tudo", ""); Live.Engine.Grab(); Until(() => !Live.OnAir); var form = Live.TestView("Título").Sheet(); form.Body.Background = Brushes.White; form.Body.Measure(new(440, 2000)); form.Body.Arrange(new(0, 0, 440, form.Body.DesiredSize.Height)); form.Body.UpdateLayout();
        { var rt = new RenderTargetBitmap(440, (int)Math.Max(1, form.Body.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32); rt.Render(form.Body); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt)); using var f = File.Create(Path.Combine(dir, "video-config.png")); enc.Save(f); } SnapWindow(Path.Combine(dir, "video-painel.png"));

        // o mesmo vídeo dentro de um título, entrando no meio
        Live.NewTest(); v = Live.AddTitle(file); Live.Title("Entrar", v); Live.Engine.Grab(); bool hid = Px() == 0; Until(() => Px() > 0, 3); int seen = Px(); Until(() => false, .3); int later = Px(); Live.Title("Sair", v); Live.Engine.Grab(); int leaving = Px(); yield return ("dentro de um título, entra no ponto da linha do tempo", hid && seen < 80 && later > seen); yield return ("e segue tocando na saída, sem voltar ao começo", leaving > 0); Until(() => Ph(v) == "off"); yield return ($"título com vídeo não vira campo de texto nem trava o painel {Live.Engine.Late} {string.Join(",", Live.Get(v).Fields)}", Live.Get(v).Fields.All(f => f.Kind == "Imagem"));
        // o caminho rápido dos quadros de vídeo dá a mesma imagem que o desenho normal
        {
            var mixed = TitleDoc.New(); var r = new Res { FileName = "video\\teste.mov", Disk = mov }; r.Parts.Add((Guid.NewGuid().ToString(), r.FileName, null)); mixed.Resources.Add(r); var under = mixed.AllObjects().First(); int cut = 0;
            var box = new XElement("Image", new XAttribute("Name", "V"), new XAttribute("Dimensions", "320,180,0"), new XAttribute("Location", "300,800,0"), new XElement("Image.Bitmap", new XElement("Bitmap", new XAttribute("Source", r.FileName)))); under.AddAfterSelf(box); var two = new XElement(box); two.SetAttributeValue("Name", "V2"); two.SetAttributeValue("Location", "1800,-40,0"); mixed.Root.Add(two);
            int Gap(double op, bool all = true, bool inner = false)
            {
                var rt = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); var a = new byte[1920 * 1080 * 4]; var b = new byte[a.Length]; ContainerVisual One(bool fast) { var v = new ContainerVisual { Opacity = op }; v.Children.Add(new Renderer(mixed) { Fast = fast, Air = .4 }.Build(null, 0)); return v; }
                rt.Render(One(false)); rt.Render(One(false)); rt.CopyPixels(a, 7680, 0); var f = new[] { One(true), One(true) }; if (f.All(v => ((ContainerVisual)v.Children[0]).Children.OfType<RawVisual>().Count() == (all ? 2 : 1))) cut++; new Mixer().Draw(f, rt, b, 1920, 1080); int max = 0; for (int i = 0; i < a.Length; i++) if (!inner || i / 4 % 1920 is not (300 or 301 or 340 or 341 or 620 or 621) && i / 7680 is not (800 or 801 or 980 or 981)) max = Math.Max(max, Math.Abs(a[i] - b[i])); return max;
            }
            int g1 = Gap(1), g2 = Gap(.6); two.SetAttributeValue("Opacity", "0.5"); int g3 = Gap(1); yield return ($"vídeo entre outras camadas sai igual, com e sem transparência: diferença {g1}, {g2}, {g3}", g1 <= 1 && g2 <= 3 && g3 <= 2 && cut == 3);
            box.SetAttributeValue("Dimensions", "480,270,0"); int g4 = Gap(1); box.SetAttributeValue("Dimensions", "200,112.5,0"); int g5 = Gap(1); box.SetAttributeValue("Dimensions", "320,180,0"); box.SetAttributeValue("Location", "300.4,800.7,0"); int g6 = Gap(1, true, true), g8 = Gap(1); yield return ($"também em outro tamanho e em posição quebrada: diferença {g4}, {g5}, {g6}, no contorno {g8}", g4 <= 6 && g5 <= 6 && g6 <= 6 && g8 < 32 && cut == 7);
            box.Add(new XElement("Image.Transform", new XElement("Transform", new XAttribute("Rotate", "0,0,0.3")))); int g7 = Gap(1, false); yield return ($"girado, volta ao desenho normal: diferença {g7}", g7 <= 1 && cut == 8);
        }
        // ritmo com um vídeo de tela cheia, sem ninguém pedindo cópias do quadro
        string full = Path.Combine(dir, "cheio.mov"); WriteMov(full, 1920, 1080, 60, Enumerable.Range(0, 90).Select(n => (Func<int, int, uint>)((x, y) => (x / 8 + y / 8 + n) % 5 == 0 ? 0x80404040 : 0xFF000000u | (uint)(x / 8 + n) % 256 << 16)).ToList());
        foreach (var (f, how) in new[] { (full, "Repetir"), (Environment.GetEnvironmentVariable("FAIXA_VIDEO") ?? "", "Repetir") }) if (File.Exists(f))
        {
            Live.NewTest(); v = Live.AddTitle(f); Live.SetMovieEnd(v, how); var cl = Live.Get(v).Doc.ClipOf(Live.Get(v).Doc.AllObjects().Single()); Until(() => false, .5); Live.Title("Entrar", v); Live.Engine.Grab(); Until(() => false, .3); int l0 = Live.Engine.Late, c0 = cl.Late; var costs = new List<double>(); var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < 4) { Until(() => false, .05); costs.Add(Live.Engine.LastRenderMs); }
            yield return ($"vídeo de tela cheia toca sem perder quadros: {Path.GetFileName(f)}, {Live.Engine.Late - l0} atrasados, {cl.Late - c0} quadros do vídeo fora de hora, desenho {costs.Average():0.0} ms, máximo {costs.Max():0.0}", Live.Engine.Late - l0 < 12 && cl.Late - c0 < 3);
        }
        Live.NewTest(); Mode(false); imageFrom = null; askRun = null; SetDoc(TitleDoc.New(), null); dirty = false; Live.Dirty = false;
    }
}
