using System.IO;
using System.Windows;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    public IEnumerable<(string Name, bool Ok)> SameTextTest(string dir)
    {
        XElement O(string n) => doc.AllObjects().FirstOrDefault(x => Str(x, "Name") == n); string T(string n) => Str(O(n), "Text"); void Say(string n, string t) => Edit(() => { O(n).SetAttributeValue("Text", t); Follow.TextChanged(O(n)); }, true);
        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 0; UpdateLayout(); string size = Str(O("Cargo"), "FontSize"); Edit(() => { Follow.Start(O("Painel"), O("Cargo")); O("Painel").SetAttributeValue(Follow.H, "Size"); }, true); double narrow = Renderer.Box(O("Painel")).Width;
        Edit(() => O("Cargo").SetAttributeValue(SameText.Of, "Nome"), true, true); yield return ("a cópia fica igual na hora, com a fonte dela", T("Cargo") == T("Nome") && Str(O("Cargo"), "FontSize") == size);
        Say("Nome", "Um nome bem comprido para esticar a tarja"); yield return ("mudar o de origem muda a cópia, e a tarja que segue a cópia estica", T("Cargo") == T("Nome") && Renderer.Box(O("Painel")).Width > narrow + 40);
        Undo(); yield return ("um desfazer volta os dois", T("Cargo") == "Nome do convidado" && T("Nome") == "Nome do convidado");
        Select(O("Cargo")); UpdateLayout(); SnapWindow(Path.Combine(dir, "mesmotexto.png")); yield return ("dois cliques na cópia escrevem no de origem", stage.EditText(O("Cargo")) && stage.Editing == O("Nome")); stage.EndText();
        yield return ("não deixa fechar um círculo", !SameText.Choices(O("Nome")).Contains(O("Cargo")) && SameText.Choices(O("Cargo")).Contains(O("Nome")));
        string now = doc.Root.ToString(); O("Nome").SetAttributeValue(SameText.Of, "Cargo"); SameText.Apply(doc.Root); yield return ("arquivo com círculo abre sem travar", T("Nome") == "Nome do convidado" && SameText.Source(O("Nome")) == null); O("Nome").SetAttributeValue(SameText.Of, null);
        Edit(() => Rename(O("Nome"), Tr("Título")), true, true); Say(Tr("Título"), "Outro"); yield return ("trocar o nome da camada de origem não perde a ligação", T("Cargo") == "Outro");
        Select(O(Tr("Título"))); Duplicate(); string dup = Str(sel, "Name"); yield return ("duplicar o de origem faz um texto solto", dup != Tr("Título") && SameText.Source(O(dup)) == null); Edit(() => O(dup).SetAttributeValue(SameText.Of, "Cargo"), true); Say(Tr("Título"), "Em fila"); yield return ("cópia de cópia acompanha o primeiro", T(dup) == "Em fila" && SameText.Source(O(dup)) == O(Tr("Título")));
        yield return ("a exportação avisa e sai com o texto certo", doc.Losses().Any(x => Said(x, "copia o texto de")) && doc.BuildExport().Descendants("TextBlock").Count(x => Str(x, "Text") == "Em fila") == 3 && !doc.BuildExport().ToString().Contains("TextOf"));
        var file = Path.Combine(dir, "copia.faixa"); doc.SaveProject(file, Thumb());

        // ao vivo: só o de origem aparece, e os dois mudam no ar
        string live = Live.AddTitle(file); var fields = Live.Get(live).Fields.Select(x => x.Name).ToList(); yield return ("no ao vivo aparece só o de origem", fields.Contains(Tr("Título")) && !fields.Contains("Cargo") && !fields.Contains(dup));
        string Air(string n) => Str(Live.Get(live).Doc.AllObjects().First(x => Str(x, "Name") == n), "Text"); Live.Engine.Set(live, Tr("Título"), Tr("No ar")); Live.Engine.Grab(); yield return ("trocar no ao vivo muda a cópia também", Air(Tr("Título")) == Tr("No ar") && Air("Cargo") == Tr("No ar") && Air(dup) == Tr("No ar"));

        Select(O("Cargo")); CopyObj(); SetDoc(TitleDoc.New(), null); Edit(() => { foreach (var n in new[] { "Cargo", "Nome" }) { RemoveRefs(O(n)); O(n).Remove(); } sel = null; }, true, true); PasteObj(); yield return ("colar em um título sem o de origem mantém o texto e solta", sel != null && Str(sel, "Text") == "Em fila" && sel.Attribute(SameText.Of) == null);
        SetDoc(TitleDoc.Load(file), null); Select(O(Tr("Título"))); Delete(); yield return ("apagar o de origem mantém o texto da cópia", T("Cargo") == "Em fila" && O("Cargo").Attribute(SameText.Of) == null); Undo(); yield return ("desfazer religa", SameText.Source(O("Cargo")) == O(Tr("Título")));
        Edit(() => { O(Tr("Título")).SetAttributeValue(NowText.Format, "HH:mm"); NowText.Write(doc.Root, new DateTime(2026, 1, 2, 13, 45, 0)); }, true); yield return ("copiar um relógio mostra a mesma hora", T("Cargo") == "13:45");
        tabs.SelectedIndex = 0; SetDoc(TitleDoc.New(), null); dirty = false; Live.Dirty = false;
    }
}