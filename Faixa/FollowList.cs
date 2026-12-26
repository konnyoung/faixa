using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Botão que mostra quem é seguido e abre a lista de marcar.</summary>
    Button FollowButton(XElement o, List<Follow.Link> links)
    {
        var names = links.Count == 0 ? Tr("Nenhuma") : string.Join(", ", links.Select(l => l.Name)); var d = new DockPanel(); var arrow = new TextBlock { Text = "▾", Foreground = Soft, Margin = new(4, 0, 0, 0) }; DockPanel.SetDock(arrow, Dock.Right); d.Children.Add(arrow); d.Children.Add(new TextBlock { Text = names, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Content = d, Height = 25, Padding = new(6, 0, 6, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = (links.Count > 1 ? names + "\n" : "") + Tr("Marque uma ou mais camadas. Com várias, a área envolve todas.") };
        System.Windows.Automation.AutomationProperties.SetName(b, Tr("Camadas seguidas: ") + names); b.Click += (_, _) => { typing?.Invoke(); OpenFollow(o, b); }; return b;
    }

    Popup OpenFollow(XElement o, FrameworkElement at)
    {
        bool changed = false; Popup pop = null; var frame = new Border { Background = Brushes.White, BorderBrush = Line, BorderThickness = new(1), CornerRadius = new(4), Padding = new(12, 10, 12, 10), Resources = Theme.Styles() };
        System.Windows.Documents.TextElement.SetFontFamily(frame, new("Segoe UI")); System.Windows.Documents.TextElement.SetFontSize(frame, 13);
        void Fill() => frame.Child = FollowList(o, a =>
        {
            if (o.AncestorsAndSelf().Last() != doc.Root) { pop.IsOpen = false; return; } // desfizeram algo com a lista aberta
            changed = true; Edit(a); Fill();
        });
        Fill(); pop = new Popup { PlacementTarget = at, StaysOpen = false, AllowsTransparency = true, Child = frame }; pop.Closed += (_, _) => { if (changed) BuildProps(); }; pop.IsOpen = true; return pop;
    }

    /// <summary>Uma linha por camada. Texto marcado também escolhe entre o que está escrito e a caixa.</summary>
    static FrameworkElement FollowList(XElement o, Action<Action> edit)
    {
        var s = new StackPanel { MinWidth = 270 }; var links = Follow.Links(o); s.Children.Add(new TextBlock { Text = Tr("Seguir estas camadas"), FontWeight = FontWeights.SemiBold, Foreground = Ink, Margin = new(0, 0, 0, 6) });
        foreach (var x in Follow.Choices(o).Reverse()) // mesma ordem da lista de camadas
        {
            string name = Str(x, "Name"); int i = links.FindIndex(l => l.To == x); var row = new DockPanel { Height = 30 };
            var c = new CheckBox { Content = new TextBlock { Text = name, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = i >= 0, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 14, 0) }; System.Windows.Automation.AutomationProperties.SetName(c, name);
            c.Click += (_, _) => edit(() => { if (i >= 0) Follow.Drop(o, name); else Follow.Add(o, x); });
            if (i >= 0 && x.Name == "TextBlock")
            {
                var two = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(two, Dock.Right); row.Children.Add(two);
                foreach (var (label, tip, box) in new[] { (Tr("Texto"), Tr("Muda de tamanho junto com as letras"), false), (Tr("Caixa"), Tr("Fica do tamanho da caixa, seja qual for o texto"), true) })
                { var b = new ToggleButton { Content = label, ToolTip = tip, IsChecked = links[i].Box == box, Height = 24, Padding = new(8, 0, 8, 0), Margin = new(3, 0, 0, 0), FontSize = 12 }; b.Click += (_, _) => { if (links[i].Box == box) b.IsChecked = true; else edit(() => Follow.SetBox(o, x, box)); }; two.Children.Add(b); }
            }
            row.Children.Add(c); s.Children.Add(row);
        }
        s.Children.Add(new TextBlock { Text = links.Count > 1 ? Tr("A área envolve todas as marcadas. Texto vazio e camada oculta ficam de fora.") : Tr("Marque mais de uma para a área envolver todas."), Foreground = Soft, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 290, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0) });
        return new ScrollViewer { Content = s, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}