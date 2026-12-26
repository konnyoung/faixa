using System.Windows;
using System.Windows.Input;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    void NowRows(XElement o)
    {
        Head(Tr("Conteúdo automático")); var now = DateTime.Now; string f = Str(o, NowText.Format); var list = NowText.Formats.Concat(f == "" || NowText.Formats.Contains(f) ? Array.Empty<string>() : new[] { f });
        Combo(Tr("Mostrar hora"), f, list.Select(x => (x, x switch { "HH:mm:ss" => Tr("Com segundos"), "HH:mm" => Tr("Hora e minuto"), _ => NowText.Say(x, now) })).Prepend(("", Tr("Desligada"))).ToArray(), v => Edit(() => { o.SetAttributeValue(NowText.Format, v == "" ? null : v); if (v == "") o.SetAttributeValue(NowText.Shift, null); NowText.Write(doc.Root, DateTime.Now); }, true)); ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Troca o texto pela hora ou pela data do computador, sempre atualizada.");
        if (f == "") return; NumRow(Tr("Acerto s"), Num(o, NowText.Shift), v => Edit(() => { o.SetAttributeValue(NowText.Shift, v == 0 ? null : F(v)); NowText.Write(doc.Root, DateTime.Now); }, true)); ((FrameworkElement)props.Children[^1]).ToolTip = Tr("Segundos a somar na hora do computador. Negativo atrasa. Serve para compensar o atraso da transmissão.");
    }

    /// <summary>Atualiza a hora no palco. Não conta como alteração do título nem entra no desfazer.</summary>
    void Beat()
    {
        if (stage.Editing != null || Mouse.LeftButton == MouseButtonState.Pressed || !NowText.Stale(doc.Root, DateTime.Now)) return;
        NowText.Write(doc.Root, DateTime.Now); Follow.Apply(doc.Root); if (!timer.IsEnabled) stage.Refresh();
    }
}