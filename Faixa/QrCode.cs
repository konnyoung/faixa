using System.Collections.Concurrent;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

/// <summary>Gera o QR Code (ISO 18004, texto em UTF-8, versões 1 a 40) e o desenha como contorno, para ficar nítido em qualquer tamanho.</summary>
public static class QrCode
{
    /// <summary>Margem branca em volta, em quadradinhos. Sem ela, muitos celulares não leem.</summary>
    public const int Quiet = 4;
    // Tabelas da norma, por nível de correção (L, M, Q, H) e versão.
    static readonly int[][] Check =
    {
        new[] { 7,10,15,20,26,18,20,24,30,18,20,24,26,30,22,24,28,30,28,28,28,28,30,30,26,28,30,30,30,30,30,30,30,30,30,30,30,30,30,30 },
        new[] { 10,16,26,18,24,16,18,22,22,26,30,22,22,24,24,28,28,26,26,26,26,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28 },
        new[] { 13,22,18,26,18,24,18,22,20,24,28,26,24,20,30,24,28,28,26,30,28,30,30,30,30,28,30,30,30,30,30,30,30,30,30,30,30,30,30,30 },
        new[] { 17,28,22,16,22,28,26,26,24,28,24,28,22,24,24,30,28,28,26,28,30,24,30,30,30,30,30,30,30,30,30,30,30,30,30,30,30,30,30,30 }
    };
    static readonly int[][] Blocks =
    {
        new[] { 1,1,1,1,1,2,2,2,2,4,4,4,4,4,6,6,6,6,7,8,8,9,9,10,12,12,12,13,14,15,16,17,18,19,19,20,21,22,24,25 },
        new[] { 1,1,1,2,2,4,4,4,5,5,5,8,9,9,10,10,11,13,14,16,17,17,18,20,21,23,25,26,28,29,31,33,35,37,38,40,43,45,47,49 },
        new[] { 1,1,2,2,4,4,6,6,8,8,8,10,12,16,12,17,16,18,21,20,23,23,25,27,29,34,34,35,38,40,43,45,48,51,53,56,59,62,65,68 },
        new[] { 1,1,2,4,4,4,5,6,8,8,11,11,16,16,18,16,19,21,25,25,25,34,30,32,35,37,40,42,45,48,51,54,57,60,63,66,70,74,77,81 }
    };

    /// <summary>Bits livres para dados e correção, já sem os desenhos fixos.</summary>
    static int Room(int v) { int r = (16 * v + 128) * v + 64; if (v >= 2) { int n = v / 7 + 2; r -= (25 * n - 10) * n - 55; if (v >= 7) r -= 36; } return r; }
    static int DataBytes(int v, int level) => Room(v) / 8 - Check[level][v - 1] * Blocks[level][v - 1];
    static bool Fits(int bytes, int v, int level) => 4 + (v < 10 ? 8 : 16) + bytes * 8 <= DataBytes(v, level) * 8;

