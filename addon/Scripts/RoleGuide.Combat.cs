using Virial.Media.Presentations;
using Part = TanukiBCL.Roles.KillMotion.Part;
using StoneArt = TanukiBCL.Roles.VoiceStoneVisual.Guide;
using Tint = Virial.Color;

namespace TanukiBCL.Roles;

internal sealed partial class RoleGuide
{
    // NoS's 1.0 crew is 0.52 units tall. The hero atlas also includes space for
    // the moving cape and feet. Align its standing pose to the crew's baseline.
    private const float HeroSize = .66f, HeroY = .035f;

    internal void Hero(bool evil)
    {
        var costume = evil ? HeroGuideVisual.Evil : HeroGuideVisual.Super;
        var opponent = evil ? HeroGuideVisual.Super : HeroGuideVisual.Evil;
        Scene("hero.transform", 6.6f);
        Crew(evil ? RedCrew : BlueCrew, -1.65f, until: 3.8f);
        Art(evil ? HeroVisual.EvilTransformIcon : HeroVisual.SuperTransformIcon, 0, 0, .62f, 0, 3.8f)
            .At(At(.75f)).ScaleTo(.8f, .13f).ScaleTo(1, .15f);
        Voice(-1.16f, .06f, 1.9f, 3.8f, Gold);
        Label("hero.word", -1.65f, .46f, Gold, 1.9f, 3.8f);
        Arrow(.46f, 1.16f, 0, Gold, 2.9f, 3.8f);
        Art(costume.Idle, 1.65f, HeroY, HeroSize, 3.6f).MoveTo(new(0, HeroY), .65f)
            .ScaleTo(1.15f, .25f).ScaleTo(1, .25f);
        Cue("hero.button", 0, 1.9f);
        Cue("hero.say", 1.9f, 3.8f);
        Cue("hero.ready", 3.8f, success: true);

        if (!evil)
        {
            Scene("hero.justice", 6);
            HeroApproach(costume, -1.8f, -.4f, .85f);
            Crew(RedCrew, .6f, left: true).At(At(2.9f)).Die(true);
            Label("hero.impostor", .6f, .49f, Red);
            Cue("hero.aimImpostor", 0, 2.9f);
            Cue("hero.killImpostor", 2.9f, success: true);
        }

        Scene(evil ? "hero.evilAttack" : "hero.misfire", 6);
        HeroApproach(costume, -1.8f, -.4f, .85f, evil ? null : 2.9f);
        var target = Crew(WhiteCrew, .6f, left: true);
        Label("hero.crew", .6f, .49f, Muted);
        if (evil) target.At(At(2.9f)).Die(true);
        else Crew(BlueCrew, -.4f, at: 2.9f).Die(true);
        Cue("hero.aim", 0, 2.9f);
        Cue(evil ? "hero.kill" : "hero.self", 2.9f, success: evil);

        // Keep the defender in place between the blocked attack and the hero duel.
        HeroGuard(evil, costume);
        Scene(evil ? "hero.superBreak" : "hero.evilBreak", 6.4f);
        Art(costume.Idle, -.65f, HeroY, HeroSize, 0, 3.3f);
        HeroApproach(opponent, 1.8f, .55f, 1.5f);
        Crew(evil ? RedCrew : BlueCrew, -.65f, at: 3.3f).Die(true);
        Cue("hero.duel", 0, 3.3f);
        Cue("hero.down", 3.3f, success: false);
    }

    private void HeroGuard(bool evil, HeroGuideVisual costume)
    {
        const float approach = .65f, run = 1.4f, attack = 2.55f, hit = 2.9f;
        Scene(evil ? "hero.sheriffGuard" : "hero.impostorGuard", 6);
        var kind = evil ? HeroKind.Evil : HeroKind.Super;
        var aura = new Nebula.Utilities.WrapSpriteLoader(() => HeroVisual.GetSprite(kind, 3));
        Art(aura, -.65f, HeroY, .85f, hit, hit + 1.1f)
            .ScaleTo(1.36f, .2f).ScaleTo(1, .55f);
        Art(costume.Idle, -.65f, HeroY, HeroSize);
        Crew(evil ? YellowCrew : RedCrew, 1.8f, left: true).Wait(approach).RunTo(new(.82f, 0), run);
        Label(evil ? "hero.sheriff" : "hero.impostor", 1.8f, .49f, evil ? Gold : Red)
            .Wait(approach).MoveTo(new(.82f, .49f), run, Easing.Linear);
        Arrow(.54f, -.26f, .02f, Red, attack, hit + .5f, hit - attack);
        Cue(evil ? "hero.sheriffAim" : "hero.impostorAttack", 0, hit);
        Cue("hero.bothSurvive", hit, success: true);
    }

