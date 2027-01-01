using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Player = Virial.Game.Player;
using Object = UnityEngine.Object;

namespace TanukiBCL.Roles;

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
        float side = maker.VanillaPlayer.cosmetics.FlipX ? -1 : 1;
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
