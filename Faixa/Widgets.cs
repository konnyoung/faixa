using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Faixa;

public partial class LiveView
{
    /// <summary>Um controle do painel: título, botão, texto, lista, dados, placar, cronômetro...</summary>
    public partial class WidgetView : Border
    {
        public Widget W { get; private set; }
        readonly LiveView m; readonly DockPanel head = new(); readonly ContentControl body = new() { Margin = new(8), Focusable = false };
        readonly Thumb grip = new() { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE, Opacity = .5 };
        // peças da tela atual
        readonly Dictionary<string, TextBox> boxes = new(); readonly List<Action> flush = new(), halt = new(); Button go; TextBox num, edit; TextBlock face, note; ListBox list;
        // textos digitados e ainda não enviados: sobrevivem quando o controle é refeito
        readonly Dictionary<string, string> drafts = new(); bool filling, spreading;
        readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(100) }; readonly Stopwatch watch = new(); double carried; int score;
        List<string> rows = new(); int chosen = -1; bool reading; DateTime stamp; string seen;
        CancellationTokenSource running;

        public WidgetView(LiveView v, Widget w)
        {
            m = v; W = w; BorderThickness = new(1); CornerRadius = new(5); SnapsToDevicePixels = true;
            var g = new Grid(); var dp = new DockPanel(); DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head); dp.Children.Add(body); g.Children.Add(dp); g.Children.Add(grip); Child = g;
            head.MouseLeftButtonDown += (_, e) => { if (Movable) { Grab(e.GetPosition(m.board)); head.CaptureMouse(); } };
            head.MouseMove += (_, e) => { if (group != null) Move(e.GetPosition(m.board)); };
            head.MouseLeftButtonUp += (_, _) => { group = null; head.ReleaseMouseCapture(); Z(); };
            head.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu().IsOpen = true; };
            grip.DragStarted += (_, _) => m.Mark(); grip.DragDelta += (_, e) => { W.W = Math.Max(100, W.W + e.HorizontalChange); W.H = Math.Max(60, W.H + e.VerticalChange); Pos(); };
            grip.DragCompleted += (_, _) => { W.W = Math.Round(W.W / 10) * 10; W.H = Math.Round(W.H / 10) * 10; Refresh(); m.Extent(); };
            tick.Tick += (_, _) => Tick();
            if (W.Type == "Placar" && W.Links.Count > 0) int.TryParse(m.Value(W.Links[0]), out score);
            chosen = W.Type == "Dados" ? W.Row : -1; Begin(); Refresh();
        }
        void Begin() { tick.Interval = TimeSpan.FromSeconds(W.Type == "Dados" ? Math.Max(LiveData.IsWeb(W.File) ? 2 : .2, W.Every) : .1); if (W.Type == "Relógio" || W.Type == "Dados") tick.Start(); }
        /// <summary>Troca os dados do controle sem perder o que ele está fazendo, como um cronômetro rodando.</summary>
        public void Use(Widget w) { W = w; Begin(); Refresh(); }
        public void Stop() { tick.Stop(); foreach (var h in halt) h(); running?.Cancel(); }

        // ---------- lugar ----------
        bool Movable => m.Assembling && !W.Locked; Point from; List<(WidgetView V, Vector At)> group; bool marked;
        void Pos() { Canvas.SetLeft(this, W.X); Canvas.SetTop(this, W.Y); Width = W.W; Height = W.H; }
        void Z() => System.Windows.Controls.Panel.SetZIndex(this, W.Type == "Região" ? -1 : 0);
        void Grab(Point p)
        {
            from = p; marked = false; System.Windows.Controls.Panel.SetZIndex(this, W.Type == "Região" ? 0 : 1);
            bool Inside(Widget o) => o.X >= W.X && o.Y >= W.Y && o.X + o.W <= W.X + W.W + 1 && o.Y + o.H <= W.Y + W.H + 1;
            group = m.views.Where(v => v == this || W.Type == "Região" && v.W.Page == W.Page && !v.W.Locked && Inside(v.W)).Select(v => (v, new Vector(v.W.X, v.W.Y))).ToList(); // a região leva junto o que está dentro
            foreach (var (v, _) in group) if (v != this) System.Windows.Controls.Panel.SetZIndex(v, 1);
        }
        void Move(Point p)
        {
            var d = p - from; double dx = Math.Max(Math.Round(d.X / 10) * 10, -group.Min(x => x.At.X)), dy = Math.Max(Math.Round(d.Y / 10) * 10, -group.Min(x => x.At.Y));
            if (!marked) { if (dx == 0 && dy == 0) return; m.Mark(); marked = true; }
            foreach (var (v, at) in group) { v.W.X = at.X + dx; v.W.Y = at.Y + dy; v.Pos(); } m.Extent();
        }

        public void Refresh()
        {
            Pos(); Z(); bool region = W.Type == "Região"; var c = B(W.Color); BorderBrush = c; Background = region ? new SolidColorBrush(Renderer.Col(W.Color)) { Opacity = .14 } : Card; head.Children.Clear(); head.Background = c; head.Cursor = Movable ? Cursors.SizeAll : Cursors.Arrow; grip.Visibility = Movable ? Visibility.Visible : Visibility.Collapsed;
            Button Small(string icon, string tip, Action a, double dim = 1) { var b = Theme.IconButton(icon, tip, Brushes.White, a, 12); b.Padding = new(4); b.Opacity = dim; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); return b; }
            if (m.Assembling)
            {
                if (!W.Locked) { Small(Theme.BinI, Tr("Excluir"), () => m.RemoveWidget(this)); Small(Theme.CopyI, Tr("Duplicar"), () => m.Copy(this)); }
                Small(GearI, Tr("Configurar"), Configure); Small(W.Locked ? Theme.LockI : Theme.UnlockI, W.Locked ? Tr("Destravar") : Tr("Travar no lugar"), () => { m.Mark(); W.Locked = !W.Locked; Refresh(); }, W.Locked ? 1 : .6);
            }
            if (W.Type is "Título" or "Texto" or "Lista")
            {
                var b = new Button { Content = Held ? Tr("SEGURANDO") : Tr("VIVO"), ToolTip = Held ? Tr("O que você digita espera o botão Enviar. Clique para voltar a enviar sozinho.") : Tr("O texto vai para o título sozinho. Clique para segurar até apertar Enviar."), FontSize = 10, FontWeight = FontWeights.Bold, Padding = new(6, 1, 6, 1), Margin = new(4, 3, 5, 3), Foreground = Brushes.White, Background = Held ? Wait : OnGreen, BorderThickness = new(0), Focusable = false };
                b.Click += (_, _) => Hold(!Held); DockPanel.SetDock(b, Dock.Right); head.Children.Add(b);
            }
            head.Children.Add(new TextBlock { Text = W.Name + (W.Hotkey == "" ? "" : $"  [{W.Hotkey}]"), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, Margin = new(8, 4, 4, 4), TextTrimming = TextTrimming.CharacterEllipsis });
            foreach (var h in halt) h(); halt.Clear(); flush.Clear(); boxes.Clear(); go = null; num = edit = null; face = note = null; list = null; body.Content = Build(); RefreshState();
        }
        const string GearI = "F0 M8.6,1 H11.4 L11.9,3.4 L13.6,4.1 L15.7,2.8 L17.6,4.7 L16.3,6.8 L17,8.5 L19.4,9 V11.8 L17,12.3 L16.3,14 L17.6,16.1 L15.7,18 L13.6,16.7 L11.9,17.4 L11.4,19.8 H8.6 L8.1,17.4 L6.4,16.7 L4.3,18 L2.4,16.1 L3.7,14 L3,12.3 L.6,11.8 V9 L3,8.5 L3.7,6.8 L2.4,4.7 L4.3,2.8 L6.4,4.1 L8.1,3.4 Z M10,7 A3.4,3.4 0 1 0 10.01,7 Z";

        ContextMenu Menu()
        {
            var c = new ContextMenu { PlacementTarget = this }; void Add(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); c.Items.Add(i); }
            Add(Tr("Configurar..."), Configure); Add(W.Locked ? Tr("Destravar") : Tr("Travar no lugar"), () => { m.Mark(); W.Locked = !W.Locked; Refresh(); }); Add(Tr("Duplicar"), () => m.Copy(this));
            if (!W.Locked) { c.Items.Add(new Separator()); Add(Tr("Excluir"), () => m.RemoveWidget(this)); } return c;
        }

        // ---------- campos de texto ----------
        public bool Held => W.Send == "Segurar";
        public void Hold(bool on) { W.Send = on ? "Segurar" : W.Type == "Título" ? "Enter" : "Digitando"; m.Dirty = true; if (!on) SendAll(); Refresh(); }
        void SendAll() { foreach (var f in flush.ToList()) f(); }
        bool typing; // o texto está indo ao ar letra por letra: animar cada pedaço só piscaria

        /// <summary>Campo ligado a um valor. Conforme o modo, envia enquanto se digita, no Enter ou só no botão Enviar.</summary>
        TextBox Box(string id, Func<string> now, Action<string> set)
        {
            var tb = new TextBox { Text = drafts.TryGetValue(id, out var d) ? d : now(), Padding = new(5, 0, 5, 0), MinHeight = 28, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = W.Send == "Digitando" ? Tr("Vai para o título enquanto você digita, sem a animação de troca de dados") : Held ? Tr("Enter ou Enviar manda para o título") : Tr("Enter envia") };
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; Brush calm = Line;
            void Sign() { tb.BorderBrush = drafts.ContainsKey(id) ? Wait : calm; tb.BorderThickness = new(drafts.ContainsKey(id) ? 2 : 1); }
            void Send() { wait.Stop(); if (!drafts.Remove(id)) return; Sign(); m.Dirty = true; typing = W.Send == "Digitando"; try { set(tb.Text); } finally { typing = false; } }
            wait.Tick += (_, _) => Send(); halt.Add(wait.Stop); flush.Add(Send);
            tb.TextChanged += (_, _) => { if (filling) return; wait.Stop(); if (tb.Text == now()) drafts.Remove(id); else { drafts[id] = tb.Text; if (W.Send == "Digitando") wait.Start(); } Sign(); };
            tb.KeyDown += (_, e) => { if (e.Key != System.Windows.Input.Key.Enter) return; Send(); tb.SelectAll(); e.Handled = true; };
            tb.LostKeyboardFocus += (_, _) => { if (!Held) Send(); }; Sign(); if (drafts.ContainsKey(id) && W.Send == "Digitando") wait.Start(); return tb;
        }
        /// <summary>Põe um valor no campo sem contar como digitação.</summary>
        void Fill(TextBox tb, string id, string v) { if (tb == null || tb.Text == v && !drafts.ContainsKey(id)) return; drafts.Remove(id); filling = true; tb.Text = v; filling = false; tb.BorderBrush = Line; tb.BorderThickness = new(1); }

        const string Row = "*"; // rascunho do campo que junta várias colunas
        string Joined() => W.Links.Count == 1 ? m.Value(W.Links[0]) : string.Join(" | ", W.Links.Select(m.Value));
        /// <summary>Divide a linha pelas barras e põe cada parte em um campo.</summary>
        void Spread(string line)
        {
            if (W.Links.Count == 1 && W.Type == "Texto") { Same(line); return; }
            var p = line.Split('|'); spreading = true; try { for (int i = 0; i < W.Links.Count; i++) m.Set(W.Links[i], i < p.Length ? p[i].Trim() : "", typing); } finally { spreading = false; }
        }
        void Same(string text) { spreading = true; try { foreach (var l in W.Links) m.Set(l, text, typing); } finally { spreading = false; } }

        static TextBlock Hint(string t) => new() { Text = t, Foreground = Soft, TextWrapping = TextWrapping.Wrap };
        static TextBlock Big(double s) => new() { FontSize = s, FontWeight = FontWeights.Bold, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        /// <summary>Número grande que também aceita digitação.</summary>
        TextBox BigBox(string text, double size, string tip, Action<string> typed)
        {
            var t = new TextBox { Text = text, FontSize = size, FontWeight = FontWeights.Bold, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new(0), ToolTip = tip }; string before = text;
            t.GotKeyboardFocus += (_, _) => { before = t.Text; t.SelectAll(); }; void Done() { if (t.Text != before) typed(t.Text); before = t.Text; }
            t.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Done(); Show(true); t.SelectAll(); e.Handled = true; } }; t.LostKeyboardFocus += (_, _) => { Done(); Show(true); }; return t;
        }
        void Show(bool force = false) { if (num != null && (force || !num.IsKeyboardFocused)) num.Text = W.Type == "Placar" ? ScoreText() : Clock(); }
        static Button Tool(string text, string tip, Action a, Brush bg = null) { var b = Btn(text, a, bg); b.ToolTip = tip; b.Padding = new(8, 4, 8, 4); b.Margin = new(0, 0, 4, 0); b.Focusable = false; return b; }
        static Button Opens(string text, string tip, Func<ContextMenu> menu) { Button b = null; b = Tool(text, tip, () => { var c = menu(); c.PlacementTarget = b; c.Placement = PlacementMode.Bottom; c.IsOpen = true; }); return b; }
        static MenuItem Add(ItemsControl to, string t, Action a, bool on = true) { var i = new MenuItem { Header = new TextBlock { Text = t }, IsEnabled = on }; if (a != null) i.Click += (_, e) => { e.Handled = true; a(); }; to.Items.Add(i); return i; }

        // ---------- montagem ----------
        UIElement Build()
        {
            string need = m.Assembling ? Tr("Clique na engrenagem para ligar a um campo.") : Tr("Sem ligação. Use Editar painel para configurar."); bool open = W.H >= 200;
            switch (W.Type)
            {
                case "Título":
                    if (m.Get(W.Title) is not { } t) return Hint(Tr("Carregue um título e escolha-o na engrenagem."));
                    var s = new StackPanel(); go = Btn("", () => Fire(), Main); go.Margin = new(0, 0, 0, 8); go.FontWeight = FontWeights.Bold; go.Padding = new(8); s.Children.Add(go);
                    foreach (var f in Sorted(t))
                    { string k = t.Name + "/" + f.Name; var tb = Box(k, () => m.Value(k), x => m.Set(k, x, typing)); tb.Margin = new(0, 1, 0, 5); boxes[k] = tb; var one = new StackPanel { Tag = f.Name }; one.Children.Add(Label(f.Name, s, one)); one.Children.Add(tb); s.Children.Add(one); }
                    slots = s; Ends();
                    if (Held) { var send = Btn(Tr("Enviar textos"), SendAll, OnGreen); send.Margin = new(0, 2, 0, 0); s.Children.Add(send); }
                    return new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
                case "Botão": go = Btn(W.Name, () => Fire(), B(W.Color)); go.Margin = new(0); go.FontWeight = FontWeights.Bold; go.FontSize = 15; return go;
                case "Texto":
                    if (W.Links.Count == 0) return Hint(need);
                    var x1 = new DockPanel(); var side = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(side, Dock.Right); x1.Children.Add(side);
                    if (Held) side.Children.Add(Tool(Tr("Enviar"), Tr("Manda o texto para o título"), SendAll, OnGreen));
                    side.Children.Add(Opens("★", Tr("Textos guardados"), SavedMenu)); bool split = W.View == "Dividir" && W.Links.Count > 1;
                    edit = Box(Row, () => split ? Joined() : m.Value(W.Links[0]), split ? Spread : Same); edit.FontSize = 16; if (!split) boxes[W.Links[0]] = edit; x1.Children.Add(edit); return x1;
                case "Lista": case "Dados": return BuildList(need);
                case "Placar":
                    var g = new DockPanel(); var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; DockPanel.SetDock(row, Dock.Bottom);
                    foreach (int p in Plus) row.Children.Add(Btn("+" + p, () => Score(score + p), Main));
                    row.Children.Add(Btn("−1", () => Score(Math.Max(0, score - 1)))); row.Children.Add(Btn(Tr("Zerar"), () => Score(0)));
                    g.Children.Add(row); num = BigBox(ScoreText(), 44, Tr("Clique para digitar o valor"), v => { if (int.TryParse(v.Trim(), out var n) && n >= 0) Score(n); }); g.Children.Add(num); return g;
                case "Cronômetro":
                    var c = new DockPanel(); var cr = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    go = Btn(Tr("Iniciar"), () => Fire(), Main); cr.Children.Add(go); cr.Children.Add(Btn(Tr("Zerar"), Rewind));
                    if (open)
                    {
                        var adj = new UniformGrid { Rows = 1, Margin = new(0, 6, 0, 0) }; DockPanel.SetDock(adj, Dock.Bottom); c.Children.Add(adj);
                        foreach (var (l, d) in new[] { ("−H", -3600), ("−M", -60), ("−S", -1), ("+H", 3600), ("+M", 60), ("+S", 1) }) { var b = Tool(l, $"{(d < 0 ? Tr("Tira") : Tr("Soma"))} {(Math.Abs(d) == 3600 ? Tr("uma hora") : Math.Abs(d) == 60 ? Tr("um minuto") : Tr("um segundo"))}", () => Adjust(d)); b.Padding = new(2, 4, 2, 4); b.Margin = new(1, 0, 1, 0); adj.Children.Add(b); }
                        var set = new DockPanel { Margin = new(0, 0, 0, 2) }; DockPanel.SetDock(set, Dock.Top); c.Children.Add(set);
                        var rev = new CheckBox { Content = Tr("Regressivo"), IsChecked = W.Mode == "Regressivo", VerticalAlignment = VerticalAlignment.Center, Focusable = false }; rev.Click += (_, _) => { m.Mark(); W.Mode = rev.IsChecked == true ? "Regressivo" : "Progressivo"; Refresh(); if (watch.IsRunning || carried != 0) Tick(); }; DockPanel.SetDock(rev, Dock.Right); set.Children.Add(rev);
                        set.Children.Add(new TextBlock { Text = Tr("Inicial"), Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) });
                        var ini = new TextBox { Text = Watch(W.Seconds), Width = 74, Height = 24, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(4, 0, 4, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Tr("Tempo de onde a contagem regressiva parte, como 10:00") };
                        void Keep() { if (ParseTime(ini.Text) is { } n && n != W.Seconds) { m.Mark(); W.Seconds = (int)n; if (!watch.IsRunning && carried == 0) { Show(); Tick(); } } ini.Text = Watch(W.Seconds); } ini.LostKeyboardFocus += (_, _) => Keep(); ini.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Keep(); }; set.Children.Add(ini);
                    }
                    DockPanel.SetDock(cr, Dock.Bottom); c.Children.Add(cr);
                    num = BigBox(Clock(), 40, Tr("Clique para digitar o tempo, como 12:30"), v => { if (ParseTime(v) is { } n) { carried = W.Mode == "Regressivo" ? W.Seconds - n : n; if (watch.IsRunning) watch.Restart(); else watch.Reset(); Send(); } }); c.Children.Add(num); return c;
                case "Relógio": face = Big(40); return face;
                case "Imagem": if (W.Links.Count == 0) return Hint(need); return Btn(Tr("Escolher imagem"), () => Fire());
                case "Região": return null;
                default: return new TextBlock { Text = W.Text, TextWrapping = TextWrapping.Wrap, FontSize = 16, Foreground = Ink };
            }
        }
        IEnumerable<int> Plus => W.Steps.Split(',').Select(x => int.TryParse(x.Trim(), out var n) ? n : 0).Where(n => n > 0);

        // ---------- textos guardados ----------
        ContextMenu SavedMenu()
        {
            var c = new ContextMenu(); string now = edit?.Text.Trim() ?? "";
            Add(c, now == "" ? Tr("Guardar este texto") : TrF($"Guardar \"{(now.Length > 30 ? now[..30] + "..." : now)}\""), () => Keep(now), now != "" && !W.Saved.Contains(now)); c.Items.Add(new Separator());
            foreach (var t in W.Saved) Add(c, t, () => Pick(t)); if (W.Saved.Count == 0) Add(c, Tr("Nenhum texto guardado"), null, false);
            c.Items.Add(new Separator()); var del = Add(c, Tr("Apagar"), null, W.Saved.Count > 0); foreach (var t in W.Saved) Add(del, t, () => { m.Mark(); W.Saved.Remove(t); });
            Add(c, Tr("Salvar em arquivo..."), () => ToFile(W.Saved), W.Saved.Count > 0); Add(c, Tr("Abrir de arquivo..."), () => FromFile(l => W.Saved = l)); return c;
        }
        public void Keep(string t) { t = t.Trim(); if (t == "" || W.Saved.Contains(t)) return; m.Mark(); W.Saved.Add(t); }
        void ToFile(List<string> l) { var d = new SaveFileDialog { Filter = LiveData.SaveFilter, FileName = W.Name }; if (d.ShowDialog() == true) Try(() => LiveData.Save(d.FileName, l)); }
        void FromFile(Action<List<string>> set) { var d = new OpenFileDialog { Filter = LiveData.OpenFilter }; if (d.ShowDialog() == true) Try(() => { var l = LiveData.Read(d.FileName, false); m.Mark(); set(l); }); }
        static void Try(Action a) { try { a(); } catch (Exception ex) when (ex is not OutOfMemoryException) { MessageBox.Show(Tr("Não foi possível usar o arquivo.\n") + ex.Message, "Faixa"); } }

        // ---------- lista e dados ----------
        List<string> Items => W.Type == "Dados" ? rows : W.Text.Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList();
        UIElement BuildList(string need)
        {
            bool data = W.Type == "Dados", drop = W.View == "Suspensa" && !data; var d = new DockPanel(); var top = new DockPanel { Margin = new(0, 0, 0, 6) }; DockPanel.SetDock(top, Dock.Top); d.Children.Add(top);
            void Right(UIElement e) { DockPanel.SetDock(e, Dock.Right); top.Children.Add(e); }
            if (data)
            {
                var on = new ToggleButton { Content = W.On ? Tr("Ligado") : Tr("Desligado"), IsChecked = W.On, BorderBrush = Line, Padding = new(8, 3, 8, 3), Focusable = false, ToolTip = Tr("Ligado: o que mudar no arquivo vai para o título") }; on.Click += (_, _) => Switch(on.IsChecked == true); Right(on);
                top.Children.Add(note = new TextBlock { Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 6, 0) }); Say(W.File == "" ? Tr("Escolha o arquivo na engrenagem") : LiveData.IsWeb(W.File) ? Tr("Planilha na internet") : Path.GetFileName(W.File));
                if (W.File != "" && rows.Count == 0) { stamp = default; Load(); }
            }
            else
            {
                Right(Opens("⋯", Tr("Salvar, abrir e arrumar a lista"), ListMenu)); Right(Tool("+", Tr("Guarda este texto na lista"), AddCurrent));
                if (drop) Right(Opens("▼", Tr("Escolher da lista"), () => { var c = new ContextMenu { MaxHeight = 420 }; var l = Items; for (int i = 0; i < l.Count; i++) { int n = i; Add(c, l[i], () => TestSelect(n)).IsChecked = i == chosen; } return c; }));
                edit = Box(Row, () => W.Links.Count == 0 ? "" : Joined(), Spread); edit.Margin = new(0, 0, 4, 0); if (W.Links.Count > 1) edit.ToolTip = Tr("Use | para separar os campos: ") + string.Join(" | ", W.Links.Select(l => l[(l.IndexOf('/') + 1)..])); top.Children.Add(edit);
            }
            var nav = new WrapPanel { Margin = new(0, 0, 0, 6) }; DockPanel.SetDock(nav, Dock.Top); nav.Children.Add(Btn(Tr("Anterior"), () => Step(-1))); nav.Children.Add(Btn(Tr("Próximo"), () => Step(1))); if (Held && !data) nav.Children.Add(Btn(Tr("Enviar"), SendAll, OnGreen)); d.Children.Add(nav);
            if (W.Links.Count == 0 && W.H >= 180) { var h = Hint(need); h.Margin = new(0, 0, 0, 6); DockPanel.SetDock(h, Dock.Top); d.Children.Add(h); }
            list = new ListBox { Visibility = drop ? Visibility.Collapsed : Visibility.Visible, MinHeight = 0 }; ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled); foreach (var l in Items) list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = l, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = l.Length > 30 ? l : null });
            if (chosen >= list.Items.Count) chosen = data ? 0 : -1; if (chosen < 0 && W.Links.Count > 0) chosen = Items.IndexOf(Joined()); if (chosen >= 0 && chosen < list.Items.Count) list.SelectedIndex = chosen;
            list.SelectionChanged += (_, _) => { if (filling || list == null || list.SelectedIndex < 0) return; chosen = list.SelectedIndex; if (data) { W.Row = chosen; m.Dirty = true; Feed(true); } else Pick(Items[chosen]); };
            list.PreviewMouseLeftButtonDown += (_, e) => { if (!data && e.OriginalSource is DependencyObject x && ItemsControl.ContainerFromElement(list, x) is ListBoxItem { IsSelected: true } && chosen >= 0) Pick(Items[chosen]); }; // clicar de novo na mesma linha manda outra vez
            d.Children.Add(list); return d;
        }
        /// <summary>Texto escolhido: vai para o ar, ou espera no campo quando o controle está segurando.</summary>
        void Pick(string line)
        {
            if (Held) { edit.Text = line; return; }
            Fill(edit, Row, line); m.Dirty = true; if (W.Type == "Texto" && W.View != "Dividir") Same(line); else Spread(line);
        }
        ContextMenu ListMenu()
        {
            var c = new ContextMenu(); int n = chosen; var l = Items; bool on = n >= 0 && n < l.Count;
            Add(c, Tr("Trocar a linha escolhida por este texto"), () => { l[n] = edit.Text.Trim(); Items_(l, n); }, on && edit?.Text.Trim() is { Length: > 0 }); Add(c, Tr("Subir"), () => Shift(-1), on && n > 0); Add(c, Tr("Descer"), () => Shift(1), on && n < l.Count - 1); Add(c, Tr("Excluir a linha"), RemoveChosen, on); c.Items.Add(new Separator());
            Add(c, Tr("Salvar lista em arquivo..."), () => ToFile(l), l.Count > 0); Add(c, Tr("Abrir lista de arquivo..."), () => FromFile(x => { W.Text = string.Join("\n", x); chosen = -1; Refresh(); }));
            Add(c, Tr("Colar lista, uma linha por item"), () => { try { Items_(l.Concat(LiveData.Lines(Clipboard.GetText())).ToList(), n); } catch (System.Runtime.InteropServices.COMException) { } }); c.Items.Add(new Separator());
            Add(c, Tr("Ordenar de A a Z"), () => { string at = on ? l[n] : null; var o = l.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(); Items_(o, o.IndexOf(at)); }, l.Count > 1); Add(c, Tr("Limpar a lista"), () => Items_(new(), -1), l.Count > 0); return c;
        }
        void Items_(List<string> l, int at) { m.Mark(); W.Text = string.Join("\n", l); chosen = at; Refresh(); }
        public void AddCurrent() { var t = edit?.Text.Trim() ?? ""; if (t == "") return; var l = Items; int at = l.IndexOf(t); if (at < 0) { l.Add(t); at = l.Count - 1; } Items_(l, at); list.ScrollIntoView(list.SelectedItem); }
        public void RemoveChosen() { var l = Items; if (chosen < 0 || chosen >= l.Count) return; l.RemoveAt(chosen); Items_(l, -1); }
        void Shift(int d) { var l = Items; int to = chosen + d; if (chosen < 0 || to < 0 || to >= l.Count) return; (l[chosen], l[to]) = (l[to], l[chosen]); Items_(l, to); }
        void Step(int d) { if (list == null || list.Items.Count == 0) return; list.SelectedIndex = Math.Clamp(list.SelectedIndex + d, 0, list.Items.Count - 1); list.ScrollIntoView(list.SelectedItem); }

        void Say(string t, bool bad = false) { if (note == null) return; note.Text = t; note.ToolTip = t; note.Foreground = bad ? Wait : Soft; }
        void Switch(bool on) { W.On = on; m.Dirty = true; seen = null; Refresh(); if (on) Feed(true); }
        /// <summary>Lê o arquivo fora da tela. Só relê quando ele muda; links são lidos a cada intervalo.</summary>
        async void Load()
        {
            if (reading || W.File == "") return; reading = true; string file = W.File; bool head = W.Header;
            try
            {
                bool net = LiveData.IsWeb(file); if (!net) { if (!File.Exists(file)) throw new FileNotFoundException(Tr("Arquivo não encontrado")); var t = File.GetLastWriteTimeUtc(file); if (t == stamp) return; stamp = t; }
                var l = await Task.Run(() => LiveData.Read(file, head)); if (file != W.File) { stamp = default; return; }
                if (!l.SequenceEqual(rows)) { rows = l; Refresh(); } Say(TrF($"{(net ? Tr("Planilha na internet") : Path.GetFileName(file))}, {l.Count} linha(s)")); Feed(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { stamp = default; Say(Tr("Não deu para ler: ") + ex.Message, true); } // os últimos valores continuam no título
            finally { reading = false; }
        }
        /// <summary>Leva a linha escolhida, ou a tabela toda em ordem, para os campos ligados. Sem mudança, não mexe em nada.</summary>
        void Feed(bool force)
        {
            if (!W.On || rows.Count == 0) return; string line = W.View == "Tudo" ? string.Join(" | ", rows) : rows[Math.Clamp(chosen, 0, rows.Count - 1)];
            if (!force && line == seen) return; seen = line; Spread(line);
        }

        // ---------- placar e tempo ----------
        string ScoreText() => score.ToString(W.TwoDigits ? "00" : "0");
        void Score(int v) { score = v; Show(true); m.Dirty = true; foreach (var l in W.Links) m.Set(l, ScoreText()); }
        double Elapsed => carried + watch.Elapsed.TotalSeconds;
        double Left => W.Mode == "Regressivo" ? Math.Max(0, Math.Ceiling(W.Seconds - Elapsed - 1e-6)) : Math.Max(0, Math.Floor(Elapsed + 1e-6));
        static string Watch(int n) => n >= 3600 ? $"{n / 3600}:{n / 60 % 60:00}:{n % 60:00}" : $"{n / 60:00}:{n % 60:00}";
        string Clock() { int n = (int)Left; return W.Format switch { "h:mm:ss" => $"{n / 3600}:{n / 60 % 60:00}:{n % 60:00}", "hh:mm:ss" => $"{n / 3600:00}:{n / 60 % 60:00}:{n % 60:00}", "ss" => n.ToString(), _ => $"{n / 60:00}:{n % 60:00}" }; }
        /// <summary>"90", "1:30" ou "1:02:03".</summary>
        public static double? ParseTime(string s) { double t = 0; var p = s.Trim().Split(':'); if (p.Length > 3) return null; foreach (var x in p) { if (!int.TryParse(x, out var n) || n < 0) return null; t = t * 60 + n; } return t < 360000 ? t : null; }
        void Send() { Show(); string t = Clock(); foreach (var l in W.Links) m.Set(l, t, true); }
        void Rewind() { bool was = watch.IsRunning; watch.Reset(); carried = 0; if (was) tick.Stop(); RefreshState(); Send(); }
        void Adjust(double d)
        {
            double now = W.Mode == "Regressivo" ? W.Seconds - Elapsed : Elapsed; d = Math.Max(d, -now); carried += W.Mode == "Regressivo" ? -d : d; Send();
        }
        void Tick()
        {
            if (W.Type == "Dados") { Load(); return; }
            if (W.Type == "Relógio") { string t = DateTime.Now.ToString(W.Format == "mm:ss" ? "HH:mm" : "HH:mm:ss"); if (face != null) face.Text = t; foreach (var l in W.Links) m.Set(l, t, true); return; }
            Send(); if (W.Mode == "Regressivo" && watch.IsRunning && Elapsed >= W.Seconds) { watch.Reset(); carried = W.Seconds; tick.Stop(); RefreshState(); if (W.EndAction != "Nada") m.Title(W.EndAction, W.Title); }
        }

        // ---------- ações ----------
        /// <summary>Ações que aceitam tecla própria ou podem ser chamadas por um botão. A principal é a tecla de atalho.</summary>
        public static string[] Actions(Widget w) => w.Type switch
        {
            "Título" => new[] { "Entrar", "Sair", "Enviar textos" }, "Texto" => new[] { "Enviar", "Ir para o campo" }, "Lista" => new[] { "Anterior", "Enviar" }, "Dados" => new[] { "Anterior", "Ligar ou desligar" },
            "Placar" => w.Steps.Split(',').Select(x => int.TryParse(x.Trim(), out var n) ? n : 0).Where(n => n > 0).Select(n => "+" + n).Concat(new[] { "−1", "Zerar" }).ToArray(),
            "Cronômetro" => new[] { "Iniciar", "Pausar", "Zerar", "+1 min", "−1 min", "+1 s", "−1 s" }, _ => Array.Empty<string>()
        };
        /// <summary>Sem nome, faz a ação principal do controle.</summary>
        public void Fire(string action = "")
        {
            switch (W.Type, action)
            {
                case ("Título", ""): bool on = m.Get(W.Title)?.Phase is "in" or "on"; if (!on) SendAll(); m.Title(on ? "Sair" : "Entrar", W.Title); break; // ao sair, o que ainda não foi enviado não aparece no ar
                case ("Título", "Entrar"): SendAll(); m.Title("Entrar", W.Title); break;
                case ("Título", "Sair"): m.Title("Sair", W.Title); break;
                case (_, "Enviar") or (_, "Enviar textos"): SendAll(); break;
                case ("Botão", _): if (W.Action == "Sequência") Run(); else m.Title(W.Action, W.Title); break;
                case ("Texto", ""): SendAll(); break;
                case ("Texto", _): edit?.Focus(); edit?.SelectAll(); break;
                case ("Lista", "") or ("Dados", ""): Step(1); break;
                case (_, "Anterior"): Step(-1); break;
                case ("Dados", _): Switch(!W.On); break;
                case ("Placar", ""): Score(score + 1); break;
                case ("Placar", "Zerar"): Score(0); break;
                case ("Placar", "−1"): Score(Math.Max(0, score - 1)); break;
                case ("Placar", _): if (int.TryParse(action, out var n)) Score(score + n); break;
                case ("Cronômetro", "Zerar"): Rewind(); break;
                case ("Cronômetro", "+1 min"): Adjust(60); break;
                case ("Cronômetro", "−1 min"): Adjust(-60); break;
                case ("Cronômetro", "+1 s"): Adjust(1); break;
                case ("Cronômetro", "−1 s"): Adjust(-1); break;
                case ("Cronômetro", _):
                    if (watch.IsRunning) { if (action != "Iniciar") { watch.Stop(); tick.Stop(); } } else if (action != "Pausar") { if (W.Mode == "Regressivo" && Elapsed >= W.Seconds) { watch.Reset(); carried = 0; } watch.Start(); tick.Start(); Send(); }
                    RefreshState(); break;
                case ("Imagem", _): var d = new OpenFileDialog { Filter = Tr("Imagens|*.png;*.jpg;*.jpeg;*.bmp") }; if (d.ShowDialog() == true) foreach (var l in W.Links) m.SetImage(l, d.FileName); break;
            }
        }
        /// <summary>Faz os passos em ordem. Clicar de novo interrompe.</summary>
        async void Run()
        {
            if (running != null) { running.Cancel(); return; } var stop = running = new(); RefreshState();
            try { foreach (var c in W.Script.ToList()) { stop.Token.ThrowIfCancellationRequested(); await m.Do(c, stop.Token); } } catch (OperationCanceledException) { } finally { running = null; RefreshState(); }
        }
        public bool Running => running != null;

        public void ValueChanged(string key, string v)
        {
            if (W.Type == "Título") { if (boxes.TryGetValue(key, out var b)) Fill(b, key, v); return; }
            if (!W.Links.Contains(key)) return;
            bool same = W.Type == "Texto" && W.View != "Dividir"; if (edit != null && !spreading && (!same || key == W.Links[0])) Fill(edit, Row, same ? v : Joined());
            if (W.Type == "Placar" && int.TryParse(v, out var n) && n != score) { score = n; Show(); }
        }
        public void RefreshState()
        {
            if (go == null) return;
            if (W.Type == "Cronômetro") { go.Content = Tr(watch.IsRunning ? "Pausar" : "Iniciar"); go.Background = go.BorderBrush = watch.IsRunning ? OnGreen : Main; return; }
            bool on = m.Get(W.Title)?.Phase is "in" or "on";
            if (W.Type == "Título") { go.Content = on ? Tr("NO AR   (clique para sair)") : Tr("ENTRAR"); go.Background = go.BorderBrush = on ? Air : Main; }
            else if (W.Type == "Botão") { if (W.Action == "Sequência") { go.Content = Running ? W.Name + "  ■" : W.Name; go.Background = Running ? OnGreen : B(W.Color); } else if (W.Action != "Tirar tudo") go.Background = on ? Air : B(W.Color); }
        }

        // ---------- configurar ----------
        void Configure()
        {
            var f = Sheet(); string file = W.File; bool top = W.Header; if (!f.Run(m.Mark)) return;
            if (W.Type == "Dados" && (file != W.File || top != W.Header)) { rows = new(); stamp = default; chosen = W.Row = 0; } seen = null;
            Begin(); Refresh(); if (W.Type == "Relógio") Tick(); if (W.Type == "Cronômetro" && (watch.IsRunning || carried != 0)) Send(); if (W.Type == "Dados") Feed(true);
        }
        static readonly (string Id, string Label)[] SendModes = { ("Digitando", Tr("Enquanto digita")), ("Enter", Tr("No Enter ou ao sair do campo")), ("Segurar", Tr("Só no botão Enviar")) };
        internal Dialogs.Form Sheet()
        {
            var f = new Dialogs.Form(Tr("Configurar ") + Tr(W.Type), W.Type == "Botão" ? 640 : 440); f.Text("Nome", W.Name, v => W.Name = v); f.Color(Tr("Cor"), W.Color, v => W.Color = v);
            void Pairs(string l, string v, (string Id, string Label)[] o, Action<string> set) => f.Combo(l, o.First(x => x.Id == v || x == o[^1]).Label, o.Select(x => x.Label), x => set(o.First(y => y.Label == x).Id));
            if (W.Type is "Título" or "Botão") f.Combo("Título", W.Title, m.TitleNames, v => W.Title = v);
            if (W.Type == "Botão") { f.Combo(Tr("Ação"), W.Action, new[] { "Alternar", "Entrar", "Sair", "Tirar tudo", "Sequência" }, v => W.Action = v, true); f.Steps(Tr("Passos da sequência"), W.Script, m, v => W.Script = v); }
            if (W.Type is "Título" or "Texto" or "Lista") Pairs(Tr("Quando enviar o texto"), W.Send, SendModes, v => W.Send = v);
            if (W.Type == "Título" && m.MovieEnd(W.Title) is { } end) Pairs(Tr("Quando o vídeo terminar"), end, new[] { ("Segurar", Tr("Segurar a última imagem")), ("Repetir", Tr("Repetir até eu tirar do ar")), ("", Tr("Sair do ar")) }, v => m.SetMovieEnd(W.Title, v));
            if (W.Type == "Título" && m.TitleNames.Where(n => n != W.Title).ToList() is { Count: > 0 } others) f.Picks(Tr("Ao ativar, desativar:"), W.Offs, others, v => W.Offs = v);
            if (W.Type == "Placar") { f.Preset(Tr("Botões de soma"), W.Steps, new[] { (Tr("Futebol"), "1"), (Tr("Basquete"), "1,2,3"), (Tr("Vôlei e tênis"), "1"), (Tr("Rúgbi"), "1,2,3,5"), (Tr("Futebol americano"), "1,2,3,6") }, v => W.Steps = v); f.Check(Tr("Sempre com dois dígitos (03)"), W.TwoDigits, v => W.TwoDigits = v); }
            if (W.Type == "Cronômetro")
            {
                f.Combo(Tr("Contagem"), W.Mode, new[] { "Regressivo", "Progressivo" }, v => W.Mode = v, true); f.Text(Tr("Tempo inicial"), Watch(W.Seconds), v => { if (ParseTime(v) is { } n) W.Seconds = (int)n; }); f.Combo(Tr("Formato"), W.Format, new[] { "mm:ss", "h:mm:ss", "hh:mm:ss", "ss" }, v => W.Format = v);
                f.Combo(Tr("Ao chegar a zero"), W.EndAction, new[] { "Nada", "Entrar", "Sair", "Tirar tudo" }, v => W.EndAction = v, true); f.Combo(Tr("Título dessa ação"), W.Title, m.TitleNames, v => W.Title = v);
            }
            if (W.Type == "Relógio") f.Combo(Tr("Formato"), W.Format == "mm:ss" ? Tr("Hora e minuto") : Tr("Com segundos"), new[] { Tr("Hora e minuto"), Tr("Com segundos") }, v => W.Format = v == Tr("Hora e minuto") ? "mm:ss" : "h:mm:ss");
            if (W.Type == "Lista") { Pairs(Tr("Aparência"), W.View, new[] { ("Suspensa", Tr("Suspensa, em uma linha")), ("", Tr("Aberta, com todas as linhas")) }, v => W.View = v); f.Lines(Tr("Linhas (colunas separadas por |)"), W.Text, v => { if (v != W.Text) { W.Text = v; chosen = -1; } }, true); }
            if (W.Type == "Dados")
            {
                f.File(Tr("Arquivo ou link do Google Planilhas"), W.File, LiveData.OpenFilter, v => W.File = v); f.Check(Tr("A primeira linha tem os nomes das colunas"), W.Header, v => W.Header = v);
                f.Text(Tr("Conferir mudanças a cada (segundos)"), W.Every.ToString("0.##"), v => { if (double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0) W.Every = Math.Clamp(n, .2, 3600); });
                Pairs(Tr("O que enviar"), W.View, new[] { ("Tudo", Tr("A tabela toda, célula por célula")), ("", Tr("A linha escolhida, uma coluna por campo")) }, v => W.View = v);
            }
            if (W.Type == "Rótulo") f.Lines("Texto", W.Text, v => W.Text = v, false);
            if (W.Type is "Texto" or "Lista" or "Dados" or "Placar" or "Cronômetro" or "Relógio" or "Imagem") f.Links(W.Type is "Lista" or "Dados" ? Tr("Campos, na ordem das colunas") : Tr("Campos ligados"), W.Links, m.FieldKeys(W.Type == "Imagem" ? "Imagem" : "Texto"), v => W.Links = v);
            if (W.Type == "Texto") f.Check(Tr("Dividir pelas barras: cada parte vai para um campo"), W.View == "Dividir", v => W.View = v ? "Dividir" : "");
            if (W.Type is not ("Rótulo" or "Relógio" or "Região")) f.Hotkey(W.Type switch { "Lista" or "Dados" => Tr("Tecla: próximo"), "Placar" => Tr("Tecla: +1"), "Cronômetro" => Tr("Tecla: iniciar e pausar"), "Título" => Tr("Tecla: entrar e sair"), _ => Tr("Tecla de atalho") }, W.Hotkey, v => W.Hotkey = v);
            if (Actions(W).Length > 0) f.Keys(Tr("Outras teclas"), Actions(W), W.Keys, v => W.Keys = v); return f;
        }

        // usados no teste
        public int ListIndex => list?.SelectedIndex ?? -1;
        public string BoxText(string key) => boxes.TryGetValue(key, out var b) ? b.Text : null;
        public void TestSelect(int i) { if (list != null) list.SelectedIndex = i; }
        public void TestScore(int v) => Score(v);
        public string EditText { get => edit?.Text; set => edit.Text = value; }
        public string Shown => num?.Text ?? face?.Text; public bool Waiting => drafts.Count > 0; public List<string> Rows => Items;
        public void TestType(string key, string v) => boxes[key].Text = v;
        public void TestNumber(string v) { num.Text = v; num.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, num, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }); }
        public void TestDrag(Vector by) { if (!Movable) return; Grab(new(5, 5)); Move(new Point(5, 5) + by); group = null; Z(); }
        public ContextMenu TestMenu(bool saved) => saved ? SavedMenu() : ListMenu();
    }
}
