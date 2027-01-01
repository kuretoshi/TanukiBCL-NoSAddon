using System;
using Nebula.Modules.Cosmetics;
using Nebula.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

// The top is an actor in KillStage. The native overlay owns its clock and lifetime.
internal sealed class TopImpact : IDisposable
{
    private readonly SortingGroup group;
    private readonly TopModel model;
    private readonly TopCues cues = new();
    private readonly int color;
    private AudioSource? hit;
    internal readonly bool FromRight;

    internal TopImpact(Transform root, Player top, Player victim)
    {
        var offset = victim.UnityTruePosition - top.UnityTruePosition;
        FromRight = offset.sqrMagnitude > .001f ? offset.x < 0 : top.VanillaPlayer.cosmetics.FlipX;
        color = top.VanillaPlayer.cosmetics.ColorId;
        if ((uint)color >= DynamicPalette.ColorsLength) color = top.PlayerId;

        hit = root.gameObject.AddComponent<AudioSource>();
        hit.playOnAwake = false;
        hit.spatialBlend = 0;
        group = UnityHelper.CreateObject<SortingGroup>("SpinningTop", root, Vector3.zero);
        group.gameObject.SetActive(false);
        model = new TopModel(group.transform);
        foreach (var child in group.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = root.gameObject.layer;
    }

    internal void Animate(float t)
    {
        if (cues.Strike(t)) TopAudio.Impact(ref hit);
        model.Draw(color, true, (FromRight ? -1 : 1) * (1260 * t + 25));
    }

    internal Transform Pose(int order)
    {
        if (!group.gameObject.activeSelf) group.gameObject.SetActive(true);
        group.sortingOrder = order;
        return group.transform;
    }

    public void Dispose() => model.Dispose();
}
