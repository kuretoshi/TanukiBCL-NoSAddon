using TanukiBCL.Roles;

internal static class NGWordModeTests
{
    public static void Run(Action<bool, string> check)
    {
        check(NGWordModeRules.TaskCount(10, 4) == 4 && NGWordModeRules.TaskCount(0, 6) == 1 &&
              NGWordModeRules.TaskCount(3, 6) == 3, "respect the map's distinct long tasks and positive quota");
        var race = new NGWordProgress();
        var solo = new NGWordProgress();
        solo.SetDummyTasks(1, 3);
        solo.SetDummyTasks(2, 3);
        solo.AddTask(1, 0);
        check(solo.Total(1, 0) == 4 && solo.Total(2, 0) == 3 && !solo.Finisher.HasValue,
            "dummies retain their own quotas without local task reports");
        check(NGWordModeRules.Target(new Random(7), 0, true, new (byte, int, bool, bool)[] {
            (0, 1, false, false), (1, solo.Total(1, 0), false, false), (2, solo.Total(2, 0), false, false)
        }) == 2, "target the dummy with fewer remaining tasks");
        check(!race.Complete(0, 0, 0, false, false, false) && !race.Finisher.HasValue, "setup cannot win");
        check(!race.Complete(1, 1, 1, false, true, false) && !race.Complete(1, 1, 1, false, false, true) &&
              !race.Complete(1, 1, 1, true, false, false), "no rewards or wins for ghosts, leavers or virtual progress");
        check(race.Complete(0, 1, 2, false, false, false) && !race.Complete(0, 1, 2, false, false, false),
            "one reward per real task");
        check(race.Complete(3, 1, 2, false, false, false) && !race.Finisher.HasValue, "never pool crew progress");
        check(race.Complete(3, 2, 2, false, false, false) && !race.Complete(0, 2, 2, false, false, false) &&
              race.Finisher == 3, "the first finisher alone wins");
        check(new NGWordProgress().Complete(0, 1, 1, false, false, false), "a new game starts clean");
        var local = new NGWordProgress();
        local.SetDummyTasks(9, 10);
        local.AddTask(3, 4);
        check(local.Personal(1, 5, 2) == (5, 2), "remote players and dummies cannot change the local task bar");
        local.AddTask(1, 5);
        check(local.Personal(1, 5, 2) == (6, 2) && local.Personal(1, 6, 3) == (6, 3),
            "the local task bar counts an extra task once, before and after the quota sync");
        check(local.Personal(2, 0, 1) == (0, 0) && local.Personal(3, 5, 5) == (5, 5),
            "the bar handles setup and full completion");

        var ok = new NGWordAssignment(NGWordList.Parse("タスク")[0].Encode(int.MaxValue));
        var unprotected = new NGWordAssignment(NGWordList.Parse("会議")[0].Encode(7));
        ok.RevealHint(1);
        ok.StartOkWord(30, 10);
        check(ok.Request == 1 && ok.HintText == "タ…" && ok.OkSecondsLeft(30) == 10 &&
            ok.ResolveHit(int.MaxValue, 31) == NGWordHit.Ignore, "activation rejects prior speech and keeps hints");
        check(unprotected.ResolveHit(7, 33) == NGWordHit.Eliminate, "another player's word remains lethal");
        ok.Used = true;
        check(ok.OkSecondsLeft(39.9) == 1 && ok.ResolveHit(1, 39.9) == NGWordHit.Win &&
            ok.ResolveHit(1, 40.2) == NGWordHit.Ignore, "the host resolves a win only once across recognizers");
        var limit = new NGWordAssignment(NGWordList.Parse("タスク")[0].Encode(9));
        limit.StartOkWord(20, 5);
        check(limit.OkSecondsLeft(25) == 0 && limit.ResolveHit(limit.Request, 25) == NGWordHit.Eliminate &&
            limit.ResolveHit(limit.Request, 26) == NGWordHit.Ignore, "ordinary NG death resumes at the deadline");
        var redeal = new NGWordAssignment(NGWordList.Parse("タスク")[0].Encode(80));
        redeal.StartOkWord(50, 60);
        int beforeShuffle = redeal.Request;
        redeal.Redeal(NGWordList.Parse("会議")[0]);
        check(redeal.OkSecondsLeft(71) == 39 && redeal.ResolveHit(beforeShuffle, 71) == NGWordHit.Ignore &&
            redeal.ResolveHit(redeal.Request, 72) == NGWordHit.Win, "only the newly assigned word can win after a shuffle");

        var extra = new NGWordProgress();
        extra.Complete(4, 3, 4, false, false, false);
        extra.AddTask(4, 4);
        extra.AddTask(4, 4);
        check(extra.Total(4, 4) == 6 && extra.Total(4, 6) == 6 && extra.Total(2, 4) == 4,
            "two extra tasks before quota sync increase only the selected player's quota");
        check(extra.Complete(4, 4, 4, false, false, false) && extra.Finisher == null,
            "reaching the old quota cannot win before sync");
        check(!extra.Complete(4, 5, 6, false, false, false, true) &&
            !extra.Complete(4, 5, 6, false, false, false) && extra.Complete(4, 6, 6, false, false, false) &&
            extra.Finisher == 4, "no delayed perk after comms repair, next task counts normally");
        var jam = new NGWordProgress();
        check(!jam.Complete(1, 1, 1, false, false, false, true) && jam.Finisher == 1,
            "a final task during comms wins without a perk");

        var random = new Random(20261227);
        var buttons = NGWordModeRules.Buttons(true, true, true, true);
        var rewards = Enumerable.Range(0, 500).Select(_ => NGWordModeRules.Draw(random, buttons, true)).ToHashSet();
        check(rewards.Count == 11 && rewards.SetEquals(Enum.GetValues<NGReward>()), "all eleven perks can be drawn");
        var afterReveal = Enumerable.Range(0, 500).Select(_ => NGWordModeRules.Draw(random, buttons, false)).ToHashSet();
        check(afterReveal.Count == 10 && !afterReveal.Contains(NGReward.Hint), "only the exhausted hint is removed");
        for (int mask = 0; mask < 16; mask++)
        {
            var pool = NGWordModeRules.Buttons((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0);
            check(pool.Distinct().Count() == pool.Length && pool.Contains(NGReward.AddTask) && pool.Contains(NGReward.Radio) &&
                pool.Contains(NGReward.OkWord) &&
                pool.Contains(NGReward.Reactor) == ((mask & 1) != 0) && pool.Contains(NGReward.Comms) == ((mask & 2) != 0) &&
                pool.Contains(NGReward.Oxygen) == ((mask & 4) != 0) && pool.Contains(NGReward.Burger) == ((mask & 8) != 0),
                "map capabilities filter unavailable perks without weighting any option twice");
        }
        var rivals = new (byte, int, bool, bool)[] {
            (0, 1, false, false), (1, 1, true, false), (2, 1, false, true), (3, 0, false, false),
            (4, 3, false, false), (5, 2, false, false), (6, 2, false, false)
        };
        check(NGWordModeRules.Target(random, 0, true, rivals.Take(4)) == null, "no eligible rival");
        var leaders = Enumerable.Range(0, 200).Select(_ => NGWordModeRules.Target(random, 0, true, rivals)).ToHashSet();
        var customers = Enumerable.Range(0, 200).Select(_ => NGWordModeRules.Target(random, 0, false, rivals)).ToHashSet();
        check(leaders.SetEquals(new byte?[] { 5, 6 }), "only tied rivals with the fewest tasks get extra work");
        check(customers.SetEquals(new byte?[] { 4, 5, 6 }), "burger and radio ignore rank and exclude self and ineligible rivals");
        var timer = new NGTaskTimer();
        timer.Start(NGReward.Burger, 30);
        timer.Tick(50, true);
        timer.Tick(25, false);
        check(timer.Remaining == 5 && timer.Active, "meetings do not shorten burger time");
        timer.Start(NGReward.Burger, 30);
        timer.Tick(30.5f, false);
        check(!timer.Active && timer.Remaining == 0, "reapplying refreshes burger time without stacking");
        timer.Start(NGReward.Burger, 30);
        timer.Start(NGReward.Radio, 60);
        timer.Tick(45, true);
        check(timer.Active && timer.Kind == NGReward.Radio && timer.Remaining == 60, "radio supersedes burger and pauses in meetings");
        timer.Tick(60, false);
        check(!timer.Active, "radio expires during task play");
        timer.Start(NGReward.Radio, 60); timer.Stop();
        check(!timer.Active, "radio effect can end early");
        CheckRadio(check);

        var sabotages = new[] { NGReward.Reactor, NGReward.Oxygen, NGReward.Comms };
        foreach (var kind in sabotages)
        {
            var round = new NGSabotageRound();
            check(round.CanReserve(false) && !round.CanReserve(true), "an existing ship emergency also blocks all sabotage perks");
            check(round.Reserve(4, kind, 1, true), "first meeting request takes the shared slot");
            check(round.Observe(false, 0) == null && round.Queued, "a queued sabotage cannot win before it starts");
            foreach (var other in sabotages)
                check(!round.CanReserve(false) && !round.Reserve(5, other, 2, true) && round.Owner == 4 && round.Kind == kind,
                    $"a queued {kind} excludes {other} while the ship is still idle");
            round.Started();
            check(round.Observe(true, 5) == null && round.Kind == kind, "the active countdown is not a win");
            foreach (var other in sabotages)
            {
                var waiting = new NGPerkSlots();
                waiting.Grant(5, other, 2);
                if (round.Reserve(5, other, 2, false)) waiting.Spend(5, other, 2);
                check(waiting.Next(5, other) == 2 && !round.CanReserve(false) && !round.CanReserve(true) &&
                    round.Owner == 4 && round.Kind == kind, $"an active {kind} blocks {other} without consuming it");
            }
            check(round.Observe(false, 10000) == null && round.Kind == null && round.Observe(false, -1) == null,
                "repairs remove the old caller and prevent stale wins");
            check(round.CanReserve(false) && round.Reserve(7, kind, 3, false), "all sabotage perks are unlocked after repair");
            round.Release(4, 1);
            round.Release(7, 1);
            check(!round.CanReserve(false) && round.Owner == 7 && round.Task == 3, "stale repair cannot release another round");
            check(round.Observe(true, 0) == (kind == NGReward.Comms ? null : (byte?)7) &&
                round.Observe(false, -1) == null, "critical expiry belongs to exactly the latest caller and comms cannot win");
            var client = new NGSabotageRound();
            client.Reserve(4, kind, 1, true);
            client.Started();
            check(!client.CanReserve(false), "client stays locked while waiting for native system updates");
            client.Release(4, 1);
            check(client.CanReserve(false) && !client.CanReserve(true), "unlock requires host confirmation and an idle ship");
        }
        foreach (var reward in rewards)
        {
            check(NGWordModeRules.CanUse(reward, false, false) == (reward != NGReward.Hint), "hints have no manual action");
            check(NGWordModeRules.CanUse(reward, true, true) == (reward is not (NGReward.Hint or NGReward.Meeting)),
                "all manual perks except forced meeting work in meetings");
            var testSlot = new NGPerkSlots();
            check(testSlot.Grant(2, reward, 1) && testSlot.Spend(2, reward, 1) == (reward != NGReward.Hint) &&
                !testSlot.Spend(2, reward, 1), "each perk is granted and applied once");
            check(!NGWordModeRules.CanUse(reward, true, false), "block actions during meeting transitions and results");
            check(NGWordModeRules.CanDiscard(reward) == (reward != NGReward.Hint),
                "discard clears every button including itself and preserves applied hints");
            foreach (var incoming in rewards)
                check(NGWordModeRules.ShouldReplace(reward, incoming) == (reward != NGReward.Hint && reward != incoming),
                    $"replace only different unused buttons: {reward} -> {incoming}");
        }
        var slots = new NGPerkSlots();
        for (int task = 1; task <= 10; task++)
            check(slots.Grant(2, NGReward.Shuffle, task) && slots.Count(2) == task, "count every grant up to a two-digit stack");
        for (int task = 1; task <= 10; task++)
            check(slots.Spend(2, NGReward.Shuffle, task) && !slots.Spend(2, NGReward.Shuffle, task) &&
                slots.Count(2) == 10 - task, "only confirmed uses decrement the displayed stack");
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
                var kind = id == 0 ? NGReward.Discard : buttons[id % buttons.Length];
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
        var practice = new NGWordSurvivors();
        practice.Count(1, false, false, false, true);
        var oneOpponent = practice;
        oneOpponent.Count(0, true, false, true);
        check(oneOpponent.Winner == 1 && !oneOpponent.Draw, "a sole surviving dummy still wins normally");
        practice.Count(2, false, false, false, true);
        var playing = practice;
        playing.Count(0, false, false, false);
        check(!playing.Draw && !playing.Winner.HasValue, "the host can play against silent dummies");
        practice.Count(0, true, false, true);
        check(practice.Draw && !practice.Winner.HasValue, "do not strand a dead host with multiple silent dummies");
        Console.WriteLine("PASS NG Word Game: 11 perks, stacked uses, OK Word, personal task bar, map pools, extra tasks, burger and radio timers, sabotage wins, comms, meetings, hints, 2–24 player redeals and last survivor");
    }

    private static void CheckRadio(Action<bool, string> check)
    {
        var random = new Random(704);
        for (int count = 10; count <= 20; count++)
        {
            var task = new NGRadioProgress(count, random);
            var seen = new HashSet<string>();
            int request = 100;
            while (!task.Finished)
            {
                int index = task.Completed;
                int start = index / 5 * 5;
                check(task.PageStart == start && task.Count == count && task.Label(5) == null &&
                    task.Label(index % 5) == NGRadioProgress.Catalog[task.Current].Display, "read only the active word on its page");
                if (index == start)
                {
                    for (int row = 0; row < 5; row++)
                    {
                        var word = task.Label(row);
                        check(start + row < count ? word != null && seen.Add(word) : word == null,
                            "no repeats between pages or padding on partial pages");
                    }
                }
                int before = task.Current;
                check(task.Begin(++request) && !task.Accept(request + 1), "unrelated recognition rejected");
                task.Pause();
                check(!task.Accept(request) && !task.Begin(request) && task.Current == before && task.Completed == index,
                    "closing or pausing retains the word and invalidates late recognition");
                check(task.Begin(++request) && task.Accept(request) && !task.Accept(request) &&
                    task.Completed == index + 1 && task.Finished == (index + 1 == count), "one count per distinct recognized word");
            }
            check(seen.Count == count && task.Current == -1 && !task.Begin(++request), "word quota completes once");
        }
        var a = new NGRadioProgress(10, random);
        var b = new NGRadioProgress(10, random);
        a.Begin(1); a.Accept(1);
        check(a.Completed == 1 && b.Completed == 0, "long tasks have independent speech progress");
        var jobs = new NGRadioRequests();
        jobs.Receive(1, 100, 2, 0);
        jobs.Receive(1, 100, 2, 4);
        jobs.Receive(2, 100, 5, 5);
        check(jobs.TryGet(1, 10, out var key, out var prompt) && key == 100 && prompt == 2, "owner refresh extends recognition");
        jobs.Receive(1, 100, -1, 10);
        jobs.Receive(1, 100, 2, 10);
        check(!jobs.TryGet(1, 10, out _, out _) && jobs.TryGet(2, 10, out _, out _), "closed prompts stay closed per player");
        jobs.Receive(1, 101, 4, 11);
        jobs.Receive(1, 100, -1, 12);
        jobs.Receive(1, 101, 3, 12);
        check(jobs.TryGet(1, 13, out key, out prompt) && key == 101 && prompt == 4 &&
            !jobs.TryGet(1, 19, out _, out _), "late packets cannot replace the current word or extend expired input");
        Console.WriteLine("PASS Radio Operator: all word counts 10–20, five-word paging, partial pages, resume, duplicate and stale results");
    }
}
