using System;
using System.Collections.Generic;
using System.Linq;

namespace TanukiBCL.Roles;

public sealed class NGWordEntry
{
    public readonly string Display;
    public readonly string[] Words;
    public readonly byte? AuthorId;
    public NGWordEntry(string display, string[] words, byte? authorId = null) { Display = display; Words = words; AuthorId = authorId; }
    public NGWordEntry WithAuthor(byte player) => new(Display, Words, player);
    public int[] Encode(int request) => (AuthorId.HasValue ? new[] { request, -1, (int)AuthorId.Value } : new[] { request })
        .Concat(string.Join("|", Words).Select(c => (int)c)).ToArray();
    public static NGWordEntry? Decode(int[] args)
    {
        if (args.Length < 3 || args.Length > 130 || args[0] < 1) return null;
        bool hasAuthor = args[1] == -1;
        int offset = hasAuthor ? 3 : 1;
        if (hasAuthor && (args[2] < 0 || args[2] > 255) || args.Length < offset + 2 || args.Skip(offset).Any(c => c < 32 || c > 65535)) return null;
        try
        {
            var entry = NGWordList.Parse(new string(args.Skip(offset).Select(c => (char)c).ToArray())).FirstOrDefault();
            return hasAuthor ? entry?.WithAuthor((byte)args[2]) : entry;
        }
        catch (ArgumentException) { return null; }
    }
}
public static class NGWordList
{
    public static NGWordEntry[] Parse(string text)
    {
        if (text.Length > 65536) throw new ArgumentException("NG word list exceeds 64 KiB of text.");
        var entries = new List<NGWordEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith("#")) continue;
            if (line.Length > 126) throw new ArgumentException("NG word entry is too long.");
            var words = line.Split('|').Select(s => s.Trim()).ToArray();
            if (words.Length > 3 || words.Any(w => w.Length < 2 || w.Length > 32 || w.Any(c => char.IsControl(c) || c == '<' || c == '>')))
                throw new ArgumentException("Use 2–32 characters per word and up to two alternate readings.");
            if (seen.Add(words[0])) entries.Add(new(words[0], words));
            if (entries.Count > 256) throw new ArgumentException("NG word list exceeds 256 entries.");
        }
        if (entries.Count == 0) throw new ArgumentException("NG word list is empty.");
        return entries.ToArray();
    }
}
