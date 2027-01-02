using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Player = Virial.Game.Player;
using Object = UnityEngine.Object;

namespace TanukiBCL.Roles;

// Local-only sight. The same world angle is sent in the launch command.
internal sealed class TopAim : IDisposable
{
    private readonly GameObject root = new("TanukiTopAim");
    private readonly Material material = new(Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
    private readonly LineRenderer shaft, tip;

    internal TopAim()
    {
        root.layer = LayerMask.NameToLayer("Objects");
        var start = new Vector3(.75f, 0, 0);
        var point = new Vector3(1.55f, 0, 0);
        var wing = new Vector3(1.27f, .19f, 0);
        var other = new Vector3(wing.x, -wing.y, 0);
        Stroke(0, .135f, start, point);
        Stroke(0, .155f, wing, point, other);
        shaft = Stroke(1, .066f, start, point);
        tip = Stroke(1, .086f, wing, point, other);
    }

    private LineRenderer Stroke(int layer, float width, params Vector3[] points)
    {
        var part = new GameObject("Stroke") { layer = root.layer };
        part.transform.SetParent(root.transform, false);
        var line = part.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.sortingOrder = 12 + layer;
        line.positionCount = points.Length;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = new Color(.04f, .09f, .14f);
        line.numCapVertices = line.numCornerVertices = 4;
        for (int i = 0; i < points.Length; i++) line.SetPosition(i, points[i]);
        return line;
    }

    internal void Draw(Vector2 origin, float angle, bool listening)
    {
        if (!root.activeSelf) root.SetActive(true);
        root.transform.position = new Vector3(origin.x, origin.y, -.5f);
        root.transform.localRotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg);
        var tint = listening ? new Color(1f, .83f, .26f) : new Color(.33f, 1f, .91f);
        shaft.startColor = shaft.endColor = tip.startColor = tip.endColor = tint;
    }

    internal void Hide() { if (root != null && root.activeSelf) root.SetActive(false); }
    public void Dispose()
    {
        if (root != null) Object.Destroy(root);
        if (material != null) Object.Destroy(material);
    }
}

// Keep the networked player, collider, camera and name upright.
internal sealed class TopVisual : IDisposable
{
    private readonly Player player;
    private readonly GameObject root;
    private readonly TopModel model;
    private readonly TopAudio audio = new();
    private readonly List<Renderer> hidden = new();
    private readonly Renderer? name;

    internal TopVisual(Player player)
    {
        this.player = player;
        var pc = player.VanillaPlayer;
        var body = pc.cosmetics.currentBodySprite.BodySprite;
        root = new GameObject("TanukiTop");
        root.transform.SetParent(pc.transform, false);
        root.AddComponent<SortingGroup>().sortingOrder = body.sortingOrder + 2;
        model = new TopModel(root.transform);
        foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = body.gameObject.layer;

        name = pc.cosmetics.nameText.GetComponent<Renderer>();
        if (name != null && name.forceRenderingOff) name = null;
        foreach (var part in pc.cosmetics.GetComponentsInChildren<SpriteRenderer>(true)) Hide(part);
        foreach (var part in pc.cosmetics.bodySprites) Hide(part.BodySprite);
    }

    private void Hide(Renderer renderer)
    {
        if (renderer == null || renderer.forceRenderingOff) return;
        hidden.Add(renderer);
        renderer.forceRenderingOff = true;
    }

    internal void Draw(TopRound round, Player maker)
    {
        var body = player.VanillaPlayer.cosmetics.currentBodySprite.BodySprite;
        bool held = round.State == TopState.Carried;
        if (name != null) name.forceRenderingOff = held;
        bool visible = !player.IsInvisible && body.enabled && body.gameObject.activeInHierarchy &&
            body.color.a > .01f && (!held || (!maker.IsInvisible && !maker.IsDived && !maker.VanillaPlayer.inVent));
        root.SetActive(visible);
        if (!visible) return;
        var listener = PlayerControl.LocalPlayer;
        float distance = listener == null ? float.MaxValue :
            Vector2.Distance(listener.GetTruePosition(), player.UnityTruePosition);
        audio.Spin(root, round, distance);
        float side = held && maker.VanillaPlayer.cosmetics.FlipX ? -1 : 1;
        root.transform.localScale = Vector3.one * (held ? .58f : 1f);
        root.transform.localPosition = held ? new Vector3(.65f * side, .08f, -.1f) : new Vector3(0, -.06f, -.05f);
        float angle = round.State == TopState.Spinning ? (float)(TopGame.Now - round.Started) * 900f : 0;
        int colorId = player.VanillaPlayer.cosmetics.ColorId;
        if ((uint)colorId >= Nebula.Modules.Cosmetics.DynamicPalette.ColorsLength) colorId = player.PlayerId;
        model.Draw(colorId, round.State == TopState.Spinning, angle);
        root.transform.localRotation = Quaternion.Euler(0, 0, held ? -12 * side :
            round.State == TopState.Stopped ? 22 : 5 * Mathf.Sin(angle * Mathf.Deg2Rad));
    }

    public void Dispose()
    {
        audio.Stop();
        if (root != null) Object.Destroy(root);
        model.Dispose();
        if (name != null) name.forceRenderingOff = false;
        foreach (var renderer in hidden) if (renderer != null) renderer.forceRenderingOff = false;
        hidden.Clear();
    }
}
