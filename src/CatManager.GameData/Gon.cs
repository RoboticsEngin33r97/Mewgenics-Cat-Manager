// GON tokenizer/parser ported from MewTree src/build_tree.py (MIT, Copyright (c) 2026 MewTree authors),
// extended to keep the comment that follows an opening brace (mutation names live there).
using System.Text;

namespace CatManager.GameData;

/// <summary>A GON value: a scalar string, a list, or an object.</summary>
public abstract record GonValue;

public sealed record GonScalar(string Value) : GonValue;

public sealed record GonList(IReadOnlyList<GonValue> Items) : GonValue;

/// <summary>A GON object. Keys keep file order; a repeated key keeps the last value (as the game's loader does for lookups).</summary>
public sealed record GonObject(IReadOnlyList<KeyValuePair<string, GonValue>> Entries, string? Comment) : GonValue
{
    private Dictionary<string, GonValue>? _index;

    public GonValue? this[string key]
    {
        get
        {
            _index ??= Entries.GroupBy(e => e.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.Ordinal);
            return _index.GetValueOrDefault(key);
        }
    }

    public string? Str(string key) => this[key] is GonScalar s ? s.Value : null;
    public GonObject? Obj(string key) => this[key] as GonObject;
}

/// <summary>Parser for Glaiel Object Notation (the game's data file format).</summary>
public static class GonParser
{
    private enum Kind { Open, Close, ListOpen, ListClose, Text, Comment }

    private readonly record struct Token(Kind Kind, string Text);

    public static GonObject Parse(string text) => Parse(text, lenient: false);

    /// <param name="lenient">
    /// Skip a value that has no key (an object or list where a key belongs) instead of failing. The game's large sound
    /// file has a few such slips, which the game itself tolerates.
    /// </param>
    public static GonObject Parse(string text, bool lenient)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = Tokenize(text).ToList();
        var pos = 0;
        return ReadObject(tokens, ref pos, topLevel: true, comment: null, lenient, depth: 0);
    }

    /// <summary>
    /// Deepest nesting of objects and lists accepted. The game's files nest a handful of levels; the limit turns a
    /// damaged or hostile file into a <see cref="FormatException"/> instead of a stack overflow, which would end the
    /// process without a chance to recover.
    /// </summary>
    public const int MaxDepth = 256;

    /// <summary>Reads the entries of an object up to its closing brace (or the end of the file at top level).</summary>
    /// <param name="t">All tokens of the file.</param>
    /// <param name="pos">Index of the first token after the opening brace; left after the closing brace.</param>
    /// <param name="topLevel">True for the file itself, which has no braces and tolerates stray closing braces.</param>
    /// <param name="comment">The comment that followed the opening brace, kept on the object.</param>
    /// <param name="lenient">See <see cref="Parse(string, bool)"/>.</param>
    /// <param name="depth">Nesting depth of this object.</param>
    private static GonObject ReadObject(List<Token> t, ref int pos, bool topLevel, string? comment, bool lenient, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException($"GON: nested deeper than {MaxDepth} levels");
        }

        var entries = new List<KeyValuePair<string, GonValue>>();
        while (pos < t.Count)
        {
            var tk = t[pos];
            if (tk.Kind == Kind.Comment)
            {
                pos++;
                continue;
            }

            if (tk.Kind == Kind.Close)
            {
                pos++;
                if (topLevel)
                {
                    continue; // stray brace: tolerate like the reference parser
                }

                break;
            }

            if (tk.Kind != Kind.Text && lenient && tk.Kind is Kind.Open or Kind.ListOpen)
            {
                _ = ReadValue(t, ref pos, lenient, depth);
                continue;
            }

            if (tk.Kind != Kind.Text)
            {
                throw new FormatException($"GON: expected a key, found '{tk.Text}'");
            }

            pos++;
            entries.Add(new(tk.Text, ReadValue(t, ref pos, lenient, depth)));
        }

        return new GonObject(entries, comment);
    }

    /// <summary>Reads one value (scalar, list or object) starting at <paramref name="pos"/>, skipping comments.</summary>
    /// <param name="depth">Nesting depth of the container that holds this value.</param>
    private static GonValue ReadValue(List<Token> t, ref int pos, bool lenient, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException($"GON: nested deeper than {MaxDepth} levels");
        }

        while (pos < t.Count && t[pos].Kind == Kind.Comment)
        {
            pos++;
        }

        if (pos >= t.Count)
        {
            throw new FormatException("GON: value missing at end of file");
        }

        var tk = t[pos++];
        switch (tk.Kind)
        {
            case Kind.Open:
                string? comment = null;
                if (pos < t.Count && t[pos].Kind == Kind.Comment)
                {
                    comment = t[pos].Text;
                }

                return ReadObject(t, ref pos, topLevel: false, comment, lenient, depth + 1);
            case Kind.ListOpen:
                var items = new List<GonValue>();
                while (pos < t.Count && t[pos].Kind != Kind.ListClose)
                {
                    if (t[pos].Kind == Kind.Comment)
                    {
                        pos++;
                        continue;
                    }

                    items.Add(ReadValue(t, ref pos, lenient, depth + 1));
                }

                pos++;
                return new GonList(items);
            case Kind.Text:
                return new GonScalar(tk.Text);
            default:
                throw new FormatException($"GON: unexpected '{tk.Text}'");
        }
    }

    private static IEnumerable<Token> Tokenize(string s)
    {
        var i = 0;
        var n = s.Length;
        while (i < n)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c) || c == ',')
            {
                i++;
            }
            else if (c == '/' && i + 1 < n && s[i + 1] == '/')
            {
                var end = s.IndexOf('\n', i);
                end = end < 0 ? n : end;
                yield return new Token(Kind.Comment, s[(i + 2)..end].Trim());
                i = end;
            }
            else if (c == '/' && i + 1 < n && s[i + 1] == '*')
            {
                var end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? n : end + 2;
            }
            else if (c is '{')
            {
                i++;
                yield return new Token(Kind.Open, "{");
            }
            else if (c is '}')
            {
                i++;
                yield return new Token(Kind.Close, "}");
            }
            else if (c is '[')
            {
                i++;
                yield return new Token(Kind.ListOpen, "[");
            }
            else if (c is ']')
            {
                i++;
                yield return new Token(Kind.ListClose, "]");
            }
            else if (c == '"')
            {
                var sb = new StringBuilder();
                var j = i + 1;
                while (j < n && s[j] != '"')
                {
                    if (s[j] == '\\' && j + 1 < n)
                    {
                        sb.Append(s[j + 1]);
                        j += 2;
                    }
                    else
                    {
                        sb.Append(s[j++]);
                    }
                }

                yield return new Token(Kind.Text, sb.ToString());
                i = j + 1;
            }
            else
            {
                var j = i;
                while (j < n && !char.IsWhiteSpace(s[j]) && s[j] is not ('{' or '}' or '[' or ']' or ',' or '"')
                       && !(s[j] == '/' && j + 1 < n && s[j + 1] is '/' or '*'))
                {
                    j++;
                }

                yield return new Token(Kind.Text, s[i..j]);
                i = j;
            }
        }
    }
}
