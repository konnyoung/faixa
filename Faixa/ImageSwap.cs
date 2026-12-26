using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Substituir a imagem de um objeto: botão na aba Início, botão direito e duplo clique no palco.</summary>
public partial class MainWindow
{
    const string SwapI = "M2,3 H12 V8 H10 V5 H4 V11 L6.5,8.5 L8.5,10.5 V13 H2 Z M14,2 L18.5,6 L14,10 V7.2 H12.5 V4.8 H14 Z M10,11 H18 V18 H10 Z";
    /// <summary>Os testes trocam a janela de abrir por um arquivo pronto.</summary>
    Func<string> imageFrom;

    string PickImage()
    {
        if (imageFrom != null) return imageFrom();
        var d = new OpenFileDialog { Title = Tr("Escolher imagem"), Filter = Tr("Imagens e vídeos|*.png;*.jpg;*.jpeg;*.bmp;*.mov") }; return d.ShowDialog(this) == true ? d.FileName : null;
    }
    void AskImage(XElement o) { if (PickImage() is { } file) SwapImage(o, Files(file)); }

    /// <summary>Só o desenho muda. Se o arquivo não abrir, nada é alterado.</summary>
    bool SwapImage(XElement o, string file) => SwapImage(o, new List<string> { file });
    bool SwapImage(XElement o, List<string> files)
    {
        if (Store(files) is not { } src) return false; bool was = doc.ClipOf(o) != null;
        Edit(() =>
        {
            var p = Prop(o, "Bitmap", true); p.RemoveAll(); p.Add(new XElement("Bitmap", new XAttribute("Source", src))); if (doc.ClipOf(o) is not { } c) return;
            var mine = AnimsOf(o, "TransitionIn").Where(a => a.Name == Seq).ToList(); foreach (var a in mine) a.SetAttributeValue("Duration", F(Natural(c))); if (!was && mine.Count == 0 && !AnimsOf(o, "Continuous").Any(IsSeq)) StartSeq(o, 0);
        }, true, true);
        status.Text = TrF($"{Str(o, "Name")}: agora com {Path.GetFileName(files[0])}.") + SeqNote(o); return true;
    }

    partial class StageView
    {
        bool Over(XElement o, Point p) { var r = Screen(o); return Str(o, "Visible") != "False" && Str(o, "Locked") != "True" && r.Contains(Turn(p, r, -Angle(o))); }
        /// <summary>A imagem selecionada que está debaixo do duplo clique.</summary>
        XElement PressImage(Point p) => m.tool == null && text == null && m.sel?.Name == "Image" && Over(m.sel, p) ? m.sel : null;
        /// <summary>Menu do botão direito: o mesmo da lista de camadas. Arrastar com ele continua movendo a tela.</summary>
        ContextMenu MenuAt(Point p)
        {
            if (m.tool != null || text != null) return null;
            var o = m.sel != null && Over(m.sel, p) ? m.sel : Objects(m.doc.Root).LastOrDefault(x => Over(x, p)); if (o == null) return null;
            if (o != m.sel) m.Select(o); return m.LayerMenu(o);
        }
        public XElement TestImageAt(Point p) => PressImage(p);
        public ContextMenu TestMenuAt(Point p) => MenuAt(p);
    }
}