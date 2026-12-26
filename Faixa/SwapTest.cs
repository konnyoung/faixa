using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Troca de dados: keyframes e propriedades no editor, e a etapa tocando no ar quando um texto ou imagem muda.</summary>
public partial class MainWindow
{
    public IEnumerable<(string Name, bool Ok)> SwapTest(string dir)
    {
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        void Pump(double s) { var end = DateTime.Now.AddSeconds(s); do { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); Thread.Sleep(5); } while (DateTime.Now < end); }
        XElement O(string n) => doc.AllObjects().First(x => Str(x, "Name") == n); void Go(string board) { sbBox.SelectedIndex = Array.FindIndex(Boards, b => b.Id == board); }
        List<string> Texts() => All<TextBlock>(this).Select(x => x.Text).ToList(); double Op(XElement o, string b, double t) => PoseAt(o, b, t).Op;
        SetDoc(TitleDoc.New(), null); Mode(false); tabs.SelectedIndex = 3; UpdateLayout(); var nome = O("Nome"); Select(nome);

        // ---------- editor ----------
        foreach (var b in new[] { Swap1, Swap2 })
        {
            Go(b); Select(nome); UpdateLayout(); yield return ($"{b}: mostra as propriedades de Transformação e a âncora", Texts() is var tx && tx.Contains(Tr("Transformação")) && tx.Contains(Tr("Âncora da entrada e da troca")) && tx.Any(x => x == Tr("Opacidade %")));
            Seek(0); AddKeys("Scale"); yield return ($"{b}: cria keyframe", Track(nome, b, "Scale").Count == 1 && LiveSel() != null); ToggleTrack(nome, "Scale"); yield return ($"{b}: o cronômetro tira o keyframe", !HasKeys(nome, b));
        }
        var still = ren.Png(null, 0); Go(Swap1); Seek(0); Edit(() => PutKey(nome, Swap1, "Op", 0, 1, 0)); Seek(.4); PutValue("Op", 0, 0, PoseNow(nome));
        yield return ("sai: mudar a opacidade depois grava o segundo keyframe", Track(nome, Swap1, "Op") is { Count: 2 } t1 && t1[0].A == 1 && t1[1] is { T: .4, A: 0 }); yield return ("sai: no começo o título está inteiro, no fim o texto sumiu", Op(nome, Swap1, 0) == 1 && Op(nome, Swap1, .4) == 0 && Program.Diff(ren.Png(Swap1, 0), still) == 0 && Program.Diff(ren.Png(Swap1, .4), still) > 40);
        Go(Swap2); Seek(0); ToggleTrack(nome, "Op"); PutValue("Op", 0, 0, PoseNow(nome)); yield return ("entra: o primeiro valor já ganha o keyframe de chegada na pose normal", Track(nome, Swap2, "Op") is { Count: 2 } t2 && t2[0].A == 0 && t2[1].A == 1 && t2[1].T > 0);
        yield return ("entra: termina igual ao título parado", Program.Diff(ren.Png(Swap2, 1), still) == 0 && Program.Diff(ren.Png(Swap2, 0), still) > 40); Go(Swap1); Seek(0); yield return ("a entrada, a saída e o título parado não mudam com a troca", Op(nome, "TransitionOut", 0) == 1 && Op(nome, null, 0) == 1 && Program.Diff(ren.Png(null, 0), still) == 0);
        bool Warned() => Texts().Any(x => x.Contains(Lang.En ? "with a jump in" : "com um pulo em")); BuildProps(); bool calm = !Warned(); Edit(() => PutKey(nome, Swap1, "Op", 0, .5, 0), true); bool warn = Warned(); Undo(); nome = O("Nome"); yield return ("avisa quando a troca começa com um pulo", calm && warn);
        SetAnchor(nome, 0, .5, "TransitionIn"); Select(nome); Go(Swap1); yield return ("a troca usa a âncora da entrada", AnchorOf(nome, Swap1) == AnchorOf(nome, "TransitionIn") && AnchorBoard == "TransitionIn"); SetAnchor(nome, .5, .5);

