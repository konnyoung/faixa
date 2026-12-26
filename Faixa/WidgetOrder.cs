using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Faixa;

public partial class LiveView
{
    public partial class WidgetView
    {
        // ---------- ordem dos textos do título: com o painel em edição, arrastar pelo nome ou usar as setas ----------
        const string DotsI = "M5,2 H8 V5 H5 Z M12,2 H15 V5 H12 Z M5,8.5 H8 V11.5 H5 Z M12,8.5 H15 V11.5 H12 Z M5,15 H8 V18 H5 Z M12,15 H15 V18 H12 Z";
        StackPanel slots, lifted; double hold;
        IEnumerable<Field> Sorted(LiveTitle t) => t.Fields.Where(f => f.Kind == "Texto").OrderBy(f => W.Order.IndexOf(f.Name) is var i and >= 0 ? i : int.MaxValue); // a ordenação mantém os empates como no arquivo
        List<StackPanel> Slots => slots == null ? new() : slots.Children.OfType<StackPanel>().Where(x => x.Tag is string).ToList();
        static double Top(Visual v) => VisualTreeHelper.GetOffset(v).Y; // lugar no painel, sem contar o quanto está sendo arrastado

        UIElement Label(string name, StackPanel all, StackPanel one)
        {
            var text = new TextBlock { Text = name, Foreground = Soft, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; if (!Movable) return text;
            var d = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = Tr("Arraste para mudar a ordem dos textos") };
            foreach (var (icon, tip, by) in new[] { (Theme.DownI, Tr("Descer"), 1), (Theme.UpI, Tr("Subir"), -1) }) { var b = Theme.IconButton(icon, tip, Ink, () => Nudge(one, by), 10); b.Padding = new(4, 3, 4, 3); b.Focusable = false; b.Cursor = Cursors.Arrow; b.Tag = by; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); }
            d.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(DotsI), Fill = Soft, Width = 10, Height = 10, Stretch = Stretch.Uniform, Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center }); d.Children.Add(text);
            d.MouseLeftButtonDown += (_, e) => { Lift(one, e.GetPosition(all).Y); d.CaptureMouse(); e.Handled = true; };
            d.MouseMove += (_, e) => { if (lifted == one) Slide(e.GetPosition(all).Y); };
            d.MouseLeftButtonUp += (_, _) => { PutDown(); d.ReleaseMouseCapture(); }; d.LostMouseCapture += (_, _) => PutDown(); return d;
        }
        /// <summary>O primeiro não sobe e o último não desce.</summary>
        void Ends()
        {
            var l = Slots; for (int i = 0; i < l.Count; i++) if (l[i].Children[0] is DockPanel d) foreach (var b in d.Children.OfType<Button>()) { bool can = b.Tag is -1 ? i > 0 : i < l.Count - 1; b.IsEnabled = can; b.Opacity = can ? 1 : .25; }
        }
        void Lift(StackPanel one, double y) { slots.UpdateLayout(); lifted = one; hold = y - Top(one); one.Opacity = .75; System.Windows.Controls.Panel.SetZIndex(one, 1); }
        void Slide(double y)
        {
            var l = Slots; double h = lifted.ActualHeight, first = Top(l[0]), last = Top(l[^1]) + l[^1].ActualHeight - h, at = Math.Clamp(y - hold, first, Math.Max(first, last)); int i = l.IndexOf(lifted);
            // O vizinho é que troca de lado: quem está na mão não sai da tela.
            void Swap(StackPanel near, int side) { slots.Children.Remove(near); slots.Children.Insert(slots.Children.IndexOf(lifted) + (side < 0 ? 1 : 0), near); slots.UpdateLayout(); l = Slots; i = l.IndexOf(lifted); }
            while (i > 0 && at < Top(l[i - 1]) + l[i - 1].ActualHeight / 2) Swap(l[i - 1], -1);
            while (i < l.Count - 1 && at + h > Top(l[i + 1]) + l[i + 1].ActualHeight / 2) Swap(l[i + 1], 1);
            lifted.RenderTransform = new TranslateTransform(0, at - Top(lifted)); lifted.BringIntoView();
        }
        void PutDown()
        {
            if (lifted == null) return; var one = lifted; lifted = null; one.Opacity = 1; one.RenderTransform = Transform.Identity; System.Windows.Controls.Panel.SetZIndex(one, 0); if (slots != null && slots.Children.Contains(one)) Arrange(Slots.Select(x => (string)x.Tag).ToList());
        }
        void Nudge(StackPanel one, int by) { var l = Slots.Select(x => (string)x.Tag).ToList(); int i = Slots.IndexOf(one), to = i + by; if (i < 0 || to < 0 || to >= l.Count) return; (l[i], l[to]) = (l[to], l[i]); Arrange(l); }
        void Arrange(List<string> names)
        {
            if (m.Get(W.Title) is not { } t || Sorted(t).Select(f => f.Name).SequenceEqual(names)) return; m.Mark(); W.Order = names; Refresh();
        }

        // usados no teste
        public List<string> TestOrder => Slots.Select(x => (string)x.Tag).ToList();
        public bool TestSortable => Slots.Any(x => x.Children[0] is DockPanel);
        public void TestNudge(string name, int by) { var b = ((DockPanel)Slots.First(x => (string)x.Tag == name).Children[0]).Children.OfType<Button>().First(x => (int)x.Tag == by); if (b.IsEnabled) b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        public List<string> TestSlide(string name, params double[] by) { var one = Slots.First(x => (string)x.Tag == name); Measure(new(W.W, W.H)); Arrange(new Rect(0, 0, W.W, W.H)); UpdateLayout(); double y = Top(one) + 6; Lift(one, y); foreach (var d in by) Slide(y + d); var seen = TestOrder; PutDown(); return seen; }
    }
}