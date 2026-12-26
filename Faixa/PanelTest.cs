using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>Painel ao vivo: listas, textos guardados, dados, tempo, placar, sequências, desfazer e arquivo.</summary>
    public IEnumerable<(string Name, bool Ok)> PanelTest(string dir)
    {
        void Pump(double s) { var end = DateTime.Now.AddSeconds(s); do { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } while (DateTime.Now < end); }
        bool Until(Func<bool> f, double s = 4) { var end = DateTime.Now.AddSeconds(s); while (!f() && DateTime.Now < end) Pump(.02); return f(); }
        void Hit(ItemsControl c, string start) => c.Items.OfType<MenuItem>().First(i => Said((i.Header as TextBlock)?.Text, start)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var file = Path.Combine(dir, "gc.faixa"); TitleDoc.New().SaveProject(file, Thumb()); string t = Live.AddTitle(file), nome = t + "/Nome", cargo = t + "/Cargo"; Mode(true); SnapWindow(Path.Combine(dir, "vazio.png"));
        string Air(string n) { Live.Engine.Grab(); return Str(Live.Get(t).Doc.AllObjects().First(o => Str(o, "Name") == n), "Text"); }

        // ---- a prévia termina sempre no último texto
        int stale = 0; for (int k = 0; k < 12; k++) { for (int j = 0; j < 6; j++) { Live.Set(nome, "Nome " + k + j); Live.Set(cargo, "Cargo " + k + j); } Live.Engine.Grab(); Pump(.12); var got = Live.TestCue(); Live.Cue(t); Live.Engine.Grab(); Pump(.12); if (got == null || !got.SequenceEqual(Live.TestCue())) stale++; } yield return ($"a prévia mostra o último texto depois de trocas rápidas ({stale} de 12 erradas)", stale == 0);

        // ---- texto: envia digitando, segura, guarda
        var tx = Live.AddWidget("Texto"); tx.W.Links = new() { nome }; tx.Refresh(); tx.EditText = "Ana Pra"; bool early = Live.Value(nome) == "Ana Pra"; tx.EditText = "Ana Prado"; yield return ("texto vai sozinho ao parar de digitar", !early && Until(() => Live.Value(nome) == "Ana Prado") && Air("Nome") == "Ana Prado" && !tx.Waiting);
        tx.Hold(true); tx.EditText = "Segredo"; Pump(.4); yield return ("segurando, o texto espera", Live.Value(nome) == "Ana Prado" && tx.Waiting); Live.Assemble(true); Live.Assemble(false); yield return ("abrir a edição do painel não perde o texto em espera", tx.EditText == "Segredo" && Live.Value(nome) == "Ana Prado");
        tx.Fire("Enviar"); yield return ("enviar manda o texto", Live.Value(nome) == "Segredo" && Air("Nome") == "Segredo" && !tx.Waiting); tx.EditText = "Outro"; tx.Hold(false); yield return ("voltar para VIVO manda o que esperava", Live.Value(nome) == "Outro");
        tx.EditText = "Rui Costa"; Until(() => Live.Value(nome) == "Rui Costa"); Hit(tx.TestMenu(true), "Guardar"); tx.EditText = "Lia"; Until(() => Live.Value(nome) == "Lia"); Hit(tx.TestMenu(true), "Rui Costa"); yield return ("texto guardado volta com um clique", tx.W.Saved.Count == 1 && Live.Value(nome) == "Rui Costa" && tx.EditText == "Rui Costa");
        var ti = Live.Show.Widgets.First(w => w.Type == "Título"); yield return ("o controle do título mostra o mesmo texto", Live.TestBoxes(nome).All(x => x == "Rui Costa") && Live.TestBoxes(nome).Count() == 2);
        tx.W.Links = new() { nome, cargo }; tx.W.View = "Dividir"; tx.Refresh(); tx.EditText = "Ivo Lima | Médico"; yield return ("um campo dividido em dois pela barra", Until(() => Live.Value(cargo) == "Médico") && Live.Value(nome) == "Ivo Lima" && tx.EditText == "Ivo Lima | Médico");

        // ---- lista
        var li = Live.AddWidget("Lista"); li.W.Links = new() { nome, cargo }; li.W.Text = "Rui Costa | Repórter\nLia Melo | Médica"; li.Refresh(); li.TestSelect(1); yield return ("escolher na lista preenche os campos na hora", Live.Value(nome) == "Lia Melo" && Live.Value(cargo) == "Médica" && li.EditText == "Lia Melo | Médica");
        li.EditText = "José Ávila | Prefeito"; Until(() => Live.Value(cargo) == "Prefeito"); li.AddCurrent(); yield return ("o texto digitado entra na lista", li.Rows.Count == 3 && li.Rows[2] == "José Ávila | Prefeito" && li.ListIndex == 2 && Live.Value(nome) == "José Ávila"); li.AddCurrent(); yield return ("sem repetir", li.Rows.Count == 3);
        Hit(li.TestMenu(false), Tr("Subir")); yield return ("subir muda a ordem e mantém a escolha", li.Rows[1].StartsWith("José") && li.ListIndex == 1); Hit(li.TestMenu(false), "Ordenar"); yield return ("ordenar de A a Z", li.Rows[0].StartsWith("José") && li.Rows[2].StartsWith("Rui") && li.ListIndex == 0);
        li.EditText = "José Ávila | Governador"; Until(() => Live.Value(cargo) == "Governador"); Hit(li.TestMenu(false), "Trocar a linha"); yield return ("trocar a linha pelo texto novo", li.Rows[0] == "José Ávila | Governador");
        var txt = Path.Combine(dir, "lista.txt"); LiveData.Save(txt, li.Rows); yield return ("lista salva em TXT e lida de volta igual", LiveData.Read(txt, false).SequenceEqual(li.Rows) && File.ReadAllLines(txt).Length == 3); File.WriteAllBytes(txt, Encoding.Latin1.GetBytes("João Conceição\r\nMaria, a prefeita\r\n\r\n")); yield return ("TXT antigo do Windows abre com acentos", LiveData.Read(txt, false).SequenceEqual(new[] { "João Conceição", "Maria, a prefeita" }));
        li.RemoveChosen(); yield return ("excluir a linha", li.Rows.Count == 2); Live.Undo(); yield return ("desfazer devolve a linha", li.Rows.Count == 3 && li.Rows[0].StartsWith("José"));
        li.Hold(true); li.TestSelect(2); yield return ("na lista, segurar deixa o próximo nome pronto", Live.Value(nome) == "José Ávila" && li.EditText.StartsWith("Rui")); li.Fire("Enviar"); yield return ("e enviar troca", Live.Value(nome) == "Rui Costa" && Live.Value(cargo) == "Repórter"); li.Hold(false);
        li.W.View = "Suspensa"; li.Refresh(); li.TestSelect(1); yield return ("lista suspensa também envia", Live.Value(nome) == "Lia Melo"); li.W.View = ""; li.Refresh(); li.W.Hotkey = "F5"; li.W.Keys["Anterior"] = "F6"; Live.Key("F5", true); string n1 = Live.Value(nome); Live.Key("F6", true); yield return ("teclas próprias para próximo e anterior", n1 == "Rui Costa" && Live.Value(nome) == "Lia Melo");

        // ---- dados de arquivo
        var csv = Path.Combine(dir, "placar.csv"); File.WriteAllText(csv, "Time;Pontos\nAzul;10\nVerde;7\n"); var da = Live.AddWidget("Dados"); da.W.Links = new() { nome, cargo }; da.W.File = csv; da.W.Every = .2; da.Use(da.W); yield return ("CSV preenche os campos pela primeira linha", Until(() => Live.Value(nome) == "Azul" && Live.Value(cargo) == "10"));
        da.TestSelect(1); yield return ("escolher outra linha", Live.Value(nome) == "Verde"); File.WriteAllText(csv, "Time;Pontos\nAzul;10\nVerde;21\n"); File.SetLastWriteTimeUtc(csv, DateTime.UtcNow.AddSeconds(3)); yield return ("mudar o arquivo muda o título sozinho", Until(() => Live.Value(cargo) == "21") && Air("Cargo") == "21");
        File.Delete(csv); Pump(.6); yield return ("sem o arquivo, o último valor fica", Live.Value(cargo) == "21"); da.Fire("Ligar ou desligar"); File.WriteAllText(csv, "Time;Pontos\nAzul;1\nVerde;2\n"); Pump(.7); yield return ("desligado não mexe no título", Live.Value(cargo) == "21");
        var xl = Path.Combine(dir, "nomes.xlsx"); File.Delete(xl); using (var z = ZipFile.Open(xl, ZipArchiveMode.Create))
        {
            void Put(string n, string x) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(x); } const string M = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";
            Put("xl/workbook.xml", $"<workbook {M} xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"rId7\"/></sheets></workbook>"); Put("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId7\" Target=\"worksheets/folha.xml\"/></Relationships>");
            Put("xl/sharedStrings.xml", $"<sst {M}><si><t>Nome</t></si><si><r><t>João </t></r><r><t>Sá</t></r></si></sst>"); Put("xl/worksheets/folha.xml", $"<worksheet {M}><sheetData><row><c r=\"A1\" t=\"s\"><v>0</v></c></row><row><c r=\"A2\" t=\"s\"><v>1</v></c><c r=\"C2\"><v>12</v></c></row></sheetData></worksheet>");
        }
        yield return ("Excel, com coluna vazia no meio", LiveData.Read(xl, true).SequenceEqual(new[] { "João Sá |  | 12" })); var js = Path.Combine(dir, "d.json"); File.WriteAllText(js, "{\"ok\":true,\"itens\":[{\"nome\":\"Ana\",\"pontos\":3},{\"nome\":\"Rui\",\"pontos\":5}]}"); yield return ("JSON", LiveData.Read(js, true).SequenceEqual(new[] { "Ana | 3", "Rui | 5" }));
        var xm = Path.Combine(dir, "d.xml"); File.WriteAllText(xm, "<r><i><n>Ana</n><p>3</p></i><i><n>Rui</n><p>5</p></i></r>"); yield return ("XML", LiveData.Read(xm, true).SequenceEqual(new[] { "Ana | 3", "Rui | 5" })); yield return ("link do Google Planilhas vira tabela", LiveData.Sheet("https://docs.google.com/spreadsheets/d/AbC-1_x/edit#gid=42") == "https://docs.google.com/spreadsheets/d/AbC-1_x/export?format=csv&gid=42");

        // ---- placar e tempo
        var pl = Live.AddWidget("Placar"); pl.W.Links = new() { cargo }; pl.W.Steps = "1,2,3,6"; pl.W.Keys = new() { ["+6"] = "F7", ["Zerar"] = "F8" }; pl.Refresh(); pl.TestScore(0); Live.Key("F7", true); pl.Fire(); yield return ("placar soma 6 pela tecla e 1 pela ação", Live.Value(cargo) == "7"); pl.TestNumber("15"); yield return ("placar digitado", Live.Value(cargo) == "15"); pl.W.TwoDigits = true; Live.Key("F8", true); yield return ("zerar com dois dígitos", Live.Value(cargo) == "00" && pl.Shown == "00");
        var cr = Live.AddWidget("Cronômetro"); cr.W.Links = new() { nome }; cr.Refresh(); cr.Fire("+1 min"); yield return ("somar um minuto parado", cr.Shown == "11:00" && Live.Value(nome) == "11:00"); cr.TestNumber("0:02"); yield return ("tempo digitado", cr.Shown == "00:02"); cr.W.EndAction = "Entrar"; cr.W.Title = t; cr.Fire("Iniciar"); Pump(.5); cr.Fire("Iniciar"); bool still = !Live.OnAir;
        yield return ("ao chegar a zero, põe o título no ar", still && Until(() => cr.Shown == "00:00" && Live.OnAir)); cr.Fire(""); yield return ("iniciar de novo recomeça do inicial", cr.Shown == "10:00"); cr.Fire("Pausar"); cr.Fire("Zerar"); yield return ("tempo escrito de várias formas", LiveView.WidgetView.ParseTime("90") == 90 && LiveView.WidgetView.ParseTime("1:02:03") == 3723 && LiveView.WidgetView.ParseTime("a") == null);

        // ---- sequência, com um vMix de mentira
        string asked = null; int port = En ? 18089 : 18088; var web = new HttpListener(); web.Prefixes.Add($"http://127.0.0.1:{port}/"); web.Start(); _ = Task.Run(async () => { var c = await web.GetContextAsync(); asked = c.Request.RawUrl; c.Response.Close(); }); Live.Show.VmixUrl = $"http://127.0.0.1:{port}";
        Live.Engine.OutAll(); Until(() => !Live.OnAir); var bt = Live.AddWidget("Botão"); bt.W.Name = "Abertura"; bt.W.Action = "Sequência"; bt.W.Script = new() { new() { Do = "Escrever texto", On = nome, Value = "Sequência" }, new() { Do = "Entrar", On = t }, new() { Do = "Acionar controle", On = "Placar", Value = "+3" }, new() { Do = "Comando do vMix", Value = "Function=Cut&Input=1" }, new() { Do = "Esperar", Value = "0,3" }, new() { Do = "Sair", On = t } }; bt.Refresh();
        bt.Fire(); yield return ("sequência escreve, põe no ar e soma", Until(() => Live.OnAir) && Live.Value(nome) == "Sequência" && Live.Value(cargo) == "03" && bt.Running); yield return ("comando chega ao vMix", Until(() => asked == "/api/?Function=Cut&Input=1")); yield return ("depois da espera, sai", Until(() => !Live.OnAir) && !bt.Running); web.Close();
        bt.W.Script = new() { new() { Do = "Esperar", Value = "30" }, new() { Do = "Entrar", On = t } }; bt.Fire(); bool ran = bt.Running; bt.Fire(); Pump(.3); yield return ("clicar de novo interrompe", ran && !bt.Running && !Live.OnAir); bt.W.Script = new() { new() { Do = "Acionar controle", On = "Abertura" } }; bt.Fire(); Pump(.1); yield return ("botão que chama a si mesmo não trava", !bt.Running);

        // ---- montar: travar, região, desfazer, páginas
        Live.Assemble(true); cr.Fire("Iniciar"); double x0 = pl.W.X; pl.TestDrag(new(43, 20)); yield return ("arrastar encaixa na grade", pl.W.X == x0 + 40); Live.Undo(); yield return ("desfazer volta o lugar sem parar o cronômetro", pl.W.X == x0 && Live.Show.Widgets.Contains(pl.W) && cr.Shown != "10:00" | Until(() => cr.Shown != "10:00")); cr.Fire("Pausar");
        pl.W.Locked = true; pl.TestDrag(new(40, 0)); yield return ("travado não sai do lugar", pl.W.X == x0); pl.W.Locked = false; int many = Live.Show.Widgets.Count; Live.RemoveWidget(pl); Live.Undo(); yield return ("desfazer devolve o controle excluído", Live.Show.Widgets.Count == many && Live.Show.Widgets.Any(w => w.Type == "Placar" && w.Steps == "1,2,3,6"));
        var rg = Live.AddWidget("Região"); var rin = Live.AddWidget("Rótulo", new(rg.W.X + 40, rg.W.Y + 60)); double rx = rin.W.X; rg.TestDrag(new(0, 30)); yield return ("região leva o que está dentro", rin.W.Y == rg.W.Y + 60 && rin.W.X == rx); Live.RemoveWidget(rin); Live.RemoveWidget(rg);
        Live.Show.Pages.Add("Esporte"); var other = Live.AddWidget("Relógio"); other.W.Page = 1; Live.RemovePage(0); yield return ("excluir a página leva os controles dela", Live.Show.Pages.Single() == "Esporte" && Live.Show.Widgets.Count == 1 && other.W.Page == 0); Live.Undo(); yield return ("desfazer devolve a página", Live.Show.Pages.Count == 2 && Live.Show.Widgets.Count == many + 1);
        Live.Assemble(false); foreach (var w in Live.Show.Widgets.Where(w => w.Type == "Relógio").ToList()) w.Page = 0;

        // ---- ordem dos textos no controle do título
        var tv = Live.TestView("Título"); tv.W.H = 260; tv.Refresh(); bool idle = !tv.TestSortable; Live.Assemble(true); Pump(.05); var plain = tv.TestOrder; Live.Set(nome, "Lia Melo"); Live.Set(cargo, "Médica"); yield return ("os textos só mudam de ordem com o painel em edição", idle && tv.TestSortable && plain.Count >= 2 && plain.Contains("Nome") && plain.Contains("Cargo"));
        string a0 = plain[0], a1 = plain[1]; var moved = tv.TestSlide(a0, 10, 45); yield return ("arrastar um texto troca a ordem", moved[0] == a1 && moved[1] == a0 && tv.TestOrder.SequenceEqual(moved) && tv.W.Order.SequenceEqual(moved)); yield return ("cada texto continua com o seu valor", tv.BoxText(nome) == "Lia Melo" && tv.BoxText(cargo) == "Médica" && Air("Nome") == "Lia Melo" && Air("Cargo") == "Médica");
        tv.TestType(nome, "Rui"); tv.Fire("Enviar textos"); yield return ("e digitar vai para o texto certo", Live.Value(nome) == "Rui" && Live.Value(cargo) == "Médica" && Air("Nome") == "Rui"); Live.Undo(); yield return ("desfazer volta a ordem", Live.TestView("Título").TestOrder.SequenceEqual(plain)); tv = Live.TestView("Título");
        Pump(.05); tv.TestSlide(a1, -500); yield return ("arrastar para cima, além do começo, para no primeiro", tv.TestOrder[0] == a1); Pump(.05); var same = Live.Show.Widgets.First(w => w.Type == "Título").Order; tv.TestSlide(a1, 60, 0); yield return ("ir e voltar não muda nada", tv.TestOrder[0] == a1 && ReferenceEquals(same, tv.W.Order));
        tv.TestNudge(a1, -1); bool top = tv.TestOrder[0] == a1; tv.TestNudge(a1, 1); yield return ("as setas também mudam, e a do primeiro não sobe", top && tv.TestOrder[0] == a0 && tv.TestOrder[1] == a1); tv.TestNudge(a1, -1); tv.W.Order = tv.W.Order.Where(x => x != a0).Prepend("Apagado").ToList(); tv.Refresh(); yield return ("texto novo no arquivo entra no fim, e o apagado é ignorado", tv.TestOrder[0] == a1 && tv.TestOrder.Count == plain.Count);
        tv.W.Locked = true; tv.Refresh(); yield return ("controle travado não muda a ordem", !tv.TestSortable); tv.W.Locked = false; tv.Refresh(); SnapWindow(Path.Combine(dir, "ordem.png")); Live.Set(nome, "Lia Melo"); Live.Assemble(false); yield return ("fora da edição a ordem fica", tv.TestOrder[0] == a1 && !tv.TestSortable);

        // ---- telas
        Live.Set(nome, "Lia Melo"); Live.Set(cargo, "Médica"); Live.Title("Entrar", t); foreach (var v in Live.Show.Widgets.Where(w => w.Type is "Lista" or "Dados").ToList()) { v.On = true; Live.TestView(v.Type).Use(v); } Pump(1.5); SnapWindow(Path.Combine(dir, "painel.png")); Live.Assemble(true); SnapWindow(Path.Combine(dir, "montar.png")); Live.Assemble(false);
        foreach (var w in Live.Show.Widgets.Where(w => w.Type == "Dados")) w.On = false; Live.Title("Sair", t); Live.Set(nome, "Lia Melo"); Live.Set(cargo, "Médica"); foreach (var w in new[] { "Botão", "Placar", "Cronômetro", "Lista", "Dados", "Texto" })
        {
            var v = Live.TestView(w); if (w == "Botão") v.W.Script = new() { new() { Do = "Escrever texto", On = nome, Value = "Ana" }, new() { Do = "Entrar", On = t }, new() { Do = "Esperar", Value = "5" }, new() { Do = "Acionar controle", On = "Placar", Value = "+3" }, new() { Do = "Sair", On = t } };
            string before = Faixa.Show.Snap(v.W); var f = v.Sheet(); var host = new Border { Child = null, Background = B("#F7F8FA"), Width = w == "Botão" ? 640 : 440 }; host.Child = f.Body; TextElementFont(host); host.Measure(new(host.Width, 2000)); host.Arrange(new(host.DesiredSize)); host.UpdateLayout();
            var rt = new RenderTargetBitmap((int)host.Width, (int)host.ActualHeight, 96, 96, PixelFormats.Pbgra32); rt.Render(host); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt)); using (var o = File.Create(Path.Combine(dir, $"conf-{w}.png"))) enc.Save(o);
            f.TestCommit(); yield return ($"abrir e aplicar a configuração sem mexer em nada: {w}", Faixa.Show.Snap(v.W) == before);
        }

        // ---- salvar e reabrir
        var sv = Path.Combine(dir, "painel.faixashow"); Live.SaveAs(sv); Live.Open(sv); yield return ("reabrir mantém a ordem dos textos", Live.TestView("Título").TestOrder[0] == a1); yield return ("reabrir traz os textos digitados", Live.Value(nome) == "Lia Melo" && Air("Nome") == "Lia Melo" && !Live.Dirty && Live.Show.Widgets.Count == many + 1 && Live.TestView("Texto").W.Saved.Single() == "Rui Costa" && Live.TestView("Lista").Rows.Count == 3);
        var d2 = TitleDoc.Load(file); d2.AllObjects().First(o => Str(o, "Name") == "Nome").SetAttributeValue("Text", "Novo no arquivo"); d2.SaveProject(file, Thumb()); Live.Open(sv); yield return ("se o título mudou no arquivo, o arquivo vence", Live.Value(nome) == "Novo no arquivo" && Live.Value(cargo) == "Médica");
        var old = Path.Combine(dir, "antigo.faixashow"); File.WriteAllText(old, "{\"Titles\":[{\"Name\":\"gc\",\"Path\":" + System.Text.Json.JsonSerializer.Serialize(file) + "}],\"Pages\":[\"P\"],\"Widgets\":[{\"Type\":\"Lista\",\"Name\":\"L\",\"Links\":[\"gc/Nome\"],\"Text\":\"A\\nB\",\"W\":260,\"H\":260},{\"Type\":\"Cronômetro\",\"Name\":\"C\",\"Links\":[],\"X\":300,\"H\":160}],\"NdiName\":\"X\"}");
        Live.Open(old); Live.TestView("Lista").TestSelect(1); yield return ("painel antigo abre e funciona", Live.Show.Widgets.Count == 2 && Live.Value("gc/Nome") == "B" && Live.Show.VmixUrl != null && Live.TestView("Cronômetro").Shown == "10:00");
        Mode(false); Live.Dirty = false; Live.Close();
    }
}