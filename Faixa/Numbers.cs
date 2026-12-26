using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace Faixa;

/// <summary>Números do editor: digitar, setas do teclado e rolagem do mouse, com um só passo de desfazer por ajuste.</summary>
public partial class MainWindow
{
    static readonly string NumTip = Tr("Digite, ou use ↑ ↓ e a rolagem do mouse. Shift anda 10 vezes mais; Ctrl, 10 vezes menos.");
    record Number(TextBox Box, double Step, Action<double> Set, Action<string> Sync, bool Rebuild);
    readonly Dictionary<string, Number> numbers = new(); string group = "";
    static string Say(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    static bool Read(string s, out double v) => double.TryParse(s.Trim().TrimEnd('%', '°', 's', ' ').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    /// <summary>Teclas presas no teste, para não depender das que alguém esteja apertando.</summary>
    ModifierKeys? held; double Pace { get { var k = held ?? Keyboard.Modifiers; return k.HasFlag(ModifierKeys.Shift) ? 10 : k.HasFlag(ModifierKeys.Control) ? .1 : 1; } }

    // ---- ajustes seguidos do mesmo número viram um passo de desfazer
    string burst; DateTime burstAt; XElement burstOn; bool hold;
    void Burst(string key, Action a)
    {
        hold = burst == key && burstOn == sel && DateTime.Now - burstAt < TimeSpan.FromSeconds(1.2); try { a(); } finally { hold = false; }
        burst = key; burstAt = DateTime.Now; burstOn = sel;
    }

    string Watch(string label, Number n)
    {
        string key = group + "/" + label; for (int i = 2; numbers.ContainsKey(key); i++) key = group + "/" + label + i; numbers[key] = n; var tb = n.Box; tb.Tag = key;
        tb.GotKeyboardFocus += (_, _) => tb.SelectAll();
        tb.PreviewKeyDown += (_, e) => { if (e.Key is Key.Up or Key.Down) { Bump(key, e.Key == Key.Up ? 1 : -1); e.Handled = true; } else if (e.Key == Key.Escape) { n.Sync(null); tb.SelectAll(); e.Handled = true; } };
        return key;
    }
    void Bump(string key, int by)
    {
        if (!numbers.TryGetValue(key, out var n)) return; if (typing != null && typing.Target != null && !n.Box.IsKeyboardFocused) { typing.Invoke(); if (!numbers.TryGetValue(key, out n)) return; } // grava antes o que foi digitado em outro campo
        if (!Read(n.Box.Text, out var v)) return; bool focus = n.Box.IsKeyboardFocused; v = Math.Round(v + by * Math.Max(.01, n.Step * Pace), 2); if (n.Rebuild) n.Sync(Say(v));
        Burst(key, () => n.Set(v)); if (n.Rebuild && numbers.TryGetValue(key, out var x) && x.Box == n.Box) BuildProps(); // mostra o valor que valeu, com os limites
        if (focus && numbers.TryGetValue(key, out x)) { x.Box.Focus(); x.Box.SelectAll(); }
    }

    // ---- rolagem: em cima de um número, ajusta; no resto da faixa, anda para os lados
    int spun; DateTime slid; internal static int Notches(ref int sum, int delta) { if (Math.Sign(sum) != Math.Sign(delta)) sum = 0; sum += delta; int n = sum / 120; sum -= n * 120; return n; }
    void RibbonWheel(ScrollViewer sv, MouseWheelEventArgs e)
    {
        var at = e.OriginalSource as DependencyObject; var box = at == null ? null : Inside<TextBoxBase>(at); bool sliding = DateTime.Now - slid < TimeSpan.FromSeconds(.5); // a faixa em movimento passa números por baixo do mouse
        var key = (box as FrameworkElement ?? (at == null ? null : Inside<Slider>(at)))?.Tag as string; if (!sliding && key != null && numbers.ContainsKey(key)) { if (Notches(ref spun, e.Delta) is var n and not 0) Bump(key, n); e.Handled = true; return; }
        if (sv.ScrollableWidth <= 0 || box is TextBox { AcceptsReturn: true }) return; slid = DateTime.Now; sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta); e.Handled = true;
    }

    void NumRow(string label, double val, Action<double> set)
    {
        var tb = Field(Say(val), s => { if (Read(s, out var v)) set(v); else BuildProps(); }, false, out var sync); Watch(label, new(tb, label == Tr("Intervalo s") ? .01 : label.EndsWith(" s") ? .1 : 1, set, sync, true)); Row(label, tb); ((FrameworkElement)props.Children[^1]).ToolTip = NumTip;
    }

    /// <param name="over">O valor digitado pode passar do fim do controle.</param>
    void Slide(string label, double val, double min, double max, Action<double> set, string fmt = "0", bool over = false)
    {
        bool turn = max == 359, open = false, coded = false; int digits = fmt == "0" ? 0 : 1; if (over) max = Math.Max(max, val); Action<string> sync = null;
        var s = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(val, min, max), IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        void Put(double v)
        {
            if (turn) v = (v % 360 + 360) % 360; if (over && v > s.Maximum) s.Maximum = v; v = Math.Clamp(v, s.Minimum, s.Maximum); if (Math.Abs(v - s.Value) < .001) { sync(Say(v)); return; }
            coded = true; s.Value = v; coded = false; open = false;
        }
        var tb = Field(Say(Math.Round(val, 1)), x => { if (Read(x, out var v)) Put(v); else sync(Say(Math.Round(s.Value, 1))); }, false, out sync); tb.Width = 40; tb.Height = 19; tb.FontSize = 12; tb.Padding = new(1, 0, 1, 0); tb.TextAlignment = TextAlignment.Right; tb.Margin = new(4, 0, 0, 0);
        // Um único passo de desfazer por ajuste do controle.
        s.ValueChanged += (_, _) => { double v = coded ? s.Value : Math.Round(s.Value, digits); if (coded || !open) { PushUndo(); open = true; } sync(Say(v)); set(v); Changed(false, false); };
        s.LostMouseCapture += (_, _) => open = false; s.LostKeyboardFocus += (_, _) => open = false;
        var key = Watch(label, new(tb, 1, Put, sync, false)); s.Tag = key; s.PreviewKeyDown += (_, e) => { if (e.Key is Key.Up or Key.Right or Key.Down or Key.Left) { Bump(key, e.Key is Key.Up or Key.Right ? 1 : -1); e.Handled = true; } };
        var d = new DockPanel(); DockPanel.SetDock(tb, Dock.Right); d.Children.Add(tb); d.Children.Add(s); Row(label, d); ((FrameworkElement)props.Children[^1]).ToolTip = NumTip;
    }
}
