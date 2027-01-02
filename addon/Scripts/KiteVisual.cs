using System;
using System.Collections.Generic;
using Nebula.Behavior;
using Nebula.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Player = Virial.Game.Player;
using Object = UnityEngine.Object;

namespace TanukiBCL.Roles;

// Use the live light source rather than recalculating the light radius, which also
// advances NoS's lighting transitions. Zoom changes the viewport, not the light.
internal readonly struct KiteSight
{
    private readonly Camera camera;
    private readonly Vector2 eye;
    private readonly float radius;
    private readonly Virial.Game.GameMap? map;
    private readonly KiteRound round;
    private readonly byte viewer;
    private readonly bool handInSight;
    internal readonly bool Witness;

    internal static Camera ViewCamera()
    {
        var wide = Nebula.Game.NebulaGameManager.Instance?.WideCamera;
        return wide != null && wide.IsShown ? wide.Camera : Camera.main;
    }

    internal KiteSight(KiteRound round, byte viewer, Player? holder = null)
    {
        this.round = round;
        this.viewer = viewer;
        camera = ViewCamera();
        var light = PlayerControl.LocalPlayer.lightSource;
        eye = light != null ? (Vector2)light.transform.position : Vector2.zero;
        radius = light != null ? light.ViewDistance : 0f;
        map = Virial.NebulaAPI.CurrentGame?.CurrentMap;
        Witness = holder?.AmOwner != true && !round.Held(viewer);
        handInSight = Witness && holder != null && SeesHolder(holder);
    }

    internal (bool String, bool Kite) VisibleParts(byte target, Vector3 position) =>
        round.VisibleParts(viewer, target, handInSight, Witness && Sees(position));

    internal float AboveScreen(float anchorY) =>
        camera == null ? 4.1f : camera.transform.position.y + camera.orthographicSize - anchorY + .7f;

    private bool SeesHolder(Player owner)
    {
        var pc = owner.VanillaPlayer;
        var body = pc.cosmetics.currentBodySprite.BodySprite;
        return !owner.IsInvisible && !owner.IsDived && !pc.inVent && body != null && body.enabled &&
            !body.forceRenderingOff && body.gameObject.activeInHierarchy && body.color.a > .01f && Sees(pc.transform.position);
    }

    internal bool InLight(Vector2 from, Vector2 point) => map != null && radius > 0f &&
        (point - from).sqrMagnitude <= radius * radius && !map.AnyShadowsBetween(from, point);

    internal Vector2 Eye => eye;

    internal bool Sees(Vector3 point)
    {
        if (camera == null) return false;
        var screen = camera.WorldToViewportPoint(point);
        return screen.x >= 0f && screen.x <= 1f && screen.y >= 0f && screen.y <= 1f && InLight(eye, point);
    }
}

internal sealed class KiteVisual : IDisposable
{
    private readonly Player target;
    private readonly KiteFlight flight;
    private readonly List<Renderer> hidden = new();
    private bool resetMotion;
    private byte? lastCarrier;

    internal KiteVisual(Player player)
    {
        target = player;
        var pc = player.VanillaPlayer;
        flight = new KiteFlight(player);
        if (player.AmOwner)
        {
            if (Minigame.Instance != null) Minigame.Instance.Close();
            if (AmongUsUtil.MapIsOpen) MapBehaviour.Instance.Close();
            pc.NetTransform.Halt();
        }
        Hide(pc.cosmetics);
        // Body sprites live outside CosmeticsLayer. Even an invisible body can tint
        // the flyer when the viewer is allowed to see translucent players.
        foreach (var body in pc.cosmetics.bodySprites) HideRenderer(body.BodySprite);
        // NoS can show invisible players' labels to spectators and to themselves.
        // Names and pets may have separate parents outside the cosmetic hierarchy.
        Hide(pc.cosmetics.nameText);
        Hide(pc.cosmetics.currentPet);
    }

