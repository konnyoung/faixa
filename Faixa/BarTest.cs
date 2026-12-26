using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Animações prontas editadas pela linha do tempo.</summary>
    public IEnumerable<(string Name, bool Ok)> BarTest(string dir)
    {
        const string In = "TransitionIn", Out = "TransitionOut"; XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); bool Is(double a, double b, double tol = .011) => Math.Abs(a - b) <= tol; IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        XElement A(int i = 0) => ReadyOf(sel).ElementAt(i); XElement L() => TextAnim.Of(sel, storyboard); bool Span(XElement a, double at, double len, double tol = .011) { var s = SpanOf(sel, a); return Is(s.At, at, tol) && Is(s.Len, len, tol); }
        void Fresh() { SetDoc(TitleDoc.New(), null); foreach (var x in doc.AllObjects().ToList()) foreach (var b in new[] { In, Out }) foreach (var q in KeyProps) SetTrack(x, b, q.Id, new()); foreach (var a in Anims(doc.Root, Out).ToList()) a.Remove(); O("Nome").SetAttributeValue("Text", "OLHA AQUI GENTE"); Select(O("Nome")); Seek(0); UpdateLayout(); }
        tabs.SelectedIndex = 3; sbBox.SelectedIndex = 0; UpdateLayout(); Fresh(); Edit(() => { TextAnim.SetQuick(sel, In, "Fade"); L().SetAttributeValue("Start", "0.5"); }, true); UpdateLayout(); double len = SpanOf(sel, L()).Len;

        // ---- letras
        yield return ("a animação de letras tem linha própria, com começo e duração", line.TestRows(sel) == 1 && Is(ValueOf(sel, TextBar, 0), .5) && Is(ValueOf(sel, TextBar, 1), len)); int un = undo.Count;
        yield return ("arrastar a barra das letras muda o começo num só desfazer", line.TestBar(sel, TextBar, L(), 0, .3) && Span(L(), .8, len) && undo.Count == un + 1 && LiveBar() == L()); Undo(); yield return ("e desfazer devolve", Span(L(), .5, len));
        double ratio = TextAnim.Overlap(L()); yield return ("puxar a ponta direita estica as letras em proporção", line.TestBar(sel, TextBar, L(), 1, .6) && Span(L(), .5, len + .6) && Is(TextAnim.Overlap(L()), ratio, .02)); yield return ("puxar a ponta esquerda mantém o fim", line.TestBar(sel, TextBar, L(), -1, .2) && Span(L(), .7, len + .4));
        yield return ("na linha da camada a barra também se arrasta", line.TestBar(sel, null, L(), 0, .13) && Is(SpanOf(sel, L()).At, .83)); yield return ("começo e duração se digitam na linha", line.TestType(TextBar, 0, "0,25") && line.TestType(TextBar, 1, "1,5 s") && Span(L(), .25, 1.5));
        line.TestScrub(TextBar, 1, -400); line.TestScrub(TextBar, 1, 0); line.TestScrub(TextBar, 0, 50); yield return ("arrastar o número anda de centésimo em centésimo", Is(SpanOf(sel, L()).At, .75)); yield return ("setas no número também", line.TestStep(TextBar, 0, 1, 1) && Is(SpanOf(sel, L()).At, .95));
        Edit(() => PutSpan(sel, L(), 0, 1.2)); Seek(.6); line.TestBar(sel, TextBar, L(), 0, .595); yield return ("a barra gruda no cursor de tempo", SpanOf(sel, L()).At == .6); line.TestBar(sel, TextBar, L(), 0, -5); yield return ("e não passa do zero", SpanOf(sel, L()).At == 0);

        // ---- sobreposição do fade
        double Fading(double k) { TextAnim.SetOverlap(sel, In, k); double step = Num(L(), "Step"), dur = Num(L(), "Dur"); return Enumerable.Range(0, 13).Count(i => .63 > i * step + .0001 && .63 < i * step + dur - .0001); }
        double t0 = SpanOf(sel, L()).Len; bool steady = true; var soft = new List<byte[]>(); foreach (double k in new[] { 1.0, 2, 3, 6 }) { double f = Fading(k); steady &= Is(TextAnim.Overlap(L()), k, .01) && Is(SpanOf(sel, L()).Len, t0) && f >= k - 1 && f <= k + 1; soft.Add(ren.Png(In, .63)); }
        yield return ("sobreposição muda quantos caracteres ficam em fade, sem mudar o tempo total", steady && soft.Zip(soft.Skip(1)).All(x => Program.Diff(x.First, x.Second) > 200)); TextAnim.SetOverlap(sel, In, 1); double st = Num(L(), "Step"); yield return ("com 1, cada caractere só começa quando o anterior termina", Is(st, Num(L(), "Dur"), .0001));
        yield return ("no fim, o texto está inteiro", Program.Diff(ren.Png(In, SpanOf(sel, L()).Len + .02), ren.Png(null, 0)) < 60); Edit(() => TextAnim.Set(sel, In, "Word"), true); TextAnim.SetOverlap(sel, In, 2); yield return ("também vale por palavra", Is(TextAnim.Overlap(L()), 2, .01) && TextAnim.Unit(L()) == Tr("palavras")); Edit(() => TextAnim.SetQuick(sel, In, "Fade"), true);

        // ---- opções
        Popup P() => barPop; void Pump() => Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); bool Chip(string name) { var b = All<ToggleButton>(P().Child).FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name); b?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); return b != null; } void Num2(string label, string v) { var n = numbers[Slot("Opções da barra/" + label)]; n.Box.Text = v; n.Box.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(n.Box) ?? PresentationSource.FromVisual(this), 0, System.Windows.Input.Key.Enter) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent }); }
        Seek(.3); line.TestLabel(sel, TextBar, "options"); bool open = P()?.IsOpen == true; Shoot(P(), Path.Combine(dir, "barra-letras.png")); yield return ("o botão de opções abre os ajustes das letras", open && Chip(Tr("Subir")) && Str(L(), "Fx") == "Rise" && Chip(Tr("Do meio para fora")) && Str(L(), "Order") == "Center" && P().IsOpen);
        Num2(Tr("Sobreposição"), "2"); yield return ("a sobreposição se ajusta ali", Is(TextAnim.Overlap(L()), 2, .01)); Bump(Slot("Opções da barra/Sobreposição"), 1); yield return ("e pela seta", Is(TextAnim.Overlap(L()), 3, .01)); Chip(Tr("Surgir sem fade")); yield return ("sem fade, a sobreposição some das opções", !numbers.ContainsKey(Slot("Opções da barra/Sobreposição"))); P().IsOpen = false; Pump(); yield return ("fechar as opções limpa os campos delas", barPop == null && !numbers.Keys.Any(k => k.StartsWith(Tr("Opções da barra"))));
        line.TestBar(sel, TextBar, L(), 0, 0, 2); yield return ("dois cliques na barra abrem as opções", P()?.IsOpen == true); Undo(); if (P() != null) P().IsOpen = false; line.TestPick(L(), sel); DeletePressed(true); yield return ("Delete apaga a animação das letras, não o texto", L() == null && doc.AllObjects().Any(x => Str(x, "Name") == "Nome") && line.TestRows(sel) == 0); Undo(); yield return ("desfazer traz de volta", L() != null);
        AddLetters(() => TextAnim.SetQuick(sel, In, "Type")); yield return ("ao adicionar, a de letras já fica selecionada", LiveBar() == L()); line.TestBar(sel, TextBar, L(), 1, .4); yield return ("letra por letra sem fade também estica", Is(SpanOf(sel, L()).Len, 13 * Num(L(), "Step"), .03) || SpanOf(sel, L()).Len > .4);

        // ---- animações prontas
        Fresh(); Select(O("Painel")); AddAnim("Fly"); Seek(.6); AddAnim("Fade"); UpdateLayout(); yield return ("cada animação pronta tem a sua linha", line.TestRows(sel) == 2 && Is(ValueOf(sel, "Bar1", 0), .6)); line.TestBar(sel, "Bar0", A(), 1, .7); yield return ("esticar a primeira não mexe na segunda", Span(A(), 0, 1.2) && Span(A(1), .6, .5)); line.TestBar(sel, "Bar1", A(1), -1, -.3); yield return ("ponta esquerda da pronta mantém o fim", Span(A(1), .3, .8));
        Seek(2); line.TestBar(sel, "Bar1", A(1), 0, .895); yield return ("a barra gruda no fim da outra", Is(SpanOf(sel, A(1)).At, 1.2, .0001)); line.TestLabel(sel, "Bar1", "options"); Shoot(P(), Path.Combine(dir, "barra-pronta.png")); bool kinds = Chip(Tr("Cresce ou diminui")) && A(1).Name == "Zoom" && Chip(Tr("Acelera ao sair")) && Str(A(1), "Interpolation") == "CubicEasingOut" && Chip(Tr("Direita")) && Str(A(1), "Direction") == "Right"; Num2(Tr("Duração s"), "0,75"); yield return ("opções da pronta trocam tipo, curva, direção e tempo", kinds && Is(SpanOf(sel, A(1)).Len, .75)); P().IsOpen = false;
        BuildProps(); UpdateLayout(); SnapWindow(Path.Combine(dir, "barras.png")); line.TestLabel(sel, "Bar0", "remove"); yield return ("o x da linha remove só aquela", ReadyOf(sel).Count() == 1 && A().Name == "Zoom"); bool quiet = Said(line.TestTip(sel, A()), "valem no lugar") == false; PutKey(sel, In, "Pos", 0, -50, 0); PutKey(sel, In, "Pos", 1, 0, 0); Changed(true, true); UpdateLayout(); yield return ("com keyframes, avisa que eles valem no lugar", quiet && Said(line.TestTip(sel, A()), "valem no lugar") == true); OnlyKeyed(true); yield return ("só animadas mantém as linhas das prontas", line.TestRows(sel) == 1); OnlyKeyed(false);

        // ---- saída, outra camada e salvar
        sbBox.SelectedIndex = 1; Select(O("Nome")); AddLetters(() => TextAnim.SetQuick(sel, Out, "Fade")); UpdateLayout(); yield return ("na saída funciona igual", line.TestBar(sel, TextBar, L(), 0, .4) && Is(Num(TextAnim.Of(O("Nome"), Out), "Start"), .4)); var letters = L(); Select(O("Painel")); UpdateLayout(); yield return ("pegar a barra de outra camada seleciona e já arrasta", line.TestBar(O("Nome"), null, letters, 0, .2) && sel == O("Nome") && Is(Num(letters, "Start"), .6));
        var file = Path.Combine(dir, "barras.faixa"); doc.SaveProject(file, Thumb()); yield return ("salva e vai ao ar igual", Program.Diff(ren.Png(Out, .8), new Renderer(LiveTitle.Load("b", file).Doc).Png(Out, .8)) == 0); sbBox.SelectedIndex = 0; tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
    /// <summary>Foto do conteúdo de uma janelinha.</summary>
    static void Shoot(Popup p, string file)
    {
        if (p?.Child is not FrameworkElement f) return; f.Measure(new(2000, 2000)); if (f.ActualWidth < 1) f.Arrange(new Rect(f.DesiredSize)); f.UpdateLayout(); var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(f.ActualWidth) + 1, (int)Math.Ceiling(f.ActualHeight) + 1, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(f); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using var s = File.Create(file); e.Save(s);
    }
}