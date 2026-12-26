using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Seletor de cores, conta-gotas e desenho das letras.</summary>
    public IEnumerable<(string Name, bool Ok)> ColorTest(string dir)
    {
        XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        void Hit(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); string Col(string n) => Str(Prop(O(n), "Fill")?.Element("Brush"), "Color"); Color C(string x) => Renderer.Col(x);
        void Shot(FrameworkElement e, string file, double w, double h) { var host = new Border { Child = e, Background = Brushes.White, Resources = Theme.Styles() }; TextElementFont(host); host.Measure(new(w, h)); host.Arrange(new(host.DesiredSize)); host.UpdateLayout(); var r = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth), (int)Math.Ceiling(host.ActualHeight), 96, 96, PixelFormats.Pbgra32); r.Render(host); var x = new PngBitmapEncoder(); x.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, file))) x.Save(f); host.Child = null; }

        // ---- contas
        int bad = 0; for (int r = 0; r < 256; r += 15) for (int g = 0; g < 256; g += 15) for (int b = 0; b < 256; b += 15) { var c = Color.FromArgb(200, (byte)r, (byte)g, (byte)b); var (h, s, v) = ColorPicker.Hsv(c); if (ColorPicker.Rgb(h, s, v, 200) != c) bad++; } yield return ($"cor vai a matiz e volta igual ({bad} erradas)", bad == 0);
        yield return ("código aceito com ou sem #, curto e com opacidade", ColorPicker.Read("ff8000") == C("#FFFF8000") && ColorPicker.Read("#f80") == C("#FFFF8800") && ColorPicker.Read("80FF0000") == C("#80FF0000") && ColorPicker.Read(" #112233 ") == C("#FF112233") && ColorPicker.Read("xyz") == null && ColorPicker.Read("") == null);

        // ---- seletor
        Color last = default; int told = 0; var pick = new ColorPicker(C("#80FF0000"), new[] { C("#FF1D6FB5"), C("#FF1D6FB5"), C("#FFFFFFFF") }); pick.Picked += c => { last = c; told++; }; Shot(pick, "cores-quadro.png", 400, 900); var sf = All<ColorPicker.Surface>(pick).ToList();
        sf[0].To(new(118, 84)); yield return ("quadro muda força e brilho, e mantém a opacidade", told == 1 && last == Color.FromArgb(128, 128, 64, 64)); sf[1].To(new(5, 84)); yield return ("barra muda o matiz", last == Color.FromArgb(128, 64, 128, 128)); sf[2].To(new(5, 0)); yield return ("barra de opacidade", last.A == 255); sf[0].To(new(999, -50)); yield return ("arrastar para fora para na borda", last == C("#FF00FFFF"));
        sf[0].To(new(0, 168)); sf[0].To(new(236, 0)); yield return ("passar pelo preto não perde o matiz", last == C("#FF00FFFF")); sf[3].To(new(5, 5)); yield return ("clicar em antes volta à cor do começo", last == C("#80FF0000"));
        var box = All<TextBox>(pick).ToList(); void Write(int i, string t) { box[i].Text = t; pick.Commit(); } Write(0, "#FF102030"); bool code = last == C("#FF102030") && box[1].Text == "16" && box[2].Text == "32" && box[3].Text == "48"; Write(1, "300"); Write(4, "-120"); yield return ("código e números digitados, com limite e volta no matiz", code && box[4].Text == "240"); Write(7, "50"); yield return ("opacidade em porcentagem", last.A is 127 or 128); Write(2, "abc"); yield return ("número inválido volta", box[2].Text != "abc");
        Hit(All<ToggleButton>(pick).First(b => b.Content as string == Tr("Roda"))); sf[0].To(new(118 + 84, 84)); yield return ("roda: borda direita é vermelho puro no brilho atual", ColorPicker.Hsv(last) is var q && (q.H < 1 || q.H > 359) && q.S > .99); sf[0].To(new(118, 84)); yield return ("roda: centro é cinza", ColorPicker.Hsv(last).S < .02); pick.Set(C("#FFE4572E")); Shot(pick, "cores-roda.png", 400, 900); Hit(All<ToggleButton>(pick).First(b => b.Content as string == Tr("Quadro")));
        Hit(All<Button>(pick).First(b => b.Content as string == "+")); yield return ("guardar em Minhas cores grava no arquivo", File.ReadAllText(ColorStore.File).Contains("#FFE4572E") && ColorStore.File.StartsWith(dir)); ColorStore.File = ColorStore.File; yield return ("e continua lá ao abrir de novo", ColorStore.All.Mine.SequenceEqual(new[] { "#FFE4572E" })); for (int i = 0; i < 30; i++) ColorStore.Used(Color.FromRgb((byte)i, 0, 0)); yield return ("recentes guardam as 12 últimas, sem repetir", ColorStore.All.Recent.Count == 12 && ColorStore.All.Recent[0] == "#FF1D0000"); File.WriteAllText(ColorStore.File, "{quebrado"); ColorStore.File = ColorStore.File; yield return ("arquivo estragado não derruba", ColorStore.All.Mine.Count == 0);

        // ---- na faixa de opções
        SetDoc(TitleDoc.New(), null); tabs.SelectedIndex = 0; Select(O("Painel")); UpdateLayout(); string before = Col("Painel"); int n = undo.Count; ButtonBase Eye() => All<Button>(tabBody[Tr("Início")]).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == Tr("Conta-gotas")); Eyedropper.Fake = () => C("#FF123456"); Hit(Eye()); yield return ("conta-gotas troca a cor, mantém a opacidade e é um só desfazer", Col("Painel") == "#" + before[1..3] + "123456" && undo.Count == n + 1 && ColorStore.All.Recent[0] == Col("Painel")); Undo(); yield return ("desfazer volta a cor", Col("Painel") == before);
        Eyedropper.Fake = () => null; n = undo.Count; Hit(Eye()); yield return ("cancelar o conta-gotas não muda nada", Col("Painel") == before && undo.Count == n); Eyedropper.Fake = null; Prop(O("Painel"), "Fill").Element("Brush").SetAttributeValue("Color", "#00FFFFFF"); Select(O("Painel")); Eyedropper.Fake = () => C("#FF123456"); Hit(Eye()); yield return ("cor invisível fica visível ao pegar outra", Col("Painel") == "#FF123456"); Eyedropper.Fake = null;
        Left = -4000; ShowActivated = false; ShowInTaskbar = false; Show(); UpdateLayout(); var at = All<Button>(tabBody[Tr("Início")]).First(b => b.ToolTip as string == Tr("Escolher cor")); n = undo.Count; int ends = 0; string got = null; var pop = ColorPicker.Open(at, C("#FF123456"), TitleColors, c => got = c.ToString(), () => ends++); var inside = (ColorPicker)((Border)pop.Child).Child; var pad = All<ColorPicker.Surface>(inside).First(); pad.To(new(10, 10)); pad.To(new(50, 50)); All<TextBox>(inside).First().Text = "#FF00FF00"; pop.IsOpen = false;
        for (int i = 0; i < 20 && ends == 0; i++) { Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); Thread.Sleep(20); } yield return ("fechar grava o que estava digitado e guarda em recentes", got == "#FF00FF00" && ends == 1 && ColorStore.All.Recent[0] == got); Hide();

        // ---- lupa
        var px = new byte[200 * 120 * 4]; for (int y = 0; y < 120; y++) for (int x = 0; x < 200; x++) { int i = (y * 200 + x) * 4; px[i] = (byte)x; px[i + 1] = (byte)(y * 2); px[i + 2] = 200; } var glass = new Eyedropper.Glass(BitmapSource.Create(200, 120, 96, 96, PixelFormats.Bgr32, null, px, 800), 1.25);
        glass.At = new(80, 40); yield return ("conta-gotas lê o ponto certo com a tela em 125%", glass.Pixel == (100, 50) && glass.Now == Color.FromRgb(200, 100, 100)); glass.At = new(-5, 999); yield return ("na borda da tela também", glass.Pixel == (0, 119));

        var see = BitmapFrame.Create(new MemoryStream(ren.Png(null, 0))); var lens = new Eyedropper.Glass(see, 1) { Width = 1920, Height = 1080, At = new(262, 912) }; Shot(lens, "conta-gotas.png", 1920, 1080);
        var (eq, of) = Eyedropper.Check(); yield return ($"foto da tela igual ao que o Windows mostra ({eq} de {of} pontos)", of > 20 && eq >= of * .9); // vídeo tocando pode mudar entre as duas leituras

        // ---- letras
        SetDoc(TitleDoc.New(), null); foreach (var x in new[] { "Painel", "Marca", "Cargo" }) { Select(O(x)); Delete(); } var t = O("Nome"); foreach (var b in new[] { "TransitionIn", "TransitionOut" }) foreach (var k in KeyProps) SetTrack(t, b, k.Id, new()); foreach (var b in doc.Root.Elements("Storyboard").ToList()) b.Remove();
        Prop(t, "Fill").Element("Brush").ReplaceWith(Grade("#FFFF0000", "#FF0000FF", false)); TextAnim.SetQuick(t, "TransitionIn", "Fade"); int off = Program.Diff(ren.Png("TransitionIn", TextAnim.End(t, "TransitionIn") - .0001), ren.Png(null, 0)); yield return ($"degradê do texto não pula no fim do letra por letra ({off} pixels)", off < 60);
        t.SetAttributeValue("TextAnim", null); var a0 = Renderer.TextRect(t); int same = 0; byte[] prev = null; for (int i = 0; i < 8; i++) { t.SetAttributeValue("Location", $"100,{F(300 + i / 8.0)},0"); var now = ren.Png(null, 0); if (prev != null && prev.SequenceEqual(now)) same++; prev = now; } yield return ($"texto anda menos de um pixel sem travar ({same} quadros iguais)", same == 0); dirty = false;
    }
}