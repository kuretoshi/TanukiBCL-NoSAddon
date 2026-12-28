using Virial.Media.Presentations;

namespace TanukiBCL.Roles;

internal sealed partial class RoleGuide
{
    internal void Hero(bool evil)
    {
        var costume = evil ? VoiceRoleIcons.EvilHero : VoiceRoleIcons.SuperHero;
        Scene("hero.transform", 6.6f);
        Crew(evil ? RedCrew : BlueCrew, -1.65f, until: 3.8f);
        Art(evil ? HeroVisual.EvilTransformIcon : HeroVisual.SuperTransformIcon, 0, 0, .62f, 0, 3.8f)
            .At(At(.75f)).ScaleTo(.8f, .13f).ScaleTo(1, .15f);
        Voice(-1.16f, .06f, 1.9f, 3.8f, Gold);
        Label("hero.word", -1.65f, .46f, Gold, 1.9f, 3.8f);
        Arrow(.46f, 1.16f, 0, Gold, 2.9f, 3.8f);
        Art(costume, 1.65f, 0, .88f, 3.6f).MoveTo(new(0, 0), .65f).ScaleTo(1.3f, .25f).ScaleTo(1.15f, .25f);
        Cue("hero.button", 0, 1.9f);
        Cue("hero.say", 1.9f, 3.8f);
        Cue("hero.ready", 3.8f, success: true);

        Scene(evil ? "hero.evilAttack" : "hero.misfire", 6);
        Art(costume, -1.8f, 0, .84f, 0, evil ? null : 2.9f).At(At(.85f)).MoveTo(new(-.4f, 0), 1.5f);
        var target = Crew(WhiteCrew, .6f, left: true);
        Label("hero.crew", .6f, .49f, Muted);
        if (evil) target.At(At(2.9f)).Die(true);
        else Crew(BlueCrew, -.4f, at: 2.9f).Die(true);
        Cue("hero.aim", 0, 2.9f);
        Cue(evil ? "hero.kill" : "hero.self", 2.9f, success: evil);

        Scene(evil ? "hero.superBreak" : "hero.evilBreak", 6.4f);
        Art(costume, -.65f, 0, .84f, 0, 3.3f);
        Art(evil ? VoiceRoleIcons.SuperHero : VoiceRoleIcons.EvilHero, 1.8f, 0, .84f)
            .At(At(1.5f)).MoveTo(new(.55f, 0), 1.5f);
        Crew(evil ? RedCrew : BlueCrew, -.65f, at: 3.3f).Die(true);
        Cue("hero.duel", 0, 3.3f);
        Cue("hero.down", 3.3f, success: false);
    }

    internal void Laser()
    {
        foreach (bool charge in new[] { true, false })
        {
            Scene(charge ? "laser.wide" : "laser.thin", 6.7f);
            Wall(.2f);
            Art(VoiceRoleIcons.MegaphoneLaser, -1.99f, -.13f, .83f);
            var target = Crew(BlueCrew, 1.82f, .25f, left: true);
            if (charge) Voice(-1.41f, .4f, .4f, 3.25f, Gold);
            Box(.41f, -.13f, 3.98f, .012f, Red, 0, 3.25f);
            Box(.41f, -.13f, 3.98f, charge ? .57f : .035f, Red, 3.25f, 4.28f);
            if (charge)
            {
                Box(.41f, -.13f, 3.98f, .23f, Gold, 3.25f, 4.28f);
                target.At(At(3.35f)).Die(true);
            }
            Cue(charge ? "laser.speak" : "laser.silent", 0, 3.25f);
            Cue("laser.auto", 3.25f, 4.5f);
            Cue(charge ? "laser.hit" : "laser.miss", 4.5f, success: charge);
        }
    }

