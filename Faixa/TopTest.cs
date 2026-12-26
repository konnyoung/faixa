using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Barra de cima, campos alinhados e o grupo Reproduzir.</summary>
    public IEnumerable<(string Name, bool Ok)> TopTest(string dir)
    {
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        Button Big(string text) => All<Button>(tabBody[Tr("Animações")]).FirstOrDefault(b => All<TextBlock>(b).Any(t => t.Text == text)); void Hit(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Pump(double s) { var end = DateTime.Now.AddSeconds(s); do { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } while (DateTime.Now < end); }
        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 0; Select(doc.AllObjects().First(x => Str(x, "Name") == "Nome")); SnapWindow(Path.Combine(dir, "topo-inicio.png")); { var tp = All<TextBlock>(tabBody[Tr("Início")]).First(t => t.Text == Tr("Tipo")); yield return ("os campos de cor de um texto cabem na tela", tp.TranslatePoint(new Point(), tabBody[Tr("Início")]).X + 226 < 1440); }
        foreach (var (tab, a) in new[] { (Tr("Início"), Tr("Tipo")), (Tr("Formato"), Tr("Espessura")) })
        {
            var labels = All<TextBlock>(tabBody[tab]).ToList(); var one = labels.First(t => t.Text == a); var group = (WrapPanel)((Grid)one.Parent).Parent; double Left(UIElement e) => e.TranslatePoint(new Point(), group).X; var rows = group.Children.OfType<Grid>().ToList();
            yield return ($"em {tab}, os campos de cor ficam alinhados", rows.Count >= 2 && rows.Select(r => Math.Round(Left(r), 1)).Distinct().Count() == 1 && rows.Select(r => Math.Round(Left(r.Children[1]), 1)).Distinct().Count() == 1 && rows.Select(r => r.Width).Distinct().Count() == 1);
        }
        yield return ("Editar e Ao vivo separados", liveBtn.TranslatePoint(new Point(), topB).X - editBtn.TranslatePoint(new Point(editBtn.ActualWidth, 0), topB).X >= 9);
        tabs.SelectedIndex = 3; Select(null); SnapWindow(Path.Combine(dir, "topo-nada.png")); yield return ("Reproduzir aparece sem nada selecionado", Big(Tr("Entrada")) != null && Big(Tr("Saída")) != null && Big(Tr("Entrada e saída")) != null);
        Hit(Big(Tr("Entrada"))); yield return ("Entrada toca a entrada", timer.IsEnabled && storyboard == "TransitionIn"); Hit(Big(Tr("Entrada"))); yield return ("clicar de novo para", !timer.IsEnabled); Hit(Big(Tr("Saída"))); yield return ("Saída toca a saída", timer.IsEnabled && storyboard == "TransitionOut"); Stop();
        Hit(Big(Tr("Entrada e saída"))); bool first = timer.IsEnabled && storyboard == "TransitionIn"; var until = DateTime.Now.AddSeconds(8); while (timer.IsEnabled && storyboard == "TransitionIn" && DateTime.Now < until) Pump(.05); bool second = timer.IsEnabled && storyboard == "TransitionOut"; while (timer.IsEnabled && DateTime.Now < until) Pump(.05);
        yield return ("Entrada e saída toca as duas e volta com o título à vista", first && second && !timer.IsEnabled && !both && storyboard == "TransitionIn" && time == Renderer.Length(doc, "TransitionIn"));
        Hit(Big(Tr("Entrada e saída"))); Pump(.1); Hit(Big(Tr("Entrada e saída"))); yield return ("clicar de novo interrompe a sequência", !timer.IsEnabled && !both);
        Select(doc.AllObjects().First(x => Str(x, "Name") == "Nome")); SnapWindow(Path.Combine(dir, "topo-animacoes.png")); Mode(true); SnapWindow(Path.Combine(dir, "topo-aovivo.png")); Mode(false); tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false;
    }
}