using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CatManager.GameData;

/// <summary>
/// The game's localisation table (data/text/combined.csv): first column KEY, then one column per language
/// ("en", "sp", "fr", "de", "it", "pt-br", "ru", "ko", "ja", "zh-cn"). Only the chosen language and English are kept.
/// </summary>
public sealed partial class GameTextTable
{
    private readonly Dictionary<string, string> _chosen;
    private readonly Dictionary<string, string> _english;

    private GameTextTable(string language, IReadOnlyList<string> languages, Dictionary<string, string> chosen, Dictionary<string, string> english)
    {
        Language = language;
        Languages = languages;
        _chosen = chosen;
        _english = english;
    }

    public string Language { get; }
    public IReadOnlyList<string> Languages { get; }
    public int Count => _english.Count;

    /// <summary>Every text key (English column).</summary>
    public IEnumerable<string> Keys => _english.Keys;

    public static GameTextTable Parse(string csv, string language = "en")
    {
        var rows = Csv.Parse(csv).GetEnumerator();
        if (!rows.MoveNext())
        {
            throw new InvalidDataException("text table is empty");
        }

        var header = rows.Current;
        var en = header.IndexOf("en");
        if (header.Count == 0 || header[0] != "KEY" || en < 0)
        {
            throw new InvalidDataException("text table header does not start with KEY and has no 'en' column");
        }

        var langs = header.Skip(1).Where(h => h != "notes").ToList();
        var col = header.IndexOf(language);
        if (col < 0)
        {
            col = en;
            language = "en";
        }

        var chosen = new Dictionary<string, string>(StringComparer.Ordinal);
        var english = new Dictionary<string, string>(StringComparer.Ordinal);
        while (rows.MoveNext())
        {
            var r = rows.Current;
            if (r.Count <= en || string.IsNullOrEmpty(r[0]))
            {
                continue;
            }

            english[r[0]] = r[en];
            if (col < r.Count && r[col].Length > 0)
            {
                chosen[r[0]] = r[col];
            }
        }

        return new GameTextTable(language, langs, chosen, english);
    }

    /// <summary>Raw text for a key in the chosen language, falling back to English; null if the key is unknown or empty.</summary>
    public string? Raw(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var v = _chosen.GetValueOrDefault(key) ?? _english.GetValueOrDefault(key);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>Text for a key with the game's markup removed ([img:str] becomes "STR", other [tags] are dropped).</summary>
    public string? Get(string? key) => Raw(key) is { } raw ? Clean(raw) : null;

    /// <summary>Dialogue text (NPC lines): like <see cref="Get"/>, but an icon standing alone is written as its name in brackets ("[Comfort]").</summary>
    public string? GetDialogue(string? key) => Raw(key) is { } raw ? Clean(raw, dialogue: true) : null;

    public static string Clean(string text, bool dialogue = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        // An icon right after a word repeats it ("Stimulation[img:stimulation]"): drop it there; elsewhere it stands for the word.
        var s = ImageTag().Replace(text, m => m.Index > 0 && char.IsLetter(text[m.Index - 1]) ? ""
            : dialogue ? "[" + Title(m.Groups[1].Value) + "]" : m.Groups[1].Value.ToUpperInvariant());
        // Keep the bracketed icon names of dialogue: only lowercase tags are markup.
        s = MarkupTag().Replace(s, "");
        s = Placeholder().Replace(s, m => m.Groups[1].Value switch
        {
            "he" => "they", "He" => "They", "his" => "their", "His" => "Their", "him" => "them", "Him" => "Them",
            "himself" => "themself", "catname" => "this cat", "Catname" => "This cat", "itemname" => "this item",
            "stacks" => "X", _ => m.Value,
        });
        s = WebUtility.HtmlDecode(s).Replace('\u00A0', ' ');
        return s.Replace("\\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Trim();
    }

    private static string Title(string name) =>
        string.Join(' ', name.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\[img:([A-Za-z_0-9]+)\]")]
    private static partial Regex ImageTag();

    [GeneratedRegex(@"\[/?[a-z]+(:[^\]]*)?\]")]
    private static partial Regex MarkupTag();
}

/// <summary>Minimal RFC 4180 CSV reader (quoted fields, doubled quotes, newlines inside quotes).</summary>
public static class Csv
{
    public static IEnumerable<List<string>> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                yield return row;
                row = [];
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            yield return row;
        }
    }
}
