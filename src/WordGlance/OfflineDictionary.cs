using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WordGlance;

internal sealed class OfflineDictionary : IDisposable
{
    private readonly Dictionary<string, string> entries = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> custom = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, string> CustomEntries => custom;
    private SqliteLexicon? general;
    public int Count => entries.Count;
    public int GeneralCount => general?.Count ?? 0;
    public string? GeneralPath => general?.Path;

    public OfflineDictionary(string path)
    {
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
            ?? throw new InvalidDataException("词典为空。");
        foreach (var entry in data)
            entries[Normalize(entry.Key)] = entry.Value;
    }

    public void AttachDatabase(string path)
    {
        var next = new SqliteLexicon(path);
        general?.Dispose();
        general = next;
    }
    public void DetachDatabase() { general?.Dispose(); general = null; }
    public void Dispose() => DetachDatabase();

    public void LoadCustom(string path)
    {
        if (!File.Exists(path)) return;
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        var next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in data)
        {
            string term = Normalize(item.Key);
            if (term.Length is > 0 and <= 160 && !string.IsNullOrWhiteSpace(item.Value)) next[term] = item.Value;
        }
        custom = next;
    }

    public void SetCustom(string path, string term, string? definition)
    {
        term = Normalize(term);
        if (term.Length is 0 or > 160) throw new ArgumentException("词条长度应在 1–160 个字符之间。");
        var next = new Dictionary<string, string>(custom, StringComparer.OrdinalIgnoreCase);
        if (definition is null) next.Remove(term);
        else
        {
            if (string.IsNullOrWhiteSpace(definition) || definition.Length > 4000) throw new ArgumentException("请输入 1–4000 个字符的释义。");
            next[term] = definition.Trim();
        }
        AppPaths.SaveJson(path, next);
        custom = next;
    }

    public static string Normalize(string text)
    {
        text = text.Trim().Replace('\u2019', '\'').Replace('\u2013', '-').Replace('\u2011', '-');
        int start = 0, end = text.Length;
        while (start < end && (char.IsPunctuation(text[start]) || char.IsWhiteSpace(text[start]))) start++;
        while (end > start && (char.IsPunctuation(text[end - 1]) || char.IsWhiteSpace(text[end - 1]))) end--;
        return Regex.Replace(text[start..end], @"\s+", " ").ToLowerInvariant();
    }

    private DictionaryMatch? Exact(string word) =>
        custom.TryGetValue(word, out string? user) ? new(word, user, "", false) :
        entries.TryGetValue(word, out string? result) ? new(word, result, "", false) : general?.Find(word);

    public DictionaryMatch? Find(string text, bool allowFallback = true)
    {
        if (text.Length > 300) return null;
        string word = Normalize(text);
        if (word.Length == 0 || word.Length > 160) return null;
        if (Exact(word) is { } direct) return direct;
        if (!allowFallback || !Regex.IsMatch(word, @"^[a-z]{4,}$")) return null;
        if (general?.Find(word, fallback: true) is { } mapped)
            return (Exact(mapped.Word) ?? mapped) with { IsFallback = true };
        foreach (string candidate in Candidates(word))
            if (Exact(candidate) is { } found) return found with { IsFallback = true };
        return null;
    }

    public string? Lookup(string text) => Find(text)?.Display();

    private static IEnumerable<string> Candidates(string word)
    {
        if (word.EndsWith("ies") && word.Length > 4) yield return word[..^3] + "y";
        if (word.EndsWith("es") && word.Length > 4)
        {
            yield return word[..^1];
            yield return word[..^2];
        }
        else if (word.EndsWith('s') && !word.EndsWith("ss") && !word.EndsWith("us") && !word.EndsWith("is"))
            yield return word[..^1];
        int suffix = word.EndsWith("ing") ? 3 : word.EndsWith("ed") ? 2 : 0;
        if (suffix > 0 && word.Length - suffix >= 3)
        {
            string stem = word[..^suffix];
            yield return stem;
            yield return stem + "e";
            if (stem.Length >= 4 && stem[^1] == stem[^2] && "aeiou".IndexOf(stem[^1]) < 0) yield return stem[..^1];
            if (stem.EndsWith('i')) yield return stem[..^1] + "y";
        }
    }
}
