using System;
using System.Collections.Generic;

namespace TanukiBCL.Roles;

// Keep the toolbar's original end points; insertion must not push its last tab off screen.
public static class HeroWardrobeTabLayout
{
    public static bool TryInsert(IReadOnlyList<float> centers, int petIndex, float maximumWidth, out float[] positions, out float scale)
    {
        positions = Array.Empty<float>(); scale = 1;
        if (centers.Count < 2 || centers.Count > 16 || petIndex < 0 || petIndex >= centers.Count || !float.IsFinite(maximumWidth) || maximumWidth <= 0) return false;
        for (int i = 0; i < centers.Count; i++)
            if (!float.IsFinite(centers[i]) || i > 0 && centers[i] <= centers[i - 1]) return false;
        float step = (centers[centers.Count - 1] - centers[0]) / centers.Count;
        if (!float.IsFinite(step) || step <= 0) return false;
        scale = Math.Min(1, step * .94f / maximumWidth);
        positions = new float[centers.Count + 1];
        for (int i = 0; i < positions.Length; i++) positions[i] = centers[0] + step * i;
        return true;
    }
}
