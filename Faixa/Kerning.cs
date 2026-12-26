using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;

namespace Faixa;

/// <summary>
/// Fontes antigas guardam o ajuste entre pares de letras (AV, TA) só na tabela "kern", que o texto do WPF ignora.
/// Para elas, desenha com uma cópia temporária que traz os mesmos valores em GPOS. A fonte instalada não muda.
/// </summary>
public static class Kerning
{
    const string Version = "1";
    static readonly ConcurrentDictionary<(string, FontStyle, FontWeight, FontStretch), Lazy<(Typeface Face, bool Fixed)>> faces = new();
    static readonly ConcurrentDictionary<string, Lazy<FontFamily>> files = new(StringComparer.OrdinalIgnoreCase);

    public static Typeface Face(string family, FontStyle style, FontWeight weight, FontStretch stretch) => Get(family, style, weight, stretch).Face;
    /// <summary>A fonte precisou do ajuste convertido.</summary>
    public static bool IsOld(string family, FontStyle style, FontWeight weight, FontStretch stretch) => Get(family, style, weight, stretch).Fixed;

    static (Typeface Face, bool Fixed) Get(string family, FontStyle style, FontWeight weight, FontStretch stretch) => faces.GetOrAdd((family, style, weight, stretch), k => new(() =>
    {
        var plain = new Typeface(new FontFamily(family), style, weight, stretch);
        try
        {
            if (!plain.TryGetGlyphTypeface(out var g) || !g.FontUri.IsFile) return (plain, false);
            var fam = files.GetOrAdd(g.FontUri.LocalPath, f => new(() => Convert(f))).Value; if (fam == null) return (plain, false);
            var face = new Typeface(fam, style, weight, stretch);
            return face.TryGetGlyphTypeface(out var n) && n.StyleSimulations == g.StyleSimulations && n.GlyphCount == g.GlyphCount ? (face, true) : (plain, false);
        }
        catch (Exception) { return (plain, false); } // sem a cópia, o texto sai como antes
    })).Value;

    static FontFamily Convert(string file)
    {
        var made = AddGpos(File.ReadAllBytes(file)); if (made == null) return null;
        string dir = Path.Combine(Path.GetTempPath(), "Faixa-fontes", Version + "-" + System.Convert.ToHexString(SHA256.HashData(made))[..24]), to = Path.Combine(dir, "fonte.ttf");
        if (!File.Exists(to) || new FileInfo(to).Length != made.Length)
        {
            Directory.CreateDirectory(dir); var part = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllBytes(part, made);
            try { File.Move(part, to, true); } catch (IOException) { try { File.Delete(part); } catch (IOException) { } if (!File.Exists(to)) throw; } // outro Faixa gravou primeiro
        }
        return Fonts.GetFontFamilies(new Uri(dir + Path.DirectorySeparatorChar)).FirstOrDefault();
    }

