using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Sequências de imagens e vídeos no editor: escolher os arquivos, a animação que toca e os ajustes dela.</summary>
public partial class MainWindow
{
    static readonly (string Id, string Tip, string Icon)[] SeqGallery =
    {
        (Seq, Tr("Toca a sequência de imagens ou o vídeo uma vez, no tempo que você escolher"), "M1,4 H13 V13 H1 Z M15,6 H16.5 V15.5 H4 V14 H15 Z M18,8 H19 V18 H7 V17 H18 Z"),
        (SeqLoop, Tr("Repete a sequência de imagens ou o vídeo sem parar"), "F0 M1,6 H12 V15 H1 Z M2.5,7.5 V13.5 H10.5 V7.5 Z M14,3 V1 L18,4 L14,7 V5 H5 V3 Z M16,8 H18 V15 H20 L17,19 L14,15 H16 Z")
    };
    /// <summary>Os testes respondem no lugar da pergunta.</summary>
    Func<List<string>, bool> askRun;

    /// <summary>Se houver arquivos numerados em seguida, pergunta se é para usar todos.</summary>
    List<string> Files(string file)
    {
        var run = Run(file); if (run.Count < 2) return run;
        bool all = askRun?.Invoke(run) ?? imageFrom == null && MessageBox.Show(this, TrF($"Há {run.Count} imagens numeradas em seguida, de {Path.GetFileName(run[0])} até {Path.GetFileName(run[^1])}.\n\nUsar todas como uma sequência de imagens?"), "Faixa", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        return all ? run : new() { file };
    }
    /// <summary>Guarda no título e devolve o nome do recurso. Se algum arquivo não abrir, avisa e devolve nulo.</summary>
    string Store(List<string> files)
    {
        string now = files[0]; bool movie = IsMovie(now), wait = movie || files.Count > 1; if (wait) System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            if (movie) return doc.AddMovie(now);
            foreach (var f in files) { now = f; using var s = File.OpenRead(f); _ = BitmapDecoder.Create(s, BitmapCreateOptions.None, files.Count > 1 ? BitmapCacheOption.None : BitmapCacheOption.OnLoad).Frames[0].PixelWidth; }
            return files.Count > 1 ? doc.AddRun(files) : doc.AddImage(now);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            status.Text = movie ? TrF($"Não consegui abrir {Path.GetFileName(now)}. Nada mudou.") : TrF($"Não consegui abrir {Path.GetFileName(now)} como imagem. Nada mudou.");
            if (movie && imageFrom == null) { System.Windows.Input.Mouse.OverrideCursor = null; MessageBox.Show(this, TrF($"Não consegui abrir {Path.GetFileName(now)}. Nada mudou.") + "\n\n" + ex.Message, "Faixa", MessageBoxButton.OK, MessageBoxImage.Warning); } return null;
        }
        finally { if (wait) System.Windows.Input.Mouse.OverrideCursor = null; }
    }

    /// <summary>Na aba Animações, a sequência começa no cursor de tempo. Nas outras, junto com o título.</summary>
    double SeqStart() => tabs.SelectedIndex == 3 && storyboard == "TransitionIn" && !showStatic ? time : 0;
    XElement StartSeq(XElement o, double at)
    {
        var c = doc.ClipOf(o); var a = new XElement(Seq, new XAttribute("Object", Str(o, "Name")), new XAttribute("Delay", F(at)), new XAttribute("Duration", F(Natural(c)))); if (c.Video) a.SetAttributeValue(Before, "Hidden");
        Storyboard(CompOf(o), "TransitionIn", true).Element("Storyboard.Animations").Add(a); return a;
    }
    /// <summary>Deixa a animação recém-criada selecionada, para arrastar ou ajustar logo em seguida.</summary>
    void SeqReady() { if (tabs.SelectedIndex != 3 || storyboard != "TransitionIn") return; keySel.Clear(); animSel = AnimsOf(sel, storyboard).LastOrDefault(IsSeq); BuildProps(); RefreshAll(); }
    string SeqNote(XElement o) => doc.ClipOf(o) is not { } c ? "" : c.Video ? TrF($" vídeo de {c.Count / c.Fps:0.##} s, com {c.Count} quadros. O começo e a duração estão na aba Animações.") : TrF($" sequência com {c.Count} imagens. O começo e a duração estão na aba Animações.");

    void PickSeq(XElement o, XElement cur, string id)
    {
        if (doc.ClipOf(o) is not { } c) { status.Text = Tr("Esta imagem tem um quadro só. Em Substituir imagem, escolha a primeira de uma sequência numerada ou um .mov."); BuildProps(); return; }
        XElement made = null; string board = id == SeqLoop ? "Continuous" : storyboard;
        Edit(() =>
        {
            foreach (var x in AnimsOf(o, storyboard).Concat(AnimsOf(o, board)).Where(IsSeq).Distinct().ToList()) x.Remove();
            made = id == SeqLoop ? new XElement(SeqLoop, new XAttribute("Object", Str(o, "Name")), new XAttribute("Speed", F(c.Fps / LoopRate))) : new XElement(Seq, new XAttribute("Object", Str(o, "Name")), new XAttribute("Duration", F(Natural(c))));
            Storyboard(CompOf(o), board, true).Element("Storyboard.Animations").Add(made);
        }, true);
        if (storyboard != board) { sbBox.SelectedIndex = Array.FindIndex(Boards, b => b.Id == board); status.Text = Tr("A repetição fica na etapa Contínua, como no GT, e toca o tempo todo em que o título está no ar."); }
        keySel.Clear(); animSel = made; showStatic = false; BuildProps(); RefreshAll();
    }

