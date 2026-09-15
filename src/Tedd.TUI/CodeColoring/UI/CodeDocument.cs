using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Tedd.TUI.CodeColoring;

public class CodeDocument : StackPanel
{
    private Theme? _theme;
    public Theme Theme
    {
        get => _theme ?? Theme.Default;
        set => _theme = value;
    }

    private StackPanel? _currentLinePanel;

    // Column the next span starts at on the current line; tab stops are measured from it.
    private int _column;

    /// <summary>
    /// Columns between tab stops when code containing tab characters is laid out: a tab advances
    /// to the next multiple of this width, the way editors indent, instead of occupying a single
    /// cell. Defaults to 4; values below 1 are treated as 1.
    /// </summary>
    public int TabSize
    {
        get;
        set => field = Math.Max(1, value);
    } = 4;

    public CodeDocument()
    {
        Orientation = Orientation.Vertical;
    }

    public void SetCode(string code, string language)
    {
        // Reset
        Children.Clear(); // StackPanel exposes Children via property but as IList usually read-only?
        // Tedd.TUI.StackPanel: public IList<UIElement> Children => _children;
        // List<T> supports Clear().
        Children.Clear();
        _column = 0;

        if (string.IsNullOrEmpty(code)) return;

        // Initialize first line
        _currentLinePanel = new StackPanel { Orientation = Orientation.Horizontal, Height = 1 };
        AddChild(_currentLinePanel);

        var grammar = LanguageRegistry.GetGrammar(language);
        if (grammar == null)
        {
            // Render plain text
            RenderText(code, "text");
            return;
        }

        var tokens = PrismTokenizer.Tokenize(code, grammar);

        foreach (var token in tokens)
        {
            RenderToken(token, "text");
        }
    }

    private void RenderToken(Token token, string parentType)
    {
        // Determine effective type for this token
        // If this token is "text", it inherits parentType.
        // If it has a specific type (e.g. "keyword"), it overrides parentType (unless we want to merge styles, which we can't easily do with ConsoleColor).
        // So we use token.Type unless it is "text".

        string type = token.Type == "text" ? parentType : token.Type;

        // Prism aliases map grammar-specific token names onto standard theme names
        // (e.g. "annotation" -> "punctuation"); use the alias when the theme has no
        // entry for the primary type.
        if (token.Alias != null && !Theme.TokenColors.ContainsKey(type) && Theme.TokenColors.ContainsKey(token.Alias))
        {
            type = token.Alias;
        }

        if (token.Content is List<Token> nestedTokens)
        {
            foreach (var nested in nestedTokens)
            {
                RenderToken(nested, type);
            }
        }
        else if (token.Content is string text)
        {
            RenderText(text, type);
        }
        else if (token.TextContent != null) // Fallback if Content is string but not matched by pattern above (should cover string)
        {
            RenderText(token.TextContent, type);
        }
    }

    private void RenderText(string text, string type)
    {
        if (string.IsNullOrEmpty(text)) return;

        ReadOnlySpan<char> remaining = text.AsSpan();

        while (!remaining.IsEmpty)
        {
            int newlineIndex = remaining.IndexOfAny('\r', '\n');

            if (newlineIndex == -1)
            {
                // No more newlines, add remaining text
                AddSpan(_currentLinePanel, remaining.ToString(), type);
                break;
            }

            // Add text before newline
            if (newlineIndex > 0)
            {
                AddSpan(_currentLinePanel, remaining.Slice(0, newlineIndex).ToString(), type);
            }

            // Handle newline - check for \r\n
            if (remaining[newlineIndex] == '\r' && newlineIndex + 1 < remaining.Length && remaining[newlineIndex + 1] == '\n')
            {
                // Windows newline, skip 2 chars
                remaining = remaining.Slice(newlineIndex + 2);
            }
            else
            {
                // \r or \n
                remaining = remaining.Slice(newlineIndex + 1);
            }

            // Start new line
            _currentLinePanel = new StackPanel { Orientation = Orientation.Horizontal, Height = 1 };
            AddChild(_currentLinePanel);
            _column = 0;
        }
    }

    private void AddSpan(StackPanel line, string text, string type)
    {
        if (string.IsNullOrEmpty(text)) return;

        text = ExpandTabs(text);
        _column += text.Length;

        var color = Theme.GetColor(type);

        var span = new TextBlock
        {
            Text = text,
            Foreground = color
        };
        line.AddChild(span);
    }

    // Intent: lay tab-indented code out on tab stops.
    // Why:
    // - A tab used to reach the cell grid as a raw '\t' in a single cell: indentation collapsed
    //   to one column per tab, and surfaces that draw text runs expanded the tab on their own (a
    //   DOM row under `white-space: pre`, a WPF text run, the legacy console) and pushed the rest
    //   of the line over the code block's frame and the scrollbar beyond it.
    // Constraints/Invariants:
    // - Stops are measured from the start of the line, so a tab after a highlighted token still
    //   lands where an editor would put it.
    private string ExpandTabs(string text)
    {
        if (text.IndexOf('\t') < 0) return text;

        var expanded = new StringBuilder(text.Length + TabSize * 2);
        int column = _column;
        foreach (char c in text)
        {
            if (c == '\t')
            {
                int spaces = TabSize - (column % TabSize);
                expanded.Append(' ', spaces);
                column += spaces;
            }
            else
            {
                expanded.Append(c);
                column++;
            }
        }
        return expanded.ToString();
    }
}