    static int U16(byte[] b, int i) => b[i] << 8 | b[i + 1];
    static int U32(byte[] b, int i) => b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3];

    /// <summary>A mesma fonte com GPOS no lugar de kern, ou null se não for o caso.</summary>
    public static byte[] AddGpos(byte[] font)
    {
        if (font.Length < 12 || (uint)U32(font, 0) is not (0x00010000 or 0x74727565 or 0x4F54544F)) return null; // coleções ficam como estão
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal); for (int i = 0, n = U16(font, 4); i < n; i++) { int r = 12 + i * 16; tables[System.Text.Encoding.Latin1.GetString(font, r, 4)] = font[U32(font, r + 8)..(U32(font, r + 8) + U32(font, r + 12))]; }
        if (tables.ContainsKey("GPOS") || !tables.TryGetValue("kern", out var kern)) return null;
        var pairs = Pairs(kern); if (pairs.Count is 0 or > 14000) return null; tables["GPOS"] = Gpos(pairs); tables.Remove("kern"); tables.Remove("DSIG"); return Write(font[..4], tables);
    }

    static SortedDictionary<int, SortedDictionary<int, int>> Group(Dictionary<(int, int), int> pairs) { var r = new SortedDictionary<int, SortedDictionary<int, int>>(); foreach (var (k, v) in pairs) { if (!r.TryGetValue(k.Item1, out var s)) r[k.Item1] = s = new(); s[k.Item2] = v; } return r; }
    static Dictionary<(int, int), int> Pairs(byte[] k)
    {
        var r = new Dictionary<(int, int), int>(); if (k.Length < 4 || U16(k, 0) != 0) return r; int at = 4;
        for (int t = U16(k, 2); t > 0 && at + 14 <= k.Length; t--)
        {
            int len = U16(k, at + 2), cover = U16(k, at + 4); if (cover >> 8 != 0) { at += Math.Max(6, len); continue; } int n = U16(k, at + 6), p = at + 14;
            if ((cover & 7) == 1) for (int i = 0; i < n && p + i * 6 + 6 <= k.Length; i++) { int v = (short)U16(k, p + i * 6 + 4); var key = (U16(k, p + i * 6), U16(k, p + i * 6 + 2)); r[key] = (cover & 8) != 0 ? v : r.GetValueOrDefault(key) + v; }
            at = p + n * 6;
        }
        foreach (var z in r.Where(x => x.Value == 0).Select(x => x.Key).ToList()) r.Remove(z); return r;
    }

    static byte[] Gpos(Dictionary<(int, int), int> pairs)
    {
        var sets = Group(pairs); var o = new List<byte>(); void W(int v) { o.Add((byte)(v >> 8)); o.Add((byte)v); } void Tag(string s) { foreach (char c in s) o.Add((byte)c); } string[] scripts = { "DFLT", "cyrl", "grek", "latn" };
        int langs = 2 + scripts.Length * 6, features = 10 + langs + 4 + 8, lookups = features + 2 + 6 + 6;
        W(1); W(0); W(10); W(features); W(lookups);
        W(scripts.Length); foreach (var s in scripts) { Tag(s); W(langs); } // todas apontam para o mesmo idioma padrão
        W(4); W(0); W(0); W(0xFFFF); W(1); W(0);
        W(1); Tag("kern"); W(8); W(0); W(1); W(0);
        W(1); W(4); W(2); W(0); W(1); W(8);
        int at = 10 + sets.Count * 2; W(1); W(at); W(4); W(0); W(sets.Count); int next = at + 4 + sets.Count * 2; foreach (var s in sets.Values) { W(next); next += 2 + s.Count * 4; }
        W(1); W(sets.Count); foreach (int g in sets.Keys) W(g); foreach (var s in sets.Values) { W(s.Count); foreach (var (g, v) in s) { W(g); W(v); } }
        if (next > 0xFFFF) throw new InvalidDataException(Tr("Ajustes demais para uma tabela.")); return o.ToArray();
    }

    static byte[] Write(byte[] kind, SortedDictionary<string, byte[]> tables)
    {
        int n = tables.Count, p = 1, e = 0; while (p * 2 <= n) { p *= 2; e++; } using var m = new MemoryStream(); void W(int v) { m.WriteByte((byte)(v >> 8)); m.WriteByte((byte)v); } void L(uint v) { W((int)(v >> 16)); W((int)(v & 0xFFFF)); }
        static uint Sum(byte[] b) { uint s = 0; for (int i = 0; i < b.Length; i += 4) for (int j = 0; j < 4; j++) s += (uint)(i + j < b.Length ? b[i + j] : 0) << (24 - j * 8); return s; }
        m.Write(kind); W(n); W(p * 16); W(e); W(n * 16 - p * 16); int at = 12 + n * 16, head = 0; if (tables.TryGetValue("head", out var h)) { h = (byte[])h.Clone(); h[8] = h[9] = h[10] = h[11] = 0; tables["head"] = h; }
        foreach (var (tag, b) in tables) { m.Write(System.Text.Encoding.Latin1.GetBytes(tag)); L(Sum(b)); L((uint)at); L((uint)b.Length); if (tag == "head") head = at; at += (b.Length + 3) & ~3; }
        foreach (var b in tables.Values) { m.Write(b); while (m.Length % 4 != 0) m.WriteByte(0); }
        var all = m.ToArray(); if (head > 0) { uint c = 0xB1B0AFBA - Sum(all); for (int j = 0; j < 4; j++) all[head + 8 + j] = (byte)(c >> (24 - j * 8)); } return all;
    }
}