    private void HeroApproach(HeroGuideVisual hero, float from, float to, float depart, float? until = null)
    {
        const float travel = 1.5f, cycle = travel / 2;
        bool left = to < from;
        var idle = Put(lib.Image(hero.Idle, new(from, HeroY), HeroSize, left), until: until);
        idle.At(At(depart)).Hide().MoveTo(new(to, HeroY), travel, Easing.Linear).Show();
        // ImageElement keeps one sprite. Only the current pose is visible along the path.
        for (int i = 0; i < HeroGuideVisual.WalkFrames; i++)
        {
            var step = lib.Image(hero.Walk(i), new(from, HeroY), HeroSize, left);
            Animation.Add(step);
            step.Hidden().At(At(depart)).MoveTo(new(to, HeroY), travel, Easing.Linear);
            for (int pass = 0; pass < 2; pass++)
            {
                float begin = depart + pass * cycle;
                step.At(At(begin + cycle * i / HeroGuideVisual.WalkFrames)).Show()
                    .At(At(begin + cycle * (i + 1) / HeroGuideVisual.WalkFrames)).Hide();
            }
        }
    }

    internal void Laser()
    {
        const float fire = 3.25f, muzzle = -1.36f, y = -.105f, targetX = 1.66f;
        var cyan = new Tint(72, 250, 255);
        var blue = new Tint(24, 123, 255);
        foreach (bool charge in new[] { true, false })
        {
            Scene(charge ? "laser.wide" : "laser.thin", 6.7f);
            Wall(.2f);
            var shooter = Crew(RedCrew, -2.08f, -.12f);
            var horn = LaserEffect(Part.Megaphone, -1.59f, -.17f, .48f, Tint.White, 0, duration);
            var target = Crew(BlueCrew, targetX, .21f, until: charge ? fire + .63f : null, left: true);
            if (charge) Voice(-1.67f, .36f, .4f, fire, Gold);
            Box(.52f, y, 3.76f, .012f, Blue, 0, fire);

            // Use the kill overlay's hand, charge flash, recoil and three beam layers.
            // Keep the same aim and the same victim position for both examples.
            float kick = charge ? .075f : .025f;
            shooter.At(At(fire)).MoveTo(new(-2.08f - kick, -.12f), .085f).MoveTo(new(-2.08f, -.12f), .31f);
            horn.At(At(fire)).MoveTo(new(-1.59f - kick, -.17f), .085f).MoveTo(new(-1.59f, -.17f), .31f);
            float startGlow = fire - KillMotion.Fire, end = fire + 1.15f;
            LaserEffect(Part.Glow, muzzle, y, charge ? .67f : .21f, cyan, startGlow, end)
                .ScaleTo(.2f, 0).ScaleTo(1, KillMotion.Fire);
            LaserEffect(Part.Star, muzzle, y, charge ? .47f : .13f, Tint.White, startGlow, end)
                .ScaleTo(.1f, 0).ScaleTo(1, KillMotion.Fire);
            float width = charge ? .69f : .043f;
            Box(.52f, y, 3.76f, width, blue, fire, end);
            Box(.52f, y, 3.76f, width * .60f, cyan, fire, end - .06f);
            Box(.52f, y, 3.76f, width * .24f, Tint.White, fire, end - .12f);
            for (int i = 0; i < 4; i++)
            {
                float t = fire + .16f * i;
                LaserEffect(Part.Ring, muzzle, y, width * .8f, Tint.White, t, t + .55f)
                    .MoveTo(new(2.17f, y), .55f, Easing.Linear);
            }
            if (charge)
            {
                // The laser dissolves the victim in a flash instead of showing a melee slash.
                target.At(At(fire + .09f)).ScaleTo(.12f, .54f);
                LaserEffect(Part.Glow, targetX, .07f, .93f, cyan, fire + .07f, end);
                LaserEffect(Part.Star, targetX, .07f, .85f, Tint.White, fire + .10f, end - .12f)
                    .ScaleTo(.15f, 0).ScaleTo(1, .23f).ScaleTo(.15f, .68f);
                for (int i = 0; i < 12; i++)
                {
                    float side = i % 2 == 0 ? 1 : -1, t = fire + .19f + i * .045f;
                    var spark = LaserEffect(i % 3 == 0 ? Part.Star : Part.Streak, targetX, .07f,
                        .06f + .026f * (i % 4), i % 3 == 1 ? cyan : Tint.White, t, t + .62f);
                    spark.Rotation.Initial = side * 24;
                    spark.MoveTo(new(targetX + .38f + i % 5 * .095f, .07f + side * (.32f + .11f * (i % 3))), .62f);
                }
            }
            Cue(charge ? "laser.speak" : "laser.silent", 0, fire);
            Cue("laser.auto", fire, 4.5f);
            Cue(charge ? "laser.hit" : "laser.miss", 4.5f, success: charge);
        }
    }

