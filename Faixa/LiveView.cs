using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Faixa;

/// <summary>Modo ao vivo: monitores, títulos carregados e páginas de controles montáveis.</summary>
public partial class LiveView : DockPanel
{
    static SolidColorBrush B(string c) { var b = new SolidColorBrush(Renderer.Col(c)); b.Freeze(); return b; }
    static readonly Brush Ink = B("#E8EBEE"), Soft = B("#98A3AD"), Panel = B("#262B30"), Card = B("#2E343A"), Line = B("#4A525B"), Face = B("#3A4149"), Bar = B("#1B1F23"), Air = B("#D63B30"), Main = B("#1D6FB5"), OnGreen = B("#2E8B4A"), Wait = B("#D98A1F"), Dark = B("#111417");
    static Brush Dots()
    {
        var d = new DrawingBrush(new DrawingGroup { Children = { new GeometryDrawing(B("#1F2429"), null, new RectangleGeometry(new(0, 0, 20, 20))), new GeometryDrawing(B("#3B434B"), null, new EllipseGeometry(new Point(10, 10), 1, 1)) } })
        { TileMode = TileMode.Tile, Viewport = new(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, 20, 20), ViewboxUnits = BrushMappingMode.Absolute }; d.Freeze(); return d;
    }

    public readonly LiveEngine Engine = new();
    public Show Show = new(); public string ShowPath; public bool Dirty;
    readonly Dictionary<string, LiveTitle> titles = new();
    readonly Dictionary<string, string> values = new(); // último valor de cada campo ligado
    readonly List<WidgetView> views = new(); readonly List<string> undo = new();
    readonly Image pgm = new() { Stretch = Stretch.Uniform }, cue = new() { Stretch = Stretch.Uniform };
    readonly StackPanel titleList = new(); readonly StackPanel pages = new() { Orientation = Orientation.Horizontal };
    readonly Canvas board = new() { Background = Dots(), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
    readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly TextBlock info = new() { Foreground = Soft, VerticalAlignment = VerticalAlignment.Center };
    readonly System.Windows.Shapes.Ellipse dot = new() { Width = 10, Height = 10, Fill = Soft, Margin = new(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock empty = new() { Text = Tr("Clique em + Carregar para trazer um título.\nO controle dele aparece aqui, pronto para operar."), Foreground = Soft, FontSize = 15, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly Button addMenu, undoBtn;
    readonly Button ndiBtn; readonly ToggleButton assemble = new() { Content = Tr("Editar painel"), IsChecked = false, BorderBrush = Line, Background = Face, Padding = new(12, 5, 12, 5), ToolTip = Tr("Mover, configurar e adicionar controles") };
    int page; string cued;

    public static readonly string[] Types = { "Título", "Botão", "Texto", "Lista", "Dados", "Placar", "Cronômetro", "Relógio", "Imagem", "Rótulo", "Região" };
    static readonly Dictionary<string, string> About = new() { ["Título"] = Tr("Título: entra, sai e textos"), ["Botão"] = Tr("Botão: uma ação ou uma sequência"), ["Texto"] = Tr("Texto: um campo com textos guardados"), ["Lista"] = Tr("Lista: nomes prontos para chamar"), ["Dados"] = Tr("Dados: planilha, CSV, JSON ou XML"), ["Região"] = Tr("Região: agrupa controles") };

    static Button Btn(string t, Action a, Brush bg = null)
    {
        var b = new Button { Content = t, Padding = new(10, 5, 10, 5), Margin = new(0, 0, 6, 0), Background = bg ?? Face, Foreground = bg == null ? Ink : Brushes.White, BorderBrush = bg ?? Line };
        b.Click += (_, _) => a(); return b;
    }

    public LiveView()
    {
        Background = Panel; Resources = Theme.Styles(true); TextBlock.SetForeground(this, Ink);
        ndiBtn = Btn(Tr("Ligar NDI"), ToggleNdi, Main); hdmiBtn = Btn(Tr("Ligar HDMI"), ToggleHdmi, Main); hdmiBtn.ToolTip = Tr("Manda os títulos para os monitores escolhidos em Saídas");
        // topo: páginas à esquerda, saída à direita
        var bar = new DockPanel { Margin = new(12, 7, 12, 7), LastChildFill = false };
        void R(UIElement e) { SetDock(e, Dock.Right); bar.Children.Add(e); }
        SetDock(pages, Dock.Left); bar.Children.Add(pages);
        var off = Btn(Tr("Tirar tudo do ar"), Engine.OutAll, Air); off.Margin = new(0); R(off);
        R(new Border { Width = 18 }); R(ndiBtn); R(hdmiBtn); var cfg = Btn(Tr("Saídas"), OutSetup); cfg.ToolTip = Tr("NDI, HDMI para mesas de corte e endereço do vMix"); R(cfg);
        info.Margin = new(0, 0, 10, 0); info.MaxWidth = 420; info.TextTrimming = TextTrimming.CharacterEllipsis; R(info); R(dot);
        var barB = new Border { Child = bar, Background = Bar }; SetDock(barB, Dock.Top); Children.Add(barB);

        // esquerda: monitores e títulos
        var left = new DockPanel { Width = 320, Margin = new(12) };
        UIElement Mon(string t, Image im, Brush c) => new Border { Margin = new(0, 0, 0, 10), BorderBrush = c, BorderThickness = new(2), CornerRadius = new(4), Background = c, Child = new StackPanel { Children = { new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new(7, 1, 0, 3) }, new Border { Background = Dark, Height = 178, Child = im } } } };
        var mons = new StackPanel { Children = { Mon(Tr("No ar"), pgm, Air), Mon(Tr("Prévia"), cue, OnGreen) } }; SetDock(mons, Dock.Top); left.Children.Add(mons);
        var cap = new DockPanel { Margin = new(0, 2, 0, 6) }; var addT = Btn(Tr("+ Carregar"), LoadDialog); addT.Margin = new(0); SetDock(addT, Dock.Right); cap.Children.Add(addT);
        cap.Children.Add(new TextBlock { Text = Tr("Títulos"), Foreground = Ink, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); SetDock(cap, Dock.Top); left.Children.Add(cap);
        left.Children.Add(new ScrollViewer { Content = titleList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        SetDock(left, Dock.Left); Children.Add(left);

        // centro: painel; os comandos de montagem só aparecem ao editar
        var tools = new DockPanel { Margin = new(0, 12, 12, 8), LastChildFill = false }; SetDock(assemble, Dock.Right); tools.Children.Add(assemble);
        addMenu = Theme.MenuButton(Tr("+ Adicionar controle"), () => Types.Select(t => (About.GetValueOrDefault(t, Tr(t)), (string)null, (Action)(() => AddWidget(t))))); addMenu.Background = Main; addMenu.BorderBrush = Main; addMenu.Foreground = Brushes.White; addMenu.Margin = new(0, 0, 6, 0); SetDock(addMenu, Dock.Left); tools.Children.Add(addMenu);
        undoBtn = Btn(Tr("Desfazer"), Undo); undoBtn.ToolTip = "Ctrl+Z"; SetDock(undoBtn, Dock.Left); tools.Children.Add(undoBtn);
        assemble.Click += (_, _) => Assemble(assemble.IsChecked == true);
        SetDock(tools, Dock.Top); Children.Add(tools);
        scroll.Content = board; scroll.SizeChanged += (_, _) => Extent(); board.MouseRightButtonUp += (_, e) => BoardMenu(e.GetPosition(board)).IsOpen = true;
        Children.Add(new Border { Child = new Grid { Children = { scroll, empty } }, BorderBrush = Line, BorderThickness = new(1), Margin = new(0, 0, 12, 12) });

        Engine.Program += b => Dispatcher.BeginInvoke(() => { pgm.Source = b; Engine.MonitorShown(); });
        Engine.Cue += b => Dispatcher.BeginInvoke(() => cue.Source = b);
        Engine.StateChanged += () => Dispatcher.BeginInvoke(RefreshState);
        Engine.Error += m => Dispatcher.BeginInvoke(() => Warn(m));
        Apply(new Show(), null);
    }

    public bool Assembling => assemble.IsChecked == true;
    public bool OnAir => titles.Values.Any(t => t.Phase != "off");
    public void Assemble(bool on) { assemble.IsChecked = on; foreach (var v in views) v.Refresh(); RefreshState(); RefreshPages(); }
    void Warn(string m) { info.Text = m; info.Foreground = Wait; }

    // ---------- painel ----------
    void Apply(Show s, string path)
    {
        foreach (var v in views) v.Stop(); views.Clear(); board.Children.Clear(); titles.Clear(); values.Clear(); Engine.Clear(); undo.Clear();
        Show = s; ShowPath = path; page = 0; cue.Source = null; cued = null;
        if (s.Pages.Count == 0) s.Pages.Add(Tr("Página 1"));
        var missing = new List<string>();
        foreach (var t in s.Titles) if (!LoadTitle(t)) missing.Add(t.Path);
        // Textos digitados da última vez voltam, a não ser que o título tenha mudado no arquivo.
        foreach (var (k, t) in s.Texts) if (values.TryGetValue(k, out var file) && file == t.File) Set(k, t.Now);
        foreach (var w in s.Widgets) AddView(w);
        Dirty = false; RefreshPages(); RefreshState();
        if (missing.Count > 0) MessageBox.Show(Tr("Títulos não encontrados ou inválidos:\n") + string.Join("\n", missing), "Faixa");
    }

    string why = "";
    /// <summary>O que o painel faz quando o .mov deste título termina. Nulo se o título não é um .mov.</summary>
    public string MovieEnd(string title) => Show.Titles.FirstOrDefault(t => t.Name == title) is { } t && TitleDoc.IsMovie(t.Path) ? t.End : null;
    public void SetMovieEnd(string title, string end) { var t = Show.Titles.FirstOrDefault(t => t.Name == title); if (t == null || t.End == end) return; t.End = end; Dirty = true; Reload(t.Path); }
    bool LoadTitle(ShowTitle st)
    {
        try
        {
            var t = LiveTitle.Load(st.Name, st.Path, st.End); titles.TryGetValue(st.Name, out var before); titles[st.Name] = t; Engine.Add(t);
            foreach (var f in t.Fields.Where(f => f.Kind == "Texto"))
            {
                string k = st.Name + "/" + f.Name;
                // O que mudou no arquivo vence. O que não mudou mantém o texto digitado no painel.
                bool edited = before?.Fields.FirstOrDefault(x => x.Name == f.Name && x.Kind == f.Kind) is not { } was || was.Value != f.Value;
                if (!edited && values.TryGetValue(k, out var old)) { Engine.Set(st.Name, f.Name, old, true); continue; }
                values[k] = f.Value; foreach (var v in views) v.ValueChanged(k, f.Value);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException) { why = ex is InvalidDataException ? "\n" + ex.Message : ""; return false; }
    }

    void LoadDialog()
    {
        var d = new OpenFileDialog { Filter = Tr("Títulos e vídeos (*.faixa;*.gtzip;*.mov)|*.faixa;*.gtzip;*.mov"), Multiselect = true };
        if (d.ShowDialog() == true) foreach (var f in d.FileNames) AddTitle(f);
    }

    /// <summary>Carrega um título e já cria o controle dele. Se o arquivo já estiver no painel, só recarrega.</summary>
    public string AddTitle(string file)
    {
        var old = Show.Titles.FirstOrDefault(t => string.Equals(t.Path, file, StringComparison.OrdinalIgnoreCase));
        if (old != null) { Reload(file); Cue(old.Name); return old.Name; } // só os controles deste título são refeitos; listas mantêm a posição
        string b = Path.GetFileNameWithoutExtension(file).Replace("/", "-"), n = b; int i = 2; while (titles.ContainsKey(n)) n = b + " " + i++;
        var st = new ShowTitle { Name = n, Path = file };
        if (!LoadTitle(st)) { MessageBox.Show(Tr("Não foi possível carregar ") + file + why, "Faixa"); return null; }
        Show.Titles.Add(st); int fields = titles[n].Fields.Count(f => f.Kind == "Texto");
        var w = new Widget { Type = "Título", Name = n, Title = n, W = 300, H = Math.Min(420, 104 + 54 * fields) }; Mark(); Place(w);
        Show.Widgets.Add(w); AddView(w); RefreshState(); Cue(n); return n;
    }
    public void Reload(string file) { var t = Show.Titles.FirstOrDefault(t => string.Equals(t.Path, file, StringComparison.OrdinalIgnoreCase)); if (t != null) { LoadTitle(t); Engine.Order(Show.Titles.Select(x => x.Name).ToList()); foreach (var v in views) if (v.W.Type == "Título" && v.W.Title == t.Name) v.Refresh(); if (cued == t.Name) Cue(cued); } }

    void Place(Widget w)
    {
        w.Page = page; double bw = Math.Max(700, scroll.ActualWidth);
        for (double y = 20; y < 3000; y += 20) for (double x = 20; x + w.W < bw; x += 20)
            if (!Show.Widgets.Any(o => o.Page == page && o.Type != "Região" && x < o.X + o.W + 10 && o.X < x + w.W + 10 && y < o.Y + o.H + 10 && o.Y < y + w.H + 10)) { w.X = x; w.Y = y; return; }
    }
    public WidgetView AddWidget(string type, Point? at = null)
    {
        var w = new Widget { Type = type, Name = Lang.Name(type), W = type switch { "Botão" or "Rótulo" => 160, "Região" => 560, "Lista" or "Dados" or "Texto" => 300, _ => 260 }, H = type switch { "Botão" => 90, "Rótulo" => 70, "Lista" or "Dados" => 260, "Texto" => 90, "Cronômetro" => 210, "Região" => 320, _ => 160 } };
        if (type == "Lista") w.Text = Tr("Nome 1 | Cargo 1\nNome 2 | Cargo 2"); if (type == "Rótulo") w.Text = Lang.Name("Rótulo"); if (type == "Placar") w.Steps = "1,2,3"; if (type == "Região") w.Color = "#FF56616C";
        if (type is "Lista" or "Texto") w.Send = "Digitando"; if (type is "Título" or "Botão") w.Title = titles.Keys.FirstOrDefault() ?? "";
        Mark(); Place(w); if (at is { } p) { w.X = Math.Round(p.X / 10) * 10; w.Y = Math.Round(p.Y / 10) * 10; } Show.Widgets.Add(w); var v = AddView(w); RefreshState(); return v;
    }
    WidgetView AddView(Widget w) { var v = new WidgetView(this, w); views.Add(v); board.Children.Add(v); v.Visibility = w.Page == page ? Visibility.Visible : Visibility.Collapsed; Extent(); return v; }
    public void RemoveWidget(WidgetView v) { Mark(); Discard(v); RefreshState(); }
    void Discard(WidgetView v) { v.Stop(); views.Remove(v); board.Children.Remove(v); Show.Widgets.Remove(v.W); Extent(); }
    static Widget Clone(Widget w) => System.Text.Json.JsonSerializer.Deserialize<Widget>(System.Text.Json.JsonSerializer.Serialize(w));
    public void Copy(WidgetView v) { var w = Clone(v.W); w.Hotkey = ""; w.Keys.Clear(); Mark(); Place(w); Show.Widgets.Add(w); AddView(w); }
    /// <summary>O painel cresce para caber tudo, e a rolagem aparece.</summary>
    void Extent() { var l = Show.Widgets.Where(w => w.Page == page).ToList(); board.MinWidth = l.Count == 0 ? 0 : l.Max(w => w.X + w.W) + 10; board.MinHeight = l.Count == 0 ? 0 : l.Max(w => w.Y + w.H) + 10; }

    ContextMenu BoardMenu(Point at)
    {
        var c = new ContextMenu { PlacementTarget = board, Placement = PlacementMode.MousePoint }; foreach (var t in Types) { var i = new MenuItem { Header = Tr("Adicionar ") + About.GetValueOrDefault(t, Tr(t)) }; i.Click += (_, _) => { if (!Assembling) Assemble(true); AddWidget(t, at); }; c.Items.Add(i); } return c;
    }

    // ---------- desfazer do painel ----------
    /// <summary>Guarda o painel como está, antes de uma mudança.</summary>
    public void Mark() { undo.Add(Show.Snap(new Show { Titles = Show.Titles, Widgets = Show.Widgets, Pages = Show.Pages })); if (undo.Count > 40) undo.RemoveAt(0); Dirty = true; if (undoBtn != null) undoBtn.IsEnabled = true; }
    /// <summary>Volta um passo. Controles que continuam existindo não são refeitos do zero: um cronômetro rodando segue rodando.</summary>
    public void Undo()
    {
        if (undo.Count == 0) return; var back = Show.Parse(undo[^1]); undo.RemoveAt(undo.Count - 1); var left = views.ToList(); var next = new WidgetView[back.Widgets.Count]; Show.Pages = back.Pages; Stack(back.Titles.Select(t => t.Name).ToList()); page = Math.Min(page, Show.Pages.Count - 1);
        for (int pass = 0; pass < 2; pass++) for (int i = 0; i < next.Length; i++)
        {
            if (next[i] != null) continue; var w = back.Widgets[i]; string j = Show.Snap(w); var v = left.FirstOrDefault(x => pass == 0 ? Show.Snap(x.W) == j : x.W.Type == w.Type && x.W.Name == w.Name) ?? (pass == 1 ? left.FirstOrDefault(x => x.W.Type == w.Type && x.W.X == w.X && x.W.Y == w.Y) : null);
            if (v == null) continue; left.Remove(v); next[i] = v; if (pass == 0) back.Widgets[i] = v.W; else v.Use(w);
        }
        Show.Widgets = back.Widgets; foreach (var v in left) { v.Stop(); board.Children.Remove(v); }
        views.Clear(); for (int i = 0; i < next.Length; i++) if (next[i] != null) views.Add(next[i]); else AddView(back.Widgets[i]);
        Dirty = true; GoPage(page); RefreshState();
    }

    void GoPage(int n) { page = n; foreach (var v in views) v.Visibility = v.W.Page == page ? Visibility.Visible : Visibility.Collapsed; Extent(); RefreshPages(); }
    void RefreshPages()
    {
        pages.Children.Clear();
        for (int i = 0; i < Show.Pages.Count; i++)
        {
            int n = i; var b = Btn(Show.Pages[i], () => GoPage(n), i == page ? Main : null);
            b.ToolTip = Tr("Botão direito: renomear ou excluir"); b.MouseRightButtonUp += (_, _) =>
            {
                var c = new ContextMenu { PlacementTarget = b }; void Add(string t, Action a, bool on = true) { var m = new MenuItem { Header = t, IsEnabled = on }; m.Click += (_, _) => a(); c.Items.Add(m); }
                Add(Tr("Renomear..."), () => { var s = Dialogs.Ask(Tr("Nome da página"), Show.Pages[n]); if (!string.IsNullOrWhiteSpace(s)) { Mark(); Show.Pages[n] = s; RefreshPages(); } }); Add(Tr("Excluir a página e os controles dela"), () => RemovePage(n), Show.Pages.Count > 1); c.IsOpen = true;
            };
            pages.Children.Add(b);
        }
        if (Assembling) pages.Children.Add(Btn(Tr("+ Página"), () => { Mark(); Show.Pages.Add(Tr("Página ") + (Show.Pages.Count + 1)); GoPage(Show.Pages.Count - 1); }));
        undoBtn.IsEnabled = undo.Count > 0;
    }
    public void RemovePage(int n)
    {
        if (Show.Pages.Count < 2) return; Mark(); foreach (var v in views.Where(v => v.W.Page == n).ToList()) Discard(v);
        Show.Pages.RemoveAt(n); foreach (var w in Show.Widgets) if (w.Page > n) w.Page--; GoPage(Math.Min(page > n ? page - 1 : page, Show.Pages.Count - 1)); RefreshState();
    }

    void RefreshState()
    {
        if (row == null) titleList.Children.Clear(); // com um título na mão, a lista espera soltar
        if (row == null) foreach (var t in Show.Titles.AsEnumerable().Reverse().ToList())
        {
            if (!titles.TryGetValue(t.Name, out var lt)) continue; bool on = lt.Phase is "in" or "on";
            var row = new DockPanel { Margin = new(0, 0, 0, 5), Tag = t.Name }; if (Assembling) row.Children.Add(RowGrip(row));
            var x = Btn("×", () => { if (lt.Phase != "off") { info.Text = Tr("Tire o título do ar antes de remover."); return; } Show.Titles.Remove(t); titles.Remove(t.Name); Engine.Remove(t.Name); Dirty = true; RefreshState(); }); x.Margin = new(0); x.ToolTip = Tr("Remover do painel"); SetDock(x, Dock.Right); x.Visibility = Assembling ? Visibility.Visible : Visibility.Collapsed; row.Children.Add(x);
            var go = Btn(on ? Tr("Sai") : Tr("Entra"), () => Title("Alternar", t.Name), on ? Air : Main); go.Width = 60; SetDock(go, Dock.Right); row.Children.Add(go);
            var nm = Btn(t.Name, () => Cue(t.Name)); nm.HorizontalContentAlignment = HorizontalAlignment.Left; nm.ToolTip = Tr("Ver na prévia"); row.Children.Add(nm); titleList.Children.Add(row);
        }
        ndiBtn.Content = Engine.NdiOn ? Tr("Desligar NDI") : Tr("Ligar NDI"); ndiBtn.Background = ndiBtn.BorderBrush = Engine.NdiOn ? Air : Main; dot.Fill = Engine.NdiOn || Engine.HdmiOn && Engine.HdmiMissing == "" ? B("#43B565") : Engine.HdmiOn ? Wait : Soft;
        hdmiBtn.Visibility = Show.Hdmi == HdmiOut.Off ? Visibility.Collapsed : Visibility.Visible; hdmiBtn.Content = Engine.HdmiOn ? Tr("Desligar HDMI") : Tr("Ligar HDMI"); hdmiBtn.Background = hdmiBtn.BorderBrush = Engine.HdmiOn ? Air : Main;
        addMenu.Visibility = undoBtn.Visibility = Assembling ? Visibility.Visible : Visibility.Hidden; empty.Visibility = Show.Widgets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        info.Foreground = Soft; info.Text = Engine.NdiOn ? TrF($"{Show.NdiName}, {Show.NdiFps} fps: {Engine.Connections} conectado(s)") : Tr("NDI desligado"); info.Text += HdmiState();
        foreach (var v in views) v.RefreshState();
    }

    void OutSetup() { var (f, back) = OutForm(); bool ok = f.Run(); if (ok) Engine.HdmiTest(false); else back(); }
    (Dialogs.Form, Action) OutForm()
    {
        var f = new Dialogs.Form(Tr("Saídas")); string n = Show.NdiName, x = Show.VmixUrl; int r = Show.NdiFps;
        f.Text(Tr("Nome da saída NDI"), n, v => { if (v != "") n = v; }); f.Combo(Tr("Quadros por segundo"), r.ToString(), new[] { "25", "30", "50", "60" }, v => r = int.Parse(v)); f.Text(Tr("Endereço do vMix, para os comandos dos botões"), x, v => { if (v != "") x = v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : "http://" + v; });
        var back = HdmiSetup(f, SetHdmi);
        f.OnCommit(() =>
        {
            if (x != Show.VmixUrl) { Show.VmixUrl = x; Dirty = true; } if (n == Show.NdiName && r == Show.NdiFps) return;
            Show.NdiName = n; Show.NdiFps = r; Dirty = true; if (Engine.NdiOn) Engine.StartNdi(n, r); RefreshState();
        });
        return (f, back);
    }

    void ToggleNdi()
    {
        if (Engine.NdiOn) { Engine.StopNdi(); return; }
        if (!Ndi.Installed && !askNdi()) return;
        Engine.StartNdi(Show.NdiName, Show.NdiFps);
    }

    // ---------- campos ----------
    public IEnumerable<string> TitleNames => titles.Keys;
    public LiveTitle Get(string n) => n != null && titles.TryGetValue(n, out var t) ? t : null;
    public IEnumerable<string> FieldKeys(string kind) => titles.Values.SelectMany(t => t.Fields.Where(f => f.Kind == kind).Select(f => t.Name + "/" + f.Name));
    public byte[] TestCue() { if (cue.Source is not BitmapSource b) return null; var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0); return px; }
    public WidgetView TestView(string type) => views.First(v => v.W.Type == type);
    public IEnumerable<string> TestBoxes(string key) => views.Select(v => v.BoxText(key)).Where(x => x != null).ToList();
    public string Value(string key) => key != null && values.TryGetValue(key, out var v) ? v : "";
    static (string, string) Split(string key) { int i = key.IndexOf('/'); return i < 0 ? (key, "") : (key[..i], key[(i + 1)..]); }
    public void Set(string key, string value, bool cut = false)
    {
        if (values.TryGetValue(key, out var old) && old == value) return;
        values[key] = value; var (t, o) = Split(key); Engine.Set(t, o, value, cut); if (cued == t) Engine.SetCue(t);
        foreach (var v in views.ToList()) v.ValueChanged(key, value);
    }
    public void SetImage(string key, string file) { var (t, o) = Split(key); Engine.SetImage(t, o, file); if (cued == t) Engine.SetCue(t); }
    public void Cue(string n) { cued = n; Engine.SetCue(n); }

    // ---------- ações ----------
    public void Title(string action, string title) { switch (action) { case "Entrar": Engine.In(title, Offs(title)); break; case "Sair": Engine.Out(title); break; case "Tirar tudo": Engine.OutAll(); break; default: Engine.Toggle(title, Offs(title)); break; } }
    /// <summary>Quem sai do ar quando este título entra, por qualquer botão, tecla ou sequência.</summary>
    HashSet<string> Offs(string title) => Show.Widgets.Where(w => w.Type == "Título" && w.Title == title).SelectMany(w => w.Offs).ToHashSet();
    public static readonly string[] Steps = { "Entrar", "Sair", "Alternar", "Tirar tudo", "Esperar", "Escrever texto", "Acionar controle", "Ir para a página", "Comando do vMix" };
    public IEnumerable<string> StepTargets(string step) => step switch { "Entrar" or "Sair" or "Alternar" => TitleNames, "Escrever texto" => FieldKeys("Texto"), "Acionar controle" => Show.Widgets.Where(w => w.Type is not ("Rótulo" or "Região" or "Relógio")).Select(w => w.Name).Distinct(), "Ir para a página" => Show.Pages, _ => Enumerable.Empty<string>() };
    /// <summary>Faz um passo da sequência de um botão.</summary>
    internal async Task Do(Cmd c, CancellationToken stop)
    {
        switch (c.Do)
        {
            case "Esperar": if (double.TryParse(c.Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0) await Task.Delay(TimeSpan.FromSeconds(Math.Min(s, 86400)), stop); break;
            case "Escrever texto": Set(c.On, c.Value); break;
            case "Acionar controle": foreach (var v in views.Where(v => v.W.Name == c.On && v.W.Type != "Rótulo").ToList()) v.Fire(c.Value.Trim()); break;
            case "Ir para a página": int n = Show.Pages.IndexOf(c.On); if (n >= 0) GoPage(n); break;
            case "Comando do vMix": try { await LiveData.Vmix(Show.VmixUrl, c.Value); } catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException) { Warn(Tr("O vMix não respondeu: ") + ex.Message); } break;
            default: Title(c.Do, c.On); break;
        }
    }

    public bool Key(string key, bool typing)
    {
        if (typing && !(key.Length > 1 && key[0] == 'F' && char.IsDigit(key[1]))) return false;
        var hits = views.Where(v => v.W.Hotkey == key).Select(v => (v, "")).Concat(views.SelectMany(v => v.W.Keys.Where(k => k.Value == key).Select(k => (v, k.Key)))).ToList();
        foreach (var (v, a) in hits) v.Fire(a); return hits.Count > 0;
    }

    // ---------- arquivo ----------
    bool Leave() => !(OnAir && MessageBox.Show(Tr("Há títulos no ar. Trocar de painel tira tudo do ar. Continuar?"), "Faixa", MessageBoxButton.YesNo) != MessageBoxResult.Yes || Dirty && MessageBox.Show(Tr("O painel tem alterações não salvas. Descartar?"), "Faixa", MessageBoxButton.YesNo) != MessageBoxResult.Yes);
    public void NewShow() { if (Leave()) Apply(new Show { NdiName = Show.NdiName, NdiFps = Show.NdiFps, VmixUrl = Show.VmixUrl }, null); }
    internal void NewTest() => Apply(new Show(), null);
    public void OpenDialog()
    {
        if (!Leave()) return; var d = new OpenFileDialog { Filter = Tr("Painel do Faixa (*.faixashow)|*.faixashow") };
        if (d.ShowDialog() == true) Open(d.FileName);
    }
    public void Open(string file)
    {
        try { Apply(Show.Parse(File.ReadAllText(file)), file); }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException) { MessageBox.Show(Tr("Não foi possível abrir o painel.\n") + ex.Message, "Faixa"); }
    }
    public void Save() => SaveAs(ShowPath);
    public void SaveAs(string file)
    {
        if (file == null) { var d = new SaveFileDialog { Filter = Tr("Painel do Faixa (*.faixashow)|*.faixashow"), FileName = ShowPath == null ? Tr("painel") : Path.GetFileName(ShowPath) }; if (d.ShowDialog() != true) return; file = d.FileName; }
        Show.Texts = titles.Values.SelectMany(t => t.Fields.Where(f => f.Kind == "Texto").Select(f => (K: t.Name + "/" + f.Name, f.Value))).Where(x => Value(x.K) != x.Value).ToDictionary(x => x.K, x => new SavedText { Now = Value(x.K), File = x.Value });
        File.WriteAllText(file, Show.Json()); ShowPath = file; Dirty = false; info.Text = Tr("Painel salvo, com os textos e as listas.");
    }
    public void Close() { foreach (var v in views) v.Stop(); Engine.Dispose(); }
}
public static class Dialogs
{
    public static string Ask(string title, string value) { string r = null; var f = new Form(title); f.Text("Nome", value, v => r = v); return f.Run() ? r : null; }

    /// <summary>Formulário simples: nada é aplicado até clicar em Aplicar.</summary>
    public class Form
    {
        readonly Window w; readonly StackPanel s = new() { Margin = new(16) }; readonly List<Action> commit = new();
        public Form(string title, double width = 440) => w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, MaxHeight = 760, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Application.Current?.MainWindow, FontFamily = new("Segoe UI"), FontSize = 13, Background = new SolidColorBrush(Renderer.Col("#F7F5F0")) };
        internal StackPanel Body => s;
        void Row(string l, UIElement e) { s.Children.Add(new TextBlock { Text = Tr(l), Margin = new(0, 0, 0, 3) }); s.Children.Add(e); s.Children.Add(new Border { Height = 10 }); }
        public void Text(string l, string v, Action<string> set) { var t = new TextBox { Text = v, Padding = new(4) }; Row(l, t); commit.Add(() => set(t.Text.Trim())); }
        /// <summary>"names": as opções são palavras do próprio Faixa, gravadas em português e mostradas no idioma da tela.</summary>
        public ComboBox Combo(string l, string v, IEnumerable<string> o, Action<string> set, bool names = false) { var c = new ComboBox { ItemsSource = o.ToList(), SelectedItem = v }; if (names) Names(c); Row(l, c); commit.Add(() => { if (c.SelectedItem is string x) set(x); }); return c; }
        /// <summary>O que fazer ao confirmar, depois dos campos já lidos.</summary>
        public void OnCommit(Action a) => commit.Add(a);
        public void Color(string l, string v, Action<string> set)
        {
            var p = new WrapPanel(); string cur = v; var chip = new Border { Width = 48, Height = 14, CornerRadius = new(2) };
            foreach (var c in new[] { "#FF2A7F86", "#FF2F5DA8", "#FF7A3E8E", "#FF3E8E4F", "#FFB3263A", "#FFB8651B", "#FF3A464C" })
            { var b = new RadioButton { IsChecked = c == v, Margin = new(0, 0, 10, 0), Content = new Border { Width = 22, Height = 18, Background = new SolidColorBrush(Renderer.Col(c)) } }; b.Checked += (_, _) => { cur = c; Show(); }; p.Children.Add(b); }
            var more = new Button { Width = 60, Height = 24, Padding = new(0), ToolTip = Tr("Escolher outra cor") }; more.Content = chip; void Show() => chip.Background = new SolidColorBrush(Renderer.Col(cur)); Show(); p.Children.Add(more);
            more.Click += (_, _) => ColorPicker.Open(more, Renderer.Col(cur), () => Array.Empty<System.Windows.Media.Color>(), x => { cur = x.ToString(); foreach (var r in p.Children.OfType<RadioButton>()) r.IsChecked = false; Show(); }, () => { });
            Row(l, p); commit.Add(() => set(cur));
        }
        public void Hotkey(string l, string v, Action<string> set)
        {
            var t = new TextBox { Text = v, IsReadOnly = true, Padding = new(4), ToolTip = Tr("Clique e aperte a tecla. Backspace limpa.") };
            t.PreviewKeyDown += (_, e) => { if (e.Key == Key.Tab) return; var k = e.Key == Key.System ? e.SystemKey : e.Key; t.Text = k is Key.Back or Key.Delete ? "" : k.ToString(); e.Handled = true; };
            Row(l, t); commit.Add(() => set(t.Text));
        }
        public void Lines(string l, string v, Action<string> set, bool csv)
        {
            var t = new TextBox { Text = v, AcceptsReturn = true, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(4) }; Row(l, t); commit.Add(() => set(t.Text.Replace("\r", "")));
            if (!csv) return;
            var b = new Button { Content = Tr("Abrir arquivo..."), ToolTip = Tr("TXT com um item por linha, CSV, Excel, JSON ou XML"), Padding = new(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 10) }; s.Children.Add(b);
            b.Click += (_, _) => { var d = new OpenFileDialog { Filter = LiveData.OpenFilter }; if (d.ShowDialog() == true) try { t.Text = string.Join("\n", LiveData.Read(d.FileName, false)); } catch (Exception ex) when (ex is not OutOfMemoryException) { MessageBox.Show(Tr("Não foi possível ler o arquivo.\n") + ex.Message, "Faixa"); } };
        }
        public void Links(string l, List<string> v, IEnumerable<string> all, Action<List<string>> set)
        {
            var cur = v.ToList(); var p = new StackPanel(); var order = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = .7 };
            void Upd() => order.Text = cur.Count == 0 ? Tr("Nenhum campo ligado") : string.Join("  >  ", cur);
            foreach (var k in all.Concat(v).Distinct()) { var c = new CheckBox { Content = new TextBlock { Text = k }, IsChecked = cur.Contains(k), Margin = new(0, 0, 0, 3) }; c.Click += (_, _) => { if (c.IsChecked == true) cur.Add(k); else cur.Remove(k); Upd(); }; p.Children.Add(c); }
            Upd(); Row(l, new ScrollViewer { Content = p, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); s.Children.Add(order); commit.Add(() => set(cur));
        }
        /// <summary>Uma lista para marcar. Só grava se algo mudou.</summary>
        public void Picks(string l, List<string> v, IEnumerable<string> all, Action<List<string>> set)
        {
            var p = new StackPanel(); foreach (var k in all) p.Children.Add(new CheckBox { Content = new TextBlock { Text = k }, Tag = k, IsChecked = v.Contains(k), Margin = new(0, 0, 0, 3) });
            Row(l, new ScrollViewer { Content = p, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); commit.Add(() => { var now = p.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList(); if (!now.ToHashSet().SetEquals(v)) set(now); });
        }
        public void Check(string l, bool v, Action<bool> set) { var c = new CheckBox { Content = l, IsChecked = v, Margin = new(0, 0, 0, 12) }; s.Children.Add(c); commit.Add(() => set(c.IsChecked == true)); }
        public void Preset(string l, string v, (string Name, string Value)[] ready, Action<string> set)
        {
            var d = new DockPanel(); var t = new TextBox { Text = v, Padding = new(4), ToolTip = Tr("Números separados por vírgula") }; var c = new ComboBox { Width = 160, Margin = new(8, 0, 0, 0), ItemsSource = ready.Select(r => r.Name).ToList(), ToolTip = Tr("Preenche com os pontos do esporte") };
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) t.Text = ready[c.SelectedIndex].Value; }; DockPanel.SetDock(c, Dock.Right); d.Children.Add(c); d.Children.Add(t); Row(l, d); commit.Add(() => set(t.Text.Trim()));
        }
        public void File(string l, string v, string filter, Action<string> set)
        {
            var d = new DockPanel(); var t = new TextBox { Text = v, Padding = new(4) }; var b = new Button { Content = Tr("Procurar..."), Padding = new(8, 3, 8, 3), Margin = new(8, 0, 0, 0) }; b.Click += (_, _) => { var o = new OpenFileDialog { Filter = filter }; if (o.ShowDialog() == true) t.Text = o.FileName; };
            DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(t); Row(l, d); commit.Add(() => set(t.Text.Trim().Trim('"')));
        }
        /// <summary>Uma caixa de tecla para cada ação do controle.</summary>
        public void Keys(string l, string[] actions, Dictionary<string, string> v, Action<Dictionary<string, string>> set)
        {
            var p = new WrapPanel(); var all = new List<(string A, TextBox T)>();
            foreach (var a in actions)
            {
                var t = new TextBox { Text = v.GetValueOrDefault(a, ""), IsReadOnly = true, Width = 54, Padding = new(3), ToolTip = Tr("Clique e aperte a tecla. Backspace limpa.") }; t.PreviewKeyDown += Catch; all.Add((a, t));
                p.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 14, 6), Children = { new TextBlock { Text = Tr(a), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) }, t } });
            }
            Row(l, p); commit.Add(() => set(all.Where(x => x.T.Text != "").ToDictionary(x => x.A, x => x.T.Text)));
        }
        static void Catch(object o, KeyEventArgs e) { if (e.Key == Key.Tab) return; var k = e.Key == Key.System ? e.SystemKey : e.Key; ((TextBox)o).Text = k is Key.Back or Key.Delete ? "" : k.ToString(); e.Handled = true; }
        /// <summary>Editor dos passos de um botão: o que fazer, em quem e com que valor.</summary>
        public void Steps(string l, List<Cmd> v, LiveView live, Action<List<Cmd>> set)
        {
            var list = new StackPanel(); var rows = new List<(FrameworkElement Line, Func<Cmd> Get)>();
            void AddRow(Cmd c)
            {
                var g = new Grid { Margin = new(0, 0, 0, 5) }; foreach (var x in new[] { new GridLength(150), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new() { Width = x });
                var act = Names(new ComboBox { ItemsSource = LiveView.Steps, SelectedItem = c.Do }); var on = new ComboBox { Margin = new(5, 0, 0, 0) }; var val = new TextBox { Text = c.Value, Padding = new(3), Margin = new(5, 0, 0, 0) }; var ask = Names(new ComboBox { Margin = new(5, 0, 0, 0) }); var no = new Button { Content = "×", Width = 24, Margin = new(5, 0, 0, 0), ToolTip = Tr("Tirar este passo") };
                string Act() => act.SelectedItem as string ?? "";
                void Acts() { var w = live.Show.Widgets.FirstOrDefault(x => x.Name == on.SelectedItem as string); ask.ItemsSource = new[] { Tr("Ação principal") }.Concat(w == null ? Array.Empty<string>() : LiveView.WidgetView.Actions(w)).ToList(); ask.SelectedItem = c.Value; if (ask.SelectedIndex < 0) ask.SelectedIndex = 0; }
                void Fit()
                {
                    var o = live.StepTargets(Act()).ToList(); if (Act() == c.Do && c.On != "" && !o.Contains(c.On)) o.Add(c.On); on.ItemsSource = o; on.SelectedItem = o.Contains(c.On) ? c.On : o.FirstOrDefault(); on.Visibility = o.Count > 0 ? Visibility.Visible : Visibility.Hidden;
                    bool ctl = Act() == "Acionar controle"; ask.Visibility = ctl ? Visibility.Visible : Visibility.Collapsed; if (ctl) Acts(); val.Visibility = Act() is "Esperar" or "Escrever texto" or "Comando do vMix" ? Visibility.Visible : Visibility.Collapsed; Grid.SetColumn(val, Act() == "Escrever texto" ? 2 : 1); Grid.SetColumnSpan(val, Act() == "Escrever texto" ? 1 : 2);
                    val.ToolTip = Act() switch { "Esperar" => Tr("Segundos, como 5 ou 0,5"), "Comando do vMix" => Tr("Como na API do vMix: Function=Cut&Input=1"), _ => Tr("Texto a escrever no campo") };
                }
                act.SelectionChanged += (_, _) => Fit(); on.SelectionChanged += (_, _) => { if (Act() == "Acionar controle") Acts(); };
                Grid.SetColumn(on, 1); Grid.SetColumn(ask, 2); Grid.SetColumn(no, 3); foreach (var e in new UIElement[] { act, on, ask, val, no }) g.Children.Add(e); Fit();
                var row = (Line: (FrameworkElement)g, Get: (Func<Cmd>)(() => new Cmd { Do = Act(), On = on.Visibility == Visibility.Visible ? on.SelectedItem as string ?? "" : "", Value = Act() == "Acionar controle" ? ask.SelectedIndex <= 0 ? "" : (string)ask.SelectedItem : val.Visibility == Visibility.Visible ? val.Text.Trim() : "" })); rows.Add(row);
                no.Click += (_, _) => { rows.Remove(row); list.Children.Remove(g); }; list.Children.Add(g);
            }
            foreach (var c in v) AddRow(c); var add = new Button { Content = Tr("+ Passo"), Padding = new(8, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left }; add.Click += (_, _) => AddRow(new Cmd { Do = "Entrar" });
            Row(l + Tr(" (vale quando a ação é Sequência)"), new StackPanel { Children = { list, add } }); commit.Add(() => set(rows.Select(r => r.Get()).ToList()));
        }
        internal void TestCommit() { foreach (var c in commit) c(); }
        public bool Run(Action before = null)
        {
            var ok = new Button { Content = Tr("Aplicar"), IsDefault = true, Padding = new(14, 5, 14, 5), Margin = new(0, 12, 8, 0) }; ok.Click += (_, _) => w.DialogResult = true;
            var no = new Button { Content = Tr("Cancelar"), IsCancel = true, Padding = new(14, 5, 14, 5), Margin = new(0, 12, 0, 0) };
            s.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, no } }); w.Content = new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (w.ShowDialog() != true) return false; before?.Invoke(); foreach (var c in commit) c(); return true;
        }
    }
}
