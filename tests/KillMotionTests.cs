using TanukiBCL.Roles;

internal sealed class KillMotionTests : KillMotion
{
    private readonly record struct Pose(Part Part, float X, float Y, float Width, float Height, float Angle, float Alpha);
    private readonly List<Pose> frame = new();
    protected override void Draw(Part part, float x, float y, float width, float height, float angle, int rgb, float alpha) =>
        frame.Add(new(part, x, y, width, height, angle, alpha));

    private List<Pose> At(Attack attack, float t, bool fromRight = false)
    {
        frame.Clear();
        Render(attack, t, fromRight);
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
                check(frame.Count(p => p.Part == Part.Killer) == (attack is Attack.NGWord or Attack.Top or Attack.Kite ? 0 : 1),
                    "Only the punches and laser draw a humanoid attacker");
                check(frame.Count(p => p.Part == Part.Top) == (attack == Attack.Top ? 1 : 0),
                    "Only a spinning top kill draws the top");
                check(frame.Count(p => p.Part == Part.Kite) == (attack == Attack.Kite && i / 120f < 1.51f ? 1 : 0),
                    "One kite until it leaves the screen, and none in other kills");
                if (attack == Attack.NGWord)
                    check(frame.Count(p => p.Part == Part.Victim) == 1, "the speaker stays visible");
                check(frame.Count(p => p.Part == Part.Victim) <= 1, "no duplicate victim");
                check(frame.Count < 50, "bounded effect count");
            }
        }
        var tied = stage.At(Attack.Kite, KiteCut - .05f);
        check(tied.Count(p => p.Part == Part.Cord) == 8 && !tied.Any(p => p.Part == Part.Burst), "intact tether and two bindings");
        check(stage.At(Attack.Kite, KiteCut).Any(p => p.Part == Part.Burst), "cut flashes at the breaking point");
        var previous = stage.At(Attack.Kite, KiteCut).Single(p => p.Part == Part.Victim);
        for (int i = 1; i <= 100; i++)
        {
            var frame = stage.At(Attack.Kite, KiteCut + .01f * i);
            var victim = frame.Single(p => p.Part == Part.Victim);
            var kite = frame.Single(p => p.Part == Part.Kite);
            check(victim.Y > previous.Y && victim.Width < previous.Width && victim.Angle == kite.Angle &&
                Math.Abs(victim.X - kite.X) < .17f && Math.Abs(victim.Y - kite.Y) < .17f &&
                frame.Count(p => p.Part == Part.Cord) >= 6, "the rider stays strapped to the rising, shrinking kite");
            previous = victim;
        }
        check(previous.Y > 3.5f && stage.At(Attack.Kite, 1.6f).Count == 0, "kite and rider clear the upper edge before the wipe");
        foreach (bool fromRight in new[] { false, true })
        {
            int side = fromRight ? -1 : 1;
            Pose AtTop(float t, Part part) => stage.At(Attack.Top, t, fromRight).Single(p => p.Part == part);
            check(AtTop(0, Part.Top).X * side < -8 && AtTop(.3f, Part.Top).X * side is > -4 and < -1 &&
                AtTop(TopContact, Part.Top).X * side < 0, "Approach from outside the frame");
            var waiting = AtTop(TopContact - .01f, Part.Victim);
            var impact = AtTop(TopContact, Part.Victim);
            var held = AtTop(TopContact + .05f, Part.Victim);
            var airborne = AtTop(TopContact + .26f, Part.Victim);
            check(impact.X * side > 0 && impact.Width < waiting.Width && held == impact,
                "Hold the victim against the rim during contact");
            check((airborne.X - impact.X) * side > 3 && airborne.Y > impact.Y &&
                airborne.Angle * side < -150, "Throw and roll away from the collision");
            check(AtTop(TopContact + .62f, Part.Victim).X * side > 9 &&
                stage.At(Attack.Top, 1.2f, fromRight).All(p => p.Part != Part.Victim) &&
                AtTop(1.7f, Part.Top).X * side > 9, "Victim clears a wide viewport before the top exits");
            foreach (int fps in new[] { 12, 30, 60, 90, 144 })
            {
                var cue = new TopCues();
                bool flashed = false;
                for (int i = 0; i < fps * 2; i++)
                {
                    float t = i / (float)fps;
                    var poses = stage.At(Attack.Top, t, fromRight);
                    bool flash = poses.Any(p => p.Part == Part.Burst);
                    check(cue.Strike(t) == (flash && !flashed), "The first impact flash and sound share a frame");
                    if (flash) check(poses.Any(p => p.Part == Part.Star), "Contact throws sparks");
                    flashed |= flash;
                }
                check(flashed, "A slow viewer still sees the contact");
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
        Console.WriteLine("PASS kill overlays: six 240-frame timelines, punches, beam, stumble, mirrored top flight and kite release");
    }
}
