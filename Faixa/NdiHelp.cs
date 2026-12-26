using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Faixa;

/// <summary>Aviso para quem não tem o NDI: explica e leva à página oficial. O Faixa não baixa nem instala nada sozinho.</summary>
public class NdiHelp : Window
{
    public const string Page = "https://ndi.video/tools/";
    /// <summary>Abre o endereço no navegador; trocado no teste.</summary>
    public static Action<string> OpenPage = u => { using var p = Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); };
    public readonly Button Go, Again, No; public readonly TextBlock Note; public bool Found { get; private set; }

    public NdiHelp()
    {
        SolidColorBrush C(string c) => new(Renderer.Col(c));
        Button Make(string text, bool main) => new() { Content = text, Padding = new(14, 6, 14, 6), Margin = new(0, 0, 8, 0), Background = C(main ? "#1D6FB5" : "#FFFFFF"), Foreground = C(main ? "#FFFFFF" : "#1F2A30"), BorderBrush = C(main ? "#1D6FB5" : "#CDD2D8") };
        Title = Tr("Falta o NDI"); Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; FontFamily = new("Segoe UI"); FontSize = 13; Background = Brushes.White; Foreground = C("#1F2A30");
        Go = Make(Tr("Abrir página do NDI"), true); Go.IsDefault = true; Again = Make(Tr("Já instalei"), false); No = Make(Tr("Agora não"), false); No.IsCancel = true; No.Margin = new(0);
        Note = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 0), Visibility = Visibility.Collapsed, Foreground = C("#A8321A") };
        TextBlock T(string t, double size, FontWeight w, double top) => new() { Text = t, FontSize = size, FontWeight = w, TextWrapping = TextWrapping.Wrap, Margin = new(0, top, 0, 0) };
        Content = new StackPanel
        {
            Margin = new(22, 18, 22, 20),
            Children =
            {
                T(Tr("Este computador não tem o NDI"), 18, FontWeights.SemiBold, 0),
                T(Tr("É ele que leva a imagem do Faixa para o vMix. É gratuito, mas vem do site oficial, separado do Faixa."), 13, FontWeights.Normal, 8),
                T(Tr("1. Na página, baixe e instale o NDI Tools para Windows.\n2. Volte aqui e clique em Já instalei."), 13, FontWeights.Normal, 10),
                Note, new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 18, 0, 0), Children = { Go, Again, No } }
            }
        };
        Go.Click += (_, _) => { try { OpenPage(Page); Say(null); } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException) { Say(Tr("O navegador não abriu. Digite este endereço nele: ") + Page); } };
        Again.Click += (_, _) => { if (Ndi.Installed) { Found = true; Close(); } else Say(Tr("Ainda não encontrei o NDI. Espere a instalação terminar e tente de novo. Se continuar, reinicie o computador.")); };
    }
    void Say(string t) { Note.Text = t ?? ""; Note.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; }
}

public partial class LiveView
{
    /// <summary>Mostra o aviso e diz se o NDI apareceu; trocado no teste.</summary>
    Func<bool> askNdi = () => { var w = new NdiHelp { Owner = Application.Current?.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner }; w.ShowDialog(); return w.Found; };

    /// <summary>Precisa rodar antes de qualquer uso do NDI no programa.</summary>
    public IEnumerable<(string Name, bool Ok)> NdiTest(string dir)
    {
        void Hit(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); void Pump(Func<bool> until, double s) { var end = DateTime.Now.AddSeconds(s); while (!until() && DateTime.Now < end) { Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); Thread.Sleep(5); } }
        void Snap(FrameworkElement e, string n) { e.UpdateLayout(); var b = new RenderTargetBitmap((int)e.ActualWidth + 44, (int)e.ActualHeight + 38, 96, 96, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var c = v.RenderOpen()) c.DrawRectangle(Brushes.White, null, new(0, 0, b.Width, b.Height)); b.Render(v); b.Render(e); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(dir, n)); enc.Save(f); }
        var look = Ndi.Var; var open = NdiHelp.OpenPage; var name = Show.NdiName; var was = Dirty; var asked = 0; var pages = new List<string>(); var real = askNdi;
        try
        {
            Show.NdiName = "Faixa Teste Aviso " + Environment.ProcessId; Ndi.Var = (_, _) => null; NdiHelp.OpenPage = pages.Add; askNdi = () => { asked++; return false; };
            yield return ("sem NDI, o Faixa percebe", !Ndi.Installed);
            Hit(ndiBtn); Pump(() => Engine.NdiOn, .4); yield return ("sem NDI, Ligar NDI mostra o aviso e não liga", asked == 1 && !Engine.NdiOn);
            var w = new NdiHelp { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = -4000, ShowActivated = false }; w.Show(); Snap((FrameworkElement)w.Content, "ndi-aviso.png");
            Hit(w.Go); yield return ("o botão abre a página oficial do NDI", pages.SequenceEqual(new[] { NdiHelp.Page }) && w.IsVisible && w.Note.Visibility != Visibility.Visible);
            NdiHelp.OpenPage = _ => throw new Win32Exception(); Hit(w.Go); yield return ("sem navegador, mostra o endereço", w.Note.IsVisible && w.Note.Text.Contains(NdiHelp.Page));
            Hit(w.Again); Snap((FrameworkElement)w.Content, "ndi-ainda-nao.png"); yield return ("Já instalei antes da hora explica e continua aberto", w.IsVisible && !w.Found && w.Note.Text == Tr("Ainda não encontrei o NDI. Espere a instalação terminar e tente de novo. Se continuar, reinicie o computador."));
            // o instalador do NDI grava as variáveis no Windows, não no programa que já estava aberto
            Ndi.Var = (n, t) => t == EnvironmentVariableTarget.Process ? null : look(n, t); Hit(w.Again); yield return ("NDI instalado com o Faixa aberto é encontrado sem reabrir", w.Found && !w.IsVisible);
            Hit(ndiBtn); Pump(() => Engine.NdiOn, 4); yield return ("com NDI, liga sem perguntar", asked == 1 && Engine.NdiOn);
            Hit(ndiBtn); Pump(() => !Engine.NdiOn, 4); yield return ("Desligar NDI continua funcionando", !Engine.NdiOn);
        }
        finally { Ndi.Var = look; NdiHelp.OpenPage = open; askNdi = real; Show.NdiName = name; Dirty = was; }
    }
}
