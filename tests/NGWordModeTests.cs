using TanukiBCL.Roles;

internal static class NGWordModeTests
{
    public static void Run(Action<bool, string> check)
    {
        check(NGWordModeRules.TaskCount(10, 4) == 4 && NGWordModeRules.TaskCount(0, 6) == 1 &&
              NGWordModeRules.TaskCount(3, 6) == 3, "respect the map's distinct long tasks and positive quota");
        var race = new NGWordProgress();
        check(!race.Complete(0, 0, 0, false, false, false) && !race.Finisher.HasValue, "setup cannot win");
        check(!race.Complete(1, 1, 1, false, true, false) && !race.Complete(1, 1, 1, false, false, true) &&
              !race.Complete(1, 1, 1, true, false, false), "no rewards or wins for ghosts, leavers or virtual progress");
        check(race.Complete(0, 1, 2, false, false, false) && !race.Complete(0, 1, 2, false, false, false),
            "one reward per real task");
        check(race.Complete(3, 1, 2, false, false, false) && !race.Finisher.HasValue, "never pool crew progress");
        check(race.Complete(3, 2, 2, false, false, false) && !race.Complete(0, 2, 2, false, false, false) &&
              race.Finisher == 3, "the first finisher alone wins");
        check(new NGWordProgress().Complete(0, 1, 1, false, false, false), "a new game starts clean");

        var random = new Random(20261227);
        var rewards = Enumerable.Range(0, 300).Select(_ => NGWordModeRules.Draw(random, true)).ToHashSet();
        check(rewards.SetEquals(new[] { NGReward.Shuffle, NGReward.Hint, NGReward.Meeting, NGReward.Discard }),
            "all four mode rewards can be drawn");
        var afterReveal = Enumerable.Range(0, 300).Select(_ => NGWordModeRules.Draw(random, false)).ToHashSet();
        check(afterReveal.SetEquals(new[] { NGReward.Shuffle, NGReward.Meeting, NGReward.Discard }),
            "all three buttons remain available after revealing the word");
        foreach (var reward in rewards)
        {
            check(NGWordModeRules.CanUse(reward, false, false) == (reward != NGReward.Hint), "hints have no manual action");
            check(NGWordModeRules.CanUse(reward, true, true) == (reward is NGReward.Shuffle or NGReward.Discard),
                "shuffle and discard have buttons during discussion and voting");
            check(!NGWordModeRules.CanUse(reward, true, false), "block actions during meeting transitions and results");
            check(NGWordModeRules.CanDiscard(reward) == (reward != NGReward.Hint),
                "discard clears every button including itself and preserves applied hints");
            foreach (var incoming in rewards)
                check(NGWordModeRules.ShouldReplace(reward, incoming) == (reward != NGReward.Hint && reward != incoming),
                    $"replace only different unused buttons: {reward} -> {incoming}");
        }
        var slots = new NGPerkSlots();
        check(slots.Grant(1, NGReward.Meeting, 1) && slots.Grant(1, NGReward.Meeting, 2) && slots.Count(1) == 2,
            "a repeated perk stacks without creating a second slot");
        check(slots.Grant(1, NGReward.Shuffle, 3) && slots.Count(1) == 1 &&
            !slots.Spend(1, NGReward.Meeting, 1) && !slots.Grant(1, NGReward.Meeting, 2),
            "replacement rejects a delayed use and a replayed grant");
        check(slots.Grant(1, NGReward.Hint, 4) && slots.Count(1) == 0 && !slots.Spend(1, NGReward.Shuffle, 3),
            "a hint replaces the held perk immediately and has no stored action");
        foreach (bool meeting in new[] { false, true })
        {
            var room = new NGPerkSlots();
            var assignment = new NGWordAssignment(NGWordList.Parse("タスク")[0].Encode(8));
            assignment.RevealHint(1);
            for (byte id = 0; id < 24; ++id)
            {
                var kind = id == 0 ? NGReward.Discard : id % 2 == 0 ? NGReward.Meeting : NGReward.Shuffle;
                room.Grant(id, kind, 2);
                room.Grant(id, kind, 3);
            }
            check(NGWordModeRules.CanUse(NGReward.Discard, meeting, meeting) &&
                room.Spend(0, NGReward.Discard, 2) && !room.Spend(0, NGReward.Discard, 3),
                "discard consumes the caller's remaining uses inside and outside meetings");
            for (byte id = 0; id < 24; ++id)
                check(room.Count(id) == 0 && !room.Grant(id, NGReward.Shuffle, 3) &&
                    room.Grant(id, NGReward.Shuffle, 4) && !room.Spend(id, NGReward.Shuffle, 2) &&
                    room.Spend(id, NGReward.Shuffle, 4), "discard clears all uses without preventing later grants");
            check(assignment.HintText == "タ…" && assignment.Entry!.Display == "タスク", "discard leaves hints intact");
        }
        var authored = new NGWordAssignment(NGWordList.Parse("タスク")[0].WithAuthor(4).Encode(5));
        var listed = new NGWordAssignment(NGWordList.Parse("会議")[0].Encode(7));
        NGWordModeRules.Redistribute(new[] { authored, listed });
        check(listed.Entry!.AuthorId == 4 && authored.Entry!.AuthorId == null, "the result author follows the shuffled word");

        var stock = new NGRewardCharges();
        stock.Add(1); stock.Add(1); stock.Add(3);
        check(stock.Count == 2 && !stock.Spend(3) && stock.Spend(1) && !stock.Spend(1), "stack charges, reject duplicate requests");
        check(stock.Next == 3 && stock.Spend(3) && !stock.Spend(0) && stock.Count == 0, "consume exactly one per click");
        stock.Add(4);
        check(!stock.Spend(3) && stock.Spend(4), "delayed click cannot spend a new charge");

        var hint = new NGWordAssignment(NGWordList.Parse("か\u3099っこう|ガッコウ")[0].Encode(int.MaxValue));
        check(hint.HintText == null && hint.CanHint, "word starts hidden");
        check(hint.RevealHint(1) && hint.HintText == "か\u3099…" && hint.CanHint, "one grapheme per grant");
        check(!hint.RevealHint(1) && hint.HintText == "か\u3099…", "a duplicate grant reveals nothing extra");
        check(hint.RevealHint(3) && hint.HintText == "か\u3099っ…", "second hint, even with a different reward between hints");
        check(hint.RevealHint(4) && hint.HintText == "か\u3099っこ…", "third hint preserves the prefix");
        check(hint.RevealHint(5) && hint.HintText == "か\u3099っこう" && !hint.CanHint && !hint.RevealHint(6),
            "full word has no trailing ellipsis, extra letters or alternate readings");
        hint.Redeal(NGWordList.Parse("🚀出発")[0]);
        check(hint.HintText == null && hint.CanHint && !hint.RevealHint(5), "shuffle clears the full reveal and rejects old grants");
        check(hint.RevealHint(7) && hint.Request == 1 && hint.HintText == "🚀…", "new hints restart at one complete character");
        check(hint.RevealHint(8) && hint.HintText == "🚀出…", "resume after a surrogate pair");
        var same = NGWordList.Parse("タスク")[0];
        var a1 = new NGWordAssignment(same.Encode(10));
        var a2 = new NGWordAssignment(same.Encode(11));
        a1.RevealHint(1); a1.RevealHint(2); a2.RevealHint(3);
        NGWordModeRules.Redistribute(new[] { a1, a2 });
        check(a1.HintText == null && a2.HintText == null && a1.RevealHint(3) && a1.HintText == "タ…",
            "shuffle resets every prefix even if two players were dealt identical words");

        for (int n = 2; n <= 24; n++)
        {
            var ids = Enumerable.Range(0, n).Select(i => (byte)(2 * i)).ToArray();
            var firstWords = new HashSet<string>();
            for (int sample = 0; sample < 40; sample++)
            {
                var encoded = ids.ToDictionary(id => id, id => NGWordList.Parse($"word{id}|よみ{id}")[0].Encode(id + 30));
                var host = ids.ToDictionary(id => id, id => new NGWordAssignment(encoded[id]));
                var peer = ids.Reverse().ToDictionary(id => id, id => new NGWordAssignment(encoded[id]));
                foreach (var word in host.Values) { word.RevealHint(1); word.RevealHint(2); word.Used = true; }
                NGWordModeRules.Shuffle(ids, random);
                NGWordModeRules.Redistribute(ids.Select(id => host[id]).ToArray());
                NGWordModeRules.Redistribute(ids.Select(id => peer[id]).ToArray());
                check(host.Values.Select(h => h.Entry!.Display).Distinct().Count() == n, "preserve the dealt pool");
                foreach (var id in ids)
                {
                    var a = host[id];
                    check(a.Entry!.Display != $"word{id}" && a.Entry.Words[1] == "よみ" + a.Entry.Display[4..],
                        "move each word and its readings together");
                    check(a.Hint == null && a.CanHint && !a.Used && a.Request != encoded[id][0], "clear hints and retire old recognition IDs");
                    check(a.Entry.Display == peer[id].Entry!.Display && a.Request == peer[id].Request, "all peers agree despite roster order");
                }
                firstWords.Add(host[0].Entry!.Display);
            }
            check(n == 2 || firstWords.Count > 1, "redistribution varies");
        }

        var survivors = new NGWordSurvivors();
        survivors.Count(4, false, false, false);
        survivors.Count(3, false, true, false);
        check(survivors.Winner == null && !survivors.Draw, "disconnect alone is not an NG kill");
        survivors.Count(1, true, false, true);
        check(survivors.Winner == 4, "only the living player wins after NG deaths");
        var nonNG = survivors;
        nonNG.Count(5, true, false, false);
        check(!nonNG.Winner.HasValue, "other causes of death cannot grant NG victory");
        survivors.Count(2, false, false, false);
        check(!survivors.Winner.HasValue && !survivors.Draw, "more than one player still alive");
        var wiped = new NGWordSurvivors();
        wiped.Count(1, true, false, true); wiped.Count(4, true, false, true);
        check(wiped.Draw && !wiped.Winner.HasValue, "simultaneous wipe is a draw");
        Console.WriteLine("PASS NG Word Game: task race, reward replacement, discard, meeting actions, progressive hints, shuffle resets, 2–24 player redeals and last survivor");
    }
}
