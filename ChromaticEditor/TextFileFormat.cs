using System.Globalization;
using System.Text;

namespace ChromaticEditor;

public enum TextEncodingKind
{
    Utf8,
    Utf8Bom,
    Utf16LittleEndian,
    Utf16BigEndian,
    Ansi
}

public enum LineEnding
{
    CrLf,
    Lf,
    Cr
}

/// <summary>How a file is stored on disk. The editor always works with CRLF text internally.</summary>
public sealed record TextFileFormat(TextEncodingKind Encoding, LineEnding LineEnding)
{
    public static TextFileFormat Default { get; } = new(TextEncodingKind.Utf8, LineEnding.CrLf);

    public static IReadOnlyList<TextEncodingKind> Encodings { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Utf8Bom, TextEncodingKind.Utf16LittleEndian,
         TextEncodingKind.Utf16BigEndian, TextEncodingKind.Ansi];

    public static string EncodingLabel(TextEncodingKind kind) => kind switch
    {
        TextEncodingKind.Utf8 => "UTF-8",
        TextEncodingKind.Utf8Bom => "UTF-8 with BOM",
        TextEncodingKind.Utf16LittleEndian => "UTF-16 LE",
        TextEncodingKind.Utf16BigEndian => "UTF-16 BE",
        _ => $"ANSI ({TextFileCodec.AnsiEncoding.WebName})"
    };

    public static string LineEndingLabel(LineEnding ending) => ending switch
    {
        LineEnding.CrLf => "Windows (CRLF)",
        LineEnding.Lf => "Unix (LF)",
        _ => "Macintosh (CR)"
    };
}

public static class TextFileCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    static TextFileCodec() => System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The Windows "ANSI" code page for the current language, such as windows-1250 or windows-1252.</summary>
    public static Encoding AnsiEncoding
    {
        get
        {
            int codePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
            try { return System.Text.Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                return System.Text.Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            }
        }
    }

    /// <summary>
    /// Reads a file's bytes. A byte order mark decides the encoding; otherwise the bytes are UTF-8 if they are
    /// valid UTF-8, else ANSI. The returned text uses CRLF line breaks; the format remembers the original ones.
    /// </summary>
    public static (string Text, TextFileFormat Format) Decode(byte[] bytes)
    {
        ReadOnlySpan<byte> data = bytes;
        TextEncodingKind kind;
        string text;
        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            kind = TextEncodingKind.Utf8Bom;
            text = StrictUtf8.GetString(data[3..]);
        }
        else if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            kind = TextEncodingKind.Utf16LittleEndian;
            text = new UnicodeEncoding(false, false, true).GetString(data[2..]);
        }
        else if (data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            kind = TextEncodingKind.Utf16BigEndian;
            text = new UnicodeEncoding(true, false, true).GetString(data[2..]);
        }
        else
        {
            try
            {
                text = StrictUtf8.GetString(data);
                kind = TextEncodingKind.Utf8;
            }
            catch (DecoderFallbackException)
            {
                text = AnsiDecoder().GetString(data);
                kind = TextEncodingKind.Ansi;
            }
        }
        return (ToCrLf(text), new TextFileFormat(kind, DetectLineEnding(text)));
    }

    /// <summary>Converts the editor's text to the file's line breaks and encoding.</summary>
    /// <exception cref="EncoderFallbackException">A character can't be stored in the chosen encoding (ANSI).</exception>
    public static byte[] Encode(string text, TextFileFormat format)
    {
        string converted = ConvertLineEndings(text, format.LineEnding);
        (Encoding encoding, byte[] preamble) = format.Encoding switch
        {
            TextEncodingKind.Utf8 => ((Encoding)StrictUtf8, Array.Empty<byte>()),
            TextEncodingKind.Utf8Bom => (StrictUtf8, new byte[] { 0xEF, 0xBB, 0xBF }),
            TextEncodingKind.Utf16LittleEndian => (new UnicodeEncoding(false, false, true), new byte[] { 0xFF, 0xFE }),
            TextEncodingKind.Utf16BigEndian => (new UnicodeEncoding(true, false, true), new byte[] { 0xFE, 0xFF }),
            _ => (AnsiEncoding, Array.Empty<byte>())
        };
        byte[] body = encoding.GetBytes(converted);
        return [.. preamble, .. body];
    }

    /// <summary>The first character the chosen encoding can't store, or null when all of them fit.</summary>
    public static char? FirstUnencodable(string text, TextEncodingKind kind)
    {
        if (kind != TextEncodingKind.Ansi) return null;
        Encoding ansi = AnsiEncoding;
        foreach (char character in text)
        {
            try { ansi.GetByteCount([character]); }
            catch (EncoderFallbackException) { return character; }
        }
        return null;
    }

    /// <summary>The most common line break in the text; CRLF when there are none.</summary>
    public static LineEnding DetectLineEnding(string text)
    {
        int crlf = 0, lf = 0, cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') { crlf++; i++; }
                else cr++;
            }
            else if (text[i] == '\n') lf++;
        }
        if (lf > crlf && lf >= cr) return LineEnding.Lf;
        if (cr > crlf && cr > lf) return LineEnding.Cr;
        return LineEnding.CrLf;
    }

    public static string ToCrLf(string text) => ConvertLineEndings(text, LineEnding.CrLf);

    public static string ConvertLineEndings(string text, LineEnding ending)
    {
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        return ending switch
        {
            LineEnding.CrLf => normalized.Replace("\n", "\r\n"),
            LineEnding.Cr => normalized.Replace('\n', '\r'),
            _ => normalized
        };
    }

    /// <summary>Characters as Notepad counts them: a line break counts as one.</summary>
    public static int CountCharacters(string text)
    {
        int count = text.Length;
        for (int i = 0; i + 1 < text.Length; i++)
            if (text[i] == '\r' && text[i + 1] == '\n') count--;
        return count;
    }

    private static Encoding AnsiDecoder()
    {
        int codePage = AnsiEncoding.CodePage;
        // Decoding never fails: every byte maps to some character (undefined ones become U+FFFD).
        return System.Text.Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
    }
}