    private void Hide(Component? part)
    {
        if (part == null) return;
        foreach (var renderer in part.GetComponentsInChildren<Renderer>(true)) HideRenderer(renderer);
    }

    private void HideRenderer(Renderer renderer)
    {
        if (renderer == null || renderer.forceRenderingOff) return;
        hidden.Add(renderer);
        renderer.forceRenderingOff = true;
    }

    internal void Follow(Player owner)
    {
        if (lastCarrier.HasValue && lastCarrier != owner.PlayerId) resetMotion = true;
        lastCarrier = owner.PlayerId;
        var carrier = owner.VanillaPlayer;
        // Everyone still follows the same ground position for collisions, audio and safe landing.
        if (carrier.onLadder || carrier.inMovingPlat || owner.IsTeleporting) resetMotion = true;
        else target.VanillaPlayer.transform.position = carrier.transform.position;
    }

    internal void Draw(Vector3 anchor, int index, int height, in KiteSight sight)
    {
        flight.Follow(anchor, index, height, sight, resetMotion);
        resetMotion = false;
    }

    internal bool Launch(int localSlot, int localCount)
    {
        Restore();
        return flight.Launch(localSlot, localCount);
    }

    private void Restore()
    {
        flight.RestoreCamera();
        foreach (var renderer in hidden) if (renderer != null) renderer.forceRenderingOff = false;
        hidden.Clear();
    }

    internal bool FlyAway(in KiteSight sight) => flight.FlyAway(sight);

    public void Dispose()
    {
        Restore();
        flight.Dispose();
    }
}

internal sealed class KiteFlight : IDisposable
{
    private const int StringPoints = 15;
    private readonly byte playerId;
    private readonly bool passenger;
    private readonly GameObject root;
    private readonly Transform sail;
    private readonly EmptyBehaviour? viewpoint;
    private readonly LineRenderer stringLine, outline;
    private readonly Material lineMaterial;
    private readonly float lifted = Time.time;
    private readonly Vector3 origin;
    private readonly KiteMotion motion = new();
    private bool skipLift, holding;
    private float level = KiteRound.DefaultHeight;
    private Vector3 takeoff;
    private float launched;
    private float flightScale = 1f;
    private Vector3 takeoffScale;

    internal KiteFlight(Player player)
    {
        playerId = player.PlayerId;
        passenger = player.AmOwner;
        var pc = player.VanillaPlayer;
        origin = pc.transform.position;
        root = new GameObject("TanukiKite");
        root.layer = LayerMask.NameToLayer(passenger ? "Objects" : "Default");
        root.transform.position = origin;
        lineMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
        outline = Line(root.transform, "StringEdge", .038f, new Color(.13f, .08f, .12f), StringPoints, 4);
        stringLine = Line(root.transform, "String", .018f, new Color(1f, .9f, .65f), StringPoints, 5);
        outline.enabled = stringLine.enabled = false;
        // A handoff can turn the holder into a witness and back during the same flight.
        sail = Child(root.transform, "Sail");
        if (passenger) viewpoint = sail.gameObject.AddComponent<EmptyBehaviour>();
        sail.gameObject.AddComponent<SortingGroup>().sortingOrder = 6;
        var cloth = Child(sail, "Cloth").gameObject.AddComponent<SpriteRenderer>();
        cloth.sprite = KiteFlyer.Kite.GetSprite();
        cloth.transform.localScale = Vector3.one * .74f;
        var rider = Child(sail, "Passenger");
        rider.gameObject.AddComponent<SortingGroup>().sortingOrder = 1;
        var avatar = AmongUsUtil.GetPlayerIcon(player.CurrentOutfit, rider, Vector3.zero, Vector3.one,
            pc.cosmetics.FlipX, false);
        foreach (var child in avatar.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = root.layer;
        var bounds = avatar.cosmetics.currentBodySprite.BodySprite.bounds;
        float scale = pc.cosmetics.currentBodySprite.BodySprite.bounds.size.y / Mathf.Max(.1f, bounds.size.y);
        var center = rider.InverseTransformPoint(bounds.center);
        avatar.transform.localScale = new Vector3(scale, scale, 1);
        avatar.transform.localPosition = new Vector3(-center.x * scale, .07f - center.y * scale, -.02f);
        // Two bindings cross below the visor. Their ends attach to the kite's frame.
        foreach (int side in new[] { -1, 1 })
        {
            var strap = Line(sail, "Binding", .033f, new Color(1f, .81f, .45f), 3, 3);
            strap.SetPosition(0, new Vector3(-.29f, .02f + side * .11f, -.5f));
            strap.SetPosition(1, new Vector3(0, -.025f, -.5f));
            strap.SetPosition(2, new Vector3(.29f, .02f - side * .11f, -.5f));
        }
        sail.gameObject.SetActive(false);
    }

    private Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name) { layer = root.layer };
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private LineRenderer Line(Transform parent, string name, float width, Color color, int points, int order)
    {
        var line = Child(parent, name).gameObject.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMaterial;
        line.useWorldSpace = false;
        line.positionCount = points;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = color;
        line.sortingOrder = order;
        return line;
    }

