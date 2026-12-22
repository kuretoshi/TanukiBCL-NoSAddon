using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TanukiBCL.Roles;

internal static class HeroWardrobeHeaderGroups
{
    // The vanilla frame/button and its picture are separate siblings. Capture both
    // before moving anything, then transform each cell around its visible center.
    internal static Transform[][] Capture(PlayerCustomizationMenu menu, Transform parent, PassiveButton[] buttons, SpriteRenderer[] frames)
    {
        var groups = buttons.Select(b => new List<Transform> { b.transform }).ToArray();
        var centers = frames.Select(f => f.bounds.center).ToArray();
        float height = frames.Max(f => f.bounds.size.y), width = frames.Max(f => f.bounds.size.x);
        foreach (var renderer in menu.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer.sprite == null || renderer.bounds.size.x > width * 2.5f || renderer.bounds.size.y > height * 2.5f) continue;
            var point = renderer.bounds.center;
            if (Math.Abs(point.y - centers[0].y) > height * .65f || point.x < centers[0].x - width || point.x > centers[centers.Length - 1].x + width) continue;
            int nearest = Enumerable.Range(0, centers.Length).OrderBy(i => Math.Abs(point.x - centers[i].x)).First();
            groups[nearest].Add(renderer.transform);
        }
        return groups.Select(g => g.DistinctBy(t => t.GetInstanceID())
            .Where(t => !g.Any(other => other.GetInstanceID() != t.GetInstanceID() && t.IsChildOf(other))).ToArray()).ToArray();
    }
    internal static void Move(Transform[] roots, Transform parent, Vector3 center, float targetX, float scale)
    {
        foreach (var root in roots)
        {
            // Native icon anchors otherwise snap the artwork back on the next frame.
            foreach (var anchor in root.GetComponentsInChildren<AspectPosition>(true)) anchor.enabled = false;
            var point = parent.InverseTransformPoint(root.position);
            root.position = parent.TransformPoint(new Vector3(targetX + (point.x - center.x) * scale,
                center.y + (point.y - center.y) * scale, point.z));
            root.localScale *= scale;
        }
    }
}
