using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.Win32;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow : Window
{
    static SolidColorBrush B(string c) { var b = new SolidColorBrush(Renderer.Col(c)); b.Freeze(); return b; }
    static readonly Brush Ink = B("#1F2A30"), Soft = B("#66757B"), Paper = B("#F4F6F8"), Line = B("#CDD2D8"), Accent = B("#E4572E"), Teal = B("#1D6FB5"), StageBg = B("#3C4146"), Night = B("#1B1E22"), LayerInk = B("#E8EBEE"), LayerSoft = B("#98A3AD");

    TitleDoc doc; Renderer ren; XElement sel;
    string path; bool dirty, loading;
    readonly Stack<string> undo = new(), redo = new();
    string storyboard = "TransitionIn"; double time; bool showStatic = true;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch clock = new(); readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(100) };

    readonly TreeView tree = new() { BorderThickness = new(0), Background = Brushes.Transparent };
    readonly StageView stage; readonly TimelineView line;
    readonly ComboBox sbBox = new() { Width = 205 };
    readonly TextBlock status = new() { Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 12, 0) };
    readonly Button play = new();

    static readonly (string Id, string Label)[] Boards =
        new[] { ("TransitionIn", Tr("Entrada")), ("TransitionOut", Tr("Saída")), (Swap1, Tr("Troca de dados: sai o antigo")), (Swap2, Tr("Troca de dados: entra o novo")), ("Continuous", Tr("Contínua")) }
        .Concat(Enumerable.Range(1, 10).Select(i => ($"Page{i}", TrF($"Página {i}")))).ToArray();
    static readonly string[] AnimTypes = { "Fade", "Fly", "Zoom", "ZoomFade", "Reveal", "Expand", "Rotate", "RotateContinuous", "Bounce", "Hidden", "None" };
    static readonly string[] Dirs = { "Left", "Right", "Top", "Bottom", "TopLeft", "TopRight", "BottomLeft", "BottomRight", "Center" };

    public MainWindow(string open)
    {
        Title = "Faixa"; Width = 1440; Height = 900; MinWidth = 1000; MinHeight = 640;
        FontFamily = new("Segoe UI"); FontSize = 13; Foreground = Ink; Background = Paper;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        stage = new StageView(this); line = new TimelineView(this);
        Content = Layout();
        timer.Tick += (_, _) =>
        {
            time = playFrom + clock.Elapsed.TotalSeconds;
            if (storyboard != "Continuous" && time > Renderer.Length(doc, storyboard) + (both && storyboard == "TransitionIn" ? 1 : both && storyboard == Swap1 ? 0 : .4)) Ended();
            stage.Refresh(); line.InvalidateVisual();
        };
        beat.Tick += (_, _) => Beat(); beat.Start();
        PreviewKeyDown += Keys_Down;
        Closing += (_, e) =>
        {
            e.Cancel = !ConfirmLoss()
                || (Live.OnAir && MessageBox.Show(this, Tr("Há títulos no ar. Fechar tira tudo do ar. Continuar?"), "Faixa", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                || (Live.Dirty && MessageBox.Show(this, Tr("O painel ao vivo não foi salvo. Fechar mesmo assim?"), "Faixa", MessageBoxButton.YesNo) != MessageBoxResult.Yes);
        };
        Closed += (_, _) => Live.Close();
        SetDoc(TitleDoc.Blank(), null);
        if (open != null) OpenFile(open);
    }

    // ---------- layout ----------
    static Button Btn(string text, Action act, string tip = null, bool main = false)
    {
        var b = new Button { Content = text, Padding = new(10, 5, 10, 5), Margin = new(0, 0, 6, 0), Background = main ? Accent : Brushes.White, Foreground = main ? Brushes.White : Ink, BorderBrush = main ? Accent : Line, ToolTip = tip };
        b.Click += (_, _) => act();
        return b;
    }

    public readonly LiveView Live = new();
    readonly Grid editor = new(); readonly TabControl tabs = new() { Background = Paper, BorderBrush = Line, BorderThickness = new(0, 0, 0, 1), Height = 148, Padding = new(0) };
    readonly Dictionary<string, StackPanel> tabBody = new(); Panel props = new StackPanel();
    readonly Dictionary<string, ToggleButton> tools = new(); string tool; Button editBtn, liveBtn; readonly WrapPanel editCmds = new();
    readonly Slider zoomBar = new() { Minimum = 5, Maximum = 400, Width = 150, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
    readonly TextBlock mouseText = new() { Width = 130, Foreground = Soft, VerticalAlignment = VerticalAlignment.Center };
    bool safe, snap = true, zoomSync;

    // Ferramentas: ícones próprios, desenhados em uma grade de 20 x 20.
    static readonly (string Type, string Tip, string Icon)[] ToolList =
    {
        (null, Tr("Selecionar (V)"), "M4,2 L4,16 L8,12.5 L10.5,18 L13,17 L10.5,11.5 L15.5,11 Z"),
        ("Anchor", Tr("Ponto de ancoragem (Y): clique ou arraste para definir"), "F0 M9,1 H11 V4.1 A6,6 0 0 1 15.9,9 H19 V11 H15.9 A6,6 0 0 1 11,15.9 V19 H9 V15.9 A6,6 0 0 1 4.1,11 H1 V9 H4.1 A6,6 0 0 1 9,4.1 Z M10,6 A4,4 0 1 0 10.01,6 Z"),
        ("TextBlock", Tr("Texto (T)"), "M3,3 H17 V7 H15 V5.4 H11.2 V15.4 H13.5 V17 H6.5 V15.4 H8.8 V5.4 H5 V7 H3 Z"),
        ("Rectangle", Tr("Retângulo (R)"), "F0 M2,4 H18 V16 H2 Z M4,6 V14 H16 V6 Z"),
        ("Ellipse", Tr("Elipse (E)"), "F0 M10,3 A8,7 0 1 1 9.99,3 Z M10,5 A6,5 0 1 0 10.01,5 Z"),
        ("Triangle", Tr("Triângulo"), "F0 M10,2 L19,17 H1 Z M10,6 L4.6,15 H15.4 Z"),
        ("RightTriangle", Tr("Triângulo retângulo"), "F0 M2,2 L18,17 H2 Z M4,6.6 V15 H13 Z"),
        ("Image", Tr("Imagem (I)"), "F0 M2,3 H18 V17 H2 Z M4,5 V13 L8,9 L11,12 L13,10 L16,13 V5 Z"),
        ("Layer", Tr("Camada (L)"), "M10,2 L19,7 L10,12 L1,7 Z M3,10 L10,14 L17,10 L19,11.5 L10,17 L1,11.5 Z"),
        ("Clock", Tr("Relógio: a hora do computador, andando sozinha"), "F0 M10,1 A9,9 0 1 1 9.99,1 Z M10,3 A7,7 0 1 0 10.01,3 Z M9,5 H11 V9.4 L14.4,11.4 L13.4,13.1 L9,10.6 Z"),
        ("Ticker", "Ticker", "M1,7 H12 V4 L19,10 L12,16 V13 H1 Z"),
        ("QRCode", "QR Code", "F0 M2,2 H9 V9 H2 Z M4,4 V7 H7 V4 Z M11,2 H18 V9 H11 Z M13,4 V7 H16 V4 Z M2,11 H9 V18 H2 Z M4,13 V16 H7 V13 Z M11,11 H14 V14 H11 Z M15,15 H18 V18 H15 Z"),
    };

    static readonly Dictionary<string, string> TabOf = new()
    {
        [Tr("Texto")] = Tr("Início"), [Tr("Conteúdo automático")] = Tr("Início"), [Tr("Link do QR Code")] = Tr("Início"), [Tr("Aparência do QR")] = Tr("Início"), [Tr("Fonte")] = Tr("Início"), [Tr("Parágrafo")] = Tr("Início"), [Tr("Imagem")] = Tr("Início"), [Tr("Preenchimento")] = Tr("Início"),
        [Tr("Objeto")] = Tr("Formato"), [Tr("Posição")] = Tr("Formato"), [Tr("Texto por partes")] = Tr("Animações"), [Tr("Seguir camada")] = Tr("Formato"), [Tr("Máscara")] = Tr("Efeitos"), [Tr("Cantos")] = Tr("Formato"), [Tr("Contorno")] = Tr("Formato"),
        [Tr("Sombra")] = Tr("Efeitos"), [Tr("Transformação")] = Tr("Animações"), ["Keyframe"] = Tr("Animações"), [Tr("Animações prontas")] = Tr("Animações"), [Tr("Edição no vMix")] = Tr("Dados")
    };
    UIElement Layout()
    {
        var root = new DockPanel { Resources = Theme.Styles() };

        // topo: arquivo à esquerda, modo à direita
        var top = new DockPanel { Margin = new(0, 0, 12, 0), Height = 38, LastChildFill = false };
        void L(UIElement e) { DockPanel.SetDock(e, Dock.Left); top.Children.Add(e); }
        void R(UIElement e) { DockPanel.SetDock(e, Dock.Right); top.Children.Add(e); }
        var fileBtn = Theme.MenuButton(Tr("Arquivo"), FileMenu); fileBtn.Background = fileBtn.BorderBrush = Teal; fileBtn.Foreground = Brushes.White; fileBtn.Padding = new(18, 0, 18, 0); fileBtn.Margin = new(0, 0, 8, 0); Theme.Square(fileBtn); L(fileBtn); L(tabHeads);
        editCmds.Children.Add(Theme.IconButton(Theme.UndoI, Tr("Desfazer (Ctrl+Z)"), Ink, Undo)); editCmds.Children.Add(Theme.IconButton(Theme.RedoI, Tr("Refazer (Ctrl+Y)"), Ink, Redo)); editCmds.VerticalAlignment = VerticalAlignment.Center;
        editCmds.Margin = new(0, 0, 14, 0);
        var modes = new StackPanel { Orientation = Orientation.Horizontal };
        modes.Children.Add(editBtn = Btn(Tr("Editar"), () => Mode(false), Tr("Desenhar títulos"))); modes.Children.Add(liveBtn = Btn(Tr("Ao vivo"), () => Mode(true), Tr("Operar os GCs e enviar por NDI")));
        editBtn.Margin = new(0); liveBtn.Margin = new(10, 0, 0, 0); editBtn.Padding = liveBtn.Padding = new(16, 5, 16, 5);
        R(modes); R(toLive = Btn(Tr("Levar ao vivo"), ToLive, Tr("Salva o projeto e o carrega no painel ao vivo"), true)); toLive.Margin = new(0, 0, 28, 0); R(editCmds); modes.VerticalAlignment = toLive.VerticalAlignment = VerticalAlignment.Center;
        topB = new Border { Child = top, BorderBrush = Line, BorderThickness = new(0, 0, 0, 1) };
        DockPanel.SetDock(topB, Dock.Top); root.Children.Add(topB);

        var grid = editor;
        grid.ColumnDefinitions.Add(new() { Width = new(46) }); grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new() { Width = new(240) });
        foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), new(0), new(0), new(28) }) grid.RowDefinitions.Add(new() { Height = h });
        void Put(UIElement e, int r, int c, int span = 1) { Grid.SetRow(e, r); Grid.SetColumn(e, c); Grid.SetColumnSpan(e, span); grid.Children.Add(e); }

        // abas de formatação
        foreach (var n in new[] { Tr("Início"), Tr("Formato"), Tr("Efeitos"), Tr("Animações"), Tr("Dados"), Tr("Estilos") })
        {
            tabBody[n] = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(12, 8, 12, 0) };
            var sv = new ScrollViewer { FontWeight = FontWeights.Normal, Content = tabBody[n], HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            sv.Resources[typeof(ScrollBar)] = root.Resources["Thin"]; sv.PreviewMouseWheel += (_, e) => RibbonWheel(sv, e);
            tabs.Items.Add(new TabItem { Header = n, Content = sv, Visibility = Visibility.Collapsed });
        }
        // Os nomes das abas ficam na barra de cima, na ordem em que se trabalha.
        foreach (int i in new[] { 0, 5, 1, 2, 3, 4 })
        {
            var h = new ToggleButton { Content = ((TabItem)tabs.Items[i]).Header, IsChecked = i == 0, Style = (Style)root.Resources["TabHead"], Focusable = false }; h.Click += (_, _) => { tabs.SelectedIndex = i; h.IsChecked = true; }; heads[i] = h; tabHeads.Children.Add(h);
        }
        tabs.SelectionChanged += (_, e) => { if (e.Source != tabs) return; foreach (var (i, h) in heads) h.IsChecked = i == tabs.SelectedIndex; ShowTimeline(tabs.SelectedIndex == 3); };
        Put(tabs, 0, 0, 3);

        // ferramentas
        var strip = new StackPanel { Margin = new(5, 8, 5, 0) }; var stripB = new Border { Child = strip, Background = Night, Resources = Theme.Styles(true) };
        foreach (var t in ToolList)
        {
            var b = new ToggleButton { Width = 36, Height = 31, Margin = new(0, 0, 0, 1), ToolTip = t.Tip, Content = Theme.Icon(t.Icon, LayerInk, 19) };
            b.Click += (_, _) => PickTool(t.Type); tools[t.Type ?? ""] = b; strip.Children.Add(b);
            if (t.Type is "Anchor" or "RightTriangle") strip.Children.Add(new Border { Height = 1, Background = B("#434A52"), Margin = new(4, 4, 4, 6) });
        }
        tools[""].IsChecked = true;
        Put(stripB, 1, 0); Put(stage, 1, 1); Put(stage.PenHost, 1, 1);

        // camadas e objetos
        var right = new DockPanel { Background = Night, Resources = Theme.Styles(true) }; right.Resources[typeof(TreeViewItem)] = System.Windows.Markup.XamlReader.Parse(LayerXaml);
        var cap = new DockPanel { Margin = new(12, 8, 6, 4) }; DockPanel.SetDock(cap, Dock.Top);
        var ord = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(ord, Dock.Right); cap.Children.Add(ord);
        Button Ord(string icon, string tip, Action a) { var b = Theme.IconButton(icon, tip, LayerInk, a, 13); b.Padding = new(4); ord.Children.Add(b); return b; }
        Button more = null; more = Ord("M8.5,2 H11.5 V8.5 H18 V11.5 H11.5 V18 H8.5 V11.5 H2 V8.5 H8.5 Z", Tr("Adicionar objeto"), () => { var m = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom }; foreach (var t in ToolList.Skip(2)) { var it = new MenuItem { Header = t.Tip.Split(" (")[0] }; it.Click += (_, _) => AddObject(t.Type); m.Items.Add(it); } m.IsOpen = true; });
        Ord("M2,8.5 H18 V11.5 H2 Z", Tr("Excluir (Delete)"), Delete); Ord(Theme.UpI, Tr("Trazer para a frente"), () => Reorder(1)); Ord(Theme.DownI, Tr("Mandar para trás"), () => Reorder(-1)); Ord(Theme.CopyI, Tr("Duplicar (Ctrl+D)"), Duplicate);
        cap.Children.Add(new TextBlock { Text = Tr("Camadas"), Foreground = LayerInk, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        right.Children.Add(cap); right.Children.Add(new Grid { Children = { tree, dropMark, nameBox }, ClipToBounds = true }); InitRename(); DragLayers(); MenuOnLayers();
        tree.SelectedItemChanged += (_, _) => { if (!loading && tree.SelectedItem is TreeViewItem { Tag: XElement x }) Select(x, false); };
        Put(right, 1, 2);
        Put(new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Line }, 2, 0, 3);

        // linha do tempo, só na aba Animações
        var bottom = new DockPanel();
        var bar = new WrapPanel { Margin = new(12, 6, 12, 5) };
        foreach (var b in Boards) sbBox.Items.Add(new ComboBoxItem { Content = b.Label, Tag = b.Id });
        sbBox.SelectedIndex = 0; sbBox.Margin = new(0, 0, 6, 0); sbBox.ToolTip = Tr("Etapa da animação");
        sbBox.SelectionChanged += (_, _) => { Stop(); storyboard = (string)((ComboBoxItem)sbBox.SelectedItem).Tag; keySel.Clear(); time = doc != null && storyboard is "TransitionIn" or Swap2 ? Renderer.Length(doc, storyboard) : 0; if (doc != null) { RefreshAll(); BuildProps(); } };
        play.Content = Tr("Tocar"); play.Padding = new(14, 4, 14, 4); play.Margin = new(0, 0, 6, 0); play.Background = Teal; play.Foreground = Brushes.White; play.BorderBrush = Teal; play.ToolTip = Tr("Espaço");
        play.Click += (_, _) => TogglePlay();
        bar.Children.Add(sbBox); bar.Children.Add(play); bar.Children.Add(new Border { Width = 18 });
        var key = Theme.MenuButton("+ Keyframe", () => KeyProps.Select(q => (q.Label, (string)null, (Action)(() => AddKeys(q.Id)))).Append((Tr("Todas"), null, () => AddKeys()))); key.ToolTip = Tr("Grava um keyframe da propriedade escolhida no tempo atual"); key.BorderBrush = Line; key.Background = Brushes.White; key.Margin = new(0, 0, 6, 0); bar.Children.Add(key);
        var add = Theme.MenuButton(Tr("+ Animação pronta"), () => (sel?.Name == "TextBlock" && KeyBoard ? TextAnim.Quick.Select(x => (x.Name, (string)null, (Action)(() => AddLetters(() => TextAnim.SetQuick(sel, storyboard, x.Fx))))).Append(("-", null, null)).Concat(TextAnim.Parts.Skip(1).Select(x => (Tr("Texto por ") + x.Item2.ToLower(), (string)null, (Action)(() => AddLetters(() => TextAnim.Set(sel, storyboard, x.Item1)))))).Append(("-", null, null)) : Enumerable.Empty<(string, string, Action)>()).Concat(AnimTypes.Select(a => (a, (string)null, (Action)(() => AddAnim(a)))))); add.ToolTip = Tr("Adiciona ao objeto selecionado, a partir do tempo atual"); add.BorderBrush = Line; add.Background = Brushes.White; add.Margin = new(0, 0, 6, 0); bar.Children.Add(add);
        var cas = Theme.MenuButton(Tr("Escalonar"), () => new[] { .05, .1, .2 }.SelectMany(s => new[] { false, true }.Select(top => ($"{s:0.00} s, {(top ? Tr("de cima para baixo") : Tr("de baixo para cima"))}", (string)null, (Action)(() => Stagger(s, top)))))); cas.ToolTip = Tr("Faz as camadas animadas desta etapa entrarem em cascata"); cas.BorderBrush = Line; cas.Background = Brushes.White; bar.Children.Add(cas);
        onlyBtn = new ToggleButton { Content = Tr("Só animadas"), Padding = new(10, 4, 10, 4), Margin = new(6, 0, 0, 0), BorderBrush = Line, ToolTip = Tr("Mostra só as propriedades que têm keyframes (U)") }; onlyBtn.Click += (_, _) => OnlyKeyed(onlyBtn.IsChecked == true); bar.Children.Add(onlyBtn);
        BuildGraph(bar); DockPanel.SetDock(bar, Dock.Top); bottom.Children.Add(bar);
        bottom.Children.Add(new Grid { Children = { new ScrollViewer { Content = line, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, graph } });
        Put(bottom, 3, 0, 3);

        // barra de status
        var foot = new DockPanel();
        var fr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 10, 0) }; DockPanel.SetDock(fr, Dock.Right);
        ToggleButton Tog(string t, bool on, Action<bool> set) { var b = new ToggleButton { Content = t, IsChecked = on, Padding = new(8, 1, 8, 1), Margin = new(0, 2, 4, 2), Focusable = false }; void Face() => b.Foreground = b.IsChecked == true ? Ink : Brushes.White; Face(); b.Click += (_, _) => { Face(); set(b.IsChecked == true); stage.Refresh(); }; return b; }
        fr.Children.Add(mouseText); fr.Children.Add(Tog(Tr("Áreas seguras"), false, v => safe = v)); fr.Children.Add(Tog(Tr("Ímã"), true, v => snap = v)); fr.Children.Add(new Border { Width = 12 });
        zoomBar.ValueChanged += (_, _) => { if (!zoomSync) stage.ZoomTo(zoomBar.Value / 100); }; fr.Children.Add(zoomBar);
        fitBtn = new Button { Content = "100%", ToolTip = Tr("Mostrar o título inteiro"), Width = 52, Margin = new(4, 2, 0, 2), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Foreground = Brushes.White }; fitBtn.Click += (_, _) => { stage.Fit(); stage.Refresh(); }; fr.Children.Add(fitBtn);
        foot.Children.Add(fr); foot.Children.Add(status);
        status.Foreground = mouseText.Foreground = Brushes.White; Put(new Border { Child = foot, Background = Teal }, 4, 0, 3);

        var both = new Grid(); both.Children.Add(editor); both.Children.Add(Live); root.Children.Add(both);
        Mode(false);
        return root;
    }
    Button toLive, fitBtn; ToggleButton onlyBtn; bool onlyKeyed; Border topB; readonly StackPanel tabHeads = new() { Orientation = Orientation.Horizontal }; readonly Dictionary<int, ToggleButton> heads = new();
    void OnlyKeyed(bool on) { onlyKeyed = on; onlyBtn.IsChecked = on; line.InvalidateMeasure(); line.InvalidateVisual(); line.ShowSelected(); }

    IEnumerable<(string, string, Action)> FileMenu()
    {
        if (Live.Visibility == Visibility.Visible) return new (string, string, Action)[] { (Tr("Novo painel"), null, Live.NewShow), (Tr("Abrir painel..."), "Ctrl+O", Live.OpenDialog), (Tr("Salvar painel"), "Ctrl+S", Live.Save), (Tr("Salvar painel como..."), "Ctrl+Shift+S", () => Live.SaveAs(null)) };
        Action New(int w, int h) => () => { if (ConfirmLoss()) SetDoc(TitleDoc.Blank(w, h), null); };
        return new (string, string, Action)[]
        {
            (Tr("Novo título Full HD"), null, New(1920, 1080)), (Tr("Novo título 4K"), null, New(3840, 2160)), (Tr("Novo título HD 720"), null, New(1280, 720)), (Tr("Novo título vertical"), null, New(1080, 1920)), (Tr("Novo: tarja que segue o texto"), null, () => { if (ConfirmLoss()) SetDoc(Examples.Tarja(), null); }), ("-", null, null),
            (Tr("Abrir..."), "Ctrl+O", OpenDialog), (Tr("Salvar projeto"), "Ctrl+S", () => Save(false)), (Tr("Salvar como..."), "Ctrl+Shift+S", () => Save(true)), ("-", null, null),
            (Tr("Exportar para o vMix (GTZIP + XML)..."), "Ctrl+E", Export), (Tr("Exportar sequência PNG..."), null, ExportPng)
        };
    }

    void ShowTimeline(bool on)
    {
        stage.EndText();
        editor.RowDefinitions[2].Height = new(on ? 5 : 0); editor.RowDefinitions[3].Height = new(on ? TimelineHeight : 0);
        if (!on) { Stop(); showStatic = true; keySel.Clear(); } // fora das animações, o palco mostra o título pronto
        else if (showStatic && doc != null) { showStatic = false; time = storyboard is "TransitionIn" or Swap2 ? Renderer.Length(doc, storyboard) : 0; }
        if (doc != null) { RefreshAll(); BuildProps(); }
    }

    void Mode(bool live)
    {
        stage.EndText();
        Stop(); Live.Visibility = live ? Visibility.Visible : Visibility.Collapsed; topB.Background = live ? B("#1B1F23") : Brushes.White; topB.BorderBrush = live ? B("#1B1F23") : Line; toLive.Visibility = editor.Visibility = editCmds.Visibility = tabHeads.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        foreach (var (b, on) in new[] { (editBtn, !live), (liveBtn, live) }) { b.Background = on ? Teal : live ? B("#3A4149") : Brushes.White; b.BorderBrush = on ? Teal : live ? B("#4A525B") : Line; b.Foreground = on || live ? Brushes.White : Ink; }
    }

    void PickTool(string t)
    {
        tool = t; foreach (var (k, b) in tools) b.IsChecked = k == (t ?? "");
        if (t == "Image") { PickTool(null); AddObject("Image"); }
        if (doc != null) stage.Refresh();
    }

    void ToLive()
    {
        typing?.Invoke();
        if (dirty || path == null || !path.EndsWith(".faixa", StringComparison.OrdinalIgnoreCase)) Save(false);
        if (dirty || path == null || !path.EndsWith(".faixa", StringComparison.OrdinalIgnoreCase)) return; // salvamento cancelado
        Live.AddTitle(path); Mode(true);
    }

    // ---------- documento ----------
    void SetDoc(TitleDoc d, string p)
    {
        stage.EndText(); Stop(); doc = d; NowText.Write(d.Root, DateTime.Now); Follow.Apply(d.Root); ren = new Renderer(d); path = p; sel = null; dirty = false; undo.Clear(); redo.Clear(); time = 0; showStatic = tabs.SelectedIndex != 3; keySel.Clear(); if (!showStatic && storyboard == "TransitionIn") time = Renderer.Length(d, storyboard);
        stage.Fit(); RebuildTree(); RefreshAll(); BuildProps();
    }

    /// <summary>Toda alteração passa por aqui, para o desfazer funcionar.</summary>
    void Edit(Action a, bool rebuildProps = false, bool rebuildTree = false)
    {
        PushUndo(); a(); Changed(rebuildProps, rebuildTree);
    }
    void PushUndo() { if (hold) { hint = null; redo.Clear(); return; } burst = null; stage.NewStep(); hint = null; undo.Push(doc.Root.ToString()); redo.Clear(); }
    void Changed(bool rebuildProps, bool rebuildTree)
    {
        dirty = true; SameText.Loose(doc.Root); Follow.Apply(doc.Root); FreeMasks(doc.Root);
        if (rebuildTree) RebuildTree();
        if (rebuildProps) BuildProps();
        RefreshAll();
    }

    void Undo() => Swap(undo, redo);
    void Redo() => Swap(redo, undo);
    void Swap(Stack<string> from, Stack<string> to)
    {
        stage.EndText(); burst = null; if (from.Count == 0) return;
        to.Push(doc.Root.ToString());
        int idx = sel == null ? -1 : doc.AllObjects().ToList().IndexOf(sel);
        doc.Root = XElement.Parse(from.Pop());
        sel = idx >= 0 ? doc.AllObjects().ElementAtOrDefault(idx) : null; keySel.Clear();
        Changed(true, true);
    }

    void RefreshAll()
    {
        status.Text = (path == null ? Tr("Sem título") : Path.GetFileName(path)) + (dirty ? Tr(" (não salvo)") : "") + $"     {Num(doc.Root, "Width")} x {Num(doc.Root, "Height")}" + (hint == null ? "" : "     " + hint);
        stage.Refresh(); line.InvalidateMeasure(); line.InvalidateVisual();
    }

    void RebuildTree()
    {
        loading = true; tree.Items.Clear(); layerRows.Clear();
        TreeViewItem Node(XElement o, int depth)
        {
            bool hid = Str(o, "Visible") == "False", lck = Str(o, "Locked") == "True"; var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Theme.Icon(ToolList.First(t => t.Type == o.Name.LocalName).Icon, LayerSoft, 14));
            var sign = MaskSign(o); row.Children.Add(new TextBlock { Text = Str(o, "Name", o.Name.LocalName), Width = Math.Max(30, (sign == null ? 124 : 105) - depth * 19), Margin = new(7, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = hid ? LayerSoft : LayerInk });
            if (sign != null) row.Children.Add(sign);
            void Flag(string on, string off, string tip, bool v, string attr, string val) { var b = Theme.IconButton(v ? on : off, tip, v ? B("#FFB454") : LayerInk, () => Edit(() => o.SetAttributeValue(attr, v ? null : val), false, true), 13); b.Padding = new(3); b.Opacity = v ? 1 : .5; row.Children.Add(b); }
            Flag(Theme.EyeOffI, Theme.EyeI, hid ? Tr("Mostrar") : Tr("Ocultar"), hid, "Visible", "False"); Flag(Theme.LockI, Theme.UnlockI, lck ? Tr("Destravar") : Tr("Travar no palco"), lck, "Locked", "True");
            var n = new TreeViewItem { Header = row, Tag = o, IsExpanded = true, IsSelected = o == sel, Padding = new(2) }; row.Background = Brushes.Transparent; layerRows.Add((o, row));
            if (o.Name == "Layer" && Inner(o) is { } c) foreach (var k in Objects(c).Reverse()) n.Items.Add(Node(k, depth + 1));
            return n;
        }
        foreach (var o in Objects(doc.Root).Reverse()) tree.Items.Add(Node(o, 0));
        loading = false;
    }

    // ---------- reordenar arrastando ----------
    readonly List<(XElement O, FrameworkElement Row)> layerRows = new(); XElement dragLayer; Point dragFrom; bool dragging; (XElement At, string Where)? drop;
    readonly Border dropMark = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false, BorderBrush = Accent, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new(2) };
    void DragLayers()
    {
        tree.PreviewMouseLeftButtonDown += (_, e) => { dragLayer = null; if (InButton(e.OriginalSource as DependencyObject)) return; dragFrom = e.GetPosition(tree); dragLayer = layerRows.Where(r => At(r.Row) is var b && dragFrom.Y >= b.Top - 2 && dragFrom.Y <= b.Bottom + 2 && dragFrom.X >= b.Left - 4).Select(r => r.O).FirstOrDefault(); if (e.ClickCount == 2 && Inside<TreeViewItem>(e.OriginalSource as DependencyObject)?.Tag is XElement two) { dragLayer = null; e.Handled = true; BeginRename(two); } };
        tree.PreviewMouseMove += (_, e) =>
        {
            if (dragLayer == null) return; if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(false); return; }
            var p = e.GetPosition(tree); if (!dragging) { if ((p - dragFrom).Length < 6) return; dragging = true; Mouse.Capture(tree, CaptureMode.SubTree); Mouse.OverrideCursor = Cursors.SizeNS; }
            ShowDrop(p.Y); e.Handled = true;
        };
        tree.PreviewMouseLeftButtonUp += (_, e) => { if (dragging) e.Handled = true; EndDrag(true); };
        tree.LostMouseCapture += (_, _) => { if (dragging && Mouse.LeftButton != MouseButtonState.Pressed) EndDrag(false); };
    }
    static T Inside<T>(DependencyObject d) where T : DependencyObject { for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is T t) return t; return null; }
    static bool InButton(DependencyObject d) { for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) { if (d is ButtonBase or ScrollBar) return true; if (d is TreeViewItem) return false; } return false; }
    Rect At(FrameworkElement r) => r.IsDescendantOf(tree) && r.ActualHeight > 0 ? r.TransformToAncestor(tree).TransformBounds(new Rect(r.RenderSize)) : new Rect(-9, -9, 0, 0);
    void ShowDrop(double y)
    {
        var all = layerRows.Select(r => (r.O, B: At(r.Row))).Where(r => r.B.Height > 0).ToList(); drop = null; if (all.Count == 0) return;
        var hit = all.OrderBy(r => y < r.B.Top ? r.B.Top - y : y > r.B.Bottom ? y - r.B.Bottom : 0).First(); double f = (y - hit.B.Top) / hit.B.Height; bool layer = hit.O.Name == "Layer" && Inner(hit.O) != null;
        string where = layer && f is > .3 and < .7 ? "in" : f < .5 ? "above" : "below"; if (hit.O == dragLayer || dragLayer.Descendants().Contains(hit.O)) { dropMark.Visibility = Visibility.Collapsed; return; }
        drop = (hit.O, where); dropMark.Visibility = Visibility.Visible; dropMark.BorderThickness = where == "in" ? new(2) : new(0, 2, 0, 0); dropMark.Height = where == "in" ? hit.B.Height + 6 : 2; dropMark.Margin = new(hit.B.Left - 3, where == "in" ? hit.B.Top - 3 : where == "above" ? hit.B.Top - 4 : hit.B.Bottom + 2, 8, 0);
    }
    void EndDrag(bool ok)
    {
        var o = dragLayer; var to = drop; bool did = dragging; dragLayer = null; drop = null; dragging = false; dropMark.Visibility = Visibility.Collapsed; if (!did) return; Mouse.OverrideCursor = null; if (Mouse.Captured != null) Mouse.Capture(null);
        if (ok && to is { } t) MoveLayer(o, t.At, t.Where);
    }
    /// <summary>Posição e escala da composição no título, na pose parada.</summary>
    static (Point O, double Sx, double Sy) RestFrame(XElement comp)
    {
        if (comp.Parent?.Parent is not { } layer || layer.Name != "Layer") return (new(0, 0), 1, 1); var (o, sx, sy) = RestFrame(CompOf(layer)); var b = Renderer.Box(layer);
        return (new(o.X + b.X * sx, o.Y + b.Y * sy), sx * b.Width / Math.Max(1, Num(comp, "Width", b.Width)), sy * b.Height / Math.Max(1, Num(comp, "Height", b.Height)));
    }
    /// <summary>A lista mostra a frente em cima, então "acima" é depois no documento. Trocar de camada não muda o lugar na tela.</summary>
    void MoveLayer(XElement o, XElement at, string where)
    {
        if (at == o || o.Descendants().Contains(at)) return; XElement from = CompOf(o), to = where == "in" ? Inner(at) : CompOf(at);
        if ((where == "above" && at.ElementsAfterSelf().FirstOrDefault(IsObject) == o) || (where == "below" && at.ElementsBeforeSelf().LastOrDefault(IsObject) == o)) return;
        Edit(() =>
        {
            if (from != to)
            {
                var (p0, ax, ay) = RestFrame(from); var (p1, bx, by) = RestFrame(to); double kx = ax / bx, ky = ay / by; var b = Renderer.Box(o); Unlink(o, from); Follow.Stop(o);
                foreach (var n in new[] { "Mask", "Bounding" }) if (Str(Prop(o, n)?.Element(n), "Object") is var r and not "" && !Objects(to).Any(x => Str(x, "Name") == r)) Prop(o, n).Remove();
                o.SetAttributeValue("Location", $"{F((p0.X + b.X * ax - p1.X) / bx)},{F((p0.Y + b.Y * ay - p1.Y) / by)},0"); o.SetAttributeValue("Dimensions", $"{F(b.Width * kx)},{F(b.Height * ky)},0");
                if (o.Attribute("FontSize") != null || o.Name.LocalName is "TextBlock" or "Ticker") o.SetAttributeValue("FontSize", F(Num(o, "FontSize", Renderer.DefaultFont) * ky));
                foreach (var bd in KeyBoards) if (Track(o, bd, "Pos") is { Count: > 0 } tr) SetTrack(o, bd, "Pos", tr.Select(k => k with { A = k.A * kx, B = k.B * ky }).ToList());
            }
            o.Remove(); if (where == "above") at.AddAfterSelf(o); else if (where == "below") at.AddBeforeSelf(o); else if (Objects(to).LastOrDefault() is { } last) last.AddAfterSelf(o); else to.AddFirst(o);
        }, true, true);
    }
    /// <summary>Faz o caminho do arraste real: escolhe o destino pela altura do ponteiro e solta.</summary>
    public bool TestDropLayer(XElement o, XElement on, double f) { var b = At(layerRows.First(r => r.O == on).Row); if (b.Height <= 0) return false; dragLayer = o; dragging = true; ShowDrop(b.Top + b.Height * f); bool ok = drop != null; EndDrag(true); return ok; }

    void Select(XElement o, bool syncTree = true)
    {
        if (o != stage.Editing) stage.EndText(); if (o != sel) keySel.Clear();
        sel = o; if (syncTree) RebuildTree();
        BuildProps(); stage.Refresh(); line.InvalidateMeasure(); line.InvalidateVisual(); line.ShowSelected();
    }

    bool ConfirmLoss() => !dirty || MessageBox.Show(this, Tr("Há alterações não salvas. Descartar?"), "Faixa", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    void OpenDialog()
    {
        if (!ConfirmLoss()) return;
        var d = new OpenFileDialog { Filter = Tr("Títulos (*.faixa;*.gtzip;*.xml;*.gtxml)|*.faixa;*.gtzip;*.xml;*.gtxml") };
        if (d.ShowDialog(this) == true) OpenFile(d.FileName);
    }
    void OpenFile(string f)
    {
        try { SetDoc(TitleDoc.Load(f), f); }
        catch (Exception ex) { MessageBox.Show(Tr("Não foi possível abrir o arquivo.\n") + ex.Message, "Faixa"); }
    }
    byte[] Thumb() => ren.Png(null, 0, 320 / Math.Max(1, Num(doc.Root, "Width", 1920)));

    /// <summary>Salva no arquivo atual. Com "como", ou sem arquivo .faixa ainda, pergunta onde.</summary>
    void Save(bool como)
    {
        typing?.Invoke();
        var p = path != null && path.EndsWith(".faixa", StringComparison.OrdinalIgnoreCase) ? path : null;
        if (p == null || como)
        {
            var d = new SaveFileDialog { Title = como ? Tr("Salvar como") : Tr("Salvar projeto"), Filter = Tr("Projeto Faixa (*.faixa)|*.faixa"), DefaultExt = ".faixa", FileName = Path.GetFileNameWithoutExtension(path ?? Tr("titulo")), InitialDirectory = path == null ? "" : Path.GetDirectoryName(Path.GetFullPath(path)) };
            if (d.ShowDialog(this) != true) return;
            p = d.FileName;
            if (!p.EndsWith(".faixa", StringComparison.OrdinalIgnoreCase))
            {
                p += ".faixa"; if (File.Exists(p) && MessageBox.Show(this, TrF($"{Path.GetFileName(p)} já existe. Substituir?"), "Faixa", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            }
        }
        try { SaveTo(p); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, Tr("Não foi possível salvar.\n") + ex.Message, "Faixa"); }
    }
    /// <summary>Grava e passa a trabalhar neste arquivo. O anterior fica como estava.</summary>
    void SaveTo(string p) { doc.SaveProject(p, Thumb()); path = p; dirty = false; RefreshAll(); Live.Reload(p); }

    void Export()
    {
        typing?.Invoke();
        var d = new SaveFileDialog { Filter = Tr("Título do vMix (*.gtzip)|*.gtzip"), FileName = Path.GetFileNameWithoutExtension(path ?? Tr("titulo")) };
        if (d.ShowDialog(this) != true) return;
        var xml = Path.ChangeExtension(d.FileName, ".xml");
        if (File.Exists(xml) && MessageBox.Show(this, TrF($"{Path.GetFileName(xml)} já existe. Substituir?"), "Faixa", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (doc.UnrollGb() is > 1.5 and var gb && MessageBox.Show(this, TrF($"Os vídeos deste título viram {doc.Unrolling()} imagens e ocupam cerca de {gb:0.0} GB da placa de vídeo no vMix. No Faixa ao vivo eles tocam sem isso.\n\nExportar mesmo assim?"), "Faixa", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Mouse.OverrideCursor = Cursors.Wait; try { doc.ExportGtzip(d.FileName, Thumb()); doc.ExportXml(xml); } finally { Mouse.OverrideCursor = null; }
        status.Text = Tr("Exportado: ") + Path.GetFileName(d.FileName) + Tr(" e ") + Path.GetFileName(xml); var lost = doc.Losses();
        if (lost.Count > 0) MessageBox.Show(this, Tr("Exportado. No vMix, algumas coisas ficam diferentes do Faixa ao vivo:\n\n") + string.Join("\n", lost.Take(12).Select(x => "• " + x)) + (lost.Count > 12 ? TrF($"\n• e mais {lost.Count - 12}") : ""), "Faixa", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    void ExportPng()
    {
        var d = new OpenFolderDialog { Title = Tr("Pasta para a sequência PNG (30 quadros por segundo)") };
        if (d.ShowDialog(this) != true) return;
        var dir = Path.Combine(d.FolderName, Path.GetFileNameWithoutExtension(path ?? Tr("titulo")) + "_" + storyboard + "_" + DateTime.Now.ToString("HHmmss"));
        Directory.CreateDirectory(dir);
        int n = (int)Math.Ceiling(Renderer.Length(doc, storyboard) * 30) + 1;
        Mouse.OverrideCursor = Cursors.Wait;
        try { for (int i = 0; i < n; i++) File.WriteAllBytes(Path.Combine(dir, $"{i:0000}.png"), ren.Png(storyboard, i / 30.0)); }
        finally { Mouse.OverrideCursor = null; }
        status.Text = TrF($"{n} quadros em {dir}");
    }

    // ---------- objetos ----------
    string Unique(string b) { var used = doc.AllObjects().Select(o => Str(o, "Name")).ToHashSet(); int i = 1; while (used.Contains(b + i)) i++; return b + i; }

    void AddObject(string type)
    {
        string img = null;
        if (type == "Image")
        {
            if ((img = PickImage()) == null || Store(Files(img)) is not { } src) return; double at = SeqStart();
            Edit(() => { Insert(type, img, src); if (doc.ClipOf(sel) != null) StartSeq(sel, at); }, true, true); if (SeqNote(sel) is { Length: > 0 } note) { SeqReady(); status.Text = Str(sel, "Name") + ":" + note; } return;
        }
        Edit(() => Insert(type, img), true, true);
    }

    XElement Insert(string type, string img, string source = null)
    {
        bool hour = type == "Clock"; if (hour) type = "TextBlock"; var comp = sel == null ? doc.Root : sel.Name == "Layer" && Inner(sel) != null ? Inner(sel) : CompOf(sel);
        double W = Num(comp, "Width", 1920), H = Num(comp, "Height", 1080);
        double w = Math.Min(type is "TextBlock" ? 600 : type == "Ticker" ? W : 300, W), h = Math.Min(type is "TextBlock" or "Ticker" ? 90 : 300, H);
        string label = type switch { "TextBlock" => Tr("Texto"), "Rectangle" => Tr("Retangulo"), "Ellipse" => Tr("Elipse"), "Triangle" => Tr("Triangulo"), "Image" => Tr("Imagem"), "Layer" => Tr("Camada"), _ => type };
        var o = new XElement(type, new XAttribute("Name", Unique(hour ? Tr("Relogio") : label)));
        if (img != null)
        {
            var src = source ?? doc.AddImage(img);
            o.Add(new XElement("Image.Bitmap", new XElement("Bitmap", new XAttribute("Source", src))));
            if (doc.ClipOf(o) is { } c) { double k = Math.Min(1, Math.Min(W / c.W, H / c.H)); w = c.W * k; h = c.H * k; }
            else try { var fr = BitmapFrame.Create(new Uri(img)); double k = Math.Min(1, Math.Min(W / fr.PixelWidth, H / fr.PixelHeight)); w = fr.PixelWidth * k; h = fr.PixelHeight * k; } catch (NotSupportedException) { }
        }
        o.SetAttributeValue("Dimensions", $"{F(w)},{F(h)},0"); o.SetAttributeValue("Location", $"{F((W - w) / 2)},{F((H - h) / 2)},0");
        if (type is "TextBlock" or "Ticker")
        {
            o.SetAttributeValue("Text", Tr("Texto")); o.SetAttributeValue("FontFamily", "Segoe UI"); o.SetAttributeValue("FontSize", "48");
            o.SetAttributeValue("VerticalAlign", "Center"); o.SetAttributeValue("TextWordWrapping", "NoWrap");
            if (type == "Ticker") o.SetAttributeValue("Speed", "4"); else o.SetAttributeValue(Accents, "True");
        }
        if (hour) { o.SetAttributeValue(NowText.Format, NowText.Formats[0]); o.SetAttributeValue("FontSize", "72"); o.SetAttributeValue("Text", NowText.Say(NowText.Formats[0], DateTime.Now)); }
        if (type == "QRCode") o.SetAttributeValue("Text", "https://");
        if (type == "Layer") o.Add(new XElement("Layer.Composition", new XElement("Composition", new XAttribute("Width", F(w)), new XAttribute("Height", F(h)))));
        else if (type is not ("Image" or "QRCode"))
        {
            o.Add(new XElement(type + ".Fill", new XElement("Brush", new XAttribute("Color", type is "TextBlock" or "Ticker" ? "#FFFFFFFF" : "#FF2A7F86"))));
            o.Add(new XElement(type + ".Stroke", new XElement("Brush", new XAttribute("Color", "#FF000000"))));
        }
        var last = Objects(comp).LastOrDefault();
        if (last != null) last.AddAfterSelf(o); else comp.AddFirst(o);
        return sel = o;
    }

    void RemoveRefs(XElement o)
    {
        var gone = o.DescendantsAndSelf().Where(IsObject).Select(x => Str(x, "Name")).ToHashSet();
        foreach (var a in doc.Root.Elements("Storyboard").Elements("Storyboard.Animations").Elements().Where(a => gone.Contains(Str(a, "Object"))).ToList()) a.Remove();
        Unlink(o, o.Parent);
    }
    /// <summary>Solta máscaras e vínculos que apontam para um objeto que saiu da composição, e os dele que ficaram sem alvo.</summary>
    static void Unlink(XElement o, XElement from)
    {
        string n = Str(o, "Name"); foreach (var x in Objects(from).Where(x => x != o)) { Follow.Drop(x, n); if (Str(Prop(x, "Mask")?.Element("Mask"), "Object") == n) Prop(x, "Mask").Remove(); if (Str(Prop(x, "Bounding")?.Element("Bounding"), "Object") == n) Prop(x, "Bounding").Remove(); }
    }
    void Delete() { if (sel != null) Edit(() => { RemoveRefs(sel); sel.Remove(); sel = null; }, true, true); }
    void Reorder(int d)
    {
        if (sel == null) return;
        var other = d > 0 ? sel.ElementsAfterSelf().FirstOrDefault(IsObject) : sel.ElementsBeforeSelf().LastOrDefault(IsObject);
        if (other == null) return;
        Edit(() => { var s = sel; s.Remove(); if (d > 0) other.AddAfterSelf(s); else other.AddBeforeSelf(s); }, false, true);
    }

    // ---------- animação ----------
    void AddAnim(string kind = "Fade")
    {
        if (sel == null) { status.Text = Tr("Selecione um objeto primeiro."); return; }
        Edit(() => Storyboard(CompOf(sel), storyboard, true).Element("Storyboard.Animations").Add(new XElement(kind,
            new XAttribute("Object", Str(sel, "Name")), new XAttribute("Delay", F(time)), new XAttribute("Duration", "0.5"), new XAttribute("Interpolation", storyboard.EndsWith("Out") ? "CubicEasingOut" : "CubicEasingIn"))), true);
        keySel.Clear(); animSel = Anims(doc.Root, storyboard).LastOrDefault(a => Str(a, "Object") == Str(sel, "Name")); BuildProps(); // já fica selecionada
        showStatic = false; RefreshAll();
    }

    void TogglePlay()
    {
        stage.EndText(); if (timer.IsEnabled) { Stop(); return; }
        // Toca a partir do cursor; no fim, volta ao começo.
        playFrom = showStatic || (storyboard != "Continuous" && time >= Renderer.Length(doc, storyboard) - .02) ? 0 : time;
        showStatic = false; clock.Restart(); timer.Start(); play.Content = Tr("Parar");
    }
    void Stop() { if (timer.IsEnabled) time = Math.Round(time, 2); timer.Stop(); both = false; play.Content = Tr("Tocar"); if (previewing) { previewing = false; showStatic = true; } }
    void Seek(double t) { stage.EndText(); Stop(); showStatic = false; time = Math.Max(0, Math.Round(t, 2)); stage.Refresh(); line.InvalidateVisual(); }

    // ---------- teclado ----------
    void Keys_Down(object s, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), typing = Keyboard.FocusedElement is TextBoxBase;
        if (Live.Visibility == Visibility.Visible)
        {
            if (ctrl && e.Key == Key.S) { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Live.SaveAs(null); else Live.Save(); e.Handled = true; } else if (ctrl && e.Key == Key.O) { Live.OpenDialog(); e.Handled = true; } else if (ctrl && e.Key == Key.Z && !typing) { Live.Undo(); e.Handled = true; }
            else if (!ctrl && !e.IsRepeat) e.Handled = Live.Key((e.Key == Key.System ? e.SystemKey : e.Key).ToString(), typing);
            return;
        }
        if (ctrl)
        {
            Action a = e.Key switch { Key.S => () => Save(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)), Key.O => OpenDialog, Key.E => Export, Key.Z when !typing => Undo, Key.Y when !typing => Redo, Key.D => Duplicate, Key.C when !typing && Animating && LiveSel().Count > 0 => CopyKeys, Key.C when !typing => CopyObj, Key.X when !typing => CutObj, Key.V when !typing && Animating && keyClip.Count > 0 => PasteKeys, Key.V when !typing => PasteObj, Key.G when !typing => AskGroup, _ => null };
            if (a != null) { a(); e.Handled = true; }
            return;
        }
        if (typing || Keyboard.FocusedElement is ComboBox or ComboBoxItem || Keyboard.FocusedElement is Slider && e.Key is Key.Up or Key.Down or Key.Left or Key.Right) return;
        if (e.Key == Key.F2 && sel != null && tree.IsKeyboardFocusWithin) { BeginRename(sel); e.Handled = true; return; } // na lista, F2 renomeia; no palco, edita o texto
        if (sel != null && (e.Key == Key.F2 || e.Key == Key.Enter && stage.IsKeyboardFocused) && stage.EditText(sel)) { e.Handled = true; return; }
        if (e.Key == Key.Delete) { DeletePressed(line.IsKeyboardFocusWithin || graph.IsKeyboardFocusWithin); e.Handled = true; }
        if (tabs.SelectedIndex == 3)
        {
            if (e.Key == Key.F9 && LiveSel().Count > 0) { EaseKeys("Suave"); e.Handled = true; }
            if (sel != null && e.Key is Key.J or Key.K) { JumpKey(e.Key == Key.K ? 1 : -1, KeyTimes(sel, storyboard)); e.Handled = true; }
            if (e.Key == Key.F3 && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { ShowGraph(!graphOn); e.Handled = true; }
            if (e.Key == Key.U) { OnlyKeyed(!onlyKeyed); e.Handled = true; }
            if (e.Key is Key.Home or Key.End) { Seek(e.Key == Key.Home ? 0 : Renderer.Length(doc, storyboard)); BuildProps(); e.Handled = true; }
        }
        if (e.Key == Key.F2 && sel != null) { BeginRename(sel); e.Handled = true; }
        if (e.Key == Key.Escape) PickTool(null);
        var pick = e.Key switch { Key.V => "", Key.Y => "Anchor", Key.T => "TextBlock", Key.R => "Rectangle", Key.E => "Ellipse", Key.I => "Image", Key.L => "Layer", _ => null };
        if (pick != null) { PickTool(pick == "" ? null : pick); e.Handled = true; }
        if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
        double st = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        var (dx, dy) = e.Key switch { Key.Left => (-st, 0.0), Key.Right => (st, 0), Key.Up => (0, -st), Key.Down => (0, st), _ => (0.0, 0.0) };
        if (sel != null && (dx != 0 || dy != 0) && Keyboard.FocusedElement is not TreeViewItem)
        { Edit(() => { var b = Renderer.Box(sel); var k = PoseNow(sel); MoveTo(b.X + k.X + dx, b.Y + k.Y + dy); }, true); e.Handled = true; }
    }

    // ---------- propriedades ----------
    /// <summary>Abre um grupo na aba certa. As linhas seguintes entram nele, em colunas.</summary>
    void Head(string t, string tab = null)
    {
        rowW = 210; rowL = 82; group = t;
        props = new WrapPanel { Orientation = Orientation.Vertical, Height = 114 };
        var g = new StackPanel { Margin = new(0, 0, 4, 0), Children = { props, new TextBlock { Text = t, FontSize = 11, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Center } } };
        tabBody[tab ?? TabOf[t]].Children.Add(new Border { Child = g, BorderBrush = Line, BorderThickness = new(0, 0, 1, 0), Margin = new(0, 0, 11, 0) });
    }
    double rowW = 210, rowL = 82; const double WideRow = 226; // grupos com cor: o conta-gotas pede um campo maior, e os outros campos acompanham
    void Toggles(string label, params (string Look, string Tip, bool On, Action Act)[] items)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in items)
        {
            object face = i.Look.Length > 3 ? Theme.Icon(i.Look, Ink, 15) : new TextBlock { Text = Tr(i.Look), FontWeight = i.Look == "N" ? FontWeights.Bold : FontWeights.Normal, FontStyle = i.Look == "I" ? FontStyles.Italic : FontStyles.Normal };
            var b = new ToggleButton { Content = face, ToolTip = i.Tip, IsChecked = i.On, Width = 28, Height = 25, Margin = new(0, 0, 3, 0) }; b.Click += (_, _) => i.Act(); s.Children.Add(b);
        }
        Row(label, s);
    }    void Row(string label, UIElement ed)
    {
        var g = new Grid { Margin = new(0, 0, 12, 3), Width = rowW, HorizontalAlignment = HorizontalAlignment.Left };
        g.ColumnDefinitions.Add(new() { Width = new(rowL) }); g.ColumnDefinitions.Add(new());
        g.Children.Add(new TextBlock { Text = Tr(label), Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(ed, 1); g.Children.Add(ed); props.Children.Add(g);
    }
    Action<string> rowSync, textSync; // o campo Texto acompanha o que se escreve no palco
    Action typing; // campo com texto digitado e ainda não gravado
    void TextRow(string label, string val, Action<string> set, bool multi = false) => Row(label, Field(val, set, multi, out rowSync));
    /// <summary>Campo que grava no Enter e ao sair dele. "sync" troca o texto sem gravar; nulo volta ao último valor.</summary>
    TextBox Field(string val, Action<string> set, bool multi, out Action<string> sync)
    {
        var tb = new TextBox { Text = val, Padding = multi ? new(4, 3, 4, 3) : new(3, 0, 3, 0), Height = multi ? 104 : 25, VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center, BorderBrush = Line, AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap };
        void Commit() { typing = null; if (tb.Text != val) { val = tb.Text; set(val); } }
        tb.TextChanged += (_, _) => typing = Commit; sync = s => { val = s ?? val; tb.Text = val; typing = null; };
        tb.LostKeyboardFocus += (_, e) =>
        {
            Commit(); // gravar pode refazer a aba: o campo para onde se ia (Tab ou clique) recebe o foco de novo
            if (e.NewFocus is TextBox { Tag: string to } go && numbers.TryGetValue(to, out var n) && n.Box != go) n.Box.Focus();
        };
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter && !multi) Commit(); };
        return tb;
    }
    void Combo(string label, string val, (string Id, string Label)[] opts, Action<string> set)
    {
        var c = new ComboBox();
        foreach (var o in opts) c.Items.Add(new ComboBoxItem { Content = o.Label, Tag = o.Id, IsSelected = o.Id == val });
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) set((string)i.Tag); };
        Row(label, c);
    }
    void ColorRow(string label, string val, Action<string> set)
    {
        var d = new DockPanel(); var c = Renderer.Col(val); bool open = false; double old = rowW; rowW = Math.Max(rowW, WideRow);
        var sw = new Button { Width = 28, Height = 24, Background = new SolidColorBrush(c), BorderBrush = Soft, Margin = new(0, 0, 3, 0), ToolTip = Tr("Escolher cor") };
        sw.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='3'/></ControlTemplate>");
        var tb = new TextBox { Text = val, Padding = new(2, 0, 2, 0), FontSize = 12, Height = 25, VerticalContentAlignment = VerticalAlignment.Center, BorderBrush = Line };
        void Apply(Color n) { if (!open) { PushUndo(); open = true; } c = n; sw.Background = new SolidColorBrush(n); tb.Text = n.ToString(); set(n.ToString()); Changed(false, false); }
        void Done() => open = false;
        sw.Click += (_, _) => { typing?.Invoke(); ColorPicker.Open(sw, c, TitleColors, Apply, Done); };
        var eye = Theme.IconButton(ColorPicker.DropI, Tr("Conta-gotas: pega uma cor de qualquer lugar da tela"), Ink, () => { typing?.Invoke(); ColorPicker.Take(this, c, Apply, Done); }, 14); eye.Padding = new(3); eye.Margin = new(0, 0, 3, 0); System.Windows.Automation.AutomationProperties.SetName(eye, Tr("Conta-gotas"));
        void Typed() { if (tb.Text == c.ToString()) return; if (ColorPicker.Read(tb.Text) is { } n) { Apply(n); Done(); } else tb.Text = c.ToString(); }
        tb.LostKeyboardFocus += (_, _) => Typed(); tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) Typed(); };
        d.Children.Add(sw); d.Children.Add(eye); d.Children.Add(tb); Row(label, d); rowW = old;
    }
    /// <summary>Cores que o título já usa, da mais comum para a menos.</summary>
    IEnumerable<Color> TitleColors() => doc.Root.Descendants().Attributes("Color").Select(x => Renderer.Col(x.Value)).Where(x => x.A > 0).GroupBy(x => x).OrderByDescending(x => x.Count()).Select(x => x.Key);
    static (string, string)[] Same(params string[] s) => s.Select(x => (x, Tr(x))).ToArray();

    void BuildProps()
    {
        numbers.Clear(); foreach (var b in tabBody.Values) b.Children.Clear();
        ClipRows(); PlayRows();
        if (sel == null)
        {
            tabBody[Tr("Início")].Children.Add(new TextBlock { Text = Tr("Selecione um objeto para editar, ou escolha uma ferramenta à esquerda e arraste no palco para criar."), Foreground = Soft, FontSize = 14, Margin = new(4, 40, 0, 0) });
            return;
        }
        var o = sel; string type = o.Name.LocalName; if (type == "Layer") tabBody[Tr("Início")].Children.Add(new TextBlock { Text = Tr("Camada com objetos dentro. Nome, tamanho e vínculos ficam em Formato."), Foreground = Soft, FontSize = 13, Width = 230, TextWrapping = TextWrapping.Wrap, Margin = new(4, 30, 14, 0) });
        void Set(string a, string v) => Edit(() => o.SetAttributeValue(a, v));
        var box = Renderer.Box(o);
        void SetBox(double x, double y, double w, double h) => Edit(() => { o.SetAttributeValue("Location", $"{F(x)},{F(y)},0"); o.SetAttributeValue("Dimensions", $"{F(Math.Max(1, w))},{F(Math.Max(1, h))},0"); Follow.Absorb(o); }, true);

        Head(Tr("Posição"));
        TextRow("Nome", Str(o, "Name"), v =>
        {
            if (!SetName(o, v, false)) BuildProps();
        });
        NumRow("X", box.X, v => SetBox(v, box.Y, box.Width, box.Height)); NumRow("Y", box.Y, v => SetBox(box.X, v, box.Width, box.Height));
        NumRow(Tr("Largura"), box.Width, v => SetBox(box.X, box.Y, v, box.Height)); NumRow(Tr("Altura"), box.Height, v => SetBox(box.X, box.Y, box.Width, v));
        Slide(Tr("Opacidade %"), Num(o, "Opacity", 1) * 100, 0, 100, v => o.SetAttributeValue("Opacity", v >= 100 ? null : F(v / 100)));
        if (type is not ("Layer" or "QRCode"))
        {
            var tr = Prop(o, "Transform")?.Element("Transform");
            NumRow(Tr("Rotação °"), Vec(tr, "Rotate", 0, 0, 0)[2] * 180 / Math.PI, v => Edit(() => TurnBase(o, v), true));
        }
        FollowRows(o); StyleRows(o);
        if (type is "TextBlock" or "Ticker" or "QRCode")
        {
            Head(type == "QRCode" ? Tr("Link do QR Code") : Tr("Texto")); rowL = 0; rowW = 206;
            if (SameText.Source(o) is { } origin) props.Children.Add(Note(TrF($"Mostra sempre o mesmo que \"{Str(origin, "Name")}\". Para mudar, escreva lá."))); else if (NowText.On(o)) props.Children.Add(Note(Tr("Este texto mostra a hora do computador e anda sozinho. Para escrever outra coisa, escolha Desligada ao lado.")));
            else TextRow("", Str(o, "Text"), v => Edit(() => { o.SetAttributeValue("Text", v); Follow.TextChanged(o); }, type == "QRCode"), type != "QRCode"); textSync = rowSync; if (type == "TextBlock" && !NowText.On(o) && SameText.Source(o) == null) ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Também dá para escrever no palco: dois cliques no texto.");
            bool plain = type == "TextBlock" && SameText.Source(o) == null; if (!plain) SameRows(o); if (type == "QRCode") QrRows(o); if (plain) { NowRows(o); SameRows(o); }
        }
        if (type is "TextBlock" or "Ticker")
        {
            Head(Tr("Fonte"));
            var ff = new ComboBox { IsEditable = true, ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(x => x).ToList(), Text = Str(o, "FontFamily", "Arial") };
            void FontCommit() { if (ff.Text != "" && ff.Text != Str(o, "FontFamily", "Arial")) Set("FontFamily", ff.Text); }
            ff.DropDownClosed += (_, _) => FontCommit(); ff.LostKeyboardFocus += (_, _) => FontCommit();
            Row(Tr("Fonte"), ff);
            NumRow(Tr("Tamanho"), Num(o, "FontSize", Renderer.DefaultFont), v => Set("FontSize", F(Math.Max(1, v))));
            string w = Str(o, "FontWeight", "Regular"); bool it = Str(o, "FontStyle") == "Italic", up = Str(o, "TextEffect") == "Uppercase";
            void Flip(string a, string v) => Edit(() => o.SetAttributeValue(a, v), true);
            Combo(Tr("Peso"), w, new[] { ("Light", Tr("Leve")), ("Regular", "Normal"), ("Medium", Tr("Médio")), ("DemiBold", Tr("Seminegrito")), ("Bold", Tr("Negrito")), ("Black", Tr("Preto")) }, v => Flip("FontWeight", v));
            Toggles(Tr("Estilo"), ("N", Tr("Negrito"), w == "Bold", () => Flip("FontWeight", w == "Bold" ? "Regular" : "Bold")), ("I", Tr("Itálico"), it, () => Flip("FontStyle", it ? null : "Italic")), ("AA", Tr("Tudo em maiúsculas"), up, () => Flip("TextEffect", up ? null : "Uppercase")));

            Head(Tr("Parágrafo")); string ha = Str(o, "TextAlign", "Left"), va = Str(o, "VerticalAlign", "Top");
            (string, string, bool, Action) H(string i, string tip, string v) => (i, tip, ha == v, () => Flip("TextAlign", v));
            (string, string, bool, Action) V(string i, string tip, string v) => (i, tip, va == v, () => Flip("VerticalAlign", v));
            Toggles(Tr("Alinhar"), H(Theme.LeftI, Tr("Esquerda"), "Left"), H(Theme.CenterI, Tr("Centro"), "Center"), H(Theme.RightI, Tr("Direita"), "Right"), H(Theme.JustI, Tr("Justificado"), "Justified"));
            Toggles(Tr("Vertical"), V(Theme.TopI, Tr("Topo"), "Top"), V(Theme.MidI, Tr("Meio"), "Center"), V(Theme.BotI, Tr("Base"), "Bottom"));
        }
        if (type == "TextBlock")
        {
            string fit = Str(o, Fit) == "Squeeze" ? "Squeeze" : Str(o, "AutoSize") == "Shrink" ? "Shrink" : "None";
            Combo(Tr("Texto longo"), fit, new[] { ("None", Tr("Deixar passar")), ("Shrink", Tr("Reduzir")), ("Squeeze", Tr("Espremer")) }, v => Edit(() =>
            { o.SetAttributeValue(Fit, v == "Squeeze" ? "Squeeze" : null); o.SetAttributeValue("AutoSize", v == "Shrink" ? "Shrink" : null); }, true));
            if (fit == "Squeeze")
            {
                Slide(Tr("Limite %"), Num(o, MinSqueeze, .5) * 100, 10, 100, v => o.SetAttributeValue(MinSqueeze, F(v / 100)));
                ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Passando do limite, a fonte também diminui. Ao vivo, ajusta a cada troca. No GTZIP, fica fixo no texto exportado.");
            }
            var rest = doc.AllObjects().Where(x => x.Name == "TextBlock" && Str(x, Accents) != "True").ToList(); bool adj = Str(o, Accents) == "True";
            props.Children.Add(Check(Tr("Ajustar acentos"), adj, on => Edit(() => o.SetAttributeValue(Accents, on ? "True" : "False"), true), Tr("Acento em cima (Â) desce o texto, cedilha (Ç) sobe, e os dois juntos ficam no meio. Ao vivo, refaz a cada troca.")));
            if (adj && rest.Count > 0) Row("", Btn(Tr("Em todos"), () => Edit(() => { foreach (var x in rest) x.SetAttributeValue(Accents, "True"); }, true), Tr("Liga o ajuste de acentos em todos os textos deste título")));
            if (fit != "Squeeze") Combo(Tr("Linhas"), Str(o, "TextWordWrapping", "Wrap"), new[] { ("Wrap", Tr("Quebrar")), ("NoWrap", Tr("Uma linha")) }, v => Set("TextWordWrapping", v == "Wrap" ? null : v));
        }
        if (type == "Image")
        {
            Head(Tr("Imagem"));
            props.Children.Add(Cmd(SwapI, Tr("Substituir imagem"), Tr("Põe outra imagem no lugar desta. Posição, tamanho, animação e máscara continuam."), () => AskImage(o)));
            Combo(Tr("Ajuste"), Str(o, "SizeMode", "Normal"), new[] { ("Normal", Tr("Proporcional")), ("Stretch", Tr("Esticar")) }, v => Set("SizeMode", v == "Normal" ? null : v)); SeqInfo(o);
        }
        if (type == "Rectangle") { Head(Tr("Cantos")); RoundRows(o); CutRows(o); }
        if (type is not ("Layer" or "Image" or "QRCode"))
        {
            Head(Tr("Preenchimento")); rowW = WideRow; BrushRows(o, "Fill");
            Head(Tr("Contorno")); rowW = WideRow; NumRow(Tr("Espessura"), Num(o, "StrokeThickness"), v => Set("StrokeThickness", v <= 0 ? null : F(v)));
            BrushRows(o, "Stroke");
        }
        ArrangeRows(); if (type is not ("Layer" or "Ticker" or "QRCode")) ShadowRows(o); MaskRows(o);
        bool ready = LiveAnim() != null || !Animated(o, storyboard); if (ready) AnimRows(o, LiveAnim()); if (type == "TextBlock" && KeyBoard) TextAnimRows(o); KeyRows(o); if (!ready) AnimRows(o);
        if (type is not ("Layer" or "Ticker"))
        {
            // Texto e imagem aparecem no vMix por padrão; formas ficam ocultas.
            Head(Tr("Edição no vMix")); bool shape = type is not ("TextBlock" or "Image" or "QRCode"); string fl = Str(o, "DataFlags", shape ? "Hidden" : "None");
            var show = new CheckBox { Content = shape ? Tr("Permitir trocar a cor no vMix") : Tr("Permitir editar no vMix"), IsChecked = fl != "Hidden", Margin = new(0, 0, 0, 6) };
            show.Click += (_, _) => Edit(() => o.SetAttributeValue("DataFlags", show.IsChecked == true ? (shape ? "None" : null) : (shape ? null : "Hidden")));
            props.Children.Add(show); props.Children.Add(Note(Tr("Vale para o GTZIP. Textos e imagens ocultos também somem dos campos no modo ao vivo.")));
        }
    }

    static TextBlock Note(string t) => new() { Text = t, Foreground = Soft, FontSize = 12, Width = 210, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 12, 4) };

    static void Rename(XElement o, string v)
    {
        string old = Str(o, "Name"); o.SetAttributeValue("Name", v);
        var comp = CompOf(o); foreach (var x in Objects(comp)) Follow.Renamed(x, old, v); SameText.Renamed(RootOf(o), old, v);
        foreach (var a in comp.Descendants().Attributes("Object").Where(a => a.Value == old && a.Parent.Ancestors("Composition").First() == comp).ToList()) a.Value = v;
        foreach (var a in RootOf(o).Elements("Storyboard").Descendants().Attributes("Object").Where(a => a.Value == old).ToList()) a.Value = v;
        foreach (var a in comp.AncestorsAndSelf("Composition").Last().Descendants("Storyboard").Attributes("DataName").Where(a => a.Value.StartsWith(old + ".")).ToList()) a.Value = v + a.Value[old.Length..];
    }

    CheckBox Check(string text, bool on, Action<bool> set, string tip = null) { var c = new CheckBox { Content = text, IsChecked = on, Margin = new(0, 5, 0, 5), ToolTip = tip }; c.Click += (_, _) => set(c.IsChecked == true); return c; }

    void FollowRows(XElement o)
    {
        var t = Follow.Target(o); var links = Follow.Links(o); if (!Follow.Choices(o).Any()) return;
        Head(Tr("Seguir camada")); string h = Str(o, Follow.H, "None"), v = Str(o, Follow.V, "None"); var p = Vec(o, Follow.Pad, 0, 0, 0, 0);
        Row(Tr("Camadas"), FollowButton(o, links));
        if (t == null)
        {
            var native = Str(Prop(o, "Bounding")?.Element("Bounding"), "Object");
            props.Children.Add(Note(native != "" ? TrF($"Já acompanha {native} pelo recurso do vMix. Escolha uma camada para ajustar aqui.") : Tr("Faz este objeto acompanhar o tamanho ou a borda de um ou mais objetos, mesmo quando o texto muda."))); return;
        }
        var (ex, ey) = Follow.Excess(o);
        if (Math.Abs(ex - 1) > .001 || Math.Abs(ey - 1) > .001)
        {
            string By(double k) => k.ToString("0.##", Lang.Culture); bool w = Math.Abs(ex - 1) > .001, t2 = Math.Abs(ey - 1) > .001;
            props.Children.Add(Note(w && t2 ? TrF($"A escala multiplica a largura por {By(ex)} e a altura por {By(ey)}.") : w ? TrF($"A escala multiplica a largura por {By(ex)}.") : TrF($"A escala multiplica a altura por {By(ey)}.")));
            var fix = new Button { Content = Tr("Corrigir o tamanho"), Height = 25, BorderBrush = Line, ToolTip = Tr("A escala passa a terminar em 100%, e a camada fica do tamanho do que ela segue. A animação continua.") }; fix.Click += (_, _) => Edit(() => Follow.Settle(o, w, t2, false), true); Row("", fix);
        }
        if (links.Count > 1)
        {
            Combo(Tr("Principal"), Str(t, "Name"), links.Select(l => (l.Name, l.Name)).ToArray(), n => Edit(() => Follow.SetMain(o, links.First(l => l.Name == n).To), true));
            ((FrameworkElement)props.Children[^1]).ToolTip = Tr("O tamanho envolve todas as camadas marcadas.\nA principal decide duas coisas: de quem copiar a animação e qual texto o vMix acompanha no GTZIP.");
        }
        else if (t.Name == "TextBlock")
        {
            Combo(Tr("Seguir"), Follow.UsesBox(o) ? "Box" : "", new[] { ("", Tr("O texto escrito")), ("Box", Tr("A caixa de texto")) }, x => Edit(() => o.SetAttributeValue(Follow.ByBox, x == "Box" ? "True" : null), true));
            ((FrameworkElement)props.Children[^1]).ToolTip = Tr("O texto escrito: muda de tamanho junto com as letras.\nA caixa de texto: fica do tamanho da caixa, seja qual for o texto.");
        }
        void Mode(string a, string m) => Edit(() => Follow.SetMode(o, a, m), true);
        Combo(Tr("Horizontal"), h, Follow.ModesH, m => Mode(Follow.H, m)); Combo(Tr("Vertical"), v, Follow.ModesV, m => Mode(Follow.V, m));
        props.Children.Add(Check(Tr("Acompanhar a animação"), Follow.Moves(o), on => Edit(() => o.SetAttributeValue(Follow.Motion, on ? "True" : null), true), links.Count > 1 ? Tr("Move, gira e escala junto com a camada principal") : Tr("Move, gira e escala junto com a camada seguida")));
        if (Follow.Moves(o) && !Follow.Moves(t) && !KeyBoards.Any(b => HasKeys(t, b) || Anims(CompOf(t), b).Any(a => Str(a, "Object") == Str(t, "Name")))) props.Children.Add(Note(TrF($"{Str(t, "Name")} ainda não tem animação para acompanhar.")));
        void Gap(string label, int i) => NumRow(label, p[i], x => Edit(() => { p[i] = x; Follow.SetPad(o, p); }, true));
        void Axis(string m, string a, string b, string one, int i) { if (m == "Size") { Gap(a, i); Gap(b, i + 2); } else if (m != "None") Gap(one, m == "Right" ? i + 2 : i); }
        Axis(h, Tr("Folga esq."), Tr("Folga dir."), Tr("Distância H"), 0); Axis(v, Tr("Folga cima"), Tr("Folga baixo"), Tr("Distância V"), 1);
        void Lim(string label, string a, int i) { var l = Vec(o, a, 0, 0); NumRow(label, l[i], x => Edit(() => { l[i] = Math.Max(0, x); if (l[1] > 0 && l[0] > l[1]) l[1 - i] = l[i]; o.SetAttributeValue(a, l[0] == 0 && l[1] == 0 ? null : $"{F(l[0])},{F(l[1])}"); }, true)); ((FrameworkElement)props.Children[^1]).ToolTip = i == 0 ? Tr("Zero deixa sem mínimo.") : Tr("Zero deixa sem máximo.") + (links.Any(l => !l.Box && l.To.Name == "TextBlock") ? Tr(" Ao chegar no máximo, só o texto que passou do limite é espremido.") : ""); }
        if (h == "Size") { Lim(Tr("Largura mín."), Follow.LimW, 0); Lim(Tr("Largura máx."), Follow.LimW, 1); } if (v == "Size") { Lim(Tr("Altura mín."), Follow.LimH, 0); Lim(Tr("Altura máx."), Follow.LimH, 1); }
    }

    void TextAnimRows(XElement o)
    {
        Head(Tr("Texto por partes")); var a = TextAnim.Of(o, storyboard); var quick = new StackPanel { Width = 186, Margin = new(0, 0, 10, 0) }; props.Children.Add(quick);
        foreach (var (fx, name, tip) in TextAnim.Quick)
        {
            bool on = TextAnim.IsQuick(o, storyboard, fx); var b = new ToggleButton { Content = name, IsChecked = on, Height = 42, Margin = new(0, 0, 0, 4), BorderBrush = Line, Focusable = false, ToolTip = tip + (on ? Tr(". Clique de novo para tirar.") : "") };
            b.Click += (_, _) => Edit(() => { if (on) TextAnim.Set(o, storyboard, ""); else TextAnim.SetQuick(o, storyboard, fx); }, true); quick.Children.Add(b);
        }
        Combo(Tr("Animar por"), a == null ? "" : Str(a, "By"), TextAnim.Parts, v => Edit(() => TextAnim.Set(o, storyboard, v), true));
        if (a == null) { props.Children.Add(Note(Tr("Faz letras, palavras ou linhas entrarem uma depois da outra."))); return; }
        void Put(string n, string v) => Edit(() => a.SetAttributeValue(n, v), true); void N(string label, string n, double def) => NumRow(label, Num(a, n, def), v => Put(n, F(Math.Max(0, v))));
        Combo(Tr("Efeito"), Str(a, "Fx", "Rise"), TextAnim.Effects, v => Put("Fx", v)); Combo(Tr("Ordem"), Str(a, "Order"), TextAnim.Orders, v => Put("Order", v == "" ? null : v)); N(Tr("Início s"), "Start", 0); N(Tr("Intervalo s"), "Step", .05); if (Str(a, "Fx") != "Type") { var now = Str(a, "Ease", "Desacelera"); Combo(Tr("Curva"), now, WithOwn(TextCurves, now), v => Put("Ease", v)); N(Tr("Duração s"), "Dur", .4); OverlapRow(o, a, x => Edit(x, true)); }
    }

    void RoundRows(XElement o)
    {
        var b = Renderer.Box(o); double half = Math.Min(b.Width, b.Height) / 2; string raio = null; double Now() => Corner(o, b.Width, b.Height).X;
        Slide(Tr("Arredondar %"), half <= 0 ? 0 : Math.Min(100, Now() / half * 100), 0, 100, v => { SetRound(o, v); if (raio != null && numbers.TryGetValue(raio, out var n)) n.Sync(Say(Math.Round(Now(), 1))); });
        ((FrameworkElement)props.Children[^1]).ToolTip = Tr("100 deixa as pontas em meia-lua, e elas continuam assim se a forma mudar de tamanho. Com chanfro, os cantos ficam retos.");
        NumRow(Tr("Raio"), Math.Round(Now(), 1), v => Edit(() => SetRadius(o, v), true)); raio = numbers.Keys.Last(k => k.EndsWith("/" + Tr("Raio")));
        ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Em pixels. O máximo é a metade do lado menor.");
    }

    void CutRows(XElement o)
    {
        if (Track(o, "TransitionIn", "Cut").Count + Track(o, "TransitionOut", "Cut").Count > 0) { props.Children.Add(Note(Tr("O chanfro deste objeto é animado. Ajuste em Animações."))); return; }
        var c = Vec(o, StillCut, 0, 0); void One(string label, int i) => NumRow(label, c[i], v => Edit(() => { c[i] = v; SetStill(o, "Cut", c[0], c[1]); }, true));
        One(Tr("Chanfro esq."), 0); One(Tr("Chanfro dir."), 1); NumRow(Tr("Chanfro alt. %"), Num(o, CutTall, 1) * 100, v => Edit(() => { v = Math.Clamp(v, 1, 100); o.SetAttributeValue(CutTall, v >= 100 ? null : F(v / 100)); }, true));
        for (int i = 1; i < 4; i++) ((FrameworkElement)props.Children[^i]).ToolTip = i == 1 ? Tr("100 inclina a borda toda; menos corta só o canto.") : Tr("Em pixels. Positivo inclina para um lado, negativo para o outro.");
    }

    void BrushRows(XElement o, string which)
    {
        var b = Prop(o, which)?.Element("Brush"); string t = Str(b, "Type", "Color");
        XElement Get() { var p = Prop(o, which, true); var x = p.Element("Brush"); if (x == null) p.Add(x = new XElement("Brush", new XAttribute("Color", "#FFFFFFFF"))); return x; }
        Combo(Tr("Tipo"), t, new[] { ("Color", Tr("Cor")), ("LinearGradient", Tr("Degradê")), ("Transparent", Tr("Transparente")) }.Concat(t is "Bitmap" or "RadialGradient" ? new[] { (t, t == "Bitmap" ? Tr("Imagem") : Tr("Degradê radial")) } : Array.Empty<(string, string)>()).ToArray(), v => Edit(() =>
        {
            var x = Get(); x.SetAttributeValue("Type", v == "Color" ? null : v);
            if (v == "LinearGradient" && x.Element("Brush.Stops") == null)
            {
                x.SetAttributeValue("StartPoint", "0,0"); x.SetAttributeValue("EndPoint", "1,0");
                x.Add(new XElement("Brush.Stops", new XElement("GradientStop", new XAttribute("Color", Str(x, "Color", "#FFFFFFFF"))), new XElement("GradientStop", new XAttribute("Color", "#FF1F2A30"), new XAttribute("Position", "1"))));
            }
        }, true));
        if (t == "Color") ColorRow(Tr("Cor"), Str(b, "Color", "#FFFFFFFF"), v => Get().SetAttributeValue("Color", v));
        if (t is "LinearGradient" or "RadialGradient")
        {
            int i = 1;
            foreach (var s in b.Element("Brush.Stops")?.Elements("GradientStop") ?? Enumerable.Empty<XElement>()) ColorRow(Tr("Cor ") + i++, Str(s, "Color", "#FFFFFFFF"), v => s.SetAttributeValue("Color", v));
        }
        if (t == "LinearGradient")
        {
            var p = Vec(b, "StartPoint", 0, 0); var q = Vec(b, "EndPoint", 1, 1);
            Slide(Tr("Ângulo °"), (Math.Atan2(q[1] - p[1], q[0] - p[0]) * 180 / Math.PI + 360) % 360, 0, 359, v =>
            {
                double a = v * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), k = .5 / Math.Max(Math.Abs(c), Math.Abs(s));
                b.SetAttributeValue("StartPoint", $"{F(.5 - c * k)},{F(.5 - s * k)}"); b.SetAttributeValue("EndPoint", $"{F(.5 + c * k)},{F(.5 + s * k)}");
            });
        }
    }

    void ShadowRows(XElement o)
    {
        Head(Tr("Sombra"));
        var list = Prop(o, "Effects")?.Elements("Effect").Where(e => Str(e, "Type") == "Shadow").ToList() ?? new();
        void Add(string color, double x, double y, double blur) => Edit(() => Prop(o, "Effects", true).Add(new XElement("Effect", new XAttribute("Type", "Shadow"), new XAttribute("Mode", "Shadow"),
            new XAttribute("Color", color), new XAttribute("Offset", $"{F(x)},{F(y)}"), new XAttribute("BlurAmount", F(blur)))), true);
        var pre = new WrapPanel { Margin = new(0, 0, 0, 6) };
        pre.Children.Add(Btn(Tr("+ Suave"), () => Add("#80000000", 0, 6, 8))); pre.Children.Add(Btn(Tr("+ Dura"), () => Add("#FF000000", 6, 6, 0))); pre.Children.Add(Btn(Tr("+ Brilho"), () => Add("#CCF2A541", 0, 0, 10)));
        props.Children.Add(pre);
        int i = 1;
        foreach (var fx in list)
        {
            var off = Vec(fx, "Offset", 0, 0); double dist = Math.Sqrt(off[0] * off[0] + off[1] * off[1]), ang = dist < .01 ? 45 : (Math.Atan2(off[1], off[0]) * 180 / Math.PI + 360) % 360;
            if (list.Count > 1) props.Children.Add(new TextBlock { Text = Tr("Sombra ") + i++, FontWeight = FontWeights.SemiBold, Margin = new(0, 4, 0, 4) });
            void Off() => fx.SetAttributeValue("Offset", $"{F(dist * Math.Cos(ang * Math.PI / 180))},{F(dist * Math.Sin(ang * Math.PI / 180))}");
            ColorRow(Tr("Cor"), Str(fx, "Color", "#FF000000"), v => fx.SetAttributeValue("Color", v));
            Slide(Tr("Distância"), dist, 0, 100, v => { dist = v; Off(); }, over: true); Slide(Tr("Ângulo °"), ang, 0, 359, v => { ang = v; Off(); });
            Slide(Tr("Desfoque"), Num(fx, "BlurAmount", 3), 0, 50, v => fx.SetAttributeValue("BlurAmount", F(v)), "0.0");
            Row("", Btn(Tr("Remover sombra"), () => Edit(() => { var p = fx.Parent; fx.Remove(); if (!p.HasElements) p.Remove(); }, true)));
        }
    }

    // ==================== palco ====================
    partial class StageView : FrameworkElement
    {
        readonly MainWindow m; ContainerVisual content; readonly DrawingVisual back = new(), over = new();
        double zoom = 1; Vector pan; bool fit = true;
        string mode; Point start; Rect startBox; Vector startPan; bool moved, creating; Size defBox;
        public StageView(MainWindow w) { m = w; ClipToBounds = true; Focusable = true; AddVisualChild(back); AddVisualChild(over); AddVisualChild(mark); InitText(); SizeChanged += (_, _) => Refresh(); }
        protected override int VisualChildrenCount => content == null ? 3 : 4;
        protected override Visual GetVisualChild(int i) => i == 0 ? back : i == VisualChildrenCount - 1 ? mark : i == 1 && content != null ? content : over;
        public void Fit() { fit = true; }
        public void ZoomTo(double z)
        {
            var c = new Vector(ActualWidth / 2, ActualHeight / 2); double k = z / zoom; fit = false; pan = c + (pan - c) * k; zoom = z; Refresh();
        }
        double W => Num(m.doc.Root, "Width", 1920); double H => Num(m.doc.Root, "Height", 1080);

        public void Refresh()
        {
            if (m.doc == null || ActualWidth < 10) return;
            if (fit) { zoom = Math.Min((ActualWidth - 48) / W, (ActualHeight - 48) / H); if (zoom <= 0) return; pan = new((ActualWidth - W * zoom) / 2, (ActualHeight - H * zoom) / 2); }
            var area = new Rect(pan.X, pan.Y, W * zoom, H * zoom);
            using (var dc = back.RenderOpen())
            {
                dc.DrawRectangle(StageBg, null, new Rect(RenderSize));
                var chk = new DrawingBrush(new DrawingGroup { Children = { new GeometryDrawing(B("#7C878B"), null, new RectangleGeometry(new Rect(0, 0, 2, 2))), new GeometryDrawing(B("#8B9599"), null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 1, 1)), new RectangleGeometry(new Rect(1, 1, 1, 1)) } }) } })
                { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute };
                dc.DrawRectangle(chk, null, area);
            }
            if (content != null) RemoveVisualChild(content);
            content = new ContainerVisual { Transform = new MatrixTransform(zoom, 0, 0, zoom, pan.X, pan.Y) };
            m.ren.Patience = m.timer.IsEnabled ? 12 : 1500; try { content.Children.Add(m.ren.Build(m.showStatic ? null : m.storyboard, m.time)); } finally { m.ren.Patience = 5000; }
            AddVisualChild(content);
            m.zoomSync = true; m.zoomBar.Value = zoom * 100; m.fitBtn.Content = $"{zoom * 100:0}%"; m.zoomSync = false;
            using (var dc = over.RenderOpen())
            {
                if (m.safe) foreach (var k in new[] { .035, .05 }) // ação 93% e título 90%
                    dc.DrawRectangle(null, new Pen(B("#B0FFFFFF"), 1), new Rect(area.X + area.Width * k, area.Y + area.Height * k, area.Width * (1 - 2 * k), area.Height * (1 - 2 * k)));
                if (m.sel != null && !m.timer.IsEnabled)
                {
                    var path = m.Animating && text == null ? Track(m.sel, m.storyboard, "Pos") : new();
                    if (path.Count > 1)
                    {
                        // caminho do movimento, pela âncora do objeto
                        var (fo, fx, fy) = Frame(CompOf(m.sel));
                        var an = Renderer.Place(m.sel, new Pose(0, 0, 1, 1, 0, 1), m.AnchorBoard).Anchor;
                        var pts = path.Select(k => new Point(pan.X + (fo.X + (an.X + k.A) * fx) * zoom, pan.Y + (fo.Y + (an.Y + k.B) * fy) * zoom)).ToList();
                        for (int i = 1; i < pts.Count; i++) dc.DrawLine(new Pen(B("#8FD0D5"), 1.5) { DashStyle = DashStyles.Dash }, pts[i - 1], pts[i]);
                        foreach (var q in pts) dc.DrawRectangle(B("#8FD0D5"), null, new Rect(q.X - 3, q.Y - 3, 6, 6));
                    }
                    var r = Screen(m.sel); dc.PushTransform(new RotateTransform(Angle(m.sel), r.X + r.Width / 2, r.Y + r.Height / 2)); dc.DrawRectangle(null, new Pen(B("#A0101417"), 1.5), r); dc.DrawRectangle(null, new Pen(Lit, 1.5) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, r); if (text == null) Label(dc, r);
                    if (CanRotate(m.sel) && text == null) { var q = RotAt(r); dc.DrawLine(new Pen(Lit, 1.5), new(q.X, r.Top), q); dc.DrawEllipse(Brushes.White, new Pen(MarkInk, 1.5), q, 5, 5); }
                    if (m.sel.Parent != null && text == null) foreach (var (_, p) in Handles(r)) dc.DrawRectangle(Brushes.White, new Pen(MarkInk, 1.5), new Rect(p.X - 4, p.Y - 4, 8, 8));
                    dc.Pop();
                    if (AnchorSeen)
                    {
                        var q = AnchorScr(m.sel); foreach (var pen in new[] { new Pen(Brushes.White, 4), new Pen(m.tool == "Anchor" ? Accent : Teal, 2) })
                        { dc.DrawEllipse(null, pen, q, 5, 5); dc.DrawLine(pen, new(q.X - 10, q.Y), new(q.X + 10, q.Y)); dc.DrawLine(pen, new(q.X, q.Y - 10), new(q.X, q.Y + 10)); }
                    }
                }
            }
            FitPen();
        }

        static readonly Brush Lit = B("#4CE07A"), MarkInk = B("#1E8A44");
        /// <summary>Etiqueta com o nome, no canto de cima da seleção.</summary>
        void Label(DrawingContext dc, Rect r)
        {
            var f = new FormattedText(Str(m.sel, "Name"), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.White, 1) { MaxTextWidth = 220, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis }; double w = f.Width + 10;
            if (CanRotate(m.sel) && r.Width / 2 - 8 < w) return; dc.DrawRectangle(MarkInk, null, new Rect(r.X - 1, r.Top - 18, w, 16)); dc.DrawText(f, new(r.X + 4, r.Top - 18)); // em objeto estreito, a etiqueta taparia a alça de girar
        }
        /// <summary>Origem e escala da composição do objeto, em coordenadas do título.</summary>
        (Point O, double Sx, double Sy) Frame(XElement comp)
        {
            var layer = comp.Parent?.Parent; if (layer == null || layer.Name != "Layer") return (new(0, 0), 1, 1);
            var (o, sx, sy) = Frame(CompOf(layer)); var b = VisBox(layer);
            return (new(o.X + b.X * sx, o.Y + b.Y * sy), sx * b.Width / Math.Max(1, Num(comp, "Width", b.Width)), sy * b.Height / Math.Max(1, Num(comp, "Height", b.Height)));
        }
        Rect Global(XElement o) { var (p, sx, sy) = Frame(CompOf(o)); var b = VisBox(o); return new(p.X + b.X * sx, p.Y + b.Y * sy, b.Width * sx, b.Height * sy); }
        Rect Screen(XElement o) { var g = Global(o); return new(pan.X + g.X * zoom, pan.Y + g.Y * zoom, g.Width * zoom, g.Height * zoom); }
        static IEnumerable<(string, Point)> Handles(Rect r)
        {
            double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            return new[] { ("NW", r.TopLeft), ("N", new Point(cx, r.Top)), ("NE", r.TopRight), ("E", new Point(r.Right, cy)), ("SE", r.BottomRight), ("S", new Point(cx, r.Bottom)), ("SW", r.BottomLeft), ("W", new Point(r.Left, cy)) };
        }

        /// <summary>Caixa do objeto como aparece agora, com a pose dos keyframes. Sem a rotação.</summary>
        Rect VisBox(XElement o)
        {
            var b = Renderer.Box(o); var k = m.PoseNow(o); var type = m.showStatic ? null : m.storyboard; var see = Renderer.Shown(o, type, m.time); double w = see.Width * Math.Abs(k.SX), h = see.Height * Math.Abs(k.SY);
            var c = Renderer.Place(o, k, type).Center; var with = Renderer.Carried(o, CompOf(o), type, m.time, false); if (!with.IsIdentity) { c = with.Transform(c); w *= with.Transform(new Vector(1, 0)).Length; h *= with.Transform(new Vector(0, 1)).Length; } return new(c.X - w / 2, c.Y - h / 2, w, h);
        }
        Point AnchorScr(XElement o) { var (p, sx, sy) = Frame(CompOf(o)); var a = Renderer.Place(o, m.PoseNow(o), m.AnchorBoard).Anchor; return new(pan.X + (p.X + a.X * sx) * zoom, pan.Y + (p.Y + a.Y * sy) * zoom); }
        void PutAnchor(Point p)
        {
            var (o, sx, sy) = Frame(CompOf(m.sel)); if (m.AnchorFor(m.sel, new(((p.X - pan.X) / zoom - o.X) / sx, ((p.Y - pan.Y) / zoom - o.Y) / sy)) is not { } a) return;
            double Grip(double v, double len) { if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) foreach (var g in new[] { 0, .5, 1 }) if (Math.Abs(v - g) * len * zoom < 8) return g; return v; } // gruda nas bordas e no centro; Alt solta
            SetAnchor(m.sel, Grip(a.X, a.LenX * sx), Grip(a.Y, a.LenY * sy), m.AnchorBoard);
        }
        double Angle(XElement o) => BaseRot(o) + m.PoseNow(o).Rot;
        bool CanRotate(XElement o) => !NoTurn(o) || m.Animating;
        static Point RotAt(Rect r) => new(r.X + r.Width / 2, r.Top - 24);
        static Point Turn(Point p, Rect r, double deg) => new RotateTransform(deg, r.X + r.Width / 2, r.Y + r.Height / 2).Transform(p);
        bool AnchorSeen => m.sel != null && text == null && (m.tool == "Anchor" || m.Animating || m.sel.Attribute(AnchorName) != null);
        /// <summary>A mira também se arrasta com a ferramenta normal. Em objeto muito pequeno ela taparia tudo, então ali vale mover.</summary>
        bool OnAnchor(Point p)
        {
            if (!AnchorSeen || (AnchorScr(m.sel) - p).Length > 9) return false; var r = Screen(m.sel); if (Math.Max(r.Width, r.Height) < 60) return false;
            return m.Animating || HandleAt(p) == null; // animando, a alça em cima da âncora não tem alavanca; fora disso, ela redimensiona
        }
        string HandleAt(Point p)
        {
            if (m.sel == null) return null; var r = Screen(m.sel); p = Turn(p, r, -Angle(m.sel));
            if (CanRotate(m.sel) && (RotAt(r) - p).Length < 9) return "rot";
            return Handles(r).Where(h => (h.Item2 - p).Length < 9).Select(h => h.Item1).FirstOrDefault();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
        XElement under; Rect startVis, startScr; Point startAnc; Vector anchorOff; Pose startPose; double startAng;
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && PressText(e.GetPosition(this), e.ClickCount, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))) { e.Handled = true; return; }
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && PressImage(e.GetPosition(this)) is { } pic) { e.Handled = true; Dispatcher.BeginInvoke(() => m.AskImage(pic)); return; }
            if (text == null) Focus();
            if (e.ChangedButton is MouseButton.Middle or MouseButton.Right) { start = e.GetPosition(this); mode = "pan"; startPan = pan; CaptureMouse(); return; }
            if (e.ChangedButton == MouseButton.Left) Down(e.GetPosition(this));
        }
        void Down(Point at)
        {
            start = at; moved = false; under = null; m.Stop(); mode = null;
            if (m.tool == "Anchor")
            {
                if (m.sel == null) { m.Select(Objects(m.doc.Root).LastOrDefault(o => Str(o, "Visible") != "False" && Str(o, "Locked") != "True" && Screen(o).Contains(start))); if (m.sel == null) return; }
                mode = "anchor"; anchorOff = AnchorScr(m.sel) - start; CaptureMouse(); if (anchorOff.Length < 12) return; // pegou na mira: arrasta
                anchorOff = new(); m.PushUndo(); moved = true; PutAnchor(start); m.dirty = true; Refresh(); return; // clicou longe: põe ali
            }
            if (m.tool != null)
            {
                m.PushUndo(); m.Insert(m.tool, null); var (fo, fx, fy) = Frame(CompOf(m.sel));
                var o = new Point(Math.Round(((start.X - pan.X) / zoom - fo.X) / fx, 1), Math.Round(((start.Y - pan.Y) / zoom - fo.Y) / fy, 1));
                defBox = Renderer.Box(m.sel).Size; m.sel.SetAttributeValue("Location", $"{F(o.X)},{F(o.Y)},0"); m.sel.SetAttributeValue("Dimensions", "1,1,0");
                creating = moved = true; mode = "SE";
            }
            else if (OnAnchor(start)) { mode = "anchor"; anchorOff = AnchorScr(m.sel) - start; }
            else mode = HandleAt(start);
            if (mode == null)
            {
                bool deep = Keyboard.Modifiers.HasFlag(ModifierKeys.Control); bool In(XElement o) { var r = Screen(o); return r.Contains(Turn(start, r, -Angle(o))); }
                if (!(m.sel != null && !deep && CompOf(m.sel) != m.doc.Root && In(m.sel)))
                {
                    var hit = (deep ? m.doc.AllObjects().Where(o => o.Name != "Layer") : Objects(m.doc.Root)).LastOrDefault(o => Str(o, "Visible") != "False" && Str(o, "Locked") != "True" && In(o));
                    // Arrastar move o selecionado, mesmo coberto por outro; só o clique simples troca a seleção.
                    if (m.sel != null && hit != null && !deep && In(m.sel)) under = hit; else if (hit != m.sel) m.Select(hit);
                }
                if (m.sel != null) mode = "move";
            }
            if (mode == null) return;
            startBox = Renderer.Box(m.sel); startVis = VisBox(m.sel); startScr = Screen(m.sel); startAnc = AnchorScr(m.sel); startPose = m.PoseNow(m.sel); startAng = Angle(m.sel); CaptureMouse(); if (creating) Refresh();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            m.mouseText.Text = $"X {(p.X - pan.X) / zoom:0}   Y {(p.Y - pan.Y) / zoom:0}";
            if (mode != null && IsMouseCaptured) { Drag(p); return; }
            if (text != null) { if (grab >= 0 && IsMouseCaptured) SelectTo(IndexAt(p)); Cursor = OverText(p) ? Cursors.IBeam : Cursors.Arrow; return; }
            if (m.tool != null) { Cursor = Cursors.Cross; return; }
            if (OnAnchor(p)) { Cursor = Cursors.Cross; ToolTip = Tr("Ponto de ancoragem: arraste para mudar"); return; } ToolTip = null;
            Cursor = HandleAt(p) switch { "NW" or "SE" => Cursors.SizeNWSE, "NE" or "SW" => Cursors.SizeNESW, "N" or "S" => Cursors.SizeNS, "E" or "W" => Cursors.SizeWE, "rot" => Cursors.Hand, _ => Cursors.Arrow };
        }
        void Drag(Point p)
        {
            var d = p - start; bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (mode == "pan") { fit = false; pan = startPan + d; Refresh(); return; }
            if (!moved && d.Length < 3) return;
            if (!moved) { m.PushUndo(); moved = true; }
            var (_, sx, sy) = Frame(CompOf(m.sel)); var b = startBox; var c = startAnc;
            if (mode == "anchor") PutAnchor(p + anchorOff);
            else if (mode == "move")
            {
                double x = startVis.X + d.X / zoom / sx, y = startVis.Y + d.Y / zoom / sy, cw = Num(CompOf(m.sel), "Width", W), ch = Num(CompOf(m.sel), "Height", H), tol = 7 / zoom;
                if (shift) { if (Math.Abs(d.X) > Math.Abs(d.Y)) y = startVis.Y; else x = startVis.X; } // Shift trava o eixo
                if (m.snap && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) // Alt desliga o ímã
                {
                    foreach (var s in new[] { 0, (cw - startVis.Width) / 2, cw - startVis.Width }) if (Math.Abs(x - s) < tol) x = s;
                    foreach (var s in new[] { 0, (ch - startVis.Height) / 2, ch - startVis.Height }) if (Math.Abs(y - s) < tol) y = s;
                }
                double mx = Math.Round(x - startVis.X, 1), my = Math.Round(y - startVis.Y, 1);
                if (m.Records(m.sel, "Pos")) m.WriteKey(m.sel, "Pos", startPose.X + mx, startPose.Y + my); else { m.sel.SetAttributeValue("Location", $"{F(b.X + mx)},{F(b.Y + my)},0"); m.Still(Tr("Posição")); }
            }
            else if (mode == "rot")
            {
                double a = startAng + Vector.AngleBetween(start - c, p - c); a = shift ? Math.Round(a / 15) * 15 : Math.Round(a, 1);
                if (m.Records(m.sel, "Rot")) m.WriteKey(m.sel, "Rot", a - (startAng - startPose.Rot), 0); else if (NoTurn(m.sel)) { m.Pinned(m.sel, () => m.sel.SetAttributeValue(StillRot, a == 0 ? null : F(a))); m.Still(Tr("Rotação")); }
                else { m.sel.SetAttributeValue("Location", $"{F(b.X)},{F(b.Y)},0"); SetBaseRot(m.sel, startAng - startPose.Rot); TurnBase(m.sel, a - startPose.Rot, m.AnchorBoard); m.Still(Tr("Rotação")); }
            }
            else if (!creating && m.Animating)
            {
                // Escala a partir da âncora, no eixo do próprio objeto.
                c = Turn(startAnc, startScr, -startAng);
                Vector q0 = Turn(start, startScr, -startAng) - c, q = Turn(p, startScr, -startAng) - c;
                double kx = Math.Max(.01, q.X * Math.Sign(q0.X) / Math.Max(1, Math.Abs(q0.X))), ky = Math.Max(.01, q.Y * Math.Sign(q0.Y) / Math.Max(1, Math.Abs(q0.Y)));
                if (Math.Abs(q0.X) < 4) kx = 1; if (Math.Abs(q0.Y) < 4) ky = 1; // alça em cima da âncora não tem alavanca
                if (m.scaleLink != shift) // travada: qualquer alça muda as duas; Shift inverte
                {
                    bool hz = mode.Contains((char)69) || mode.Contains((char)87), vt = mode.Contains((char)78) || mode.Contains((char)83);
                    kx = ky = hz && vt ? (q0.Length < 4 ? 1 : Math.Max(.01, q * q0 / q0.LengthSquared)) : hz ? kx : ky;
                }
                else {
                if (!mode.Contains('E') && !mode.Contains('W')) kx = 1; if (!mode.Contains('N') && !mode.Contains('S')) ky = 1; }
                m.PutScale(m.sel, Math.Round(startPose.SX * kx, 3), Math.Round(startPose.SY * ky, 3));
            }
            else
            {
                var dl = new RotateTransform(-startAng).Transform((Point)d); double dx = dl.X / zoom / sx / Math.Max(.01, startPose.SX), dy = dl.Y / zoom / sy / Math.Max(.01, startPose.SY);
                double l = b.Left, t = b.Top, r = b.Right, bt = b.Bottom;
                if (mode.Contains('W')) l = Math.Min(r - 1, l + dx); if (mode.Contains('E')) r = Math.Max(l + 1, r + dx);
                if (mode.Contains('N')) t = Math.Min(bt - 1, t + dy); if (mode.Contains('S')) bt = Math.Max(t + 1, bt + dy);
                if (mode.Length == 2 && shift && b.Width > 0) { double nh = (r - l) * b.Height / b.Width; if (mode.Contains('N')) t = bt - nh; else bt = t + nh; } // Shift mantém a proporção
                m.sel.SetAttributeValue("Location", $"{F(Math.Round(l, 1))},{F(Math.Round(t, 1))},0"); m.sel.SetAttributeValue("Dimensions", $"{F(Math.Max(1, Math.Round(r - l, 1)))},{F(Math.Max(1, Math.Round(bt - t, 1)))},0");
            }
            if (mode is "move" or "N" or "S" or "E" or "W" or "NW" or "NE" or "SW" or "SE" && !m.Records(m.sel, "Pos")) Follow.Absorb(m.sel); Follow.Apply(m.doc.Root);
            m.dirty = true; Refresh(); m.line.InvalidateMeasure(); m.line.InvalidateVisual();
        }
        protected override void OnMouseUp(MouseButtonEventArgs e) { if (grab >= 0) { grab = -1; ReleaseMouseCapture(); return; } var p = e.GetPosition(this); bool menu = e.ChangedButton == MouseButton.Right && mode == "pan" && (p - start).Length < 4; Up(p); if (menu && MenuAt(p) is { } c) { c.PlacementTarget = this; c.IsOpen = true; } }
        void Up(Point at)
        {
            if (creating)
            {
                creating = false; var b = Renderer.Box(m.sel);
                if ((at - start).Length < 5) b = new(b.Location, defBox); // só um clique: tamanho padrão
                m.sel.SetAttributeValue("Dimensions", $"{F(b.Width)},{F(b.Height)},0");
                if (m.sel.Name == "Layer") { Inner(m.sel).SetAttributeValue("Width", F(b.Width)); Inner(m.sel).SetAttributeValue("Height", F(b.Height)); }
                moved = false; mode = null; ReleaseMouseCapture(); m.PickTool(null); m.Changed(true, true); EditText(m.sel); return; // texto novo já pode ser escrito
            }
            bool did = moved && mode != "pan"; mode = null; moved = false; ReleaseMouseCapture(); if (did) m.Changed(true, false); else if (under != null && under != m.sel) m.Select(under); under = null;
        }
        /// <summary>Percorre o mesmo caminho do mouse real: apertar, arrastar e soltar.</summary>
        public Point TestAnchor => AnchorScr(m.sel);
        public Rect TestBox => Screen(m.sel);
        public void TestDrag(string part, Vector by)
        {
            var r = Screen(m.sel); var p = part == "move" ? new Point(r.X + r.Width / 3, r.Y + r.Height / 2) : part == "rot" ? RotAt(r) : part == "anchor" ? Turn(AnchorScr(m.sel), r, -Angle(m.sel)) : Handles(r).First(h => h.Item1 == part).Item2;
            p = Turn(p, r, Angle(m.sel)); Down(p); Drag(p + by); Up(p + by);
        }        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            var p = (Vector)e.GetPosition(this); double k = e.Delta > 0 ? 1.12 : 1 / 1.12; k = Math.Clamp(zoom * k, .05, 8) / zoom;
            fit = false; pan = p + (pan - p) * k; zoom *= k; Refresh();
        }
    }

    // ---------- testes ----------
    public void Snapshot(string file)
    {
        SetDoc(TitleDoc.New(), null); Select(doc.AllObjects().First(o => Str(o, "Name") == "Nome")); time = .7; BuildProps(); SnapWindow(file);
        tabs.SelectedIndex = 1; SnapWindow(file.Replace("janela", "formato")); tabs.SelectedIndex = 3; SnapWindow(file.Replace("janela", "animar")); tabs.SelectedIndex = 0;
    }
    public void SnapKeys(string file)
    {
        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 3; Select(doc.AllObjects().First(o => Str(o, "Name") == "Painel"));
        Seek(.5); stage.TestDrag("move", new(60, -60)); ToggleTrack(sel, "Scale"); Seek(.8); stage.TestDrag("SE", new(40, 20)); Seek(.65); keySel.Add(new(sel, "Scale", .8)); SetAnchor(sel, 0, .5); PickTool("Anchor"); BuildProps(); SnapWindow(file); PickTool(null); tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null);
    }
    public void SnapAnim(string file)
    {
        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 3; var o = doc.AllObjects().First(x => Str(x, "Name") == "Nome"); foreach (var p in KeyProps) SetTrack(o, storyboard, p.Id, new());
        Select(o); Seek(0); AddAnim("Fly"); Seek(.6); AddAnim("Zoom"); UpdateLayout(); line.TestPick(Anims(doc.Root, storyboard).First(a => a.Name == "Fly"), o); SnapWindow(file); tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null);
    }
    void SnapWindow(string file)
    {
        var root = (FrameworkElement)Content; Content = null;
        var host = new Border { Child = root, Background = Paper, Width = 1440, Height = 900 };
        TextElementFont(host);
        for (int i = 0; i < 2; i++) { host.Measure(new(1440, 900)); host.Arrange(new(0, 0, 1440, 900)); host.UpdateLayout(); stage.Refresh(); }
        var rt = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32); rt.Render(host);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt)); using (var f = File.Create(file)) enc.Save(f);
        host.Child = null; Content = root;
    }
    public IEnumerable<(string Name, bool Ok)> LiveUiTest(string dir, string file)
    {
        var a = Live.AddTitle(System.IO.Path.Combine(dir, "vivo.faixa")); yield return ("carregar título cria o controle", a != null && Live.Show.Widgets.Count == 1);
        var li = Live.AddWidget("Lista"); li.W.Links = new() { a + "/Nome", a + "/Cargo" }; li.W.Text = "Rui Costa | Repórter\nLia Melo | Médica"; li.Refresh(); li.TestSelect(1);
        yield return ("lista preenche os dois campos", Live.Value(a + "/Nome") == "Lia Melo" && Live.Value(a + "/Cargo") == "Médica");
        var pl = Live.AddWidget("Placar"); pl.W.Links = new() { a + "/Cargo" }; pl.TestScore(3); yield return ("placar escreve no campo", Live.Value(a + "/Cargo") == "3");
        Live.AddWidget("Cronômetro"); Live.AddWidget("Relógio"); var bt = Live.AddWidget("Botão"); bt.W.Hotkey = "F1"; bt.Refresh();
        yield return ("tecla de atalho aciona o botão", Live.Key("F1", true)); li.TestSelect(0);
        var back = Faixa.Show.Parse(Live.Show.Json()); yield return ("painel salvo reabre igual", back.Json() == Live.Show.Json());
        var f2 = System.IO.Path.Combine(dir, "vivo2.faixa"); File.Copy(System.IO.Path.Combine(dir, "vivo.faixa"), f2, true); var d2 = Live.AddTitle(f2); Live.Set(d2 + "/Cargo", "Digitado no painel");
        SetDoc(TitleDoc.Load(f2), f2); Select(doc.AllObjects().First(o => Str(o, "Name") == "Nome")); string was = Str(sel, "Text");
        TextBox Find(DependencyObject o) => o is TextBox t && t.Text == was && t.AcceptsReturn ? t : LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().Select(Find).FirstOrDefault(x => x != null);
        var typed = Find(tabBody[Tr("Início")]); if (typed != null) typed.Text = "Nome novo"; ToLive(); Live.Engine.Grab();
        string Air(string n) => Str(Live.Get(d2).Doc.AllObjects().First(o => Str(o, "Name") == n), "Text");
        yield return ("texto editado vai ao vivo", typed != null && Live.Value(d2 + "/Nome") == "Nome novo" && Air("Nome") == "Nome novo");
        yield return ("lista mantém a posição ao levar título", li.ListIndex == 0); yield return ("texto digitado no painel continua", Live.Value(d2 + "/Cargo") == "Digitado no painel" && Air("Cargo") == "Digitado no painel");
        Edit(() => sel.SetAttributeValue("Text", "Outro nome")); Save(false); Live.Engine.Grab(); yield return ("salvar também atualiza o título carregado", Live.Value(d2 + "/Nome") == "Outro nome" && Air("Nome") == "Outro nome" && Live.TestBoxes(d2 + "/Nome").All(x => x == "Outro nome") && Live.TestBoxes(d2 + "/Nome").Any());
        SetDoc(TitleDoc.New(), null);
        Mode(true); var end = DateTime.Now.AddSeconds(2.5); while (DateTime.Now < end) { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(10); }
        yield return ("botão colocou o título no ar", Live.OnAir); SnapWindow(file); Mode(false); Live.Dirty = false; Live.Close();
    }
    void TextElementFont(DependencyObject d) { System.Windows.Documents.TextElement.SetFontFamily(d, FontFamily); System.Windows.Documents.TextElement.SetFontSize(d, FontSize); }

    public IEnumerable<(string Name, bool Ok)> UiTest()
    {
        int n = doc.AllObjects().Count(); var before = doc.Root.ToString();
        sel = null; Edit(() => Insert("TextBlock", null), true, true); yield return ("adicionar texto", doc.AllObjects().Count() == n + 1);
        Edit(() => Insert("Layer", null), true, true); Edit(() => Insert("Rectangle", null), true, true); yield return ("objeto entra na camada", CompOf(sel) != doc.Root);
        time = 1; AddKeys(); yield return ("criar keyframe", KeyTimes(sel, storyboard).Single() == 1);
        AddAnim(); yield return ("animação de objeto interno fica na raiz", doc.Root.Elements("Storyboard").Descendants().Any(a => Str(a, "Object") == Str(sel, "Name")) && !Inner(CompOf(sel).Parent.Parent).Elements("Storyboard").Any());
        Duplicate(); yield return ("duplicar com nome único", doc.AllObjects().Select(o => Str(o, "Name")).Distinct().Count() == doc.AllObjects().Count());
        var c = CompOf(sel); Rename(sel, "Novo nome"); yield return ("renomear atualiza animações", Anims(c, storyboard).Any(a => Str(a, "Object") == "Novo nome"));
        foreach (var o in doc.AllObjects().ToList()) Select(o);
        while (undo.Count > 0) Undo();
        yield return ("desfazer volta ao início", doc.Root.ToString() == before);
        dirty = false;
    }
}
