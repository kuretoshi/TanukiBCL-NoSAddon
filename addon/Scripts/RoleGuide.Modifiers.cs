using Virial.Media.Presentations;

namespace TanukiBCL.Roles;

internal sealed partial class RoleGuide
{
    // Ten segments show relative levels only. The lobby controls the actual thresholds and times.
    private void Gauge()
    {
        for (int i = 0; i < 10; i++) Box(-.6f + .28f * i, 0, .245f, .22f, new(63, 72, 87));
    }

    internal void Volume()
    {
        foreach (bool loud in new[] { false, true })
        {
            Scene(loud ? "volume.loud" : "volume.quiet", 5.5f);
            var actor = Crew(WhiteCrew, -1.95f);
            Voice(-1.45f, .09f, .65f, 3.15f, loud ? Red : Blue);
            Gauge();
            Box(.94f, 0, .025f, .55f, Red);
            Label("volume.limit", .94f, .46f, Red);
            for (int i = 0; i < (loud ? 7 : 4); i++)
                Box(-.6f + .28f * i, 0, .245f, .22f, i >= 6 ? Red : Blue, .8f + i * .35f);
            Cue(loud ? "volume.shout" : "volume.soft", 0, 2.9f);
            if (loud) actor.At(At(2.9f)).Die(true);
            Cue(loud ? "volume.over" : "volume.safe", 2.9f, success: !loud);
        }
    }

    internal void Silence()
    {
        foreach (bool speak in new[] { true, false })
        {
            Scene(speak ? "silence.reset" : "silence.timeout", 6.6f);
            var actor = Crew(WhiteCrew, -1.95f);
            Gauge();
            Label("silence.time", .66f, .44f, Muted);
            for (int i = 0; i < 10; i++)
            {
                float end = .55f + (9 - i) * .37f;
                Box(-.6f + .28f * i, 0, .245f, .22f, i < 3 ? Red : Blue, 0, speak && end > 3.1f ? null : end);
                if (speak && end <= 3.1f) Box(-.6f + .28f * i, 0, .245f, .22f, Green, 3.1f);
            }
            Cue("silence.quiet", 0, speak ? 2.5f : 3.88f);
            if (speak)
            {
                Voice(-1.45f, .09f, 2.5f, 4.7f, Green);
                Cue("silence.speak", 2.5f, 3.6f);
                Cue("silence.full", 3.6f, success: true);
            }
            else
            {
                actor.At(At(3.88f)).Die(true);
                Cue("silence.zero", 3.88f, success: false);
            }
        }
    }

    internal void SpeechBudget()
    {
        Scene("budget.drain", 7);
        Crew(WhiteCrew, -1.95f);
        Gauge();
        Label("budget.time", .66f, .44f, Muted);
        for (int i = 0; i < 10; i++)
            Box(-.6f + .28f * i, 0, .245f, .22f, Blue, 0, i < 4 ? null : .8f + (9 - i) * .48f);
        Voice(-1.45f, .09f, .35f, 3.25f, Blue);
        Cue("budget.speak", 0, 3.25f);
        Cue("budget.pause", 3.25f, success: true);

        Scene("budget.reward", 6);
        Crew(WhiteCrew, -1.95f);
        Gauge();
        Label("budget.time", .66f, .44f, Muted);
        for (int i = 0; i < 7; i++)
            Box(-.6f + .28f * i, 0, .245f, .22f, i < 4 ? Blue : Green, i < 4 ? 0 : 2.4f + (i - 4) * .27f);
        Cue("budget.task", 0, 2.4f);
        Cue("budget.more", 2.4f, success: true);
    }

    internal void ForbiddenWord()
    {
        foreach (bool match in new[] { false, true })
        {
            Scene(match ? "word.match" : "word.clear", 5.6f);
            var actor = Crew(WhiteCrew, -1.7f).At(At(.55f)).RunTo(new(-.85f, 0), .75f);
            Label("word.example", 1.27f, .33f, Gold);
            Art(VoiceRoleIcons.NGWord, 1.27f, -.19f, .6f);
            Voice(-.4f, .05f, 1.45f, 3.1f, Blue);
            Label(match ? "word.wrong" : "word.right", -.85f, .48f, Blue, 1.35f);
            Cue("word.compare", 0, 3.1f);
            if (match) actor.At(At(3.1f)).Die(true);
            Cue(match ? "word.out" : "word.safe", 3.1f, success: !match);
        }
    }

    internal void LastWords()
    {
        Scene("last.record", 7.7f);
        Crew(WhiteCrew, -1.65f).At(At(.95f)).Die(true).Wait(2.5f).MoveTo(new(-2.22f, .35f), .8f);
        Voice(-1.15f, .05f, 1.25f, 3.4f, Blue);
        Art(VoiceRoleIcons.DyingVoiceMessage, -1.55f, -.18f, .56f, 3.85f);
        Crew(BlueCrew, 2.15f, -.18f, 3.8f, left: true).At(At(4.25f)).RunTo(new(-.28f, -.18f), 1.45f);
        Voice(-.94f, -.12f, 5.7f, 7.6f, Gold);
        Cue("last.death", 0, 1.25f);
        Cue("last.save", 1.25f, 3.85f);
        Cue("last.approach", 3.85f, 5.7f);
        Cue("last.hear", 5.7f, success: true);

        Scene("last.replay", 6.3f);
        Art(VoiceRoleIcons.DyingVoiceMessage, -1.55f, 0, .65f);
        Crew(BlueCrew, -.28f).At(At(.45f)).RunTo(new(2.15f, 0), 1.4f).Wait(.75f).RunTo(new(-.28f, 0), 1.4f);
        Voice(-.94f, 0, 4, 6.2f, Gold);
        Cue("last.leave", 0, 4);
        Cue("last.again", 4, success: true);
    }

    internal void Bits()
    {
        Scene("bits.progress", 9.6f);
        var levels = BitCharacterProgress.Bits;
        Box(0, -.35f, 4.4f, .018f, Muted);
        for (int i = 0; i <= levels.Length; i++)
        {
            float x = -2.2f + i * .88f, at = i * 1.4f;
            bool normal = i == levels.Length;
            string title = normal ? Tr("bits.normal") : levels[i] + "bit";
            Put(lib.Text(title, new(x, -.57f), 1.12f, Muted));
            Box(x, -.35f, .09f, .09f, Green, at);
            if (normal) Crew(RedCrew, x, .12f, at);
            else Art(BitCharacterVisual.GuideStages[i], x, .12f, 1.06f, at, at + 1.4f)
                .Wait(.68f).MoveTo(new(x + .88f, .12f), .72f, Easing.Linear);
        }
        Cue("bits.advance", 0, 7);
        Cue("bits.back", 7, success: true);
        Scene("bits.meeting", 6);
        Art(BitCharacterVisual.GuideStages[2], -1.5f, 0, 1.2f, 0, 4);
        Art(BitCharacterVisual.GuideStages[3], -1.5f, 0, 1.2f, 4);
        Put(lib.Text("8bit", new(0, 0), 1.8f, Gold));
        Voice(1.45f, 0, .4f, 3.3f, Blue);
        Cue("bits.pause", 0, 3.3f);
        Arrow(.54f, 1.18f, 0, Green, 3.3f);
        Put(lib.Text("16bit", new(1.72f, 0), 1.8f, Green), 4);
        Cue("bits.resume", 3.3f, success: true);
    }
}
