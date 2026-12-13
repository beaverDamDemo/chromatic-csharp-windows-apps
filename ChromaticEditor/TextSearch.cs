using System.Text;

namespace ChromaticEditor;

public static class TextSearch
{
    public static int FindNext(string text, string query, int start, bool matchCase)
    {
        if (query.Length == 0) return -1;
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int index = text.IndexOf(query, start, comparison);
        return index >= 0 || start == 0 ? index : text.IndexOf(query, 0, comparison);
    }

    public static (string Text, int Count) ReplaceAll(string text, string query, string replacement, bool matchCase)
    {
        if (query.Length == 0) return (text, 0);
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var result = new StringBuilder();
        int start = 0;
        int count = 0;
        int index;
        while ((index = text.IndexOf(query, start, comparison)) >= 0)
        {
            result.Append(text, start, index - start).Append(replacement);
            start = index + query.Length;
            count++;
        }
        if (count == 0) return (text, 0);
        result.Append(text, start, text.Length - start);
        return (result.ToString(), count);
    }
}
