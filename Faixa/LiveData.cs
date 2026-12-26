using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Faixa;

/// <summary>Leitura de listas e tabelas para o painel ao vivo, e conversa com a API do vMix.</summary>
public static class LiveData
{
    public static readonly string OpenFilter = Tr("Listas e tabelas|*.txt;*.csv;*.xlsx;*.json;*.xml|Todos os arquivos|*.*"), SaveFilter = Tr("Texto, um item por linha (*.txt)|*.txt");
    static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(8) };
    public static bool IsWeb(string s) => s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Colunas juntas em uma linha, como aparecem na lista.</summary>
    public static string Join(IEnumerable<string> cells) => string.Join(" | ", cells.Select(Clean));
    static string Clean(string s) => (s ?? "").Replace('|', '/').Replace("\r", "").Replace('\n', ' ').Trim();
    public static List<string> Lines(string t) => t.Replace("\r", "").Split('\n').Select(x => x.Replace("\t", " | ").Trim()).Where(x => x != "").ToList();

    /// <summary>Linhas do arquivo, link ou tabela. A primeira só é tirada quando header vale e o formato não traz os nomes à parte.</summary>
    public static List<string> Read(string source, bool header)
    {
        byte[] b; string kind;
        if (IsWeb(source)) { b = web.GetByteArrayAsync(Sheet(source)).GetAwaiter().GetResult(); kind = b.Length > 1 && b[0] == 'P' && b[1] == 'K' ? ".xlsx" : ""; }
        else
        {
            using var f = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // o Excel pode estar com ele aberto
            using var m = new MemoryStream(); f.CopyTo(m); b = m.ToArray(); kind = Path.GetExtension(source).ToLowerInvariant();
        }
        if (kind == ".xlsx") return Skip(Excel(b).Select(Join), header);
        string t = Text(b), s = t.TrimStart();
        if (kind == "") // da internet: descobre pelo conteúdo
        {
            if (s.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || s.StartsWith("<html", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Tr("O link abriu uma página, não uma tabela. No Google Planilhas, libere o acesso para quem tem o link."));
            kind = s.StartsWith('{') || s.StartsWith('[') ? ".json" : s.StartsWith('<') ? ".xml" : ".csv";
        }
        return kind switch { ".json" => Json(s).Select(Join).ToList(), ".xml" => Xml(s).Select(Join).ToList(), ".csv" => Skip(Csv(t).Select(Join), header), _ => Skip(Lines(t), header) };
    }
    static List<string> Skip(IEnumerable<string> l, bool header) => (header ? l.Skip(1) : l).Where(x => x.Trim(' ', '|') != "").ToList();

    /// <summary>Link comum do Google Planilhas vira o link que entrega a tabela.</summary>
    public static string Sheet(string url)
    {
        var m = Regex.Match(url, @"docs\.google\.com/spreadsheets/d/(?!e/)([\w-]+)"); if (!m.Success) return url;
        var g = Regex.Match(url, @"[#&?]gid=(\d+)"); return $"https://docs.google.com/spreadsheets/d/{m.Groups[1].Value}/export?format=csv" + (g.Success ? "&gid=" + g.Groups[1].Value : "");
    }

    /// <summary>UTF-8 quando o arquivo é válido assim; senão, a codificação antiga do Windows, comum em listas do Bloco de Notas e do Excel.</summary>
    public static string Text(byte[] b)
    {
        if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b.Length > 1 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(b); }
    }
    public static void Save(string file, IEnumerable<string> lines) => File.WriteAllText(file, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(true));

    static IEnumerable<string[]> Csv(string t)
    {
        string first = t.Split('\n').FirstOrDefault(x => x.Trim() != "") ?? "", sep = first.Contains(';') ? ";" : first.Contains('\t') ? "\t" : ",";
        using var p = new Microsoft.VisualBasic.FileIO.TextFieldParser(new StringReader(t)) { TextFieldType = Microsoft.VisualBasic.FileIO.FieldType.Delimited }; p.SetDelimiters(sep);
        var rows = new List<string[]>(); while (!p.EndOfData) rows.Add(p.ReadFields() ?? Array.Empty<string>()); return rows;
    }

    static IEnumerable<string[]> Json(string t)
    {
        using var d = JsonDocument.Parse(t); var r = d.RootElement; bool Many(JsonElement e) => e.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
        if (r.ValueKind == JsonValueKind.Object && r.EnumerateObject().FirstOrDefault(x => x.Value.ValueKind == JsonValueKind.Array) is { Value.ValueKind: JsonValueKind.Array } inner) r = inner.Value;
        string[] Row(JsonElement e) => e.ValueKind == JsonValueKind.Object ? e.EnumerateObject().Where(x => !Many(x.Value)).Select(x => x.Value.ToString()).ToArray() : e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Where(x => !Many(x)).Select(x => x.ToString()).ToArray() : new[] { e.ToString() };
        return r.ValueKind == JsonValueKind.Array ? r.EnumerateArray().Select(Row).ToList() : new List<string[]> { Row(r) };
    }
    static IEnumerable<string[]> Xml(string t)
    {
        var r = XDocument.Parse(t).Root; string[] Row(XElement e) => e.HasElements ? e.Elements().Where(x => !x.HasElements).Select(x => x.Value).ToArray() : e.HasAttributes ? e.Attributes().Select(a => a.Value).ToArray() : new[] { e.Value };
        return r.Elements().Any(e => e.HasElements || e.HasAttributes) ? r.Elements().Select(Row).ToList() : new List<string[]> { Row(r) };
    }

    /// <summary>Primeira aba da pasta de trabalho. Datas e horas saem como o número que o Excel guarda.</summary>
    static IEnumerable<string[]> Excel(byte[] b)
    {
        using var z = new ZipArchive(new MemoryStream(b)); XElement Part(string n) { var e = z.GetEntry(n); if (e == null) return null; using var s = e.Open(); return XDocument.Load(s).Root; }
        XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string id = (string)Part("xl/workbook.xml")?.Element(n + "sheets")?.Elements(n + "sheet").FirstOrDefault()?.Attribute(r + "id");
        string to = (string)Part("xl/_rels/workbook.xml.rels")?.Elements().FirstOrDefault(x => (string)x.Attribute("Id") == id)?.Attribute("Target") ?? "worksheets/sheet1.xml";
        string All(XElement e) => string.Concat(e.Descendants(n + "t").Where(x => x.Parent.Name != n + "rPh").Select(x => x.Value));
        var shared = Part("xl/sharedStrings.xml")?.Elements(n + "si").Select(All).ToList() ?? new(); var sheet = Part(to.StartsWith('/') ? to[1..] : "xl/" + to) ?? throw new InvalidDataException(Tr("Planilha sem abas."));
        var rows = new List<string[]>();
        foreach (var row in sheet.Element(n + "sheetData")?.Elements(n + "row") ?? Enumerable.Empty<XElement>())
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(n + "c"))
            {
                int col = 0; foreach (char ch in ((string)c.Attribute("r") ?? "").TakeWhile(char.IsLetter)) col = col * 26 + (char.ToUpperInvariant(ch) - 'A' + 1); if (col > 0) while (cells.Count < col - 1) cells.Add("");
                string v = (string)c.Element(n + "v") ?? "", t = (string)c.Attribute("t");
                cells.Add(t == "s" && int.TryParse(v, out var i) && i < shared.Count ? shared[i] : t == "inlineStr" ? All(c) : t is null or "n" && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ? Math.Round(num, 10).ToString(CultureInfo.CurrentCulture) : v);
            }
            rows.Add(cells.ToArray());
        }
        int wide = rows.Count == 0 ? 0 : rows.Max(x => x.Length); return rows.Select(x => x.Concat(Enumerable.Repeat("", wide - x.Length)).ToArray()).ToList();
    }

    /// <summary>Envia uma função para a API do vMix, como "Function=Cut&amp;Input=1".</summary>
    public static async Task Vmix(string url, string query)
    {
        using var stop = new CancellationTokenSource(3000); using var r = await web.GetAsync(url.TrimEnd('/') + "/api/?" + query.TrimStart('?'), stop.Token);
        if (!r.IsSuccessStatusCode) throw new HttpRequestException(TrF($"o vMix respondeu {(int)r.StatusCode}"));
    }
}