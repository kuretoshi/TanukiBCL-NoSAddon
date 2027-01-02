using System;
using System.Collections.Generic;
using Nebula.Behavior;
using Nebula.Configuration;
using Nebula.Game;
using Nebula.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.DI;
using Virial.Events.Player;
using Virial.Game;
using Virial.Runtime;
using Object = UnityEngine.Object;
using Color = UnityEngine.Color;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostRoles)]
public sealed partial class TanukiKillOverlay : AbstractModule<Game>, IGameOperator
{
    // NoS still resolves the hit, blink, dead body and ghost assignment.
    // Replace only the automatic victim overlay, after the kill is confirmed.
    internal const KillParameter Punch = KillParameter.NormalKill & ~KillParameter.WithOverlay;
    internal const KillParameter Laser = KillParameter.RemoteKill & ~KillParameter.WithOverlay;

    public static void Preprocess(NebulaPreprocessor preprocessor) =>
        preprocessor.DIManager.RegisterModule<Game>(() => new TanukiKillOverlay());
    protected override void OnInjected(Game game) => this.Register(game);

    private GameObject? scene;

    private void OnMurdered(PlayerMurderedEvent ev)
    {
        if (!ev.Dead.AmOwner) return;
        var state = ev.Dead.PlayerState;
        // A confirmed self-kill goes through this event both in play and in
        // meetings. The word itself never needs to be read by the overlay.
        if (state == AddonDeathStates.NGWord)
        {
            Play(KillMotion.Attack.NGWord, null, ev.Dead);
            return;
        }
        if (ev.Murderer.PlayerId == ev.Dead.PlayerId) return;
        if (KiteGame.ConsumeCut(ev.Dead))
        {
            Play(KillMotion.Attack.Kite, null, ev.Dead);
            return;
        }
        if (TopGame.WasFlung(ev.Dead))
        {
            Play(KillMotion.Attack.Top, ev.Murderer, ev.Dead);
            return;
        }
        KillMotion.Attack attack;
        if (state == AddonDeathStates.SuperHero) attack = KillMotion.Attack.Super;
        else if (state == AddonDeathStates.EvilHero) attack = KillMotion.Attack.Evil;
        else if (state == AddonDeathStates.MegaphoneLaser) attack = KillMotion.Attack.Laser;
        else return;

        bool anonymous = !ev.WithBlink && GeneralConfigurations.HideFarKillerOption;
        Play(attack, anonymous ? null : ev.Murderer, ev.Dead);
    }

    private void Play(KillMotion.Attack attack, Player? attacker, Player dead)
    {
        var hud = HudManager.Instance;
        if (!hud || !hud.KillOverlay) return;
        var overlay = hud.KillOverlay;
        var manager = NebulaGameManager.Instance!;
        var killer = attacker?.CurrentOutfit ?? manager.UnknownOutfit;
        var victim = dead.CurrentOutfit;
        Close();
        try
        {
            var punch = FindPunch(overlay);
            if (!punch)
            {
                overlay.ShowKillAnimation(overlay.KillAnims[0], MakeData(killer, victim));
                return;
            }
            // Give the queue an instance of its own. Never modify the shared
            // PunchShootKill prefab or a concurrent meeting/kill animation.
            scene = UnityHelper.CreateObject("TanukiKillScene", hud.transform, Vector3.zero, overlay.gameObject.layer);
            var stage = new KillStage(scene.transform, overlay, attack, killer, victim, attacker, dead);
            stage.Start(punch!, MakeData(killer, victim));
        }
        catch (Exception ex)
        {
            Close();
            NebulaAPI.Logging.NebulaLogger("TanukiKill").Error(ex.ToString());
            overlay.ShowKillAnimation(overlay.KillAnims[0], MakeData(killer, victim));
        }
    }

    private static KillOverlayInitData MakeData(OutfitDefinition killer, OutfitDefinition victim) =>
        new(killer.outfit, PlayerBodyTypes.Normal, victim.outfit, PlayerBodyTypes.Normal);

    private static OverlayKillAnimation? FindPunch(KillOverlay overlay)
    {
        foreach (var animation in overlay.KillAnims)
            if (animation && animation.KillType == KillAnimType.Shoot) return animation;
        foreach (var animation in overlay.ClassicKillAnims)
            if (animation && animation.KillType == KillAnimType.Shoot) return animation;
        return null;
    }

    private void Close()
    {
        if (scene) Object.Destroy(scene);
        scene = null;
    }
    void IGameOperator.OnReleased() => Close();
}

internal sealed class KillStage : KillMotion
{
    private static readonly WrapSpriteLoader Sheet = VoiceRoleIcons.Cached("KillEffects.png", 3);
    private static readonly WrapSpriteLoader SpeechSheet = VoiceRoleIcons.Cached("NGWordKill.png", 2);
    private static readonly Sprite?[] Cells = new Sprite?[(int)Part.Killer];

