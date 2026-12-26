using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using static Faixa.TitleDoc;

namespace Faixa;

public partial class MainWindow
{
    /// <summary>
    /// Escrever direto no palco. Um campo invisível recebe o teclado, com acentos, colar e desfazer;
    /// quem desenha as letras é o próprio título, então a tarja, a sombra e a compressão acompanham.
    /// </summary>
    partial class StageView
    {
        static readonly string Tip = Tr("Editando o texto. Esc ou um clique fora termina.");
        XElement text; bool wasStatic, typed, filling, blinkOn; int grab = -1; (int Index, Rect At)[] stops;
        readonly DrawingVisual mark = new(); readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(530) };
        readonly TextBox pen = new() { Opacity = 0, AcceptsReturn = true, BorderThickness = new(0), Padding = new(0), IsTabStop = false, Visibility = Visibility.Collapsed };
        public Canvas PenHost { get; private set; }
        public XElement Editing => text;
        public TextBox TestPen => pen;
        public bool TestClean => mark.Drawing == null || mark.Drawing.Bounds.IsEmpty;

        void InitText()
        {
            PenHost = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Children = { pen } };
            blink.Tick += (_, _) => { blinkOn = !blinkOn; Mark(); };
            pen.TextChanged += (_, _) => Typed(); pen.SelectionChanged += (_, _) => { blinkOn = true; Mark(); };
            pen.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape || e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { EndText(); e.Handled = true; } };
            pen.LostKeyboardFocus += (_, e) => { if (e.NewFocus != null) EndText(false); }; // trocar de programa não encerra
        }

        /// <summary>Começa a escrever neste texto, com tudo selecionado.</summary>
        public bool EditText(XElement o)
        {
            EndText(); if (o == null || o.Name != "TextBlock" || !Free(o)) return false; if (SameText.Source(o) is { } from) { if (from.Name == "TextBlock" && Free(from) && !NowText.On(from)) o = from; else { m.hint = TrF($"Este texto copia \"{Str(from, "Name")}\". Para mudar, escreva lá."); m.RefreshAll(); return false; } } if (NowText.On(o)) { m.hint = Tr("Este texto mostra a hora sozinho. Para escrever nele, desligue a hora automática na aba Início."); m.RefreshAll(); return false; }
            m.Stop(); if (m.tool != null) m.PickTool(null); if (m.sel != o) m.Select(o);
            wasStatic = m.showStatic; m.showStatic = true; text = o; typed = false; grab = -1; // na pose final, para o texto estar sempre à vista
            filling = true; pen.IsUndoEnabled = false; pen.Text = Str(o, "Text"); pen.IsUndoEnabled = true; filling = false;
            pen.Visibility = Visibility.Visible; blinkOn = true; blink.Start(); m.hint = Tip; m.RefreshAll(); pen.Focus(); pen.SelectAll(); return true;
        }
        /// <summary>Termina a edição. O texto já está gravado a cada tecla.</summary>
        public void EndText(bool rebuild = true)
        {
            if (text == null) return; bool did = typed; text = null; typed = false; blink.Stop(); if (grab >= 0) { grab = -1; ReleaseMouseCapture(); }
            if (pen.IsKeyboardFocused) Focus(); pen.Visibility = Visibility.Collapsed; if (!wasStatic) m.showStatic = false; if (m.hint == Tip) m.hint = null;
            if (did && rebuild) m.BuildProps(); m.RefreshAll();
        }
        /// <summary>Outra alteração entrou no desfazer: o que for digitado depois é um passo novo.</summary>
        public void NewStep() => typed = false;
        void Typed()
        {
            if (filling || text == null || pen.Text == Str(text, "Text")) return; if (!typed) { m.PushUndo(); typed = true; m.hint = Tip; }
            text.SetAttributeValue("Text", pen.Text); Follow.TextChanged(text); m.textSync?.Invoke(pen.Text); m.Changed(false, false);
        }

        // ---------- geometria ----------
        /// <summary>Do espaço do texto para a tela, passando pelas camadas de fora.</summary>
        Matrix Map(XElement o)
        {
            var k = Renderer.ToComp(o, CompOf(o));
            for (var c = CompOf(o); c.Parent?.Parent is { } l && l.Name == "Layer"; c = CompOf(l)) { var b = Renderer.Box(l); k.Scale(b.Width / Math.Max(1, Num(c, "Width", b.Width)), b.Height / Math.Max(1, Num(c, "Height", b.Height))); k.Append(Renderer.ToComp(l, CompOf(l))); }
            k.Scale(zoom, zoom); k.Translate(pan.X, pan.Y); return k;
        }
        Point? Inside(XElement o, Point p) { var k = Map(o); if (!k.HasInverse) return null; k.Invert(); return k.Transform(p); }
        static Rect Full(XElement o) => new(Renderer.Box(o).Size);
        static bool Free(XElement o) => o.AncestorsAndSelf().Where(IsObject).All(x => Str(x, "Visible") != "False" && Str(x, "Locked") != "True");
        /// <summary>Texto debaixo do ponteiro, inclusive dentro de camadas. O que está escrito ganha da caixa vazia.</summary>
        XElement TextAt(Point p)
        {
            var all = m.doc.AllObjects().Where(o => o.Name == "TextBlock" && Free(o)).Select(o => (O: o, At: Inside(o, p))).Where(x => x.At != null).ToList();
            XElement Pick(Func<XElement, Rect> area) { var hit = all.Where(x => area(x.O).Contains(x.At.Value)).Select(x => x.O).ToList(); return hit.Contains(m.sel) ? m.sel : hit.LastOrDefault(); }
            return Pick(Renderer.TextRect) ?? Pick(Full);
        }
        bool OverText(Point p) => Inside(text, p) is { } q && (Near(Full(text)).Contains(q) || Near(Renderer.TextRect(text)).Contains(q)); static Rect Near(Rect r) { if (!r.IsEmpty) r.Inflate(4, 4); return r; } // clicar rente à primeira letra ainda é clicar no texto

        static Rect? Cell(FormattedText ft, double x, double y, int a)
        {
            var s = ft.Text; while (a > 0 && a < s.Length && (char.IsLowSurrogate(s[a]) || char.GetUnicodeCategory(s[a]) == UnicodeCategory.NonSpacingMark)) a--;
            if (a < 0 || a >= s.Length || s[a] is '\r' or '\n') return null; int n = 1; while (a + n < s.Length && (char.IsLowSurrogate(s[a + n]) || char.GetUnicodeCategory(s[a + n]) == UnicodeCategory.NonSpacingMark)) n++;
            var g = ft.BuildHighlightGeometry(new Point(x, y), a, n); return g == null || g.Bounds.IsEmpty ? null : g.Bounds;
        }
        /// <summary>Traço do cursor antes da letra i, no espaço do texto.</summary>
        static Rect CaretAt(XElement o, int i)
        {
            var (ft, x, y, sx, _) = Renderer.LayOf(o, null); Rect At(double cx, Rect r, double k) => new(cx * k, r.Y, 0, r.Height);
            if (Cell(ft, x, y, i) is { } next) return At(next.Left, next, sx); if (Cell(ft, x, y, i - 1) is { } last) return At(last.Right, last, sx);
            // linha vazia: mede com uma letra provisória
            var s = Str(o, "Text"); i = Math.Clamp(i, 0, s.Length); var one = new XElement(o.Name, o.Attributes()); one.SetAttributeValue("Text", s.Insert(i, "x")); var (f2, x2, y2, k2, _) = Renderer.LayOf(one, null);
            return Cell(f2, x2, y2, i) is { } c ? At(Str(o, "TextAlign") switch { "Center" => (c.Left + c.Right) / 2, "Right" => c.Right, _ => c.Left }, c, k2) : new Rect(0, 0, 0, Renderer.Box(o).Height);
        }
        int IndexAt(Point p)
        {
            if (Inside(text, p) is not { } q) return 0; var s = pen.Text; stops ??= StringInfo.ParseCombiningCharacters(s).Append(s.Length).Select(i => (i, CaretAt(text, i))).ToArray();
            return stops.OrderBy(c => Math.Max(0, Math.Max(c.At.Top - q.Y, q.Y - c.At.Bottom))).ThenBy(c => Math.Abs(c.At.X - q.X)).First().Index;
        }

        void Mark()
        {
            using var dc = mark.RenderOpen(); if (text == null) return; var k = Map(text);
            if (pen.SelectionLength > 0)
            {
                var (ft, x, y, sx, _) = Renderer.LayOf(text, null); int a = Math.Min(pen.SelectionStart, ft.Text.Length), n = Math.Min(pen.SelectionLength, ft.Text.Length - a); if (n <= 0) return;
                dc.PushTransform(new MatrixTransform(k)); dc.PushTransform(new ScaleTransform(sx, 1)); dc.DrawGeometry(B("#662F8F98"), null, ft.BuildHighlightGeometry(new Point(x, y), a, n)); dc.Pop(); dc.Pop(); return;
            }
            var c = CaretAt(text, pen.CaretIndex); Point p = k.Transform(c.TopLeft), q = k.Transform(c.BottomLeft); Canvas.SetLeft(pen, p.X); Canvas.SetTop(pen, p.Y); if (!blinkOn) return;
            dc.DrawLine(new Pen(Brushes.White, 4), p, q); dc.DrawLine(new Pen(Ink, 2), p, q); // aparece em fundo claro e escuro
        }
        /// <summary>O campo invisível quebra as linhas como o título, para as setas para cima e para baixo.</summary>
        void FitPen()
        {
            stops = null; if (text == null) { Mark(); return; } bool wrap = Str(text, "TextWordWrapping", "Wrap") != "NoWrap" && Str(text, TitleDoc.Fit) != "Squeeze" && text.Attribute(Follow.Cap) == null;
            pen.FontFamily = Renderer.FaceOf(text).FontFamily; pen.FontSize = Math.Clamp(Num(text, "FontSize", Renderer.DefaultFont), 1, 3000); pen.FontWeight = Str(text, "FontWeight") is "Bold" or "DemiBold" or "ExtraBold" ? FontWeights.Bold : FontWeights.Normal;
            pen.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap; pen.Width = wrap ? Math.Max(10, Renderer.Box(text).Width + 4) : double.NaN; Mark();
        }

        // ---------- mouse ----------
        /// <summary>Trata o clique que é da edição de texto. Falso deixa o palco agir como sempre.</summary>
        bool PressText(Point p, int clicks, bool shift)
        {
            if (text == null) return clicks == 2 && m.tool == null && TextAt(p) is { } hit && EditText(hit);
            if (!OverText(p)) { EndText(); return false; }
            pen.Focus(); int i = IndexAt(p); var s = pen.Text;
            if (clicks >= 3) { pen.SelectAll(); return true; }
            if (clicks == 2) { int a = i, b = i; while (a > 0 && !char.IsWhiteSpace(s[a - 1])) a--; while (b < s.Length && !char.IsWhiteSpace(s[b])) b++; pen.Select(a, b - a); return true; }
            grab = shift ? (i < pen.SelectionStart + pen.SelectionLength ? pen.SelectionStart + pen.SelectionLength : pen.SelectionStart) : i; SelectTo(i); CaptureMouse(); return true;
        }
        void SelectTo(int i) => pen.Select(Math.Min(grab, i), Math.Abs(i - grab));

        // ---------- testes ----------
        public Point TestSpot(int i) { var c = CaretAt(text ?? m.sel, i); return Map(text ?? m.sel).Transform(new Point(c.X, c.Y + c.Height / 2)); }
        public bool TestPress(Point p, int clicks = 1, bool shift = false) { bool ok = PressText(p, clicks, shift); if (!ok) { Down(p); Up(p); } return ok; }
        public void TestSelectTo(Point p) { if (grab >= 0) SelectTo(IndexAt(p)); grab = -1; ReleaseMouseCapture(); }
    }
}