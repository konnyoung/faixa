// Instalador e desinstalador do Faixa. Usa só o .NET Framework que já vem no Windows, para rodar em computador sem nada instalado.
// Com o pacote embutido ele instala; sem o pacote, é o desinstalador. Instala só para o usuário atual, sem pedir administrador.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Instalador do Faixa")]
[assembly: AssemblyProduct("Faixa")]

static class Setup
{
    public const string App = "Faixa.exe", List = "arquivos-instalados.txt", Remover = "Desinstalar Faixa.exe", Kind = "Faixa.Titulo";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Faixa", Classes = @"Software\Classes\";
    public static string Version { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }
    public static string DefaultDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Faixa"); } }
    static string MenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Faixa.lnk"); } }
    static string DeskLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Faixa.lnk"); } }
    // ---------- idioma: "auto" segue o Windows. O Faixa lê a escolha neste arquivo, na pasta dele ----------
    public const string LangFile = "idioma.txt"; public static string Lang = "auto";
    static bool En { get { return Lang == "en" || Lang != "pt" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt"; } }
    public static string T(string pt, string en) { return En ? en : pt; }
    public static string ReadLang(string dir) { var f = dir == null ? null : Path.Combine(dir, LangFile); return f != null && File.Exists(f) ? Known(File.ReadAllText(f)) : "auto"; }
    static string Known(string s) { s = (s ?? "").Trim().ToLowerInvariant(); return s == "pt" || s == "en" ? s : "auto"; }
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int id, uint flags, IntPtr a, IntPtr b);

    static string Arg(string[] args, string name) { var a = args.FirstOrDefault(x => x.StartsWith("/" + name + "=", StringComparison.OrdinalIgnoreCase)); return a == null ? null : a.Substring(name.Length + 2).Trim('"'); }
    static bool Has(string[] args, string name) { return args.Any(x => x.Equals("/" + name, StringComparison.OrdinalIgnoreCase)); }
    static Stream Package() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("pacote.zip"); }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); bool quiet = Has(args, "silencioso");
        try
        {
            using (var p = Package()) if (p == null) return Uninstall(args, quiet);
            Lang = Arg(args, "idioma") != null ? Known(Arg(args, "idioma")) : ReadLang(InstalledDir());
            if (!Environment.Is64BitOperatingSystem) { Tell(T("O Faixa precisa de um Windows de 64 bits.", "Faixa needs 64-bit Windows."), quiet); return 2; }
            if (!quiet) { Application.Run(new Window()); return Window.Done ? 0 : 1; }
            var to = Target(Arg(args, "pasta") ?? InstalledDir() ?? DefaultDir); if (Arg(args, "idioma") == null) Lang = ReadLang(to); Install(to, !Has(args, "sem-menu"), !Has(args, "sem-atalho"), !Has(args, "sem-abrir"), null); return 0;
        }
        catch (Exception ex) { Tell(T("Não deu certo.\n\n", "Something went wrong.\n\n") + ex.Message, quiet); return 1; }
    }
    static void Tell(string text, bool quiet) { if (quiet) Console.Error.WriteLine(text); else MessageBox.Show(text, "Faixa", MessageBoxButtons.OK, MessageBoxIcon.Warning); }

    /// <summary>Onde já está instalado, para atualizar no mesmo lugar.</summary>
    public static string InstalledDir()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) { var d = k == null ? null : k.GetValue("InstallLocation") as string; return d != null && File.Exists(Path.Combine(d, List)) ? d : null; }
    }
    /// <summary>Nunca mistura os arquivos com os de uma pasta que já tem outras coisas.</summary>
    public static string Target(string dir)
    {
        dir = Path.GetFullPath(dir.Trim()); if (File.Exists(Path.Combine(dir, List)) || !Directory.Exists(dir) || !Directory.EnumerateFileSystemEntries(dir).Any()) return dir;
        var sub = Path.Combine(dir, "Faixa"); if (File.Exists(Path.Combine(sub, List)) || !Directory.Exists(sub) || !Directory.EnumerateFileSystemEntries(sub).Any()) return sub;
        throw new IOException(T("A pasta escolhida já tem outros arquivos. Escolha uma pasta vazia.", "The chosen folder already has other files. Choose an empty folder."));
    }
    public static bool Running(string dir)
    {
        foreach (var p in Process.GetProcessesByName("Faixa")) using (p) try { if (string.Equals(Path.GetDirectoryName(p.MainModule.FileName), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true; } catch (Win32Exception) { } catch (InvalidOperationException) { }
        return false;
    }

    public static void Install(string dir, bool menu, bool desk, bool open, Action<int> step)
    {
        if (Running(dir)) throw new IOException(T("O Faixa está aberto. Salve seu trabalho, feche o Faixa e tente de novo.", "Faixa is open. Save your work, close Faixa and try again."));
        Directory.CreateDirectory(dir); var list = Path.Combine(dir, List); var before = File.Exists(list) ? File.ReadAllLines(list, Encoding.UTF8) : new string[0]; var now = new List<string>(); long size = 0;
        using (var pack = Package()) using (var zip = new ZipArchive(pack, ZipArchiveMode.Read))
        {
            var all = zip.Entries.Where(e => e.Name != "").ToList(); long total = Math.Max(1, all.Sum(e => e.Length)); var root = dir.TrimEnd('\\') + "\\";
            // a lista vai antes dos arquivos: se faltar disco no meio, o desinstalador ainda sabe o que limpar
            File.WriteAllLines(list, before.Union(all.Select(e => e.FullName.Replace('/', '\\')), StringComparer.OrdinalIgnoreCase).Union(new[] { LangFile }), Encoding.UTF8);
            foreach (var e in all)
            {
                var name = e.FullName.Replace('/', '\\'); var to = Path.GetFullPath(Path.Combine(dir, name)); if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("Pacote inválido."); Directory.CreateDirectory(Path.GetDirectoryName(to));
                using (var a = e.Open()) using (var b = File.Create(to)) a.CopyTo(b); File.SetLastWriteTime(to, e.LastWriteTime.LocalDateTime); now.Add(name); size += e.Length; if (step != null) step((int)(size * 100 / total));
            }
        }
        File.WriteAllText(Path.Combine(dir, LangFile), Lang); now.Add(LangFile);
        foreach (var old in before.Except(now, StringComparer.OrdinalIgnoreCase)) Wipe(dir, old);
        File.WriteAllLines(list, now, Encoding.UTF8);

        var exe = Path.Combine(dir, App); if (menu) Link(MenuLink, exe, dir); if (desk) Link(DeskLink, exe, dir);
        if (open)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + Kind)) k.SetValue("", T("Título do Faixa", "Faixa title"));
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + Kind + @"\DefaultIcon")) k.SetValue("", "\"" + exe + "\",0");
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + Kind + @"\shell\open\command")) k.SetValue("", "\"" + exe + "\" \"%1\"");
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + ".faixa")) k.SetValue("", Kind);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            var un = "\"" + Path.Combine(dir, Remover) + "\""; k.SetValue("DisplayName", "Faixa"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Faixa"); k.SetValue("DisplayIcon", exe); k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", un); k.SetValue("QuietUninstallString", un + " /silencioso"); k.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord); k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }
    static void Link(string file, string exe, string dir)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell"); object shell = Activator.CreateInstance(type); object l = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file }); var t = l.GetType();
        t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, l, new object[] { exe }); t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, l, new object[] { dir }); t.InvokeMember("Description", BindingFlags.SetProperty, null, l, new object[] { T("Editor e gerador de caracteres", "Title editor and character generator") }); t.InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
    }
    static string LinkTarget(string file) { var type = Type.GetTypeFromProgID("WScript.Shell"); object l = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, Activator.CreateInstance(type), new object[] { file }); return (string)l.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, l, null); }
    static void Wipe(string dir, string name) { var f = Path.GetFullPath(Path.Combine(dir, name)); if (f.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(f)) File.Delete(f); }

    // ---------- desinstalar ----------
    static int Uninstall(string[] args, bool quiet)
    {
        var dir = Arg(args, "remover");
        if (dir == null)
        {
            dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); if (!File.Exists(Path.Combine(dir, List))) { Tell(T("Não encontrei uma instalação do Faixa nesta pasta.", "No Faixa installation was found in this folder."), quiet); return 2; }
            Lang = ReadLang(dir);
            if (!quiet && MessageBox.Show(T("Remover o Faixa deste computador?\n\nSeus títulos e painéis salvos não são apagados.", "Remove Faixa from this computer?\n\nYour saved titles and panels are not deleted."), "Faixa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 1;
            // um programa aberto não apaga a si mesmo: uma cópia na pasta temporária faz o serviço
            var copy = Path.Combine(Path.GetTempPath(), "Faixa-remover-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe"); File.Copy(Assembly.GetExecutingAssembly().Location, copy);
            using (var p = Process.Start(new ProcessStartInfo(copy, "\"/remover=" + dir + "\" /espera=" + Process.GetCurrentProcess().Id + (quiet ? " /silencioso" : "")) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })) { } return 0;
        }
        Lang = ReadLang(dir); int id; if (int.TryParse(Arg(args, "espera"), out id)) try { using (var p = Process.GetProcessById(id)) p.WaitForExit(15000); } catch (ArgumentException) { }
        var list = Path.Combine(dir, List); if (!File.Exists(list)) return 2;
        while (Running(dir)) { if (quiet) return 3; if (MessageBox.Show(T("O Faixa está aberto. Salve seu trabalho, feche o Faixa e tente de novo.", "Faixa is open. Save your work, close Faixa and try again."), "Faixa", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return 1; }
        // só sai o que o instalador pôs; qualquer outro arquivo na pasta fica
        var names = File.ReadAllLines(list, Encoding.UTF8); foreach (var n in names) for (int i = 0; ; i++) try { Wipe(dir, n); break; } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException) || i >= 20) throw; Thread.Sleep(150); }
        File.Delete(list); foreach (var d in names.Select(n => Path.GetDirectoryName(n)).Where(d => d != "").Distinct().OrderByDescending(d => d.Length).Select(d => Path.Combine(dir, d)).Concat(new[] { dir })) if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        var exe = Path.Combine(dir, App); foreach (var l in new[] { MenuLink, DeskLink }) if (File.Exists(l) && string.Equals(LinkTarget(l), exe, StringComparison.OrdinalIgnoreCase)) File.Delete(l);
        string cmd; using (var k = Registry.CurrentUser.OpenSubKey(Classes + Kind + @"\shell\open\command")) cmd = k == null ? null : k.GetValue("") as string;
        if (cmd != null && cmd.StartsWith("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase))
        {
            Registry.CurrentUser.DeleteSubKeyTree(Classes + Kind, false); bool ours; using (var k = Registry.CurrentUser.OpenSubKey(Classes + ".faixa")) ours = k != null && (k.GetValue("") as string) == Kind;
            if (ours) using (var k = Registry.CurrentUser.OpenSubKey(Classes + ".faixa", true)) k.DeleteValue("", false); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        bool here; using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) here = k != null && string.Equals(k.GetValue("InstallLocation") as string, dir, StringComparison.OrdinalIgnoreCase); if (here) Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        if (!quiet) MessageBox.Show(T("O Faixa foi removido.", "Faixa was removed.") + (Directory.Exists(dir) ? T("\n\nA pasta ficou, porque tem arquivos que não são do instalador:\n", "\n\nThe folder stays, because it has files that do not belong to the installer:\n") + dir : ""), "Faixa", MessageBoxButtons.OK, MessageBoxIcon.Information); return 0;
    }
}

