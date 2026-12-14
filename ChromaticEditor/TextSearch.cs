using System.Text;

namespace ChromaticEditor;

public static class TextSearch
{
    /// <summary>The first match at or after <paramref name="start"/>, wrapping to the top; -1 when there is none.</summary>
    public static int FindNext(string text, string query, int start, bool matchCase, bool wholeWord = false)
    {
        if (query.Length == 0) return -1;
        start = Math.Clamp(start, 0, text.Length);
        int index = IndexOf(text, query, start, matchCase, wholeWord);
        return index >= 0 || start == 0 ? index : IndexOf(text, query, 0, matchCase, wholeWord);
    }

    /// <summary>The last match that ends at or before <paramref name="end"/>, wrapping to the bottom; -1 when there is none.</summary>
    public static int FindPrevious(string text, string query, int end, bool matchCase, bool wholeWord = false)
    {
        if (query.Length == 0) return -1;
        end = Math.Clamp(end, 0, text.Length);
        int index = LastIndexOf(text, query, end, matchCase, wholeWord);
        return index >= 0 || end == text.Length ? index : LastIndexOf(text, query, text.Length, matchCase, wholeWord);
    }

    public static (string Text, int Count) ReplaceAll(string text, string query, string replacement, bool matchCase,
        bool wholeWord = false)
    {
        if (query.Length == 0) return (text, 0);
        var result = new StringBuilder();
        int start = 0;
        int count = 0;
        int index;
        while ((index = IndexOf(text, query, start, matchCase, wholeWord)) >= 0)
        {
            result.Append(text, start, index - start).Append(replacement);
            start = index + query.Length;
            count++;
        }
        if (count == 0) return (text, 0);
        result.Append(text, start, text.Length - start);
        return (result.ToString(), count);
    }

    /// <summary>True when the text at <paramref name="index"/> is the query, and a whole word if required.</summary>
    public static bool IsMatchAt(string text, string query, int index, bool matchCase, bool wholeWord)
    {
        if (query.Length == 0 || index < 0 || index + query.Length > text.Length) return false;
        if (string.Compare(text, index, query, 0, query.Length, Comparison(matchCase)) != 0) return false;
        return !wholeWord || IsWholeWord(text, index, query.Length);
    }

    private static int IndexOf(string text, string query, int start, bool matchCase, bool wholeWord)
    {
        while (start <= text.Length)
        {
            int index = text.IndexOf(query, start, Comparison(matchCase));
            if (index < 0 || !wholeWord || IsWholeWord(text, index, query.Length)) return index;
            start = index + 1;
        }
        return -1;
    }

    private static int LastIndexOf(string text, string query, int end, bool matchCase, bool wholeWord)
    {
        // Matches must end at or before `end`.
        int searchFrom = end - query.Length;
        while (searchFrom >= 0)
        {
            int index = text.LastIndexOf(query, searchFrom + query.Length - 1, searchFrom + query.Length, Comparison(matchCase));
            if (index < 0 || !wholeWord || IsWholeWord(text, index, query.Length)) return index;
            searchFrom = index - 1;
        }
        return -1;
    }

    private static bool IsWholeWord(string text, int index, int length) =>
        (index == 0 || !IsWordCharacter(text[index - 1])) &&
        (index + length >= text.Length || !IsWordCharacter(text[index + length]));

    private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

    private static StringComparison Comparison(bool matchCase) =>
        matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
}
