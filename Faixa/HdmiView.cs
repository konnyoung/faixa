using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Faixa;

/// <summary>Botão e configuração da saída por monitor (HDMI) no ao vivo.</summary>
public partial class LiveView
{
    readonly Button hdmiBtn;

    void ToggleHdmi()
    {
        if (Engine.HdmiOn) { Engine.StopHdmi(); return; }
        if (HdmiProblem(Screen.All()) is { } why) { Warn(why); return; }
        StartHdmi();
    }
    void StartHdmi() => Engine.StartHdmi(Show.Hdmi, Show.HdmiFill, Show.HdmiKey, Show.HdmiShift, HdmiOut.Pattern(Show.Hdmi));

    /// <summary>O que impede ligar, ou null. Nunca cobre o monitor principal nem o do próprio Faixa.</summary>
    string HdmiProblem(List<Screen> all)
    {
        bool two = Show.Hdmi == HdmiOut.Two; Screen fill = all.FirstOrDefault(s => s.Id == Show.HdmiFill), key = all.FirstOrDefault(s => s.Id == Show.HdmiKey);
        if (fill == null) return Tr("O monitor da imagem não está ligado. Confira em Saídas."); if (two && key == null) return Tr("O monitor do recorte não está ligado. Confira em Saídas.");
        if (two && fill.Id == key.Id) return Tr("A imagem e o recorte precisam de monitores diferentes. Confira em Saídas.");
        if (fill.Primary || two && key.Primary) return Tr("O monitor principal não pode ser usado como saída. Troque o principal nas configurações do Windows.");
        var here = PresentationSource.FromVisual(this) is HwndSource h ? Screen.DeviceOf(h.Handle) : null;
        return here != null && (here == fill.Device || two && here == key.Device) ? Tr("O Faixa está nesse monitor. Arraste a janela dele para outro antes de ligar.") : null;
    }

    /// <summary>Parte HDMI da janela Saídas. Devolve o que desfazer se a janela for cancelada.</summary>
    Action HdmiSetup(Dialogs.Form f, Action<string, string, string, int> set)
    {
        string mode = Show.Hdmi, fill = Show.HdmiFill, key = Show.HdmiKey; int shift = Show.HdmiShift; var extra = Screen.All().Where(s => !s.Primary).ToList(); string none = Tr("Nenhum outro monitor ligado"), gone = Tr("Monitor desligado agora");
        if (fill == "" && extra.Count > 0) fill = extra[0].Id; if (key == "" && extra.Count > 1) key = extra.First(s => s.Id != fill).Id;
        ComboBox Pick(string l, string id, Action<string> put)
        {
            var o = extra.Select(s => (s.Label, s.Id)).ToList(); if (id != "" && extra.All(s => s.Id != id)) o.Insert(0, (gone, id)); if (o.Count == 0) o.Add((none, ""));
            return f.Combo(l, o.FirstOrDefault(x => x.Item2 == id, o[0]).Item1, o.Select(x => x.Item1), v => put(o.First(x => x.Item1 == v).Item2));
        }
        var m = f.Combo(Tr("Saída por HDMI, para ATEM e outras mesas"), mode, HdmiOut.Modes, v => mode = v, true);
        int from = f.Body.Children.Count; var a = Pick(Tr("Monitor da imagem"), fill, v => fill = v); int mid = f.Body.Children.Count; Pick(Tr("Monitor do recorte"), key, v => key = v);
        var names = Enumerable.Range(-HdmiOut.MaxShift, HdmiOut.MaxShift * 2 + 1).Select(n => (n, n == 0 ? Tr("Juntos") : n > 0 ? TrF($"Recorte {n} quadro(s) depois") : TrF($"Imagem {-n} quadro(s) depois"))).ToList();
        var s = f.Combo(Tr("Acerto entre os cabos"), names.First(x => x.n == Math.Clamp(shift, -HdmiOut.MaxShift, HdmiOut.MaxShift)).Item2, names.Select(x => x.Item2), v => shift = names.First(x => x.Item2 == v).n);
        s.ToolTip = Tr("Se aparecer um contorno em volta do que se move, troque até sumir. Com a imagem de teste ligada, a mudança vale na hora."); s.SelectionChanged += (_, _) => { if (s.SelectedItem is string v) Engine.HdmiShift(names.First(x => x.Item2 == v).n); };
        int end = f.Body.Children.Count; var test = new CheckBox { Content = Tr("Mostrar a imagem de teste enquanto esta janela estiver aberta"), Margin = new(0, 0, 0, 12), IsEnabled = Engine.HdmiOn, ToolTip = Engine.HdmiOn ? null : Tr("Ligue o HDMI primeiro.") };
        ToolTipService.SetShowOnDisabled(test, true); test.Click += (_, _) => Engine.HdmiTest(test.IsChecked == true); f.Body.Children.Add(test);
        void Fit() { bool on = (string)m.SelectedItem != HdmiOut.Off, two = (string)m.SelectedItem == HdmiOut.Two; for (int i = from; i <= end; i++) f.Body.Children[i].Visibility = on && (two || i < mid || i == end) ? Visibility.Visible : Visibility.Collapsed; }
        m.SelectionChanged += (_, _) => Fit(); Fit(); f.OnCommit(() => set(mode, fill, key, shift)); return () => { Engine.HdmiTest(false); Engine.HdmiShift(Show.HdmiShift); };
    }
    void SetHdmi(string mode, string fill, string key, int shift)
    {
        if (mode == HdmiOut.Off) (fill, key, shift) = (Show.HdmiFill, Show.HdmiKey, Show.HdmiShift); bool same = mode == Show.Hdmi && fill == Show.HdmiFill && key == Show.HdmiKey; if (same && shift == Show.HdmiShift) return;
        (Show.Hdmi, Show.HdmiFill, Show.HdmiKey, Show.HdmiShift) = (mode, fill, key, shift); Dirty = true;
        if (Engine.HdmiOn && same) Engine.HdmiShift(shift); else if (Engine.HdmiOn) { Engine.StopHdmi(); if (mode != HdmiOut.Off) { if (HdmiProblem(Screen.All()) is { } why) { RefreshState(); Warn(why); return; } StartHdmi(); } }
        RefreshState();
    }
    string HdmiState() => !Engine.HdmiOn ? "" : "   HDMI: " + (Engine.HdmiMissing is { Length: > 0 } m ? m : Tr("no ar"));

    internal (Dialogs.Form Form, Action Back) TestOutForm() => OutForm(); internal Button TestHdmiButton => hdmiBtn; internal string TestInfo => info.Text; internal string TestProblem(List<Screen> all) => HdmiProblem(all);
}