public class Window : Form
{
    public static bool Done; static readonly Color Orange = Color.FromArgb(228, 87, 46), Blue = Color.FromArgb(29, 111, 181), Ink = Color.FromArgb(31, 42, 48), Soft = Color.FromArgb(102, 117, 123);
    readonly TextBox dir = new TextBox(); readonly Button browse = new Button(), go = new Button(), cancel = new Button(); readonly CheckBox desk = new CheckBox(), open = new CheckBox(), run = new CheckBox(); readonly ProgressBar bar = new ProgressBar(); readonly Label say = new Label(), where = new Label(); bool busy;

    readonly Label sub = new Label(), langName = new Label(); readonly ComboBox lang = new ComboBox(); static readonly string[] Codes = { "auto", "pt", "en" }; readonly string had = Setup.InstalledDir();

    public Window()
    {
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(540, 400); Font = new Font("Segoe UI", 9.75f); BackColor = Color.White; ForeColor = Ink; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        using (var i = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)) Icon = (Icon)i.Clone();
        var top = new Panel { Bounds = new Rectangle(0, 0, 540, 92), BackColor = Orange }; Controls.Add(top); var art = Assembly.GetExecutingAssembly().GetManifestResourceStream("icone.png"); if (art != null) top.Controls.Add(new PictureBox { Image = Image.FromStream(art), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(20, 14, 64, 64), BackColor = Color.Transparent });
        top.Controls.Add(new Label { Text = "Faixa", Font = new Font("Segoe UI Semibold", 20f), ForeColor = Color.White, AutoSize = true, Location = new Point(92, 14) }); sub.ForeColor = Color.White; sub.AutoSize = true; sub.Location = new Point(96, 54); top.Controls.Add(sub);
        langName.Location = new Point(24, 114); langName.AutoSize = true; Controls.Add(langName); lang.DropDownStyle = ComboBoxStyle.DropDownList; lang.Bounds = new Rectangle(176, 110, 340, 26); Controls.Add(lang);
        where.AutoSize = true; where.Location = new Point(24, 150); dir.Text = had ?? Setup.DefaultDir; dir.Bounds = new Rectangle(24, 174, 388, 26); Flat(browse, "", new Rectangle(420, 172, 96, 29), Color.White, Ink);
        browse.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = Setup.T("Pasta onde o Faixa será instalado", "Folder where Faixa will be installed"), SelectedPath = Directory.Exists(dir.Text) ? dir.Text : "" }) if (d.ShowDialog(this) == DialogResult.OK) try { dir.Text = Setup.Target(d.SelectedPath); } catch (IOException ex) { Warn(ex.Message); } };
        Check(desk, "", 214); Check(open, "", 242); Check(run, "", 270);
        bar.Bounds = new Rectangle(24, 306, 492, 8); bar.Visible = false; Controls.Add(bar); say.Bounds = new Rectangle(24, 322, 492, 22); say.ForeColor = Soft; Controls.Add(say);
        Flat(go, "", new Rectangle(296, 354, 108, 32), Blue, Color.White); Flat(cancel, "", new Rectangle(412, 354, 104, 32), Color.White, Ink); Controls.Add(where); Controls.Add(dir); AcceptButton = go; CancelButton = cancel;
        cancel.Click += (s, e) => Close(); go.Click += (s, e) => Start(); FormClosing += (s, e) => { if (busy) e.Cancel = true; };
        Speak(); lang.SelectedIndexChanged += (s, e) => { if (speaking || lang.SelectedIndex < 0) return; Setup.Lang = Codes[lang.SelectedIndex]; Speak(); };
    }
    bool speaking;
    /// <summary>Escreve a janela no idioma escolhido, na hora.</summary>
    void Speak()
    {
        speaking = true; lang.Items.Clear(); lang.Items.AddRange(new object[] { Setup.T("Automático (o idioma do Windows)", "Automatic (the Windows language)"), "Português", "English" }); lang.SelectedIndex = Array.IndexOf(Codes, Setup.Lang); speaking = false;
        Text = Setup.T("Instalador do Faixa", "Faixa Setup"); sub.Text = Setup.T("Editor e gerador de caracteres    versão ", "Title editor and character generator    version ") + Setup.Version; langName.Text = Setup.T("Idioma do Faixa:", "Faixa language:");
        where.Text = had == null ? Setup.T("Instalar em:", "Install in:") : Setup.T("O Faixa já está instalado aqui. Ele será atualizado:", "Faixa is already installed here. It will be updated:"); browse.Text = Setup.T("Procurar...", "Browse...");
        desk.Text = Setup.T("Criar atalho na área de trabalho", "Create a desktop shortcut"); open.Text = Setup.T("Abrir arquivos .faixa com o Faixa", "Open .faixa files with Faixa"); run.Text = Setup.T("Abrir o Faixa ao terminar", "Open Faixa when finished");
        say.Text = Setup.T("Instala só para o seu usuário. Não precisa de administrador.", "Installs only for your user. No administrator needed."); go.Text = had == null ? Setup.T("Instalar", "Install") : Setup.T("Atualizar", "Update"); cancel.Text = Setup.T("Cancelar", "Cancel");
    }
    void Flat(Button b, string text, Rectangle r, Color back, Color fore) { b.Text = text; b.Bounds = r; b.BackColor = back; b.ForeColor = fore; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = back == Color.White ? Color.FromArgb(205, 210, 216) : back; Controls.Add(b); }
    void Check(CheckBox c, string text, int y) { c.Text = text; c.Checked = true; c.AutoSize = true; c.Location = new Point(24, y); Controls.Add(c); }
    void Warn(string t) { MessageBox.Show(this, t, "Faixa", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    void Lock(bool on) { busy = on; foreach (var c in new Control[] { lang, dir, browse, desk, open, run, go, cancel }) c.Enabled = !on; bar.Visible = on; }
    void Start()
    {
        string to; try { to = Setup.Target(dir.Text); } catch (Exception ex) { Warn(Setup.T("Não posso usar essa pasta.\n\n", "This folder cannot be used.\n\n") + ex.Message); return; } dir.Text = to; Lock(true); say.Text = Setup.T("Copiando os arquivos...", "Copying the files..."); bool d = desk.Checked, o = open.Checked;
        var w = new BackgroundWorker { WorkerReportsProgress = true }; int last = -1; w.DoWork += (s, e) => Setup.Install(to, true, d, o, n => { if (n != last) w.ReportProgress(last = n); }); w.ProgressChanged += (s, e) => bar.Value = Math.Min(100, e.ProgressPercentage);
        w.RunWorkerCompleted += (s, e) =>
        {
            Lock(false); if (e.Error != null) { say.Text = Setup.T("A instalação não terminou.", "The installation did not finish."); Warn(Setup.T("Não consegui instalar.\n\n", "Could not install.\n\n") + e.Error.Message); return; }
            Done = true; if (run.Checked) try { using (Process.Start(new ProcessStartInfo(Path.Combine(to, Setup.App)) { WorkingDirectory = to })) { } } catch (Win32Exception ex) { Warn(Setup.T("O Faixa foi instalado, mas não abriu.\n\n", "Faixa was installed, but did not open.\n\n") + ex.Message); } else MessageBox.Show(this, Setup.T("O Faixa foi instalado.", "Faixa was installed."), "Faixa", MessageBoxButtons.OK, MessageBoxIcon.Information); Close();
        };
        w.RunWorkerAsync();
    }
}