    /// <summary>Quadradinhos escuros em [linha, coluna], ou null se o texto for vazio ou grande demais.</summary>
    public static bool[,] Encode(string text, int atLeast = 1, int level = -1)
    {
        var data = Encoding.UTF8.GetBytes(text ?? ""); if (data.Length == 0) return null; int v = 0, best = level < 0 ? 1 : level;
        foreach (int l in level < 0 ? new[] { 1, 0 } : new[] { level }) { best = l; v = Enumerable.Range(atLeast, 41 - atLeast).FirstOrDefault(x => Fits(data.Length, x, l)); if (v > 0) break; } if (v == 0) return null;
        if (level < 0) while (best < 3 && Fits(data.Length, v, best + 1)) best++; // correção maior quando cabe no mesmo tamanho

        var bits = new List<bool>(); void Add(int value, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        int total = DataBytes(v, best) * 8; Add(4, 4); Add(data.Length, v < 10 ? 8 : 16); foreach (var b in data) Add(b, 8); Add(0, Math.Min(4, total - bits.Count)); Add(0, (8 - bits.Count % 8) % 8); for (int pad = 0xEC; bits.Count < total; pad ^= 0xEC ^ 0x11) Add(pad, 8);
        var words = new byte[bits.Count / 8]; for (int i = 0; i < bits.Count; i++) if (bits[i]) words[i / 8] |= (byte)(128 >> i % 8);
        return Place(Weave(words, v, best), v, best);
    }

    // ---------- correção de erros ----------
    static int Mul(int a, int b) { int r = 0; for (int i = 7; i >= 0; i--) { r = r << 1 ^ (r >> 7) * 0x11D; r ^= (b >> i & 1) * a; } return r; }
    static byte[] Weave(byte[] data, int v, int level)
    {
        int n = Blocks[level][v - 1], ec = Check[level][v - 1], raw = Room(v) / 8, small = n - raw % n, len = raw / n - ec;
        var gen = new int[ec]; gen[ec - 1] = 1; for (int i = 0, root = 1; i < ec; i++, root = Mul(root, 2)) for (int j = 0; j < ec; j++) { gen[j] = Mul(gen[j], root); if (j + 1 < ec) gen[j] ^= gen[j + 1]; }
        var parts = new List<(byte[] D, int[] E)>(); for (int i = 0, at = 0; i < n; i++)
        {
            var d = data[at..(at += len + (i < small ? 0 : 1))]; var e = new int[ec];
            foreach (var b in d) { int f = b ^ e[0]; Array.Copy(e, 1, e, 0, ec - 1); e[ec - 1] = 0; for (int j = 0; j < ec; j++) e[j] ^= Mul(gen[j], f); } parts.Add((d, e));
        }
        var r = new List<byte>(raw); for (int i = 0; i <= len; i++) foreach (var (d, _) in parts) if (i < d.Length) r.Add(d[i]); for (int i = 0; i < ec; i++) foreach (var (_, e) in parts) r.Add((byte)e[i]); return r.ToArray();
    }

    // ---------- desenho dos quadradinhos ----------
    static bool[,] Place(byte[] words, int v, int level)
    {
        int n = v * 4 + 17; var on = new bool[n, n]; var used = new bool[n, n]; void Set(int y, int x, bool b) { on[y, x] = b; used[y, x] = true; }
        for (int i = 0; i < n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cy, cx) in new[] { (3, 3), (3, n - 4), (n - 4, 3) }) for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) if (cy + dy >= 0 && cy + dy < n && cx + dx >= 0 && cx + dx < n) { int d = Math.Max(Math.Abs(dy), Math.Abs(dx)); Set(cy + dy, cx + dx, d != 2 && d != 4); }
        if (v >= 2)
        {
            int k = v / 7 + 2, step = v == 32 ? 26 : (v * 4 + k * 2 + 1) / (k * 2 - 2) * 2; var at = new int[k]; at[0] = 6; for (int i = k - 1, p = n - 7; i >= 1; i--, p -= step) at[i] = p;
            for (int i = 0; i < k; i++) for (int j = 0; j < k; j++) if (!((i == 0 && j == 0) || (i == 0 && j == k - 1) || (i == k - 1 && j == 0))) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(at[i] + dy, at[j] + dx, Math.Max(Math.Abs(dy), Math.Abs(dx)) != 1);
        }
        void Format(int mask)
        {
            int data = new[] { 1, 0, 3, 2 }[level] << 3 | mask, rem = data; for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537; int f = (data << 10 | rem) ^ 0x5412; bool B(int i) => (f >> i & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(i, 8, B(i)); Set(7, 8, B(6)); Set(8, 8, B(7)); Set(8, 7, B(8)); for (int i = 9; i < 15; i++) Set(8, 14 - i, B(i));
            for (int i = 0; i < 8; i++) Set(8, n - 1 - i, B(i)); for (int i = 8; i < 15; i++) Set(n - 15 + i, 8, B(i)); Set(n - 8, 8, true);
        }
        Format(0); if (v >= 7) { int rem = v; for (int i = 0; i < 12; i++) rem = rem << 1 ^ (rem >> 11) * 0x1F25; int f = v << 12 | rem; for (int i = 0; i < 18; i++) { bool b = (f >> i & 1) != 0; Set(i / 3, n - 11 + i % 3, b); Set(n - 11 + i % 3, i / 3, b); } }
        int w = 0; for (int right = n - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5; bool up = (right + 1 & 2) == 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < 2; j++) { int x = right - j, y = up ? n - 1 - i : i; if (used[y, x] || w >= words.Length * 8) continue; on[y, x] = (words[w >> 3] >> 7 - (w & 7) & 1) != 0; w++; }
        }
        static bool Flip(int m, int y, int x) => m switch { 0 => (x + y) % 2, 1 => y % 2, 2 => x % 3, 3 => (x + y) % 3, 4 => (x / 3 + y / 2) % 2, 5 => x * y % 2 + x * y % 3, 6 => (x * y % 2 + x * y % 3) % 2, _ => ((x + y) % 2 + x * y % 3) % 2 } == 0;
        void Mask(int m) { for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (!used[y, x] && Flip(m, y, x)) on[y, x] = !on[y, x]; }
        int pick = 0, low = int.MaxValue; for (int m = 0; m < 8; m++) { Mask(m); Format(m); int c = Cost(on, n); if (c < low) { low = c; pick = m; } Mask(m); } Mask(pick); Format(pick); return on;
    }
    /// <summary>Quanto a máscara atrapalha a leitura, pelas quatro regras da norma.</summary>
    static int Cost(bool[,] on, int n)
    {
        int cost = 0, dark = 0;
        for (int turn = 0; turn < 2; turn++) for (int a = 0; a < n; a++)
        {
            int run = 0; bool last = false; int seen = 0;
            for (int b = 0; b < n; b++)
            {
                bool c = turn == 0 ? on[a, b] : on[b, a]; if (b > 0 && c == last) { run++; if (run == 5) cost += 3; else if (run > 5) cost++; } else { run = 1; last = c; }
                seen = (seen << 1 | (c ? 1 : 0)) & 0x7FF; if (b >= 10 && seen is 0b10111010000 or 0b00001011101) cost += 40;
            }
        }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (on[y, x]) dark++; if (y > 0 && x > 0 && on[y, x] == on[y - 1, x] && on[y, x] == on[y, x - 1] && on[y, x] == on[y - 1, x - 1]) cost += 3; }
        return cost + (int)(Math.Abs(dark * 100.0 / (n * n) - 50) / 5) * 10;
    }

    // ---------- contorno ----------
    static readonly ConcurrentDictionary<string, (Geometry Shape, int Size)> made = new();
    /// <summary>Parte escura em unidades de quadradinho, sem a margem. Size 0 quando não há código.</summary>
    public static (Geometry Shape, int Size) Shape(string text)
    {
        text = (text ?? "").Trim(); if (made.TryGetValue(text, out var r)) return r; var m = Encode(text); r = m == null ? (Geometry.Empty, 0) : (Trace(m), m.GetLength(0)); if (made.Count > 100) made.Clear(); return made[text] = r;
    }
    /// <summary>Segue as bordas entre claro e escuro. Desenhar quadrado por quadrado deixaria riscos claros entre vizinhos.</summary>
    static Geometry Trace(bool[,] on)
    {
        int n = on.GetLength(0); bool D(int y, int x) => y >= 0 && x >= 0 && y < n && x < n && on[y, x]; var next = new Dictionary<(int X, int Y), Stack<(int X, int Y)>>(); void Edge(int x0, int y0, int x1, int y1) { if (!next.TryGetValue((x0, y0), out var s)) next[(x0, y0)] = s = new(); s.Push((x1, y1)); }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (on[y, x]) { if (!D(y - 1, x)) Edge(x, y, x + 1, y); if (!D(y, x + 1)) Edge(x + 1, y, x + 1, y + 1); if (!D(y + 1, x)) Edge(x + 1, y + 1, x, y + 1); if (!D(y, x - 1)) Edge(x, y + 1, x, y); }
        var g = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var c = g.Open()) foreach (var start in next.Keys.ToList()) while (next[start].Count > 0)
        {
            var path = new List<(int X, int Y)> { start }; var at = next[start].Pop(); while (at != start) { path.Add(at); at = next[at].Pop(); }
            var turns = path.Where((q, i) => { var a = path[(i + path.Count - 1) % path.Count]; var b = path[(i + 1) % path.Count]; return (a.X == q.X) != (q.X == b.X); }).Select(q => new Point(q.X, q.Y)).ToList(); c.BeginFigure(turns[0], true, true); c.PolyLineTo(turns.Skip(1).ToList(), false, false);
        }
        g.Freeze(); return g;
    }

    // ---------- aparência, guardada só no projeto do Faixa ----------
    static string A(string n) => "{" + TitleDoc.Ed.NamespaceName + "}" + n;
    /// <summary>Inner: margem do fundo em volta do código, em quadradinhos. Outer: espaço vazio em volta do fundo, em pixels.</summary>
    public static readonly string Inner = A("QrInner"), Outer = A("QrOuter"), Radius = A("QrRadius"), Ink = A("QrInk"), Back = A("QrBack");
    static readonly string[] Looks = { Inner, Outer, Radius, Ink, Back };
    public static bool Styled(XElement o) => Looks.Any(a => o.Attribute(a) != null);
    public static void Reset(XElement o) { foreach (var a in Looks) o.SetAttributeValue(a, null); }
    static double InnerOf(XElement o) => Math.Clamp(Num(o, Inner, Quiet), 0, 40);
    static Rect Plate(XElement o, double w, double h) { double m = Math.Clamp(Num(o, Outer), 0, Math.Max(0, Math.Min(w, h) / 2 - 1)); return new(m, m, w - m * 2, h - m * 2); }

    /// <summary>Fundo na caixa toda, menos a margem externa, e o código no maior quadrado que cabe dentro dele.</summary>
    public static void Draw(DrawingContext dc, XElement o, double w, double h, Brush flat)
    {
        if (w <= 0 || h <= 0) return; var r = Plate(o, w, h); double round = Math.Clamp(Num(o, Radius), 0, Math.Min(r.Width, r.Height) / 2); dc.DrawRoundedRectangle(flat ?? new SolidColorBrush(Renderer.Col(Str(o, Back, "#FFFFFFFF"))), null, r, round, round);
        if (flat != null) return; var (g, n) = Shape(Str(o, "Text")); if (n == 0) return; double k = Math.Min(r.Width, r.Height) / (n + InnerOf(o) * 2);
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, r.X + (r.Width - n * k) / 2, r.Y + (r.Height - n * k) / 2)); dc.DrawGeometry(new SolidColorBrush(Renderer.Col(Str(o, Ink, "#FF000000"))), null, g); dc.Pop();
    }
    static double Light(Color c) { static double L(byte b) { double v = b / 255.0; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); } return .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B); }
    /// <summary>Recado para quem edita: o que impede ou atrapalha a leitura.</summary>
    public static string Advice(XElement o)
    {
        var text = Str(o, "Text").Trim(); if (text == "") return Tr("Digite o link ou o texto do código."); int n = Shape(text).Size; if (n == 0) return Tr("Texto grande demais para um QR Code. Encurte para gerar.");
        var b = Renderer.Box(o); var r = Plate(o, b.Width, b.Height); var ink = Renderer.Col(Str(o, Ink, "#FF000000")); var back = Renderer.Col(Str(o, Back, "#FFFFFFFF"));
        if (back.A > 200 && (Light(back) + .05) / (Light(ink) + .05) < 3) return Tr("Pode não ler: o código precisa ser bem mais escuro que o fundo.");
        if (back.A <= 200) return Tr("Fundo transparente: só lê se atrás dele for claro e liso.");
        if (InnerOf(o) < 2) return Tr("Pode não ler: margem interna pequena. O recomendado é 4.");
        return Math.Min(r.Width, r.Height) / (n + InnerOf(o) * 2) < 4 ? Tr("Os quadradinhos estão pequenos para ler na TV. Aumente o objeto, diminua as margens ou encurte o link.") : Tr("Para trocar, digite e aperte Enter. Links curtos são mais fáceis de ler.");
    }
}