    // The role dictionary uses the same cells without creating a kill overlay.
    internal static Sprite EffectSprite(Part part)
    {
        int i = (int)part;
        if (!VoiceRoleIcons.IsAlive(Cells[i]))
            Cells[i] = Sprite.Create(Sheet.GetSprite().texture, new Rect((i % 3) * 256, (2 - i / 3) * 256, 256, 256),
                new Vector2(.5f, .5f), 256f);
        return Cells[i]!;
    }

    private static Sprite? cord;
    private static AudioClip? hitchSound, landingSound;
    private static AudioClip? silent;
    private readonly KillOverlay overlay;
    private readonly Transform root;
    private readonly Attack attack;
    private readonly Actor? killer;
    private readonly Actor? victim;
    private readonly TopImpact? top;
    private readonly ScriptBehaviour playback;
    private bool caughtBreath;
    private readonly bool useNativePunch;
    private readonly List<SpriteRenderer> effects = new();
    private readonly List<SpriteRenderer> hands = new();
    private GameObject templateParent = null!;
    private OverlayKillAnimation? current;
    private Animator? clock;
    private AudioSource? impact;
    private Vector3 targetOrigin;
    private int used, order;
    private float started = -1, queued;
    private float? ending;
    private bool struck, retracted;

    internal KillStage(Transform root, KillOverlay overlay, Attack attack, OutfitDefinition shooter, OutfitDefinition target,
        Player? attacker, Player dead)
    {
        this.root = root;
        this.overlay = overlay;
        this.attack = attack;
        playback = root.gameObject.AddComponent<ScriptBehaviour>();
        root.gameObject.AddComponent<SortingGroup>().sortingOrder = 3000;
        for (int i = 0; i < (int)Part.Bubble; i++) EffectSprite((Part)i);
        // A full-body transformation replaces the outfit only on the map.
        // Capture it before death handlers have a chance to restore the hat.
        if (attack == Attack.NGWord)
        {
            LoadSpeechEffects();
            victim = new Actor(root, dead, target, false);
            return;
        }
        if (attack == Attack.Kite)
        {
            if (!VoiceRoleIcons.IsAlive(cord))
                cord = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
            victim = new Actor(root, dead, target, dead.VanillaPlayer.cosmetics.FlipX);
            return;
        }
        if (attack == Attack.Top)
        {
            top = new TopImpact(root, attacker!, dead);
            playback.DestroyHandler += top.Dispose;
            victim = new Actor(root, dead, target, !top.FromRight);
            return;
        }
        useNativePunch = attack != Attack.Laser && !WearingCostume(attacker);
        killer = new Actor(root, attacker, shooter, false);
        if (attack == Attack.Laser || WearingCostume(dead))
            victim = new Actor(root, dead, target, attack == Attack.Laser);
    }

    private static bool WearingCostume(Player? player) => player?.Role.GetAbility<HeroAbility>()?.WearingCostume == true;

