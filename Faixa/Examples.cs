using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Títulos de exemplo, montados só com recursos que qualquer título pode usar.</summary>
public static class Examples
{
    /// <summary>Duas tarjas que crescem com o texto. A de cima abre com a ponta inclinada, que se endireita no fim.</summary>
    public static TitleDoc Tarja()
    {
        XElement Fill(string type, string c) => new(type + ".Fill", new XElement("Brush", new XAttribute("Color", c)));
        XElement Bar(string name, double y, double h, string c, string follow, double pad, double min, double max) => new("Rectangle", new XAttribute("Name", name), new XAttribute("Dimensions", $"600,{F(h)},0"), new XAttribute("Location", $"120,{F(y)},0"),
            new XAttribute(Follow.Of, follow), new XAttribute(Follow.H, "Size"), new XAttribute(Follow.Pad, $"{F(pad)},0,{F(pad)},0"), new XAttribute(Follow.LimW, $"{F(min)},{F(max)}"), new XAttribute(AnchorName, "0,0.5"), Fill("Rectangle", c));
        XElement Text(string name, string t, double y, double h, double size, string c, string weight, string mask) => new("TextBlock", new XAttribute("Name", name), new XAttribute("Dimensions", $"1200,{F(h)},0"), new XAttribute("Location", $"152,{F(y)},0"),
            new XAttribute("Text", t), new XAttribute("FontFamily", "Segoe UI"), new XAttribute("FontSize", F(size)), new XAttribute("FontWeight", weight), new XAttribute("VerticalAlign", "Center"), new XAttribute("TextWordWrapping", "NoWrap"), new XAttribute(XName.Get(Accents), "True"),
            new XElement("TextBlock.Mask", new XElement("Mask", new XAttribute("Object", mask))), Fill("TextBlock", c));
        var root = new XElement("Composition", new XAttribute("Width", 1920), new XAttribute("Height", 1080), new XAttribute(XNamespace.Xmlns + "faixa", Ed.NamespaceName),
            Bar("Tarja de baixo", 916, 58, "#FFF4EFE6", "Assunto", 32, 220, 1500), Text("Assunto", "Repórter em Santos", 916, 58, 32, "#FF1F2A30", "Regular", "Tarja de baixo"),
            Bar("Tarja de cima", 830, 86, "#FF2A7F86", "Nome", 32, 260, 1300), Text("Nome", "Marina Duarte", 830, 86, 56, "#FFFFFFFF", "Bold", "Tarja de cima"));
        var d = new TitleDoc { Root = root }; XElement O(string n) => d.AllObjects().First(e => Str(e, "Name") == n);
        void Go(string bar, string text, double t0, double t1, double tip)
        {
            SetTrack(O(bar), "TransitionIn", "Size", new() { new(t0, 0, 1, "Linear"), new(t1, 1, 1, "Desacelera") }); SetTrack(O(text), "TransitionIn", "Pos", new() { new(t0, -28, 0, "Linear"), new(t1, 0, 0, "Desacelera") });
            if (tip > 0) SetTrack(O(bar), "TransitionIn", "Cut", new() { new(t0, 0, tip, "Linear"), new(t0 + (t1 - t0) * .5, 0, tip, "Linear"), new(t1, 0, 0, "Suave") });
        }
        Go("Tarja de cima", "Nome", 0, .9, 90); Go("Tarja de baixo", "Assunto", .35, 1.1, 0);
        void Leave(string bar, double t0, double t1, double tip) { SetTrack(O(bar), "TransitionOut", "Size", new() { new(t0, 1, 1, "Linear"), new(t1, 0, 1, "Acelera") }); if (tip > 0) SetTrack(O(bar), "TransitionOut", "Cut", new() { new(t0, 0, 0, "Linear"), new(t0 + .15, 0, tip, "Suave") }); }
        Leave("Tarja de baixo", 0, .4, 0); Leave("Tarja de cima", .15, .65, 90); Follow.Apply(Lang.Example(root)); return d;
    }
}