        // A pose normal muda junto na troca quando a entrada perde a trilha.
        SetTrack(nome, "TransitionIn", "Pos", new() { new(0, -50, 0, "Linear"), new(.5, 30, 0, "Linear") }); SetTrack(nome, Swap2, "Pos", new() { new(0, 30, 40, "Linear"), new(.3, 30, 0, "Linear") }); Point At(double t) => Renderer.Place(nome, PoseAt(nome, Swap2, t)).Center; var p0 = At(0); var p1 = At(.3);
        Go("TransitionIn"); Seek(.5); ToggleTrack(nome, "Pos"); yield return ("tirar a trilha da entrada não desloca a troca", (At(0) - p0).Length < .01 && (At(.3) - p1).Length < .01); SetTrack(nome, Swap2, "Pos", new());

        // Animações prontas: como no vMix, DataChangeIn tira e DataChangeOut traz.
        var gt = TitleDoc.New(); var cargo = gt.AllObjects().First(x => Str(x, "Name") == "Cargo"); foreach (var b in new[] { Swap1, Swap2 }) Storyboard(gt.Root, b, true).Element("Storyboard.Animations").Add(new XElement("Fade", new XAttribute("Object", "Cargo"), new XAttribute("Duration", "0.5")));
        var gr = new Renderer(gt); var rest = gr.Png(null, 0); yield return ("animação pronta: sai em DataChangeIn e entra em DataChangeOut, como no vMix", Program.Diff(gr.Png(Swap1, 0), rest) == 0 && Program.Diff(gr.Png(Swap1, .5), rest) > 40 && Program.Diff(gr.Png(Swap2, 0), rest) > 40 && Program.Diff(gr.Png(Swap2, .5), rest) == 0);

        // Exportar.
        SetTrack(nome, Swap1, "Pos", new() { new(0, 0, 0, "Linear"), new(.3, 0, 80, "Acelera") }); SetTrack(nome, Swap2, "Pos", new() { new(.1, 0, -80, "Linear"), new(.4, 0, 0, "Desacelera") }); var ex = doc.BuildExport(); XElement A(string b, string k) => Anims(ex, b).FirstOrDefault(a => a.Name == k && Str(a, "Object") == "Nome");
        yield return ("exporta a troca como Fade e Fly do vMix, com sentido e tempo certos", A(Swap1, "Fade") != null && A(Swap2, "Fade") != null && Str(A(Swap1, "Fly"), "Direction") == "Bottom" && Str(A(Swap2, "Fly"), "Direction") == "Top" && Num(A(Swap2, "Fly"), "Delay") == .1 && Math.Abs(Num(A(Swap2, "Fly"), "Duration") - .3) < .001 && !ex.ToString().Contains("Keyframes"));
        TextAnim.SetQuick(O("Cargo"), Swap2, "Fade"); yield return ("texto por letra na troca vira um aparecer no vMix, com aviso", Anims(doc.BuildExport(), Swap2).Any(a => a.Name == "Fade" && Str(a, "Object") == "Cargo") && doc.Losses().Any(x => x.Contains("Cargo"))); TextAnim.Set(O("Cargo"), Swap2, "");
        var file = Path.Combine(dir, "troca.faixa"); doc.SaveProject(file, Thumb()); var again = TitleDoc.Load(file).AllObjects().First(x => Str(x, "Name") == "Nome"); yield return ("salva e reabre com a troca", Track(again, Swap1, "Pos").Count == 2 && Track(again, Swap2, "Op").Count == 2);

