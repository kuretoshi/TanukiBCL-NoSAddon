using Virial.Media.Presentations;
using Radar = TanukiBCL.Roles.SonarmanVisual.Guide;

namespace TanukiBCL.Roles;

internal sealed partial class RoleGuide
{
    internal void Megaphone()
    {
        Scene("megaphone.range", 7);
        Crew(WhiteCrew, -2);
        Crew(BlueCrew, 2, left: true);
        Voice(-1.55f, .04f, .3f, 2.7f, Muted);
        Arrow(-1.25f, -.15f, 0, Muted, .5f, 2.7f);
        Cue("megaphone.far", 0, 2.7f, false);
        Art(VoiceRoleIcons.PortableMegaphone, -2, .49f, .39f, 2.7f);
        Voice(-1.55f, .04f, 2.7f, 6.8f, Blue);
        Arrow(-1.25f, 1.64f, 0, Blue, 2.95f, travel: 1.35f);
        Cue("megaphone.on", 2.7f, 4.3f);
        Cue("megaphone.hear", 4.3f, success: true);

        Scene("megaphone.battery", 7);
        Crew(WhiteCrew, -1.85f);
        Art(VoiceRoleIcons.PortableMegaphone, -1.85f, .49f, .39f, 0, 3);
        Gauge();
        Label("megaphone.charge", .66f, .44f, Muted);
        for (int i = 0; i < 6; i++) Box(-.6f + .28f * i, 0, .245f, .22f, Gold, 0, 3 - i * .41f);
        Box(-.6f, 0, .245f, .22f, Green, 4.65f);
        Cue("megaphone.drain", 0, 3);
        Cue("megaphone.empty", 3, 4.65f, false);
        Cue("megaphone.task", 4.65f, success: true);
    }

    internal void Interview()
    {
        Scene("interview.sight", 6.5f);
        Crew(WhiteCrew, -2.32f).RunTo(new(-1.94f, 0), .45f);
        Wall(.6f);
        Label("interview.visible", -.59f, .48f, Green);
        Label("interview.hidden", 1.65f, .48f, Red);
        Crew(BlueCrew, -.45f, left: true);
        Crew(YellowCrew, 1.94f, left: true);
        Voice(-.93f, .07f, .5f, 3.3f, Blue);
        Voice(1.42f, .07f, 3.4f, 6.25f, Gold);
        Arrow(-1.2f, -1.52f, .04f, Green, .85f, 3.3f);
        Arrow(1.15f, .72f, .04f, Red, 3.75f);
        Cue("interview.record", 0, 3.35f, true);
        Cue("interview.skip", 3.35f, success: false);

        Scene("interview.meeting", 6.2f);
        Crew(WhiteCrew, 0);
        Crew(BlueCrew, -1.95f);
        Crew(YellowCrew, 1.95f, left: true);
        Voice(0, .53f, 1.65f, 6, Blue);
        Arrow(-.48f, -1.6f, 0, Blue, 1.8f);
        Arrow(.48f, 1.6f, 0, Blue, 1.8f);
        Cue("interview.play", 0, 2.45f);
        Cue("interview.everyone", 2.45f, success: true);
    }

    internal void Listen()
    {
        Scene("ear.use", 8.3f);
        Wall(0);
        Crew(WhiteCrew, -2.18f).At(At(.85f)).RunTo(new(-1.13f, 0), 1.2f)
            .At(At(6)).RunTo(new(-2.18f, 0), 1.1f);
        var ear = Art(WallEarVisual.GuideImage, -.47f, 0, .53f);
        ear.Color.Add(At(2.1f), .15f, Green);
        ear.Color.Add(At(6), .15f, new(255, 255, 255));
        Crew(BlueCrew, 1.95f, left: true);
        Voice(1.46f, .06f, 2.1f, 5.95f, Blue);
        Arrow(1.15f, -.25f, 0, Blue, 2.4f, 6, 1);
        Cue("ear.near", 0, 2.1f);
        Cue("ear.listen", 2.1f, 3.7f);
        Cue("ear.freeze", 3.7f, 6, true);
        Cue("ear.release", 6, success: true);

        Scene("ear.otherSide", 5.3f);
        Wall(0);
        Art(WallEarVisual.GuideImage, -.47f, 0, .53f);
        Crew(WhiteCrew, 2.05f, left: true).At(At(.4f)).RunTo(new(.46f, 0), 1.5f);
        Cue("ear.try", 0, 1.9f);
        Cue("ear.blocked", 1.9f, success: false);
    }

