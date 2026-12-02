using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Text.Json;

namespace CSLittleHelper;

/// <summary>
/// PowerShell script editor with line numbers and basic syntax highlighting.
/// </summary>
internal sealed class ScriptEditor : Control
{
    private string _text = string.Empty;
    private int _firstVisibleLine = 0;
    private int _lineHeight = 20;
    private int _charWidth = 9;
    private int _marginWidth = 50;
    private Point _scrollPosition = Point.Empty;
    private int _caretLine = 0;
    private int _caretColumn = 0;
    private bool _caretVisible = true;
    private readonly System.Windows.Forms.Timer _caretTimer = new() { Interval = 530 };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new string Text
    {
        get => _text;
        set { _text = value ?? string.Empty; UpdateCaretFromPosition(); Invalidate(); }
    }

    public new event EventHandler? TextChanged;

    public ScriptEditor()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        Font = new Font("Cascadia Code", 10F, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        _caretTimer.Tick += (_, _) => { if (Focused) { _caretVisible = !_caretVisible; InvalidateCaret(); } };
        _caretTimer.Start();
        UpdateFontMetrics();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateFontMetrics();
    }

    private void UpdateFontMetrics()
    {
        using var g = CreateGraphics();
        var size = TextRenderer.MeasureText("M", Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        _charWidth = size.Width;
        _lineHeight = size.Height + 2;
        _marginWidth = (int)(_charWidth * 4.5);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        HandleKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        SetCaretFromMouse(e.Location);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _firstVisibleLine = Math.Max(0, _firstVisibleLine - e.Delta / 120 * 3);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        g.Clear(BackColor);

        // Line number margin background
        using var marginBrush = new SolidBrush(Theme.SurfaceAlt);
        g.FillRectangle(marginBrush, 0, 0, _marginWidth, Height);

        // Margin separator
        using var sepPen = new Pen(Theme.Border);
        g.DrawLine(sepPen, _marginWidth - 1, 0, _marginWidth - 1, Height);

        var visibleLines = Height / _lineHeight + 2;
        var lines = _text.Split('\n');

        for (int i = 0; i < visibleLines; i++)
        {
            var lineIndex = _firstVisibleLine + i;
            var y = i * _lineHeight;

            if (lineIndex >= lines.Length) break;

            // Line number
            var lineNum = (lineIndex + 1).ToString();
            using var numBrush = new SolidBrush(lineIndex == _caretLine ? Theme.Accent : Theme.TextMuted);
            var numSize = TextRenderer.MeasureText(lineNum, Font);
            g.DrawString(lineNum, Font, numBrush, _marginWidth - 10 - numSize.Width, y + 1);

            // Line text with basic highlighting
            DrawHighlightedLine(g, lines[lineIndex], y, lineIndex == _caretLine);
        }

        // Caret
        if (Focused && _caretVisible)
        {
            var caretX = _marginWidth + _caretColumn * _charWidth;
            var caretY = (_caretLine - _firstVisibleLine) * _lineHeight;
            if (caretY >= 0 && caretY < Height)
            {
                using var caretPen = new Pen(Theme.Accent, 2);
                g.DrawLine(caretPen, caretX, caretY, caretX, caretY + _lineHeight);
            }
        }
    }

    private void DrawHighlightedLine(Graphics g, string line, int y, bool isCurrentLine)
    {
        if (isCurrentLine)
        {
            using var lineBrush = new SolidBrush(Color.FromArgb(30, Theme.Accent));
            g.FillRectangle(lineBrush, _marginWidth, y, Width - _marginWidth, _lineHeight);
        }

        // Very basic tokenization for highlighting
        var tokens = Tokenize(line);
        var x = _marginWidth + 4;

        foreach (var (token, kind) in tokens)
        {
            var color = kind switch
            {
                TokenKind.Keyword => Theme.Accent,
                TokenKind.String => Theme.Success,
                TokenKind.Comment => Theme.TextMuted,
                TokenKind.Variable => Theme.Warning,
                TokenKind.Number => Theme.InfoText,
                TokenKind.Operator => Theme.TextSecondary,
                _ => ForeColor
            };
            using var brush = new SolidBrush(color);
            var size = TextRenderer.MeasureText(token, Font);
            g.DrawString(token, Font, brush, x, y + 1);
            x += size.Width;
        }
    }

    private static IEnumerable<(string Token, TokenKind Kind)> Tokenize(string line)
    {
        var keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "if", "else", "elseif", "switch", "case", "default", "break", "continue",
            "for", "foreach", "while", "do", "until", "return", "exit", "throw", "try", "catch", "finally", "trap",
            "function", "filter", "param", "begin", "process", "end", "dynamicparam",
            "new", "using", "namespace", "class", "enum", "hidden", "static",
            "public", "private", "protected", "internal", "readonly", "const",
            "and", "or", "not", "xor", "band", "bor", "bxor", "bnot",
            "is", "isnot", "as", "contains", "notcontains", "in", "notin",
            "eq", "ne", "gt", "ge", "lt", "le", "like", "notlike", "match", "notmatch",
            "replace", "split", "join"
        };

        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];

