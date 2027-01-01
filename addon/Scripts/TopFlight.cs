using System;
using Nebula.Game;
using Nebula.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Player = Virial.Game.Player;
using Object = UnityEngine.Object;
using Point = System.Numerics.Vector2;

namespace TanukiBCL.Roles;

// A short-lived portrait, independent of the player's ghost, camera and collider.
internal sealed class TopFlight : IDisposable
{
    private readonly Transform root;
    private readonly Vector3 start, end;
    private readonly float turn;
    private readonly double launched = TopGame.Now;
    private const float Duration = .56f;

    internal static TopFlight? Create(Player victim, Vector2 position, Vector2 direction)
    {
        var game = NebulaGameManager.Instance;
        var ui = HudManager.Instance?.UICamera;
        var wide = game?.WideCamera;
        var world = wide != null && wide.IsShown ? wide.Camera : Camera.main;
        if (ui == null || world == null || victim.VanillaPlayer == null) return null;
        var screen = world.WorldToViewportPoint(position);
        if (screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) return null;
        // Only show the launch to a witness who could see the collision.
        // Once visible, the portrait can cross walls and the edge of the light.
        var session = Virial.NebulaAPI.CurrentGame;
        if (session == null) return null;
        if (!victim.AmOwner && session.LocalPlayer is { IsDead: false } viewer)
        {
            var light = viewer.VanillaPlayer.lightSource;
            if (light == null || session.CurrentMap is not { } map) return null;
            Vector2 eye = light.transform.position;
            if ((position - eye).sqrMagnitude > light.ViewDistance * light.ViewDistance ||
                map.AnyShadowsBetween(eye, position)) return null;
        }
        var delta = world.WorldToViewportPoint(position + direction) - screen;
        return new TopFlight(victim, ui, world.orthographicSize,
            new Point((screen.x * 2 - 1) * ui.aspect, screen.y * 2 - 1), new Point(delta.x * ui.aspect, delta.y));
    }

    private TopFlight(Player victim, Camera ui, float worldSize, Point origin, Point direction)
    {
        root = new GameObject("TanukiTopFlight").transform;
        root.SetParent(ui.transform, false);
        root.gameObject.AddComponent<SortingGroup>().sortingOrder = 100;
        var pc = victim.VanillaPlayer;
        var avatar = AmongUsUtil.GetPlayerIcon(victim.CurrentOutfit, root, Vector3.zero, Vector3.one,
            pc.cosmetics.FlipX, false);
        int layer = LayerMask.NameToLayer("UI");
        foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
        var bounds = avatar.cosmetics.currentBodySprite.BodySprite.bounds;
        float height = Mathf.Max(.6f, pc.cosmetics.currentBodySprite.BodySprite.bounds.size.y) / worldSize;
        float scale = height * ui.orthographicSize / Mathf.Max(.1f, bounds.size.y);
        avatar.transform.localPosition = -root.InverseTransformPoint(bounds.center) * scale;
        avatar.transform.localScale = Vector3.one * scale;
        var exit = TopFlightPath.Exit(origin, direction, ui.aspect, height * 1.5f);
        start = new Vector3(origin.X * ui.orthographicSize, origin.Y * ui.orthographicSize, 10f);
        end = new Vector3(exit.X * ui.orthographicSize, exit.Y * ui.orthographicSize, 10f);
        turn = direction.X < 0 ? 540f : -540f;
        root.localPosition = start;
    }

    internal bool Draw()
    {
        float t = (float)(TopGame.Now - launched) / Duration;
        if (root == null || t >= 1f) return false;
        root.localPosition = Vector3.Lerp(start, end, t * (1.3f - .3f * t));
        root.localRotation = Quaternion.Euler(0, 0, turn * t);
        root.localScale = Vector3.one * (1f + .24f * Mathf.Sin(Mathf.PI * t));
        return true;
    }

    public void Dispose()
    {
        if (root != null) Object.Destroy(root.gameObject);
    }
}
