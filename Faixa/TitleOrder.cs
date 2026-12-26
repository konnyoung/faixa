using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Faixa;

public partial class LiveView
{
    // ---------- quem fica na frente no ar: com o painel em edição, arrastar o título pelos dois tracinhos ----------
    // Show.Titles vai do fundo para a frente, como o motor desenha; a lista na tela mostra ao contrário, com o da frente em cima.
    const string BarsI = "M2,6 H18 V8.2 H2 Z M2,11.8 H18 V14 H2 Z";
    DockPanel row; double rowHold;
    List<DockPanel> Rows => titleList.Children.OfType<DockPanel>().ToList();
    static double RowTop(Visual v) => VisualTreeHelper.GetOffset(v).Y;

    UIElement RowGrip(DockPanel one)
    {
        var g = new Border
        {
            Background = Brushes.Transparent, Padding = new(3, 0, 8, 0), Cursor = Cursors.SizeNS, ToolTip = Tr("Arraste para mudar a ordem. No ar, o de cima fica na frente."),
            Child = new System.Windows.Shapes.Path { Data = Geometry.Parse(BarsI), Fill = Soft, Width = 15, Height = 9, Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Center }
        };
        g.MouseLeftButtonDown += (_, e) => { RowLift(one, e.GetPosition(titleList).Y); g.CaptureMouse(); e.Handled = true; };
        g.MouseMove += (_, e) => { if (row == one) RowSlide(e.GetPosition(titleList).Y); };
        g.MouseLeftButtonUp += (_, _) => { RowDrop(); g.ReleaseMouseCapture(); }; g.LostMouseCapture += (_, _) => RowDrop(); return g;
    }
    void RowLift(DockPanel one, double y) { titleList.UpdateLayout(); row = one; rowHold = y - RowTop(one); one.Opacity = .75; System.Windows.Controls.Panel.SetZIndex(one, 1); }
    void RowSlide(double y)
    {
        var l = Rows; double h = row.ActualHeight, first = RowTop(l[0]), last = RowTop(l[^1]) + l[^1].ActualHeight - h, at = Math.Clamp(y - rowHold, first, Math.Max(first, last)); int i = l.IndexOf(row);
        // O vizinho é que troca de lado: a linha na mão não sai da tela e não perde o mouse.
        void Swap(DockPanel near, int side) { titleList.Children.Remove(near); titleList.Children.Insert(titleList.Children.IndexOf(row) + (side < 0 ? 1 : 0), near); titleList.UpdateLayout(); l = Rows; i = l.IndexOf(row); }
        while (i > 0 && at < RowTop(l[i - 1]) + l[i - 1].ActualHeight / 2) Swap(l[i - 1], -1);
        while (i < l.Count - 1 && at + h > RowTop(l[i + 1]) + l[i + 1].ActualHeight / 2) Swap(l[i + 1], 1);
        row.RenderTransform = new TranslateTransform(0, at - RowTop(row)); row.BringIntoView();
    }
    void RowDrop()
    {
        if (row == null) return; row = null; var front = Rows.Select(r => (string)r.Tag).ToList();
        // Título cujo arquivo não foi achado não aparece na lista, e fica no lugar em que estava.
        var back = new Queue<string>(front.AsEnumerable().Reverse()); var next = Show.Titles.Select(t => titles.ContainsKey(t.Name) ? back.Dequeue() : t.Name).ToList();
        if (!next.SequenceEqual(Show.Titles.Select(t => t.Name))) { Mark(); Stack(next); }
        RefreshState(); // também mostra o que mudou no ar durante o arraste
    }
    /// <summary>Põe os títulos nesta ordem, do fundo para a frente, no painel e no ar. Quem não está na ordem dada vai para a frente.</summary>
    void Stack(List<string> names)
    {
        Show.Titles = Show.Titles.OrderBy(t => names.IndexOf(t.Name) is var i and >= 0 ? i : int.MaxValue).ToList(); Engine.Order(Show.Titles.Select(t => t.Name).ToList());
    }

    // usados no teste
    public List<string> TestRows => Rows.Select(r => (string)r.Tag).ToList();
    public bool TestRowGrips => Rows.All(r => r.Children.OfType<Border>().Any(b => b.Cursor == Cursors.SizeNS));
    public List<string> TestRowSlide(string name, Action during, params double[] by)
    {
        // A janela do teste não aparece: a lista precisa de um lugar com tamanho para as linhas terem altura.
        var home = (ScrollViewer)titleList.Parent; home.Content = null; var host = new Border { Child = titleList, Width = 296, Height = 400 }; host.Measure(new(296, 400)); host.Arrange(new(0, 0, 296, 400)); host.UpdateLayout();
        try { var one = Rows.First(r => (string)r.Tag == name); double y = RowTop(one) + 6; RowLift(one, y); foreach (var d in by) { RowSlide(y + d); during?.Invoke(); } var seen = TestRows; RowDrop(); return seen; }
        finally { host.Child = null; home.Content = titleList; }
    }
}
