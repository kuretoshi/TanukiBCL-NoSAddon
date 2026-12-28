using TanukiBCL.Roles;

internal sealed class KillMotionTests : KillMotion
{
    private readonly record struct Pose(Part Part, float X, float Y, float Width, float Height, float Angle, float Alpha);
    private readonly List<Pose> frame = new();
    protected override void Draw(Part part, float x, float y, float width, float height, float angle, int rgb, float alpha) =>
        frame.Add(new(part, x, y, width, height, angle, alpha));

    private List<Pose> At(Attack attack, float t)
    {
        frame.Clear();
        Render(attack, t);
        return frame;
    }

    internal static void Run(Action<bool, string> check)
    {
        var stage = new KillMotionTests();
        check(FinishTime(-.16f, -.16f) < Fire && FinishTime(.16f, -.16f) > 1.20f,
            "even an immediate results fade includes contact and disappearance");
        check(FinishTime(.87f, .87f) >= .87f, "a later result never rewinds the hit");
        foreach (var attack in Enum.GetValues<Attack>())
        {
            check(stage.At(attack, -.01f).Count == 0 && stage.At(attack, Duration).Count == 0, "respect NoS overlay boundaries");
            for (int i = 0; i < 240; i++)
            {
                var frame = stage.At(attack, i / 120f);
                check(frame.All(p => float.IsFinite(p.X + p.Y + p.Width + p.Height + p.Angle) &&
                    p.Width >= 0 && p.Height >= 0 && p.Alpha is >= 0 and <= 1), "valid transforms and opacity");
                check(frame.Count(p => p.Part == Part.Killer) == (attack == Attack.NGWord ? 0 : 1), "no attacker on a word elimination");
                if (attack == Attack.NGWord)
                    check(frame.Count(p => p.Part == Part.Victim) == 1, "the speaker stays visible");
                check(frame.Count(p => p.Part == Part.Victim) <= 1, "no duplicate victim");
                check(frame.Count < 50, "bounded effect count");
            }
        }
        foreach (var attack in new[] { Attack.Super, Attack.Evil })
        {
            Pose Target(float t) => stage.At(attack, t).Single(p => p.Part == Part.Victim);
            var before = Target(Contact - .04f);
            var contact = Target(Contact);
            var hold = Target(Launch - .01f);
            var flying = Target(Launch + .23f);
            check(contact.Width < before.Width && Math.Abs(hold.X - contact.X) < .07f, "hit stop before launch");
            check(ThrowX(Contact) == 0 && ThrowY(Launch) == 0 && Roll(Launch) == 0, "native actors remain anchored through contact");
            check(ThrowX(.80f) > 7 && Roll(.80f) < -320 && ThrowY(.80f) > 1, "native victim clears the frame before the shot");
            check(!stage.At(attack, .55f).Any(p => p.Part is Part.Claw or Part.Fist), "no hanging glove after follow-through");
            check(flying.X > contact.X + 2 && flying.Y > contact.Y && flying.Angle < -150, "rotate and launch up and away");
            check(Target(Launch + .55f).X > 7 && !stage.At(attack, 1.5f).Any(p => p.Part == Part.Victim), "clear the viewport");
            var hit = stage.At(attack, Contact);
            check(hit.Any(p => p.Part == (attack == Attack.Super ? Part.Fist : Part.Claw)) &&
                hit.Any(p => p.Part == Part.Burst) && hit.All(p => p.Part != Part.Beam), "role-specific single punch");
        }
        var charge = stage.At(Attack.Laser, Fire - .04f);
        check(charge.Any(p => p.Part == Part.Victim && p.Alpha == 1) && charge.All(p => p.Part != Part.Beam), "charge precedes beam");
        var beam = stage.At(Attack.Laser, .9f);
        check(beam.Any(p => p.Part == Part.Beam) && beam.Any(p => p.Part == Part.Victim && p.Alpha is > 0 and < 1),
            "dissolve victim inside beam");
        var after = stage.At(Attack.Laser, 1.35f);
        check(after.All(p => p.Part != Part.Victim) && after.Any(p => p.Part == Part.Streak), "fragments outlive victim");
        check(stage.At(Attack.Laser, 1.91f).All(p => p.Part is Part.Killer or Part.Megaphone), "beam and debris clear");
        var caught = stage.At(Attack.NGWord, Hitch + .10f);
        check(caught.Any(p => p.Part == Part.Bubble) && caught.Any(p => p.Part == Part.Glove) &&
            caught.Any(p => p.Part == Part.Sweat), "speech catches and the character reaches up");
        Pose Speaker(float t) => stage.At(Attack.NGWord, t).Single(p => p.Part == Part.Victim);
        check(Speaker(.96f).Height < .85f && Speaker(1.23f).Angle is > 30 and < 75, "sag before tipping");
        check(Speaker(Landing).Angle == 90 && Speaker(Landing + .08f).Angle < 90, "touch down and rebound");
        check(Speaker(1.89f).Angle == 90 && stage.At(Attack.NGWord, 1.92f).Count == 1, "rest on the floor after the dust clears");
        foreach (bool landing in new[] { false, true })
        {
            var cue = NGWordFallSound.Create(landing);
            check(cue[0] == 0 && cue[^1] == 0 && cue.All(s => Math.Abs(s) < .85f) && cue.Any(s => Math.Abs(s) > .20f),
                "breath and landing have audible peaks, clean edges and headroom");
        }
        Console.WriteLine("PASS kill overlays: four 240-frame timelines, impact, flight, dissolve, stumble and landing sounds");
    }
}
