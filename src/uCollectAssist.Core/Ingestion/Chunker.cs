using System.Text;
using System.Text.RegularExpressions;

namespace uCollectAssist.Core.Ingestion;

public sealed record TextChunk(int Ordinal, string Heading, string Text)
{
    /// <summary>What gets embedded: the page title and heading give the chunk its context.</summary>
    public string EmbeddingText(string title) =>
        Heading.Length > 0 ? $"{title}\n{Heading}\n\n{Text}" : $"{title}\n\n{Text}";
}

/// <summary>
/// Groups a page's paragraphs into chunks of roughly <c>chunkTokens</c> tokens (≈ 4 characters each),
/// breaking at headings where possible and carrying a small overlap between consecutive chunks.
/// </summary>
public static partial class Chunker
{
    public static List<TextChunk> Split(IReadOnlyList<Section> sections, int chunkTokens, int overlapTokens)
    {
        var maxChars = Math.Max(400, chunkTokens * 4);
        var overlapChars = Math.Clamp(overlapTokens * 4, 0, maxChars / 2);

        var chunks = new List<TextChunk>();
        var buffer = new List<string>();
        var bufferLength = 0;
        var heading = "";

        void Flush(bool keepOverlap)
        {
            if (bufferLength == 0) return;
            chunks.Add(new TextChunk(chunks.Count, heading, string.Join("\n", buffer).Trim()));

            var tail = new List<string>();
            var tailLength = 0;
            if (keepOverlap)
            {
                for (var i = buffer.Count - 1; i >= 0 && tailLength + buffer[i].Length <= overlapChars; i--)
                {
                    tail.Insert(0, buffer[i]);
                    tailLength += buffer[i].Length + 1;
                }
            }
            buffer = tail;
            bufferLength = tailLength;
        }

        foreach (var section in sections)
        {
            // Start a fresh chunk at a heading unless the current one is still small.
            if (section.Heading.Length > 0 && bufferLength > maxChars * 0.4)
                Flush(keepOverlap: false);

            if (section.Heading.Length > 0)
            {
                if (bufferLength == 0) heading = section.Heading;
                Add($"## {section.Heading}");
            }

            foreach (var paragraph in section.Paragraphs)
                foreach (var piece in SplitLong(paragraph, maxChars))
                    Add(piece);

            void Add(string text)
            {
                if (bufferLength > 0 && bufferLength + text.Length > maxChars)
                {
                    Flush(keepOverlap: true);
                    if (section.Heading.Length > 0) heading = section.Heading;
                }
                if (bufferLength == 0 && section.Heading.Length > 0) heading = section.Heading;
                buffer.Add(text);
                bufferLength += text.Length + 1;
            }
        }
        Flush(keepOverlap: false);

        // Drop chunks that are only overlap/headings with no real content.
        return chunks.Where(c => c.Text.Length > 20)
                     .Select((c, i) => c with { Ordinal = i })
                     .ToList();
    }

    /// <summary>Splits a paragraph longer than the chunk size at sentence boundaries.</summary>
    private static IEnumerable<string> SplitLong(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            yield return text;
            yield break;
        }

        var sb = new StringBuilder();
        foreach (var sentence in SentenceEnd().Split(text))
        {
            if (sb.Length > 0 && sb.Length + sentence.Length > maxChars)
            {
                yield return sb.ToString().Trim();
                sb.Clear();
            }
            // A single "sentence" longer than the limit is cut hard.
            var s = sentence;
            while (s.Length > maxChars)
            {
                yield return s[..maxChars];
                s = s[maxChars..];
            }
            sb.Append(s).Append(' ');
        }
        if (sb.Length > 0) yield return sb.ToString().Trim();
    }

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();
}