    // FollowerCamera.Update samples its target before the kite moves in LateUpdate.
    // Synchronize the displayed frame without changing zoom, light radius or wall checks.
    private static void Center(FollowerCamera camera, Vector3 position)
    {
        // The next native Update interpolates from this cached center, even on release.
        camera.centerPosition = position;
        var view = camera.transform;
        view.position = new Vector3(position.x, position.y, view.position.z);
        var light = PlayerControl.LocalPlayer.lightSource;
        if (light != null) light.transform.position = position;
    }

    internal void RestoreCamera()
    {
        if (viewpoint == null || HudManager.Instance == null || PlayerControl.LocalPlayer == null) return;
        var camera = HudManager.Instance.PlayerCam;
        if (camera == null || camera.Target != viewpoint) return;
        AmongUsUtil.SetCamTarget();
        Center(camera, PlayerControl.LocalPlayer.transform.position);
    }

    internal void Follow(Vector3 anchor, int index, int height, in KiteSight sight, bool interrupted)
    {
        bool isHolder = !passenger && !sight.Witness;
        if (holding != isHolder)
        {
            holding = isHolder;
            stringLine.gameObject.layer = outline.gameObject.layer = LayerMask.NameToLayer(holding ? "Objects" : "Default");
        }
        if (motion.Advance(anchor.x, anchor.y, Time.timeAsDouble, interrupted)) skipLift = true;
        var lag = motion.Lag;
        var hand = anchor + new Vector3(.21f, .02f, -.05f);
        root.transform.position = hand;
        float t = Time.time - lifted;
        float phase = t * 2.3f + playerId * 2.4f;
        level = Mathf.MoveTowards(level, height, 4f * Time.deltaTime);
        var (x, y) = motion.Position(index, phase, level);
        if (holding) y = Math.Max(y, sight.AboveScreen(hand.y));
        float rise = passenger && !skipLift ? Mathf.SmoothStep(0, 1, t / .58f) : 1f;
        var end = Vector3.Lerp(origin - hand, new Vector3(x, y, -.02f), rise);
        var parts = sight.VisibleParts(playerId, hand + end);
        if (sail.gameObject.activeSelf != parts.Kite) sail.gameObject.SetActive(parts.Kite);
        if (parts.Kite)
        {
            sail.localPosition = end;
            sail.localEulerAngles = new Vector3(0, 0, -(index % 5) * 3 + Mathf.Sin(phase) * 6 + motion.Tilt * rise);
            if (viewpoint != null && HudManager.Instance != null && HudManager.Instance.PlayerCam != null)
            {
                var camera = HudManager.Instance.PlayerCam;
                if (camera.Target != viewpoint) AmongUsUtil.SetCamTarget(viewpoint);
                Center(camera, sail.position);
            }
        }
        outline.enabled = stringLine.enabled = parts.String;
        if (!parts.String) return;
        // Clip from the viewer's end. The light sample in KiteSight predates this frame's lift.
        Vector2 eye = passenger ? (Vector2)(hand + end) : sight.Eye;
        var previous = Vector3.zero;
        // Keep the grip fixed. The middle of the string keeps swinging through a turn.
        float bend = motion.Bend * rise;
        float bow = (passenger ? .57f : .86f) + .18f * lag.Y;
        if (stringLine.positionCount != StringPoints) outline.positionCount = stringLine.positionCount = StringPoints;
        for (int i = 0; i < StringPoints; i++)
        {
            float f = (float)(passenger ? StringPoints - 1 - i : i) / (StringPoints - 1);
            var point = end * f;
            // Bow the strings to the right of the flyer's name.
            float arc = passenger ? f : Mathf.Pow(f, .76f);
            point.x += Mathf.Sin(arc * Mathf.PI) * (bow + .06f * Mathf.Sin(phase + f) - x * .06f + f * bend);
            point.y -= .09f * Mathf.Sin(f * Mathf.PI);
            // Sprites/Default lines can render across map shadows. End at the
            // first occluded segment, refining its edge so the tip doesn't jump.
            if ((sight.Witness || passenger) && i > 0 && !sight.InLight(eye, hand + point))
            {
                for (int n = 0; n < 4; n++)
                {
                    var mid = (previous + point) * .5f;
                    if (sight.InLight(eye, hand + mid)) previous = mid;
                    else point = mid;
                }
                outline.SetPosition(i, previous);
                stringLine.SetPosition(i, previous);
                outline.positionCount = stringLine.positionCount = i + 1;
                break;
            }
            outline.SetPosition(i, point);
            stringLine.SetPosition(i, point);
            previous = point;
        }
    }

