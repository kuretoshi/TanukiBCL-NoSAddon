using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Nebula.Modules;

namespace TanukiBCL.Roles;

// Only the game host reads a saved dictionary. Peers use the synchronized room
// snapshot; a joining peer's private file never participates in recognition.
public static class VoiceStoneRoomDictionary
{
    private const string Empty = "{\"schema\":1,\"entries\":[]}";
    private static int room = int.MinValue, host = -1, revision;
    private static int playerCount = -1;
    private static bool ready;
    private static long nextRead, nextBroadcast, fileStamp = long.MinValue;
    private static string content = Empty, error = "";
    private static JsonElement dictionary = Element(Empty);
    private static readonly string path = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ??
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TanukiBCL", "VoiceStoneDictionary.json");
    private static JsonElement Element(string json) { using var d = JsonDocument.Parse(json); return d.RootElement.Clone(); }
    public static object Profile => new { schema = 1, entries = dictionary.GetProperty("entries"), ready, revision, error };
    private static readonly RemoteProcess<(int room, int host, int revision, string dictionary)> SyncRpc =
        new("TanukiVoiceStoneDictionaryV1", (message, calledByMe) =>
        {
            var client = AmongUsClient.Instance;
            if (client == null || message.room != client.GameId || message.host != client.HostId ||
                message.revision < 1 || calledByMe && !client.AmHost || !calledByMe && client.AmHost) return;
            Scope(client.GameId, client.HostId);
            if (message.revision < revision) return;
            try
            {
                string parsed = VoiceStoneDictionaryRules.Parse(message.dictionary);
                if (ready && message.revision == revision && parsed != content) return;
                content = parsed; dictionary = Element(parsed); revision = message.revision; ready = true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is JsonException || ex is InvalidOperationException || ex is KeyNotFoundException) { }
        });
    public static void EnsureRegistered() { _ = SyncRpc; }
    private static void Scope(int nextRoom, int nextHost)
    {
        if (room == nextRoom && host == nextHost) return;
        bool preserve = room == nextRoom && ready;
        room = nextRoom; host = nextHost; revision = 0; error = "";
        nextRead = nextBroadcast = 0; playerCount = -1;
        // On host transfer keep the room's words until the new host edits them.
        fileStamp = preserve ? Stamp() : long.MinValue;
        if (!preserve) { content = Empty; dictionary = Element(Empty); ready = false; }
    }
    private static long Stamp()
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : -1; }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return -2; }
    }
    public static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null || client.GameState is not (InnerNet.InnerNetClient.GameStates.Joined or InnerNet.InnerNetClient.GameStates.Started))
        { Scope(int.MinValue, -1); return; }
        Scope(client.GameId, client.HostId);
        if (!client.AmHost) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now >= nextRead)
        {
            nextRead = now + 500;
            long stamp = Stamp();
            if (!ready || stamp != fileStamp)
            {
                fileStamp = stamp;
                try
                {
                    string next = Empty;
                    if (File.Exists(path))
                    {
                        using var file = File.OpenRead(path);
                        byte[] bytes = new byte[VoiceStoneDictionaryRules.MaximumBytes + 1];
                        int read = 0, n;
                        while (read < bytes.Length && (n = file.Read(bytes, read, bytes.Length - read)) > 0) read += n;
                        if (read > VoiceStoneDictionaryRules.MaximumBytes) throw new ArgumentException("dictionary_size");
                        next = VoiceStoneDictionaryRules.Parse(Encoding.UTF8.GetString(bytes, 0, read));
                    }
                    if (!ready || next != content) { content = next; dictionary = Element(next); nextBroadcast = 0; revision++; }
                    ready = true; error = "";
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is JsonException || ex is InvalidOperationException || ex is KeyNotFoundException)
                { ready = true; if (revision == 0) revision = 1; error = "登録辞書を読み込めません。ホストが登録内容を確認してください。"; }
            }
        }
        // Joined can precede the local player used by NoS for the RPC sender's NetId.
        // Keep the first broadcast pending until the sender exists.
        if (PlayerControl.LocalPlayer == null) return;
        int count = PlayerControl.AllPlayerControls.Count;
        if (count != playerCount) { playerCount = count; nextBroadcast = 0; }
        if (ready && now >= nextBroadcast)
        {
            nextBroadcast = now + 3000;
            if (revision == 0) revision = 1;
            SyncRpc.Invoke((room, host, revision, content));
        }
    }
}
