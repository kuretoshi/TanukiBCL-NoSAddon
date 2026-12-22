using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TanukiBCL.Roles;

public static class VoiceStoneDictionaryRules
{
    public const int MaximumBytes = 8192;
    private sealed record Entry(string word, string[] readings);
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Text(JsonElement value, int maximum)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: <= 128 } input) throw new ArgumentException("dictionary_text");
        string text = input.Trim().Normalize(NormalizationForm.FormKC);
        if (text.EnumerateRunes().Count() < 1 || text.EnumerateRunes().Count() > maximum ||
            !text.EnumerateRunes().All(r => Rune.IsLetterOrDigit(r) || r.Value is 'ー' or '々')) throw new ArgumentException("dictionary_text");
        return text;
    }
    public static string Parse(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaximumBytes) throw new ArgumentException("dictionary_size");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.GetProperty("schema").ValueKind != JsonValueKind.Number || !root.GetProperty("schema").TryGetInt32(out int schema) || schema != 1) throw new ArgumentException("dictionary_schema");
        var rows = root.GetProperty("entries");
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 100) throw new ArgumentException("dictionary_entries");
        var entries = new List<Entry>(); var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.EnumerateArray())
        {
            string word = Text(row.GetProperty("word"), 12);
            if (!words.Add(word)) throw new ArgumentException("dictionary_duplicate");
            var readings = new List<string>();
            if (row.TryGetProperty("readings", out var aliases))
            {
                if (aliases.ValueKind != JsonValueKind.Array || aliases.GetArrayLength() > 3) throw new ArgumentException("dictionary_readings");
                foreach (var alias in aliases.EnumerateArray())
                { string value = Text(alias, 32); if (!readings.Contains(value)) readings.Add(value); }
            }
            entries.Add(new(word, readings.ToArray()));
        }
        string canonical = JsonSerializer.Serialize(new { schema = 1, entries }, Options);
        if (Encoding.UTF8.GetByteCount(canonical) > MaximumBytes) throw new ArgumentException("dictionary_size");
        return canonical;
    }
}
