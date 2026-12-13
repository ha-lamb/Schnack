namespace Schnack.Services.Internal;

/// <summary>Bereitet das Vokabular für die Hotword-Suche von sherpa-onnx auf.</summary>
internal static class ParakeetVocabulary
{
    /// <summary>
    /// Begriffe mit Zeichen, die in keinem Token vorkommen, fallen weg: sherpa-onnx verwirft
    /// sonst das gesamte Vokabular. Doppelpunkte läse es als Gewichtung.
    /// </summary>
    public static string[] Hotwords(IEnumerable<string> terms, IEnumerable<string> tokenLines)
    {
        var known = tokenLines
            .Select(line => line.Split(' ')[0])
            .Where(token => !token.StartsWith('<'))
            .SelectMany(token => token)
            .ToHashSet();

        return VocabularyPrompt.Normalize(terms.Select(t => t.Replace(':', ' ')))
            .Where(term => term.All(c => c == ' ' || known.Contains(c)))
            .ToArray();
    }

    // Der Modellexport bringt keine bpe.vocab mit. Die Token-Reihenfolge ersetzt die Scores;
    // gemessen reicht das bei Gewichtung 4.
    public static IEnumerable<string> BpeVocab(IEnumerable<string> tokenLines) =>
        tokenLines
            .Select(line => line.Split(' '))
            .Where(parts => parts.Length == 2 && parts[0] != "<blk>")
            .Select(parts => $"{parts[0]}\t-{parts[1]}");
}