        // Prévia: as duas metades em sequência.
        PreviewBoth(Swap1); var seen = new List<string>(); for (int i = 0; i < 400 && timer.IsEnabled; i++) { if (seen.LastOrDefault() != storyboard) seen.Add(storyboard); Pump(.01); } yield return ("o botão Troca de dados toca a saída do antigo e a entrada do novo", seen.SequenceEqual(new[] { Swap1, Swap2 }) && !timer.IsEnabled);
        Go(Swap1); Seek(.2); Select(O("Nome")); UpdateLayout(); SnapWindow(Path.Combine(dir, "troca.png")); dirty = false;
        foreach (var x in SwapLive(dir, file)) yield return x;
        Live.NewTest(); Mode(false); dirty = false; Live.Dirty = false;
    }

    static IEnumerable<(string, bool)> SwapLive(string dir, string file)
    {
        string err = null; using var e = new LiveEngine(); e.Error += m => err = m; bool Until(Func<bool> f) { var end = DateTime.Now.AddSeconds(5); while (!f() && DateTime.Now < end) Thread.Sleep(2); return f(); }
        string Text(TitleDoc d, string n) => Str(d.AllObjects().First(x => Str(x, "Name") == n), "Text"); int Same(byte[] a, byte[] b) { int n = 0; for (int i = 3; i < a.Length; i += 4) if (Math.Abs(a[i] - b[i]) > 3 || a[i] > 8 && Math.Abs(a[i - 1] - b[i - 1]) > 6) n++; return n; }
        LiveTitle On(string name, string f) { var x = LiveTitle.Load(name, f); e.Add(x); e.In(name); e.Grab(); Until(() => x.Phase == "on"); return x; } void Off(LiveTitle x) { e.Out(x.Name); e.Grab(); Until(() => x.Phase == "off"); }
        var t = On("gc", file); var old = e.Grab(); e.Set("gc", "Nome", "Rui Paz", true); var want = e.Grab(); want = e.Grab(); yield return ("com corte, muda na hora", t.Swap == 0 && Text(t.Doc, "Nome") == "Rui Paz" && Same(old, want) > 200);
        e.Set("gc", "Nome", "Ana Lima", true); old = e.Grab(); old = e.Grab(); e.Set("gc", "Nome", "Rui Paz"); var first = e.Grab(); bool began = t.Swap == 1 && Text(t.Doc, "Nome") == "Ana Lima" && Text(t.Latest, "Nome") == "Rui Paz"; yield return ("no ar, o texto antigo fica enquanto sai", began && Same(first, old) < Same(first, want));
        int steps = 0, last = 0; while (t.Swap != 0 && steps < 400) { if (t.Swap != last) { last = t.Swap; steps += 100; } Thread.Sleep(2); } Thread.Sleep(80); var end = e.Grab(); yield return ("depois o novo entra e termina igual à troca seca", steps == 200 && t.Phase == "on" && Same(end, want) == 0 && err == null);
        double at0 = 0; var clock = System.Diagnostics.Stopwatch.StartNew(); e.Set("gc", "Nome", "Lia"); e.Set("gc", "Cargo", "Médica"); e.Grab(); Until(() => t.Swap == 2); at0 = clock.Elapsed.TotalSeconds; yield return ($"dois campos mudam em uma troca só, no tempo programado ({at0:0.00} s)", Text(t.Doc, "Nome") == "Lia" && Text(t.Doc, "Cargo") == "Médica" && t.Next == null && at0 is > .33 and < .6);
        Thread.Sleep(120); e.Set("gc", "Nome", "Eva"); e.Set("gc", "Nome", "Eva Dias"); e.Grab(); bool wait = t.Swap == 2 && Text(t.Doc, "Nome") == "Lia" && Text(t.Latest, "Nome") == "Eva Dias"; Until(() => t.Swap == 1); bool re = t.Swap == 1 && Text(t.Doc, "Nome") == "Lia"; Until(() => t.Swap == 0); yield return ("mudança no meio espera o novo terminar de entrar, e só vai a última", wait && re && Text(t.Doc, "Nome") == "Eva Dias" && t.Next == null);
        e.Set("gc", "Nome", "Eva Dias"); e.Grab(); yield return ("mandar o mesmo texto não toca a troca", t.Swap == 0);
        e.Set("gc", "Nome", "Bia"); e.Grab(); bool mid = t.Swap == 1; e.Out("gc"); e.Grab(); yield return ("tirar do ar no meio da troca sai na hora, já com o texto novo", mid && t.Phase == "out" && t.Swap == 0 && t.Next == null && Text(t.Doc, "Nome") == "Bia"); Until(() => t.Phase == "off"); e.Grab(); yield return ("e limpa a tela", e.Grab().All(b => b == 0));
        e.Set("gc", "Nome", "Leo"); e.Grab(); yield return ("fora do ar, muda direto", t.Swap == 0 && Text(t.Doc, "Nome") == "Leo"); e.In("gc"); e.Set("gc", "Nome", "Gil"); e.Grab(); yield return ("durante a entrada, muda direto", t.Phase == "in" && t.Swap == 0 && Text(t.Doc, "Nome") == "Gil"); Until(() => t.Phase == "on"); Off(t);

        var plain = Path.Combine(dir, "sem-troca.faixa"); var pd = TitleDoc.New(); pd.SaveProject(plain, new Renderer(pd).Png(null, 0, .1)); var p = On("liso", plain); e.Set("liso", "Nome", "Zé"); e.Grab(); yield return ("sem nada programado na troca, continua mudando na hora", p.Swap == 0 && Text(p.Doc, "Nome") == "Zé"); Off(p);

        // Imagem: só a etapa de entrada programada, então troca e o novo aparece.
        var png = Path.Combine(dir, "nova.png"); File.WriteAllBytes(png, new Renderer(pd).Png(null, 0, .1)); var im = TitleDoc.New(); im.Root.Elements("Storyboard").First().AddBeforeSelf(new XElement("Image", new XAttribute("Name", "Foto"), new XAttribute("Dimensions", "200,200,0"), new XAttribute("Location", "1400,200,0"), new XElement("Image.Bitmap", new XElement("Bitmap", new XAttribute("Source", im.AddImage(png))))));
        SetTrack(im.AllObjects().First(x => Str(x, "Name") == "Foto"), Swap2, "Op", new() { new(0, 0, 0, "Linear"), new(.4, 1, 0, "Linear") }); var pf = Path.Combine(dir, "foto.faixa"); im.SaveProject(pf, new Renderer(im).Png(null, 0, .1)); var ph = On("foto", pf); e.SetImage("foto", "Foto", png); e.Grab(); bool ent = ph.Swap == 2; Until(() => ph.Swap == 0); yield return ("trocar imagem também toca, mesmo só com a entrada do novo", ent && ph.Swap == 0 && ph.Next == null); Off(ph);

        // Etapa de um campo só, como nos placares do vMix.
        var one = TitleDoc.New(); void Board(string type, string data, string obj) { var s = new XElement("Storyboard", new XAttribute("Type", type), new XElement("Storyboard.Animations", new XElement("Fade", new XAttribute("Object", obj), new XAttribute("Duration", "0.3")))); if (data != "") s.SetAttributeValue("DataName", data); one.Root.Add(s); }
        Board(Swap1, "Cargo.Text", "Cargo"); Board(Swap1, "", "Nome"); Board(Swap2, "Cargo.Text", "Cargo"); yield return ("o editor abre a etapa geral, não a de um campo só", Str(Anims(one.Root, Swap1).Single(), "Object") == "Nome");
        var of = Path.Combine(dir, "campo.faixa"); one.SaveProject(of, new Renderer(one).Png(null, 0, .1)); var c = On("campo", of); string Who() => string.Join(",", Anims(c.Doc.Root, Swap1).Select(a => Str(a, "Object"))); e.Set("campo", "Cargo", "Juíza"); e.Grab(); var w1 = Who(); Until(() => c.Swap == 0); e.Set("campo", "Nome", "Ivo"); e.Grab(); var w2 = Who(); Until(() => c.Swap == 0);
        yield return ("etapa com DataName só toca quando aquele campo muda", w1 == "Cargo" && w2 == "Nome" && c.Doc.Root.Elements("Storyboard").Count(s => Str(s, "DataName") != "") == 2 && Text(c.Doc, "Cargo") == "Juíza"); Off(c);

        // A hora anda sem disparar a troca, e o que gira não para.
        var hd = TitleDoc.New(); var ho = hd.AllObjects().First(x => Str(x, "Name") == "Cargo"); ho.SetAttributeValue(NowText.Format, "HH:mm:ss"); SetTrack(ho, Swap1, "Op", new() { new(0, 1, 0, "Linear"), new(.5, 0, 0, "Linear") }); var hf = Path.Combine(dir, "hora.faixa"); hd.SaveProject(hf, new Renderer(hd).Png(null, 0, .1)); var hr = On("hora", hf); var h0 = Text(hr.Doc, "Cargo"); bool any = false; var stop = DateTime.Now.AddSeconds(1.3); while (DateTime.Now < stop) { any |= hr.Swap != 0; Thread.Sleep(2); }
        yield return ("a hora anda sem tocar a troca", !any && Text(hr.Doc, "Cargo") != h0); Off(hr); yield return ("nenhum erro no motor", err == null);
    }
}