    internal void Jam()
    {
        Scene("jam.target", 8.4f);
        Art(VoiceRoleIcons.VoiceJamminger, -1.9f, 0, .78f, 0, 3.3f).Wait(.45f).MoveTo(new(-.5f, 0), 1.4f);
        Crew(BlueCrew, .5f, 0, left: true);
        Label("jam.marked", .5f, .45f, Red, 1.85f, 6.25f);
        Voice(.02f, .07f, 1.85f, 3.3f, Blue);
        Voice(.02f, .07f, 6.25f, 8.25f, Blue);
        Cue("jam.near", 0, 1.85f);
        Cue("jam.set", 1.85f, 3.3f);
        Put(lib.Mark(MarkType.Cross, new(-.1f, .05f), 3, Red), 3.3f, 6.25f);
        Cue("jam.mute", 3.3f, 6.25f, false);
        Cue("jam.restore", 6.25f, success: true);

        Scene("jam.pitch", 6.5f);
        Crew(RedCrew, -1.36f);
        Crew(BlueCrew, 1.36f, left: true);
        Voice(-.85f, .08f, .4f, 6.35f, Gold);
        Voice(.85f, .08f, .4f, 6.35f, Blue);
        Label("jam.high", -1.36f, .36f, Gold, 1.35f, 4.4f).MoveTo(new(-1.36f, .62f), .55f);
        Label("jam.low", 1.36f, -.36f, Blue, 1.35f, 4.4f).MoveTo(new(1.36f, -.59f), .55f);
        Cue("jam.button", 0, 1.35f);
        Cue("jam.random", 1.35f, 4.4f);
        Cue("jam.normal", 4.4f, success: true);
    }

    internal void SwapVoices()
    {
        Scene("swap.positions", 9);
        Crew(RedCrew, -1.6f);
        Crew(BlueCrew, 1.6f, left: true);
        var a = Label("swap.red", -1.6f, .48f, Red);
        var b = Label("swap.blue", 1.6f, .48f, Blue);
        a.At(At(2)).MoveTo(new(1.6f, .48f), 1.2f).At(At(6)).MoveTo(new(-1.6f, .48f), 1.2f);
        b.At(At(2)).MoveTo(new(1.6f, -.5f), .3f).MoveTo(new(-1.6f, -.5f), .6f).MoveTo(new(-1.6f, .48f), .3f)
            .At(At(6)).MoveTo(new(-1.6f, -.5f), .3f).MoveTo(new(1.6f, -.5f), .6f).MoveTo(new(1.6f, .48f), .3f);
        Voice(-1.09f, .06f, 0, 2, Red);
        Voice(1.09f, .06f, 0, 2, Blue);
        Voice(-1.09f, .06f, 3.2f, 6, Blue);
        Voice(1.09f, .06f, 3.2f, 6, Red);
        Voice(-1.09f, .06f, 7.2f, 8.9f, Red);
        Voice(1.09f, .06f, 7.2f, 8.9f, Blue);
        Cue("swap.before", 0, 2);
        Cue("swap.active", 2, 3.2f);
        Cue("swap.hear", 3.2f, 6);
        Cue("swap.end", 6, success: true);
    }

    internal void Stone()
    {
        Scene("stone.draw", 7);
        Art(VoiceRoleIcons.VoiceStone, -1.77f, 0, .77f);
        Voice(-1.23f, .06f, .35f, 2.2f, Blue);
        Label("stone.word", -1.77f, .52f, Blue, .35f, 2.2f);
        Arrow(-.9f, 1.85f, 0, Green, 2.2f, 4.5f, 1.85f);
        Box(.46f, 0, 2.72f, .43f, Muted, 4.5f);
        Label("stone.text", .46f, 0, new(38, 44, 58), 4.5f);
        Cue("stone.say", 0, 2.2f);
        Cue("stone.drag", 2.2f, 4.5f);
        Cue("stone.release", 4.5f, success: true);

        Scene("stone.pass", 7.2f);
        Box(0, 0, .43f, 1.34f, Muted);
        Label("stone.text", 0, 0, new(38, 44, 58)).RotateTo(90, 0);
        Crew(WhiteCrew, -2.05f, .31f).Wait(.4f).RunTo(new(-.48f, .31f), 1.55f);
        Crew(BlueCrew, -2.05f, -.34f).Die().Wait(3.1f).RunTo(new(1.8f, -.34f), 2.15f);
        Cue("stone.walk", 0, 1.95f);
        Cue("stone.block", 1.95f, 3.75f, false);
        Cue("stone.ghost", 3.75f, success: true);
    }
}