    private ImageElement LaserEffect(Part part, float x, float y, float size, Tint tint, float at, float until)
    {
        var image = new Nebula.Utilities.WrapSpriteLoader(() => KillStage.EffectSprite(part));
        var effect = Art(image, x, y, size, at, until);
        effect.Color.Initial = tint;
        return effect;
    }

    internal void Jam()
    {
        Scene("jam.target", 8.4f);
        Crew(RedCrew, -1.9f, until: 3.3f).Wait(.45f).RunTo(new(-.5f, 0), 1.4f);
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
        const float drag = 2.2f, travel = 1.85f, release = 4.5f;
        // The illustrated wall is two cells high, even if a translation is missing.
        if (!VoiceStoneRules.TryWord(Tr("stone.text"), 2, out var word) || VoiceStoneRules.Count(word) != 2) word = "NO";
        int count = VoiceStoneRules.Count(word);
        float length = VoiceStonePath.MaximumLength(count, StoneArt.Cell);
        float half = length / 2;
        Scene("stone.draw", 7);
        Crew(WhiteCrew, -2.28f).RunTo(new(-1.77f, 0), .45f);
        Voice(-1.31f, .06f, .5f, drag, Blue);
        Label("stone.word", -1.77f, .48f, Blue, .5f, drag);

        // Keep the left edge at the drag origin as the green guide line extends.
        var line = Put(lib.Rectangle(new(-half, 0), new(length, .045f), new Tint(77, 242, 128, 217)), drag, release);
        line.Scale.Initial = 0;
        line.MoveTo(new(0, 0), travel, Easing.Linear).At(At(drag)).ScaleTo(1, travel, Easing.Linear);
        // As the cursor moves, the preview fits every letter to the current stroke.
        float fraction = VoiceStonePath.MinimumLength / length;
        float show = drag + travel * fraction, grow = travel * (1 - fraction);
        var startPoints = VoiceStonePath.LetterCenters(new VoiceStonePoint[] { new(-half, 0), new(-half + VoiceStonePath.MinimumLength, 0) }, count);
        var across = VoiceStonePath.LetterCenters(new VoiceStonePoint[] { new(-half, 0), new(half, 0) }, count);
        for (int i = 0; i < count; i++)
        {
            var preview = Art(StoneArt.Letter(word, i, false), startPoints[i].X, 0, StoneArt.Span, show, release);
            preview.Color.Initial = Tint.White.AlphaMultiplied(.8f);
            preview.Scale.Initial = fraction;
            preview.MoveTo(new(across[i].X, 0), grow, Easing.Linear).At(At(show)).ScaleTo(1, grow, Easing.Linear);
            Art(StoneArt.Letter(word, i, true), across[i].X, 0, StoneArt.Span, release);
        }
        Cue("stone.say", 0, drag);
        Cue("stone.drag", drag, release);
        Cue("stone.release", release, success: true);

        Scene("stone.pass", 7.2f);
        var down = VoiceStonePath.LetterCenters(new VoiceStonePoint[] { new(0, half), new(0, -half) }, count);
        for (int i = 0; i < count; i++)
            Art(StoneArt.Letter(word, i, true), 0, down[i].Y, StoneArt.Span);
        Crew(WhiteCrew, -2.05f, .31f).Wait(.4f).RunTo(new(-.48f, .31f), 1.55f);
        Crew(BlueCrew, -2.05f, -.34f).Die().Wait(3.1f).RunTo(new(1.8f, -.34f), 2.15f);
        Cue("stone.walk", 0, 1.95f);
        Cue("stone.block", 1.95f, 3.75f, false);
        Cue("stone.ghost", 3.75f, success: true);
    }
}