    internal bool Launch(int localSlot, int localCount)
    {
        // The passenger gets the native red kill screen, never a second world-space rider.
        if (sail == null || passenger) return false;
        holding = localSlot >= 0;
        if (holding)
        {
            var camera = KiteSight.ViewCamera();
            if (camera == null) return false;
            var slot = KiteMotion.ReleaseSlot(localSlot, localCount, camera.aspect);
            var center = camera.transform.position;
            float half = camera.orthographicSize;
            flightScale = half / 3f;
            root.transform.position = new Vector3(center.x + slot.X * half, center.y + slot.Y * half, root.transform.position.z);
            sail.localPosition = new Vector3(0, 0, -.02f);
            sail.localScale = Vector3.one * (slot.Size * flightScale);
            foreach (var child in sail.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = LayerMask.NameToLayer("Objects");
            sail.gameObject.SetActive(true);
        }
        else if (!sail.gameObject.activeSelf) return false;
        outline.enabled = stringLine.enabled = false;
        launched = Time.time;
        takeoff = sail.localPosition;
        takeoffScale = sail.localScale;
        return true;
    }

    internal bool FlyAway(in KiteSight sight)
    {
        float t = Time.time - launched;
        if (sail == null || t >= 1.4f) return false;
        var (rise, scale) = KiteMotion.Departure(t);
        float sway = .24f * Mathf.Sin(5 * t) * (playerId % 2 == 0 ? 1 : -1);
        sail.localPosition = takeoff + new Vector3(sway * takeoffScale.x, rise * flightScale, 0);
        if (!holding && (!sight.Witness || !sight.Sees(sail.position))) return false;
        sail.localScale = takeoffScale * scale;
        sail.localEulerAngles = new Vector3(0, 0, -42f * sway);
        return true;
    }

    public void Dispose()
    {
        if (root != null) Object.Destroy(root);
        if (lineMaterial != null) Object.Destroy(lineMaterial);
    }
}