    private static void LoadSpeechEffects()
    {
        var atlas = SpeechSheet.GetSprite().texture;
        for (int i = 0; i < 4; i++)
        {
            int part = (int)Part.Bubble + i;
            if (!VoiceRoleIcons.IsAlive(Cells[part]))
                Cells[part] = Sprite.Create(atlas, new Rect(i % 2 * 256, (1 - i / 2) * 256, 256, 256),
                    new Vector2(.5f, .5f), 256f);
        }
        static AudioClip Clip(bool landing)
        {
            var samples = NGWordFallSound.Create(landing);
            var clip = AudioClip.Create(landing ? "TanukiFall" : "TanukiHitch", samples.Length, 1, NGWordFallSound.Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
        if (!hitchSound) hitchSound = Clip(false);
        if (!landingSound) landingSound = Clip(true);
    }
    internal void Start(OverlayKillAnimation punch, KillOverlayInitData data)
    {
        templateParent = UnityHelper.CreateObject("Template", root, Vector3.zero);
        templateParent.SetActive(false);
        var template = Object.Instantiate(punch, templateParent.transform, false);
        // The original Sfx contains both the hit and the later gunshot. Mute
        // its animation event on this instance only and cue the impact below.
        if (!silent) silent = AudioClip.Create("TanukiKillSilent", 64, 1, 44100, false);
        template.Sfx = silent;
        if (attack is not (Attack.Laser or Attack.Top or Attack.Kite) && (attack == Attack.NGWord || punch.Sfx))
        {
            impact = root.gameObject.AddComponent<AudioSource>();
            impact.playOnAwake = false;
            impact.spatialBlend = 0;
            if (attack != Attack.NGWord) impact.clip = punch.Sfx;
            impact.outputAudioMixerGroup = SoundManager.Instance.SfxChannel;
        }
        queued = Time.time;
        playback.UpdateHandler += Tick;
        overlay.ShowKillAnimation(template, data);
    }

    private static void Hide(Transform part)
    {
        foreach (var r in part.GetComponentsInChildren<SpriteRenderer>(true)) r.forceRenderingOff = true;
    }

    // ShowKillAnimation instantiates the queued template under KillOverlay.
    // Bind only our copy when NoS actually starts it, even after a meeting.
    private bool Bind()
    {
        foreach (var item in overlay.GetComponentsInChildren<OverlayKillAnimation>(true))
        {
            if (!item || item.Sfx != silent || !item.gameObject.activeInHierarchy) continue;
            current = item;
            Object.Destroy(templateParent);
            if (attack is Attack.Laser or Attack.NGWord or Attack.Top or Attack.Kite) Hide(item.transform);
            else
            {
                if (!useNativePunch) Hide(item.killerParts.transform);
                if (victim != null) Hide(item.victimParts.transform);
                foreach (var r in item.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (r.name == "ImpostorGun") r.forceRenderingOff = true;
                    if (r.name.StartsWith("killGun_hand", StringComparison.Ordinal)) hands.Add(r);
                }
                // Do not drop the victim's hat/visor on the floor in midair.
                foreach (var a in item.victimParts.GetComponentsInChildren<Animator>(true)) a.fireEvents = false;
                targetOrigin = item.victimParts.transform.localPosition;
            }
            clock = item.killerParts.cosmetics.currentBodySprite.BodySprite.GetComponent<Animator>();
            root.SetParent(item.transform, false);
            root.localPosition = -item.transform.localPosition + new Vector3(0, attack == Attack.Laser ? -.38f : 0, -1.5f);
            started = Time.time;
            return true;
        }
        return false;
    }

    private void Tick()
    {
        try
        {
            if (started < 0 && !Bind())
            {
                if (Time.time - queued > 10f || !overlay.IsOpen && Time.time - queued > .5f) Object.Destroy(root.gameObject);
                return;
            }
            float t = clock && clock!.isInitialized ? clock.GetCurrentAnimatorStateInfo(0).normalizedTime * Duration : Time.time - started;
            if (NebulaGameManager.Instance?.EndState != null)
            {
                ending ??= t;
                t = FinishTime(t, ending.Value);
            }
            if (t >= Duration) return; // The native wipe owns the lifetime of this child.
            if (attack == Attack.NGWord)
            {
                if (!caughtBreath && t >= Hitch)
                {
                    caughtBreath = true;
                    if (impact && t < Landing && Constants.ShouldPlaySfx()) impact!.PlayOneShot(hitchSound);
                }
                if (!struck && t >= Landing)
                {
                    struck = true;
                    if (impact && Constants.ShouldPlaySfx()) impact!.PlayOneShot(landingSound);
                }
            }
            else if (top != null) top.Animate(t);
            else if (attack is Attack.Super or Attack.Evil) UpdatePunch(t);
            order = used = 0;
            if (killer != null) killer.Visible = false;
            if (victim != null) victim.Visible = false;
            Render(attack, t, top?.FromRight ?? false);
            killer?.ApplyVisibility();
            victim?.ApplyVisibility();
            for (int i = used; i < effects.Count; i++) effects[i].enabled = false;
        }
        catch (Exception ex)
        {
            Object.Destroy(root.gameObject);
            NebulaAPI.Logging.NebulaLogger("TanukiKill").Error(ex.ToString());
        }
    }

    private void UpdatePunch(float t)
    {
        if (!struck && t >= Contact)
        {
            struck = true;
            if (impact && Constants.ShouldPlaySfx())
            {
                impact!.Play();
                impact.SetScheduledEndTime(AudioSettings.dspTime + .235);
            }
        }
        if (impact && impact!.isPlaying)
            impact.volume = Mathf.Clamp01((.23f - impact.time) / .045f);
        // Later body frames include fingers wrapped around the gun, even
        // when the separate weapon and hand renderers are both hidden.
        if (!retracted && t >= Recovery)
        {
            retracted = true;
            if (useNativePunch) Hide(current!.killerParts.transform);
            foreach (var hand in hands) if (hand) hand.forceRenderingOff = true;
        }
        if (victim != null || t <= Launch) return;
        var target = current!.victimParts.transform;
        target.localPosition = targetOrigin + new Vector3(ThrowX(t), ThrowY(t), 0);
        target.localEulerAngles = new Vector3(0, 0, Roll(t));
    }

    protected override void Draw(Part part, float x, float y, float width, float height, float angle, int rgb, float alpha)
    {
        if (useNativePunch)
        {
            if (part == Part.Fist || part == Part.Claw) return;
            if (part == Part.Killer && !retracted) return;
        }
        if (alpha <= 0 || width <= 0 || height <= 0) return;
        order++;
        Transform transform;
        if (part == Part.Top) transform = top!.Pose(order);
        else if (part == Part.Killer || part == Part.Victim)
        {
            var actor = part == Part.Killer ? killer : victim;
            if (actor == null) return;
            transform = actor.Pose(order, alpha);
        }
        else
        {
            if (used == effects.Count)
                effects.Add(UnityHelper.CreateSpriteRenderer("Effect", root, Vector3.zero));
            var sprite = effects[used++];
            sprite.enabled = true;
            sprite.sortingOrder = order;
            if (part == Part.Kite)
            {
                var cloth = KiteFlyer.Kite.GetSprite();
                sprite.sprite = cloth;
                width /= cloth.bounds.size.x;
                height /= cloth.bounds.size.y;
            }
            else sprite.sprite = part == Part.Cord ? cord : Cells[(int)part];
            sprite.color = new Color((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
            transform = sprite.transform;
        }
        transform.localPosition = new Vector3(x, y, -.01f * order);
        transform.localEulerAngles = new Vector3(0, 0, angle);
        transform.localScale = new Vector3(width, height, 1);
    }

    private sealed class Actor
    {
        private readonly SortingGroup group;
        private readonly PoolablePlayer? icon;
        private readonly List<SpriteRenderer> costume = new();
        private float opacity = 1;
        internal bool Visible;

        internal Actor(Transform parent, Player? player, OutfitDefinition outfit, bool flip)
        {
            group = UnityHelper.CreateObject<SortingGroup>("Actor", parent, Vector3.zero);
            if (WearingCostume(player) &&
                CaptureCostume(player!.VanillaPlayer.cosmetics, flip))
            {
                ApplyVisibility();
                return;
            }
            icon = AmongUsUtil.GetPlayerIcon(outfit, group.transform, Vector3.zero, Vector3.one, flip, false);
            foreach (var child in icon.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = parent.gameObject.layer;
            // The native pivot is at the feet. Rotate about the visible body,
            // independent of the size of the player's hat and accessories.
            var body = icon.cosmetics.currentBodySprite.BodySprite;
            float scale = 1.54f / Mathf.Max(.1f, body.bounds.size.y);
            var center = group.transform.InverseTransformPoint(body.bounds.center);
            icon.transform.localScale = new Vector3(scale, scale, 1);
            icon.transform.localPosition = new Vector3(-center.x * scale, -center.y * scale, 0);
            ApplyVisibility();
        }

        // The transformed body lives under the player's hat rather than in
        // their NoS outfit. Snapshot that player's visible layers, including
        // per-player tints and accessories, before the death handler restores them.
        private bool CaptureCostume(CosmeticsLayer cosmetics, bool flip)
        {
            var parts = new List<SpriteRenderer>();
            var bounds = new Bounds();
            foreach (var part in cosmetics.hat.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!part.enabled || part.forceRenderingOff || !VoiceRoleIcons.IsAlive(part.sprite)) continue;
                if (parts.Count == 0) bounds = part.bounds;
                else bounds.Encapsulate(part.bounds);
                parts.Add(part);
            }
            if (parts.Count == 0 || bounds.size.y < .01f) return false;
            float fit = 1.52f / bounds.size.y;
            bool mirror = cosmetics.FlipX != flip;
            var properties = new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                var copy = UnityHelper.CreateSpriteRenderer("Costume", group.transform, Vector3.zero);
                costume.Add(copy);
                copy.sprite = part.sprite;
                copy.sharedMaterial = part.sharedMaterial;
                part.GetPropertyBlock(properties);
                copy.SetPropertyBlock(properties);
                copy.color = new Color(part.color.r, part.color.g, part.color.b, 1);
                copy.sortingOrder = part.sortingOrder;
                copy.flipX = part.flipX != mirror;
                copy.flipY = part.flipY;
                var delta = (part.transform.position - bounds.center) * fit;
                var scale = part.transform.lossyScale * fit;
                copy.transform.localPosition = new Vector3(mirror ? -delta.x : delta.x, delta.y, delta.z);
                copy.transform.localScale = new Vector3(scale.x, scale.y, 1);
            }
            return true;
        }

        internal Transform Pose(int order, float alpha)
        {
            Visible = true;
            group.sortingOrder = order;
            if (!group.gameObject.activeSelf) group.gameObject.SetActive(true);
            if (alpha != opacity)
            {
                if (icon != null) icon.SetAlpha(alpha);
                foreach (var part in costume)
                {
                    var tint = part.color;
                    tint.a = alpha;
                    part.color = tint;
                }
                opacity = alpha;
            }
            return group.transform;
        }
        internal void ApplyVisibility()
        {
            if (!Visible && group.gameObject.activeSelf) group.gameObject.SetActive(false);
        }
    }
}
