using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Renomear direto na lista de camadas: duplo clique, F2 ou botão direito.</summary>
public partial class MainWindow
{
    // Fica por cima da lista, e não dentro dela: a lista usa para si teclas como + e − do teclado numérico.
    readonly TextBox nameBox = new() { Visibility = Visibility.Collapsed, FontSize = 13, Padding = new(3, 0, 3, 0), Margin = new(0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center }; XElement naming;

    void InitRename()
    {
        nameBox.PreviewKeyDown += (_, e) => { if (e.Key is not (Key.Enter or Key.Escape)) return; e.Handled = true; if (EndRename(e.Key == Key.Enter)) stage.Focus(); };
        nameBox.TextChanged += (_, _) => { if (naming != null) typing = () => EndRename(true); }; // Salvar também grava o nome que está sendo digitado
        nameBox.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (naming != null && !nameBox.IsKeyboardFocusWithin) EndRename(true, false); }, DispatcherPriority.Input); // depois do clique, para a camada clicada ser escolhida
        tree.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => { if (naming != null && e.VerticalChange != 0) PlaceName(); }));
    }
    bool PlaceName()
    {
        var row = layerRows.FirstOrDefault(r => r.O == naming).Row; if (row == null) return false; var b = At(row); if (b.Height <= 0) return false;
        nameBox.Margin = new(b.Left + 18, b.Top - 3, 0, 0); nameBox.Height = b.Height + 6; nameBox.Width = Math.Max(70, tree.ActualWidth - b.Left - 18 - 24); return true;
    }
    void BeginRename(XElement o)
    {
        if (o == null) return; typing?.Invoke(); if (sel != o) Select(o); naming = o;
        if (!PlaceName()) { RebuildTree(); tree.UpdateLayout(); if (!PlaceName()) { naming = null; return; } } // dentro de uma camada fechada: abre a lista
        layerRows.First(r => r.O == o).Row.BringIntoView(); tree.UpdateLayout(); PlaceName(); nameBox.ClearValue(BorderBrushProperty); nameBox.Text = Str(o, "Name"); typing = null; nameBox.Visibility = Visibility.Visible; nameBox.UpdateLayout(); nameBox.Focus(); nameBox.SelectAll();
    }
    /// <summary>Falso se o nome não serve e o campo continua aberto. "stay" falso: quem saiu do campo não volta a ele.</summary>
    bool EndRename(bool ok, bool stay = true)
    {
        if (naming == null) return true; var o = naming; string v = nameBox.Text.Trim(); bool gone = o.AncestorsAndSelf().Last() != doc.Root, change = ok && !gone && v != "" && v != Str(o, "Name");
        if (change && !FreeName(o, v) && stay && nameBox.IsKeyboardFocusWithin) { nameBox.BorderBrush = Accent; nameBox.SelectAll(); return false; }
        naming = null; typing = null; nameBox.Visibility = Visibility.Collapsed; if (change) SetName(o, v, true); return true;
    }
    bool FreeName(XElement o, string v) { bool free = !doc.AllObjects().Any(x => x != o && Str(x, "Name") == v); if (!free) status.Text = TrF($"Já existe uma camada chamada {v}. Escolha outro nome."); return free; }
    bool SetName(XElement o, string v, bool props)
    {
        v = v.Trim(); if (v == "") { status.Text = Tr("O nome não pode ficar vazio."); return false; } if (v == Str(o, "Name")) return true; if (!FreeName(o, v)) return false; Edit(() => Rename(o, v), props, true); return true;
    }
}