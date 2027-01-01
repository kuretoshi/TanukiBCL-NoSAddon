using Virial.Media.Presentations;

namespace TanukiBCL.Roles;

internal sealed partial class RoleGuide
{
    internal void FlyKites()
    {
        Scene("kite.tie", 6);
        Crew(BlueCrew, -1.75f, -.22f);
        for (int i = 0; i < 2; i++)
        {
            float x = .05f + 1.53f * i, tie = 1.05f + 1.4f * i;
            Crew(i == 0 ? WhiteCrew : YellowCrew, x, -.28f, left: true)
                .At(At(tie)).MoveTo(new(x, .04f), .55f);
            Art(KiteFlyer.Kite, x, .05f, .42f, tie).MoveTo(new(x, .42f), .55f);
            Arrow(-1.48f, x - .28f, .13f + .16f * i, Gold, tie, travel: .55f);
        }
        Cue("kite.capture", 0, 3.2f);
        Cue("kite.hold", 3.2f, success: true);

        Scene("kite.danger", 5.2f);
        Crew(BlueCrew, -1.55f, -.15f);
        Art(KiteFlyer.Kite, 1.3f, .35f, .45f, until: 3.3f)
            .At(At(2.6f)).MoveTo(new(1.3f, 1.1f), .7f);
        Crew(WhiteCrew, 1.3f, -.05f, until: 3.3f, left: true)
            .At(At(2.6f)).MoveTo(new(1.3f, .74f), .7f);
        Arrow(-1.25f, .95f, .1f, Gold, 0, 2.6f);
        Cue("kite.keep", 0, 2.6f);
        Cue("kite.lost", 2.6f, success: false);
    }

    internal void LaunchTop(bool partner)
    {
        Scene(partner ? "spin.steer" : "spin.make", 6);
        Crew(BlueCrew, -1.85f, -.08f);
        Crew(WhiteCrew, -.76f, -.08f, until: 1.15f, left: true);
        Art(TopMaker.TopIcon, -.76f, -.08f, .45f, 1.1f, 2.5f)
            .MoveTo(new(-1.44f, .04f), .47f);
        Label("spin.shout", -1.68f, .46f, Gold, 1.55f, 2.9f);
        var top = Art(TopMaker.TopIcon, -1.44f, .04f, .6f, 2.45f);
        top.MoveTo(new(.96f, -.05f), 1.2f, Easing.Linear)
            .MoveTo(new(1.96f, -.05f), .53f, Easing.Linear);
        top.At(At(2.45f)).RotateTo(14, .4f).RotateTo(-13, .4f).RotateTo(14, .4f).RotateTo(-12, .53f);
        Crew(YellowCrew, 1.26f, -.05f, until: 4.32f, left: true)
            .At(At(3.65f)).MoveTo(new(3.1f, .44f), .62f, Easing.Linear);
        Cue(partner ? "spin.wait" : "spin.capture", 0, 2.45f);
        Cue(partner ? "spin.turn" : "spin.fire", 2.45f, 3.65f);
        Cue("spin.hit", 3.65f, success: true);

        Scene("spin.recover", 5);
        Art(TopMaker.TopIcon, 1.25f, -.1f, .58f, until: 2.55f);
        Crew(BlueCrew, -1.8f, -.13f).At(At(.85f)).MoveTo(new(.77f, -.13f), 1.7f);
        Art(TopMaker.TopIcon, 1.25f, -.1f, .45f, 2.55f).MoveTo(new(1.16f, .04f), .4f);
        Cue("spin.stop", 0, 2.55f);
        Cue("spin.again", 2.55f, success: true);
    }
}