    /// <summary>Ajustes próprios da sequência, na faixa e na janelinha da barra.</summary>
    void SeqRows(XElement o, XElement a, Action<Action> edit)
    {
        var c = doc.ClipOf(o); int n = Math.Max(1, (c?.Count ?? 1) - 1);
        if (a.Name == SeqLoop)
        {
            NumRow(Tr("Velocidade"), Num(a, "Speed", 1), v => edit(() => a.SetAttributeValue("Speed", F(Math.Max(0, v))))); Tip(Tr("Com 1, passa uma imagem a cada quadro, 60 por segundo. Com 0,5, metade disso."));
            NumRow(Tr("Imagens/s"), Num(a, "Speed", 1) * LoopRate, v => edit(() => a.SetAttributeValue("Speed", (Math.Max(0, v) / LoopRate).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)))); return;
        }
        NumRow(Tr("Imagens/s"), Math.Round(n / Math.Max(.001, Num(a, "Duration", 1)), 2), v => edit(() => a.SetAttributeValue("Duration", F(n / Math.Clamp(v, .01, 1000))))); Tip(TrF($"Muda a duração. O ritmo original é {c?.Fps ?? 30:0.##} por segundo."));
        void Box(string text, string attr, string on, string tip) => props.Children.Add(Check(text, Str(a, attr) == on, v => edit(() => a.SetAttributeValue(attr, v ? on : null)), tip));
        Box(Tr("De trás para a frente"), "Reverse", "True", Tr("Na saída a sequência já volta do fim para o começo; marcado, ela vai do começo para o fim.")); if (storyboard != "TransitionIn") return;
        Box(Tr("Escondida antes de começar"), Before, "Hidden", Tr("Sem isso, a primeira imagem fica à mostra até a sequência começar.")); Box(Tr("Some ao terminar"), After, "Hidden", Tr("Sem isso, a última imagem fica à mostra."));
        void Tip(string t) => ((FrameworkElement)props.Children[^1]).ToolTip = t;
    }
    void SeqAdjust(XElement o, XElement a)
    {
        void Do(Action x) => Edit(x, true); Head(Tr("Ajuste"), Tr("Animações"));
        if (a.Name == Seq) { NumRow(Tr("Atraso s"), Num(a, "Delay"), v => Do(() => a.SetAttributeValue("Delay", v <= 0 ? null : F(v)))); NumRow(Tr("Duração s"), Num(a, "Duration", 1), v => Do(() => a.SetAttributeValue("Duration", F(Math.Max(0, v))))); Combo(Tr("Curva"), BarCurve(a), WithOwn(Curves, BarCurve(a)), v => Edit(() => SetEase(a, v))); }
        var del = Btn(Tr("Remover"), () => DeleteAnims(a), Tr("Apaga esta animação (Delete)")); del.Padding = new(10, 0, 10, 0); del.Height = 25; Row("", del); Head(Tr("Sequência"), Tr("Animações")); SeqRows(o, a, Do);
    }
    /// <summary>No grupo Imagem: o que o objeto tem e como passar as imagens.</summary>
    void SeqInfo(XElement o)
    {
        var c = doc.ClipOf(o, out var error); if (error != null) { props.Children.Add(Note(error)); return; } if (c == null) return; var b = BitmapOf(o);
        props.Children.Add(Note(c.Video ? TrF($"Vídeo {Faixa.Clip.CodecName(c.Codec)}: {c.Count} quadros, {c.Fps:0.##} por segundo") : TrF($"Sequência de {c.Count} imagens")));
        if (c.Video) { Combo(Tr("Transparência"), Str(b, AlphaMode), new[] { ("", Tr("Automática")), ("Straight", Tr("Direta")), ("Premul", Tr("Pré-multiplicada")) }, v => Edit(() => b.SetAttributeValue(AlphaMode, v == "" ? null : v), true)); ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Mude se a borda do vídeo ficar escura ou clara demais. O After chama de Straight e Premultiplied."); }
        Combo(Tr("Ritmo"), Str(b, "PositionMode", "Stretched"), new[] { ("Stretched", Tr("Na duração da animação")), ("Once", Tr("60 por segundo, uma vez")), ("Looped", Tr("60 por segundo, repetindo")) }, v => Edit(() => b.SetAttributeValue("PositionMode", v == "Stretched" ? null : v), true));
    }
}
