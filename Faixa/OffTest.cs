using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>"Ao ativar, desativar": um título que entra tira outros do ar.</summary>
    public IEnumerable<(string Name, bool Ok)> OffTest(string dir)
    {
        bool Until(Func<bool> f) { var end = DateTime.Now.AddSeconds(5); while (!f() && DateTime.Now < end) { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } return f(); }
        static IEnumerable<CheckBox> Boxes(DependencyObject o) { foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { if (c is CheckBox { Tag: string } b) yield return b; foreach (var x in Boxes(c)) yield return x; } }
        Live.NewTest(); Mode(true); var n = new[] { "manchete", "nome", "relogio" }.Select(x => { var f = Path.Combine(dir, x + ".faixa"); TitleDoc.New().SaveProject(f, Thumb()); return Live.AddTitle(f); }).ToArray(); Widget W(int i) => Live.Show.Widgets.First(w => w.Type == "Título" && w.Title == n[i]);
        string Phase(int i) => Live.Get(n[i]).Phase; bool On(int i) => Phase(i) is "in" or "on"; void Clear() { Live.Title("Tirar tudo", ""); Live.Engine.Grab(); Until(() => !Live.OnAir); } void Do(string a, int i) { Live.Title(a, n[i]); Live.Engine.Grab(); }

        Do("Entrar", 0); Do("Entrar", 1); yield return ("sem marcar nada, os títulos convivem no ar", On(0) && On(1)); Clear();
        var form = Live.TestView("Título").Sheet(); var ticks = Boxes(form.Body).ToList(); yield return ("a configuração lista os outros títulos, sem ele mesmo", ticks.Select(c => (string)c.Tag).SequenceEqual(new[] { n[1], n[2] }) && ticks.All(c => c.IsChecked == false));
        Live.Mark(); ticks[0].IsChecked = true; form.TestCommit(); yield return ("marcar grava só neste controle", W(0).Offs.SequenceEqual(new[] { n[1] }) && W(1).Offs.Count == 0);
        Live.Undo(); bool undone = W(0).Offs.Count == 0; W(0).Offs = new() { n[1] }; yield return ("desfazer volta a escolha", undone);

        Do("Entrar", 1); Do("Entrar", 2); Until(() => Phase(1) == "on" && Phase(2) == "on"); Do("Entrar", 0); yield return ("ao entrar, tira do ar o marcado, com a saída dele, e deixa os outros", On(0) && Phase(1) == "out" && On(2) && Until(() => Phase(1) == "off") && On(2));
        Do("Entrar", 1); yield return ("vale só no sentido marcado", On(0) && On(1)); Do("Entrar", 0); yield return ("chamar quem já está no ar não tira ninguém", On(0) && On(1)); Do("Sair", 0); yield return ("sair não tira ninguém", !On(0) && On(1)); Until(() => Phase(0) == "off");
        Do("Alternar", 0); yield return ("vale também pelo botão que alterna", On(0) && !On(1)); Until(() => Phase(1) == "off"); W(1).Offs = new() { n[0], n[2] };
        Live.TestView("Título"); Do("Entrar", 1); yield return ("marcados um no outro, só o último fica", On(1) && !On(0) && !On(2)); Clear();
        var b = Live.AddWidget("Botão"); b.W.Action = "Entrar"; b.W.Title = n[0]; Do("Entrar", 1); b.Fire(); Live.Engine.Grab(); yield return ("vale também em um controle Botão", On(0) && !On(1)); Clear();
        var show = Path.Combine(dir, "desativar.faixashow"); Live.SaveAs(show); yield return ("o painel guarda a escolha, e os antigos abrem sem nada marcado", Faixa.Show.Parse(File.ReadAllText(show)).Widgets.First(w => w.Title == n[1]).Offs.SequenceEqual(new[] { n[0], n[2] }) && Faixa.Show.Parse("{\"Widgets\":[{\"Type\":\"Título\"}]}").Widgets[0].Offs.Count == 0);
        var shot = Live.TestView("Título").Sheet(); shot.Body.Background = System.Windows.Media.Brushes.White; shot.Body.Measure(new(440, 2000)); shot.Body.Arrange(new(0, 0, 440, shot.Body.DesiredSize.Height)); shot.Body.UpdateLayout();
        var rt = new System.Windows.Media.Imaging.RenderTargetBitmap(440, (int)Math.Max(1, shot.Body.DesiredSize.Height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rt.Render(shot.Body); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rt)); using (var f = File.Create(Path.Combine(dir, "desativar.png"))) enc.Save(f);
        Live.NewTest(); Mode(false); dirty = false; Live.Dirty = false;
    }
}
