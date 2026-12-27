using System;
using System.Collections.Generic;
using System.Linq;

namespace TanukiBCL.Roles;

// One independently resumable sequence per original long-task ID.
internal sealed class NGRadioProgress
{
    public const int PageSize = 5;
    public static readonly NGWordEntry[] Catalog = NGWordList.Parse(
        "バナナ|ばなな\nリンゴ|りんご|林檎\nロケット|ろけっと\nトマト|とまと\nペンギン|ぺんぎん\n" +
        "ライオン|らいおん\nピアノ|ぴあの\nラジオ|らじお\nマイク|まいく\nテレビ|てれび\n" +
        "コーヒー|こーひー|珈琲\nサクラ|さくら\nアイス|あいす\nレモン|れもん\nゴリラ|ごりら\n" +
        "クジラ|くじら\nメロン|めろん\nミルク|みるく\nニンジン|にんじん|人参\nイチゴ|いちご\n" +
        "ヒマワリ|ひまわり|向日葵\nサイコロ|さいころ\nタオル|たおる\nタイヤ|たいや\nキリン|きりん|麒麟\n" +
        "ウサギ|うさぎ\nミカン|みかん|蜜柑\nパンダ|ぱんだ\nクッキー|くっきー\nプリン|ぷりん\n" +
        "オレンジ|おれんじ\nスイカ|すいか|西瓜\nコアラ|こあら\nイチョウ|いちょう|銀杏\nカレー|かれー");
    private readonly int[] words;
    private int lastRequest;
    public int Count => words.Length;
    public int Completed { get; private set; }
    public int Request { get; private set; }
    public bool Finished => Completed == Count;
    public int Current => Finished ? -1 : words[Completed];
    public int PageStart => Completed / PageSize * PageSize;
    public string? Label(int row) => row >= 0 && row < PageSize && PageStart + row < Count
        ? Catalog[words[PageStart + row]].Display : null;

    public NGRadioProgress(int count, Random random)
    {
        if (count < 10 || count > 20) throw new ArgumentOutOfRangeException(nameof(count));
        words = Enumerable.Range(0, Catalog.Length).OrderBy(_ => random.Next()).Take(count).ToArray();
    }

    public bool Begin(int request)
    {
        if (Finished || Request != 0 || request <= lastRequest) return false;
        lastRequest = Request = request;
        return true;
    }

    public void Pause() => Request = 0;

    public bool Accept(int request)
    {
        if (request <= 0 || request != Request || Finished) return false;
        Completed++;
        Pause();
        return true;
    }
}

// The owner publishes just the current prompt. The host can recognize it for
// remote microphones. Late keepalives must not revive closed prompts.
internal sealed class NGRadioRequests
{
    private readonly Dictionary<byte, (int request, int index, double until)> latest = new();

    public void Receive(byte id, int request, int index, double now)
    {
        if (request <= 0 || index < -1 || index >= NGRadioProgress.Catalog.Length) return;
        if (latest.TryGetValue(id, out var old) && (request < old.request ||
            (request == old.request && index >= 0 && old.index != index))) return;
        latest[id] = (request, index, now + 8);
    }

    public bool TryGet(byte id, double now, out int request, out int index)
    {
        if (latest.TryGetValue(id, out var job) && job.index >= 0 && job.until > now)
        {
            request = job.request;
            index = job.index;
            return true;
        }
        request = 0;
        index = -1;
        return false;
    }
}