            // Whitespace
            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                yield return (line.Substring(start, i - start), TokenKind.None);
                continue;
            }

            // Comment
            if (c == '#')
            {
                yield return (line.Substring(i), TokenKind.Comment);
                yield break;
            }

            // String
            if (c == '"' || c == '\'')
            {
                char quote = c;
                int start = i;
                i++;
                while (i < line.Length && line[i] != quote)
                {
                    if (line[i] == '`' && i + 1 < line.Length) i += 2;
                    else i++;
                }
                if (i < line.Length) i++;
                yield return (line.Substring(start, i - start), TokenKind.String);
                continue;
            }

            // Variable
            if (c == '$')
            {
                int start = i;
                i++;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_' || line[i] == ':')) i++;
                yield return (line.Substring(start, i - start), TokenKind.Variable);
                continue;
            }

            // Number
            if (char.IsDigit(c))
            {
                int start = i;
                while (i < line.Length && (char.IsDigit(line[i]) || line[i] == '.')) i++;
                yield return (line.Substring(start, i - start), TokenKind.Number);
                continue;
            }

            // Operator
            if ("=+-*/%<>()[]{},.;:".Contains(c))
            {
                yield return (c.ToString(), TokenKind.Operator);
                i++;
                continue;
            }

            // Identifier / keyword
            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_' || line[i] == '-')) i++;
                var token = line.Substring(start, i - start);
                yield return (token, keywords.Contains(token) ? TokenKind.Keyword : TokenKind.None);
                continue;
            }

            // Unknown char
            yield return (c.ToString(), TokenKind.None);
            i++;
        }
    }

    private void HandleKeyDown(KeyEventArgs e)
    {
        var lines = _text.Split('\n');
        bool handled = true;

        switch (e.KeyCode)
        {
            case Keys.Left:
                if (_caretColumn > 0) _caretColumn--;
                else if (_caretLine > 0) { _caretLine--; _caretColumn = lines[_caretLine].Length; }
                break;
            case Keys.Right:
                if (_caretColumn < lines[_caretLine].Length) _caretColumn++;
                else if (_caretLine < lines.Length - 1) { _caretLine++; _caretColumn = 0; }
                break;
            case Keys.Up:
                if (_caretLine > 0) { _caretLine--; _caretColumn = Math.Min(_caretColumn, lines[_caretLine].Length); }
                break;
            case Keys.Down:
                if (_caretLine < lines.Length - 1) { _caretLine++; _caretColumn = Math.Min(_caretColumn, lines[_caretLine].Length); }
                break;
            case Keys.Home:
                _caretColumn = 0; break;
            case Keys.End:
                _caretColumn = lines[_caretLine].Length; break;
            case Keys.Enter:
                InsertText("\n");
                break;
            case Keys.Back:
                if (_caretColumn > 0)
                {
                    var line = lines[_caretLine];
                    lines[_caretLine] = line.Remove(_caretColumn - 1, 1);
                    _caretColumn--;
                    _text = string.Join("\n", lines);
                    TextChanged?.Invoke(this, EventArgs.Empty);
                }
                else if (_caretLine > 0)
                {
                    var prevLen = lines[_caretLine - 1].Length;
                    lines[_caretLine - 1] += lines[_caretLine];
                    var newLines = lines.Where((_, idx) => idx != _caretLine).ToArray();
                    _text = string.Join("\n", newLines);
                    _caretLine--;
                    _caretColumn = prevLen;
                    TextChanged?.Invoke(this, EventArgs.Empty);
                }
                break;
            case Keys.Delete:
                if (_caretColumn < lines[_caretLine].Length)
                {
                    var line = lines[_caretLine];
                    lines[_caretLine] = line.Remove(_caretColumn, 1);
                    _text = string.Join("\n", lines);
                    TextChanged?.Invoke(this, EventArgs.Empty);
                }
                else if (_caretLine < lines.Length - 1)
                {
                    lines[_caretLine] += lines[_caretLine + 1];
                    var newLines = lines.Where((_, idx) => idx != _caretLine + 1).ToArray();
                    _text = string.Join("\n", newLines);
                    TextChanged?.Invoke(this, EventArgs.Empty);
                }
                break;
            case Keys.Tab:
                InsertText("    ");
                break;
            default:
                handled = false;
                break;
        }

        if (handled)
        {
            EnsureCaretVisible();
            Invalidate();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!char.IsControl(e.KeyChar))
        {
            InsertText(e.KeyChar.ToString());
            Invalidate();
            e.Handled = true;
        }
    }

    private void InsertText(string text)
    {
        var lines = _text.Split('\n');
        var line = lines[_caretLine];
        lines[_caretLine] = line.Insert(_caretColumn, text);
        _caretColumn += text.Length;
        _text = string.Join("\n", lines);
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetCaretFromMouse(Point location)
    {
        var lines = _text.Split('\n');
        var lineIndex = _firstVisibleLine + location.Y / _lineHeight;
        _caretLine = Math.Clamp(lineIndex, 0, lines.Length - 1);
        var col = (location.X - _marginWidth) / _charWidth;
        _caretColumn = Math.Clamp(col, 0, lines[_caretLine].Length);
        Invalidate();
    }

    private void UpdateCaretFromPosition()
    {
        // Keep caret at end of text
        var lines = _text.Split('\n');
        _caretLine = lines.Length - 1;
        _caretColumn = lines[_caretLine].Length;
    }

    private void EnsureCaretVisible()
    {
        if (_caretLine < _firstVisibleLine)
            _firstVisibleLine = _caretLine;
        else if (_caretLine >= _firstVisibleLine + Height / _lineHeight)
            _firstVisibleLine = _caretLine - Height / _lineHeight + 1;
    }

    private void InvalidateCaret()
    {
        var caretY = (_caretLine - _firstVisibleLine) * _lineHeight;
        if (caretY >= 0 && caretY < Height)
            Invalidate(new Rectangle(_marginWidth + _caretColumn * _charWidth, caretY, 2, _lineHeight));
    }
}

internal enum TokenKind
{
    None,
    Keyword,
    String,
    Comment,
    Variable,
    Number,
    Operator
}