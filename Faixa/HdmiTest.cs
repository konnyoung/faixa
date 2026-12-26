using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;

namespace Faixa;

public partial class MainWindow
{
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int op); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, int[] info, uint use, out IntPtr bits, IntPtr sec, uint off);

    /// <summary>Saída por monitor. Usa duas janelas pequenas no canto da tela, por alguns segundos, no lugar dos dois cabos.</summary>
    public IEnumerable<(string Name, bool Ok)> HdmiTest(string dir)
    {
        const int W = LiveEngine.W, H = LiveEngine.H, w = 480, h = 270; void Pump() => Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        bool Until(Func<bool> f, double s = 5) { var end = DateTime.Now.AddSeconds(s); while (!f() && DateTime.Now < end) { Pump(); Thread.Sleep(5); } return f(); }
        static uint At(byte[] b, int x, int y) => BitConverter.ToUInt32(b, (y * W + x) * 4);

        // ---- cor e recorte
        var pre = new byte[W * H * 4]; void Put(int x, uint c) => BitConverter.GetBytes(c).CopyTo(pre, x * 4); Put(1, 0xFF172E4D); Put(2, 0x80400080); Put(3, 0x33333333); byte[] a = new byte[pre.Length], b = new byte[pre.Length];
        HdmiOut.Compose(pre, a, b, HdmiOut.Two, 0, H); yield return ("dois cabos: imagem em fundo preto e recorte com a transparência em cinza", At(a, 0, 0) == 0xFF000000 && At(b, 0, 0) == 0xFF000000 && At(a, 1, 0) == 0xFF172E4D && At(b, 1, 0) == 0xFFFFFFFF && At(a, 2, 0) == 0xFF400080 && At(b, 2, 0) == 0xFF808080 && At(b, 3, 0) == 0xFF333333);
        HdmiOut.Compose(pre, a, b, HdmiOut.Green, 0, H); bool green = At(a, 0, 0) == 0xFF00FF00 && At(a, 1, 0) == 0xFF172E4D && At(a, 2, 0) == 0xFF407F80 && At(a, 3, 0) == 0xFF33FF33; HdmiOut.Compose(pre, a, b, HdmiOut.Blue, 0, H); yield return ("um cabo: títulos sobre verde ou azul puros", green && At(a, 0, 0) == 0xFF0000FF && At(a, 1, 0) == 0xFF172E4D && At(a, 2, 0) == 0xFF4000FF);
        double p = 1 / 60.0; yield return ("o ritmo vem do monitor que deixa mais folga para o outro", HdmiOut.Pacer(new() { .012, .0121, .0119 }, p) == (0, .012) && HdmiOut.Pacer(new() { .003, .0031, .0165 }, p) is (1, > .013) && HdmiOut.Pacer(new() { .0001, .0002, .0001 }, p) is (1, > .016));
        var edid = new byte[128]; edid[72 + 3] = 0xFC; System.Text.Encoding.ASCII.GetBytes("ATEM Switcher").CopyTo(edid, 72 + 5); edid[54] = 1; yield return ("o nome do aparelho vem dele mesmo", Screen.NameIn(edid) == "ATEM Switcher" && Screen.NameIn(new byte[128]) == null);
        var main = Screen.All().First(s => s.Primary); yield return ($"reconhece o monitor ligado ({main.Label})", main.W >= 640 && main.H >= 480 && main.Hz > 20 && main.Id.StartsWith(@"\\?\"));

        // ---- placa de vídeo
        (bool Same, double Hz, string Err) card = default; var real = new Screen("t", main.Device, "teste", main.X + main.W - w - 20, main.Y + 20, w, h, main.Hz, false, false);
        var th = new Thread(() =>
        {
            try
            {
                Screen.SetThreadDpiAwarenessContext(Screen.RealPixels); using var s = new ScreenWindow(real, W, H); var px = new byte[W * H * 4]; new Random(5).NextBytes(px); for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                s.Load(px); bool same = s.ReadBack().AsSpan().SequenceEqual(px); s.Present(); s.WaitBlank(); var sw = Stopwatch.StartNew(); for (int i = 0; i < 60; i++) s.WaitBlank(); card = (same, 60 / sw.Elapsed.TotalSeconds, null);
            }
            catch (Exception e) { card = (false, 0, e.Message); }
        }); th.Start(); th.Join();
        yield return ($"a imagem chega à placa sem mudar um ponto ({card.Err ?? "ok"})", card.Same); yield return ($"espera a varredura do monitor ({card.Hz:0.0} de {main.Hz:0.0} por segundo)", Math.Abs(card.Hz - main.Hz) < main.Hz * .03);

        // ---- no ar, com dois "monitores" no canto da tela
        Screen fill = real with { Id = "a", X = main.X + main.W - 2 * w - 20 }, key = real with { Id = "b", Name = "teste 2" }; var had = Screen.All; var on = new List<Screen> { main, fill, key }; Screen.All = () => on.ToList();
        var x0 = main.X + main.W - 2 * w - 20; var shot = new byte[2 * w * h * 4]; void Grab()
        {
            var was = Screen.SetThreadDpiAwarenessContext(Screen.RealPixels); var sc = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(sc); var bmp = CreateDIBSection(sc, new[] { 40, 2 * w, -h, 1 | 32 << 16, 0, 0, 0, 0, 0, 0 }, 0, out var bits, IntPtr.Zero, 0); var old = SelectObject(dc, bmp);
            BitBlt(dc, 0, 0, 2 * w, h, sc, x0, main.Y + 20, 0x00CC0020); Marshal.Copy(bits, shot, 0, shot.Length); SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, sc); Screen.SetThreadDpiAwarenessContext(was);
        }
        // centro do que é claro na linha y de um dos lados
        double Mid(int side, int y) { double n = 0, sum = 0; for (int x = 0; x < w; x++) { int v = shot[(y * 2 * w + side * w + x) * 4 + 1]; if (v > 40) { n += v; sum += v * x; } } return n < 200 ? -1 : sum / n; }
        void Save(string n) { var bs = System.Windows.Media.Imaging.BitmapSource.Create(2 * w, h, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, shot, 2 * w * 4); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bs)); using var f = File.Create(Path.Combine(dir, n)); e.Save(f); }
        try
        {
            var doc = new TitleDoc { Root = XElement.Parse("<Composition Width=\"1920\" Height=\"1080\" xmlns:faixa=\"urn:faixa-editor\"><Rectangle Name=\"Bloco\" Location=\"0,400,0\" Dimensions=\"200,200,0\"><Rectangle.Fill><Brush Color=\"#FFFFFFFF\" /></Rectangle.Fill><faixa:Keyframes><faixa:Track P=\"Pos\"><faixa:K T=\"0\" A=\"0\" B=\"0\" Ease=\"Linear\" /><faixa:K T=\"3\" A=\"1700\" B=\"0\" Ease=\"Linear\" /></faixa:Track></faixa:Keyframes></Rectangle><Rectangle Name=\"Vidro\" Location=\"800,800,0\" Dimensions=\"300,200,0\"><Rectangle.Fill><Brush Color=\"#80FF0000\" /></Rectangle.Fill></Rectangle></Composition>") };
            var file = Path.Combine(dir, "bloco.faixa"); doc.SaveProject(file, Thumb());
            using (var e = new LiveEngine())
            {
                var errs = new List<string>(); e.Error += m => { lock (errs) errs.Add(m); }; e.Add(LiveTitle.Load("b", file)); e.StartHdmi(HdmiOut.Two, "a", "b", 0, HdmiOut.Pattern(HdmiOut.Two)); Thread.Sleep(900);
                int seen = 0, apart = 0, torn = 0; double worst = 0; void Watch(double sec, double lag) { var sw = Stopwatch.StartNew(); double last = -1; seen = apart = torn = 0; worst = 0; while (sw.Elapsed.TotalSeconds < sec) { Grab(); double l = Mid(0, 125), r = Mid(1, 125); if (Math.Abs(l - Mid(0, 148)) > .6) torn++; if (l < 60 || l > 420 || r < 0 || l == last) { Thread.Sleep(2); continue; } last = l; seen++; double d = Math.Abs(l - r - lag); worst = Math.Max(worst, d); if (d > .6) apart++; } }
                e.In("b"); Watch(3.2, 0); Save("hdmi-no-ar.png"); yield return ($"imagem e recorte mostram sempre o mesmo quadro ({seen} posições vistas, {apart} desencontradas, {torn} capturas rasgadas, maior diferença {worst:0.00})", seen > 60 && apart <= 1); // aqui a tela é de 165 Hz: a folga entre varreduras é quase três vezes menor que a 60 Hz
                Grab(); int g = (225 * 2 * w + 237) * 4, k = g + w * 4; yield return ($"meio transparente: vermelho pela metade na imagem e cinza no recorte ({shot[g + 2]}, {shot[k]})", Math.Abs(shot[g + 2] - 128) < 3 && shot[g + 1] < 3 && Math.Abs(shot[k] - 128) < 3 && Math.Abs(shot[k + 2] - 128) < 3);
                e.HdmiTest(true); Thread.Sleep(400); int moved = 0, off = 0; double was = -1; for (var sw = Stopwatch.StartNew(); sw.Elapsed.TotalSeconds < 1.5; Thread.Sleep(3)) { Grab(); double l = Mid(0, 195), r = Mid(1, 195); if (l == was || l < 0) continue; was = l; moved++; if (Math.Abs(l - r) > .6) off++; } Save("hdmi-teste.png");
                yield return ($"imagem de teste: degraus de 20 em 20% e barra andando junto ({moved} posições, {off} desencontradas)", moved > 30 && off <= 1 && Enumerable.Range(0, 5).All(i => Math.Abs(shot[(115 * 2 * w + w + 75 + i * 80) * 4] - 51 * (i + 1)) < 3));
                e.HdmiTest(false); Thread.Sleep(500); Grab(); yield return ("tirar a imagem de teste volta ao que está no ar", Mid(1, 195) < 0 && Mid(1, 125) > 0);

                on.Remove(key); e.TestHdmi.Recheck(); bool lost = Until(() => e.HdmiMissing == Tr("falta o monitor do recorte")); Thread.Sleep(200); Grab(); bool stays = Mid(0, 125) > 0; on.Add(key); bool back = Until(() => e.HdmiMissing == ""); Thread.Sleep(400); Grab(); yield return ("monitor que cai avisa, o outro segue, e ao voltar retoma sozinho", lost && stays && back && Mid(1, 125) > 0);
                e.StartHdmi(HdmiOut.Green, "a", "", 0, null); Thread.Sleep(700); Grab(); Save("hdmi-verde.png"); int c0 = (10 * 2 * w + 10) * 4; yield return ("trocar para um cabo: fundo verde sem perder o que está no ar", shot[c0] == 0 && shot[c0 + 1] == 255 && shot[c0 + 2] == 0 && shot[(125 * 2 * w + 445) * 4] == 255);
                e.StopHdmi(); Thread.Sleep(400); Grab(); yield return ("desligar tira a janela da frente", !e.HdmiOn && !(shot[c0] == 0 && shot[c0 + 1] == 255 && shot[c0 + 2] == 0)); yield return ($"nenhum erro ({string.Join(" | ", errs)})", errs.Count == 0);

                // ---- ritmo de 59,94, imitado porque o monitor daqui tem outro
                HdmiOut.FakeHz = 60000 / 1001.0; on.Clear(); on.AddRange(new[] { main, fill with { Hz = HdmiOut.FakeHz }, key with { Hz = HdmiOut.FakeHz } }); e.OutAll(); Thread.Sleep(500); e.StartHdmi(HdmiOut.Two, "a", "b", 0, null); Thread.Sleep(900); e.In("b"); Thread.Sleep(300);
                var o = e.TestHdmi; (long T, long F, long D) s0 = (o.Ticks, o.Fresh, o.Dropped); int late = e.Late; Thread.Sleep(2300); (long T, long F, long D) s1 = (o.Ticks, o.Fresh, o.Dropped); long t = s1.T - s0.T, fr = s1.F - s0.F, dr = s1.D - s0.D;
                yield return ($"segue o ritmo do monitor: {t} varreduras, {fr} quadros novos, {dr} perdidos, {e.Late - late} atrasados", t is > 125 and < 150 && fr == t && dr == 0); 
                (int N, int Bad) Lag(int by) { var l = new List<(object F, object K)>(); e.HdmiShift(by); e.OutAll(); Thread.Sleep(500); e.In("b"); Thread.Sleep(300); o.Spy = (f, k) => l.Add((f, k)); Thread.Sleep(900); o.Spy = null; Thread.Sleep(50); int bad = 0; for (int i = 3; i < l.Count - 3; i++) if (l[i].F == l[i - 1].F || l[i + by].K != l[i].F) bad++; return (l.Count - 6, bad); }
                var lags = new[] { 0, 1, -1, 2 }.Select(Lag).ToList(); yield return ($"o acerto atrasa um cabo pelo número certo de quadros, para os dois lados ({string.Join(", ", lags.Select(x => $"{x.N - x.Bad} de {x.N}"))})", lags.All(x => x.N > 40 && x.Bad == 0)); e.HdmiShift(0);
                if (Ndi.Installed) { e.StartNdi("Faixa Teste HDMI " + Environment.ProcessId, 60); e.OutAll(); e.Grab(); Thread.Sleep(500); e.In("b"); e.Grab(); Thread.Sleep(300); long f0 = o.Fresh, d0 = o.Dropped, t0 = o.Ticks, w0 = o.Waited; Thread.Sleep(1000); t0 = o.Ticks - t0; w0 = o.Waited - w0; f0 = o.Fresh - f0; d0 = o.Dropped - d0; bool both = e.NdiOn && e.HdmiOn; e.StopNdi(); yield return ($"NDI e HDMI juntos ({f0} quadros novos em um segundo, {d0} perdidos, {t0} varreduras, {w0} esperas)", both && f0 is > 57 and < 63 && d0 < 3 && errs.Count == 0); }
                HdmiOut.FakeHz = 0;
            }

            // ---- janela Saídas
            on.Clear(); on.AddRange(new[] { main, fill, key }); Live.NewTest(); Mode(true); var (form, undo) = Live.TestOutForm(); var boxes = form.Body.Children.OfType<ComboBox>().ToList(); var seenBox = () => boxes.Count(q => q.Visibility == Visibility.Visible);
            yield return ("começa desligada, sem botão no topo e sem opções a mais", Live.Show.Hdmi == HdmiOut.Off && Live.TestHdmiButton.Visibility != Visibility.Visible && seenBox() == 2);
            boxes[1].SelectedItem = HdmiOut.Green; int one = seenBox(); boxes[1].SelectedItem = HdmiOut.Two; int two = seenBox(); yield return ("mostra só o que o modo usa", one == 3 && two == 5); yield return ("oferece os outros monitores, nunca o principal", ((IEnumerable<string>)boxes[2].ItemsSource).SequenceEqual(new[] { fill.Label, key.Label }) || fill.Label == key.Label);
            { form.Body.Background = System.Windows.Media.Brushes.White; form.Body.Measure(new(440, 2000)); form.Body.Arrange(new(0, 0, 440, form.Body.DesiredSize.Height)); form.Body.UpdateLayout(); var rt = new System.Windows.Media.Imaging.RenderTargetBitmap(440, (int)form.Body.DesiredSize.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rt.Render(form.Body); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rt)); using var f = File.Create(Path.Combine(dir, "hdmi-saidas.png")); enc.Save(f); }
            boxes[4].SelectedIndex = 3; form.TestCommit(); Pump(); yield return ("confirmar grava os dois monitores e o acerto, e mostra o botão", Live.Show is { Hdmi: HdmiOut.Two, HdmiFill: "a", HdmiKey: "b", HdmiShift: 1 } && Live.TestHdmiButton.Visibility == Visibility.Visible);
            var path = Path.Combine(dir, "hdmi.faixashow"); Live.SaveAs(path); var again = Faixa.Show.Parse(File.ReadAllText(path)); yield return ("o painel guarda a escolha, e os antigos abrem com a saída desligada", again.Hdmi == HdmiOut.Two && again.HdmiKey == "b" && again.HdmiShift == 1 && Faixa.Show.Parse("{}").Hdmi == HdmiOut.Off);
            bool no = Live.TestProblem(new() { main, fill }) != null && Live.TestProblem(new() { main }) != null && Live.TestProblem(new() { fill with { Primary = true }, key }) != null && Live.TestProblem(new() { main, fill with { Device = "x" }, key with { Device = "y" } }) == null; Live.Show.HdmiKey = "a"; no &= Live.TestProblem(new() { main, fill, key }) != null; Live.Show.HdmiKey = "b"; yield return ("não liga sem monitor, com o mesmo nos dois cabos nem em cima do principal", no);
            on.Clear(); on.AddRange(new[] { main, fill with { Id = "a" }, key }); Live.TestHdmiButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); bool lit = Until(() => Live.Engine.HdmiOn && Live.TestInfo.Contains("HDMI")); Until(() => false, .5); SnapWindow(Path.Combine(dir, "hdmi-painel.png")); Live.TestHdmiButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); yield return ("o botão liga e desliga", lit && Until(() => !Live.Engine.HdmiOn && !Live.TestInfo.Contains("HDMI")));
        }
        finally { Screen.All = had; HdmiOut.FakeHz = 0; }
        Live.NewTest(); Mode(false); dirty = false; Live.Dirty = false;
    }
}
