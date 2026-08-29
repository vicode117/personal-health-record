using System.IO.Compression;
using System.Text;

namespace PersonalHealthRecords.Api.Features.Ai;

/// <summary>
/// Minimal, dependency-free text extraction for simple text-layer PDFs (uncompressed or
/// Flate-compressed content streams, literal and hex strings). It intentionally does not
/// implement CID fonts, encodings beyond PDFDocEncoding/Latin-1, or layout analysis:
/// when extraction yields too little text the extraction service falls back to sending
/// the page image to a vision model instead.
/// </summary>
public static class PdfTextExtractor
{
    private const int MinUsefulLength = 12;

    public static string? ExtractText(byte[] pdf)
    {
        if (pdf.Length < 8 || !pdf.AsSpan().StartsWith("%PDF-"u8))
        {
            return null;
        }

        var text = new StringBuilder();
        var offset = 0;

        while (true)
        {
            var streamStart = IndexOf(pdf, "stream"u8, offset);
            if (streamStart < 0)
            {
                break;
            }

            var contentStart = streamStart + "stream".Length;
            if ((uint)contentStart < (uint)pdf.Length && pdf[contentStart] == (byte)'\r')
            {
                contentStart++;
            }

            if ((uint)contentStart < (uint)pdf.Length && pdf[contentStart] == (byte)'\n')
            {
                contentStart++;
            }

            var streamEnd = IndexOf(pdf, "endstream"u8, contentStart);
            if (streamEnd < 0)
            {
                break;
            }

            // Look backwards from "stream" for the dictionary to detect compression.
            var dictStart = Math.Max(0, streamStart - 600);
            var isFlate = Contains(pdf, dictStart, streamStart, "/FlateDecode"u8);

            var content = isFlate ? TryInflate(pdf, contentStart, streamEnd) : pdf[contentStart..streamEnd];
            if (content is not null)
            {
                AppendContentText(text, content);
            }

            offset = streamEnd + "endstream".Length;
        }

        var result = text.ToString().Trim();
        return result.Length >= MinUsefulLength ? result : null;
    }

    private static byte[]? TryInflate(byte[] pdf, int start, int end)
    {
        var payload = pdf[start..end];
        // zlib streams start with a 2-byte header; PDFs sometimes pad content with trailing whitespace.
        for (var skip = 0; skip <= 1; skip++)
        {
            if (payload.Length <= skip + 1)
            {
                continue;
            }

            try
            {
                using var input = new MemoryStream(payload, skip + (skip == 0 ? 2 : 0), payload.Length - skip - (skip == 0 ? 2 : 0));
                using var inflate = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                inflate.CopyTo(output);
                return output.ToArray();
            }
            catch (InvalidDataException)
            {
                // try the next skip
            }
        }

        return null;
    }

    private static void AppendContentText(StringBuilder text, byte[] content)
    {
        var i = 0;
        while (i < content.Length)
        {
            if (content[i] == (byte)'(')
            {
                var (literal, next) = ReadLiteralString(content, i + 1);
                if (next < 0)
                {
                    break;
                }

                if (IsTextOperatorAhead(content, next))
                {
                    text.Append(literal);
                    if (StartsNewLine(content, next))
                    {
                        text.Append('\n');
                    }
                    else
                    {
                        text.Append(' ');
                    }
                }

                i = next;
                continue;
            }

            if (content[i] == (byte)'<' && i + 1 < content.Length && content[i + 1] != (byte)'<')
            {
                var close = Array.IndexOf(content, (byte)'>', i + 1);
                if (close < 0)
                {
                    break;
                }

                var hex = Encoding.Latin1.GetString(content, i + 1, close - i - 1)
                    .Where(char.IsAsciiHexDigit).ToArray();
                if (hex.Length >= 2 && IsTextOperatorAhead(content, close + 1))
                {
                    for (var h = 0; h + 1 < hex.Length; h += 2)
                    {
                        text.Append((char)(Convert.ToInt32($"{hex[h]}{hex[h + 1]}", 16)));
                    }

                    text.Append(' ');
                }

                i = close + 1;
                continue;
            }

            if (StartsNewLine(content, i) && text.Length > 0 && text[^1] != '\n')
            {
                text.Append('\n');
            }

            i++;
        }
    }

    /// <summary>A string literal counts as shown text when followed by Tj, ' or " operators.</summary>
    private static bool IsTextOperatorAhead(byte[] content, int position)
    {
        var j = position;
        // Skip whitespace and inline numeric operands (e.g. "…) Tj" or "…) 10 Tj").
        while (j < content.Length)
        {
            var b = content[j];
            if (b is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t')
            {
                j++;
                continue;
            }

            if (b is (byte)'-' or (byte)'.' or (byte)'+' || (b >= (byte)'0' && b <= (byte)'9'))
            {
                j++;
                continue;
            }

            break;
        }

        return Matches(content, j, "Tj"u8) || Matches(content, j, "TJ"u8)
            || Matches(content, j, "'"u8) || Matches(content, j, "\""u8);
    }

    /// <summary>Detects text-positioning operators that start a new line (Td, TD, T*, ET).</summary>
    private static bool StartsNewLine(byte[] content, int position)
    {
        var window = content.AsSpan(Math.Max(0, position - 1), Math.Min(6, content.Length - Math.Max(0, position - 1)));
        return window.IndexOf("T*"u8) >= 0 || window.IndexOf("Td"u8) >= 0
            || window.IndexOf("TD"u8) >= 0 || window.IndexOf("ET"u8) >= 0;
    }

    private static (string value, int nextIndex) ReadLiteralString(byte[] content, int start)
    {
        var text = new StringBuilder();
        var depth = 1;
        var i = start;
        while (i < content.Length && depth > 0)
        {
            var b = content[i];
            if (b == (byte)'\\' && i + 1 < content.Length)
            {
                var escaped = content[i + 1];
                text.Append(escaped switch
                {
                    (byte)'n' => '\n',
                    (byte)'r' => '\r',
                    (byte)'t' => '\t',
                    (byte)'b' => '\b',
                    (byte)'f' => '\f',
                    (byte)'(' => '(',
                    (byte)')' => ')',
                    (byte)'\\' => '\\',
                    _ => (char)escaped,
                });
                i += 2;
                continue;
            }

            if (b == (byte)'(')
            {
                depth++;
            }
            else if (b == (byte)')')
            {
                depth--;
                if (depth == 0)
                {
                    i++;
                    break;
                }
            }

            text.Append((char)b);
            i++;
        }

        if (depth > 0)
        {
            return (string.Empty, -1);
        }

        return (text.ToString(), i);
    }

    private static bool Contains(byte[] haystack, int start, int end, ReadOnlySpan<byte> needle)
    {
        if (end - start < needle.Length)
        {
            return false;
        }

        return haystack.AsSpan(start, end - start).IndexOf(needle) >= 0;
    }

    private static bool Matches(byte[] content, int position, ReadOnlySpan<byte> token)
    {
        return position + token.Length <= content.Length
            && content.AsSpan(position, token.Length).SequenceEqual(token);
    }

    private static int IndexOf(byte[] haystack, ReadOnlySpan<byte> needle, int from)
    {
        for (var i = Math.Max(from, 0); i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return -1;
    }
}
