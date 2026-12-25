using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WordGlance;

internal sealed record OcrLookupResult(string Original, string Detail, bool Found);

internal static class OcrTextLookup
{
    public static OcrLookupResult Lookup(string raw, OfflineDictionary? dictionary)
    {
        string original = raw.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (string.IsNullOrWhiteSpace(original))
            return new("未识别到文字", "请框选清晰的英文单词或短语。", false);
        if (dictionary is null) return new(original, "本地词典不可用。", false);
        string? exact = dictionary.Find(original)?.Display(phonetic: true);
        if (exact is not null) return new(original, exact, true);

        // First try longer known phrases, then individual words. Preserve OCR original.
        var tokens = Regex.Matches(original, @"[A-Za-z]+(?:[-'][A-Za-z]+)*").Select(m => m.Value).Take(250).ToArray();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var meanings = new List<string>();
        for (int i = 0; i < tokens.Length && meanings.Count < 8;)
        {
            bool matched = false;
            for (int n = Math.Min(4, tokens.Length - i); n >= 1; n--)
            {
                string term = string.Join(" ", tokens, i, n);
                string? meaning = dictionary.Find(term, allowFallback: n == 1)?.Display(showBase: true);
                if (meaning is null) continue;
                if (seen.Add(term)) meanings.Add($"{term}：{meaning}");
                i += n;
                matched = true;
                break;
            }
            if (!matched) i++;
        }
        return new(original, meanings.Count == 0 ? "本地词典暂无释义。" : string.Join("\n", meanings), meanings.Count > 0);
    }
}