    internal void Clone()
    {
        Scene("clone.summon", 7.5f);
        Crew(WhiteCrew, -1.95f);
        Label("clone.original", -1.95f, .45f, Muted);
        Voice(-1.43f, .06f, .4f, 2.75f, Blue);
        Cue("clone.record", 0, 2.8f);
        Crew(WhiteCrew, -1.18f, at: 2.8f).Wait(.5f).RunTo(new(1.7f, 0), 2);
        Label("clone.copy", -1.18f, .45f, Gold, 2.8f).Wait(.5f).MoveTo(new(1.7f, .45f), 2, Easing.Linear);
        Voice(2.18f, .06f, 5.3f, 7.35f, Blue);
        Cue("clone.spawn", 2.8f, 5.3f);
        Cue("clone.loop", 5.3f, success: true);

        Scene("clone.hit", 6.5f);
        Crew(WhiteCrew, -1.85f);
        Label("clone.original", -1.85f, .45f, Green);
        Crew(WhiteCrew, .55f, until: 3.4f).At(At(2.45f)).Die(true);
        Label("clone.copy", .55f, .45f, Gold, 0, 3.4f);
        Crew(RedCrew, 2.12f, left: true).At(At(.85f)).RunTo(new(1.2f, 0), 1.6f);
        Cue("clone.attack", 0, 2.45f);
        Cue("clone.gone", 2.45f, 4.2f);
        Cue("clone.alive", 4.2f, success: true);
    }

    internal void Parrot()
    {
        Scene("bird.memory", 8.7f);
        Art(ParrotVisual.GuideImage, -.86f, 0, .6f).At(At(5.85f)).ScaleTo(1.25f, .2f).ScaleTo(1, .3f);
        Crew(BlueCrew, -1.96f);
        Voice(-1.51f, .08f, .35f, 2.35f, Blue);
        Label("bird.example", -1.96f, .48f, Blue, .35f, 2.35f);
        Crew(WhiteCrew, .28f, left: true).At(At(2.35f)).RunTo(new(2.2f, 0), 1.25f)
            .Wait(.8f).RunTo(new(.28f, 0), 1.45f);
        Voice(-.33f, .08f, 5.85f, 8.55f, Blue);
        Label("bird.example", -.86f, .48f, Blue, 5.85f);
        Cue("bird.record", 0, 2.35f);
        Cue("bird.leave", 2.35f, 4.4f);
        Cue("bird.return", 4.4f, 5.85f);
        Cue("bird.play", 5.85f, success: true);

        Scene("bird.stay", 5);
        Art(ParrotVisual.GuideImage, -.55f, 0, .6f);
        Crew(WhiteCrew, 1.85f, left: true).At(At(.2f)).RunTo(new(.48f, 0), 1.15f);
        Voice(-.05f, .08f, 1.35f, 2.55f, Blue);
        Cue("bird.once", 0, 2.55f);
        Cue("bird.wait", 2.55f, success: false);
    }

    internal void Sonar()
    {
        const float entry = -1.54f, x = -.86f, walk = .65f, blue = 2.01f, period = 3, speak = 1.95f;
        float hit = period * (1 + (float)SonarmanRound.Bearing(blue - x, 0));
        Scene("sonar.direction", 3 * period);
        Wall(.53f);
        Crew(BlueCrew, blue, left: true);
        Voice(1.49f, .05f, speak, hit + 1, Blue);
        // Keep every radar layer centred on the walking player. The first pass
        // over blue is silent, and the second pass still uses the live bearing.
        Art(Radar.Face, entry, 0, Radar.Width).MoveTo(new(x, 0), walk, Easing.Linear);
        var scan = Art(Radar.Sweep, entry, 0, Radar.Width);
        scan.MoveTo(new(x, 0), walk, Easing.Linear).At(At(0));
        scan.Rotation.Initial = SonarmanVisual.Angle(0);
        for (int turn = 0; turn < 3; turn++)
        {
            float at = turn * period, time = System.Math.Min(period, duration - at);
            scan.RotateTo(SonarmanVisual.Angle(turn + time / period), time, Easing.Linear);
            var wave = lib.Image(Radar.Wave, new(turn == 0 ? entry : x, 0), Radar.Width);
            Animation.Add(wave);
            if (turn == 0) wave.At(At(0)).MoveTo(new(x, 0), walk, Easing.Linear);
            wave.Scale.Initial = SonarmanVisual.WaveSize(0);
            wave.Hidden().At(At(at)).FadeIn(.05f).FadeOut(time - .05f);
            wave.At(At(at)).ScaleTo(SonarmanVisual.WaveSize(time / period), time, Easing.Linear);
        }
        Crew(WhiteCrew, entry).RunTo(new(x, 0), walk);
        var signal = lib.Image(Radar.Signal, new(x + Radar.Rim, 0), Radar.Width);
        Animation.Add(signal);
        signal.Hidden().At(At(hit)).Show().At(At(hit + period)).Hide();
        Cue("sonar.quiet", 0, speak);
        Cue("sonar.speak", speak, hit);
        Cue("sonar.dot", hit, hit + period, true);
        Cue("sonar.silent", hit + period);
    }
}
