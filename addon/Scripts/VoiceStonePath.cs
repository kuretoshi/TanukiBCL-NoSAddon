using System;
using System.Collections.Generic;

namespace TanukiBCL.Roles;

public readonly struct VoiceStonePoint
{
    public float X { get; }
    public float Y { get; }
    public VoiceStonePoint(float x, float y) { X = x; Y = y; }
}

// The preview and received placement use the same bounded world-space polyline.
// Arc-length sampling does not depend on mouse event frequency.
public static class VoiceStonePath
{
    public const int MaximumPoints = 32;
    public const float MinimumLength = .2f;
    public const float LengthTolerance = .02f;
    public const float MaximumCoordinate = 10000f;
    private const float Epsilon = .00001f;
    public static float MaximumLength(int count, float cellWidth) =>
        count >= 1 && count <= VoiceStoneRules.MaxCharacters && float.IsFinite(cellWidth) && cellWidth >= .2f && cellWidth <= .8f
            ? count * cellWidth : 0f;

    public static float Length(IReadOnlyList<VoiceStonePoint> points)
    {
        if (points == null || points.Count > MaximumPoints) return float.NaN;
        double length = 0;
        for (int i = 0; i < points.Count; i++)
        {
            if (!Finite(points[i])) return float.NaN;
            if (i > 0) length += Distance(points[i - 1], points[i]);
        }
        return length <= float.MaxValue ? (float)length : float.NaN;
    }

    public static float[] Flatten(IReadOnlyList<VoiceStonePoint> points)
    {
        if (points == null || points.Count > MaximumPoints) return Array.Empty<float>();
        var result = new float[points.Count * 2];
        for (int i = 0; i < points.Count; i++)
        {
            if (!Finite(points[i])) return Array.Empty<float>();
            result[i * 2] = points[i].X; result[i * 2 + 1] = points[i].Y;
        }
        return result;
    }

    public static bool TryValidate(float[]? flattened, float originX, float originY, int count, float cellWidth,
        out VoiceStonePoint[] points)
    {
        points = Array.Empty<VoiceStonePoint>();
        float budget = MaximumLength(count, cellWidth);
        if (flattened == null || flattened.Length < 4 || flattened.Length > MaximumPoints * 2 || flattened.Length % 2 != 0 ||
            !Finite(new VoiceStonePoint(originX, originY)) || budget == 0) return false;
        var origin = new VoiceStonePoint(originX, originY);
        var accepted = new List<VoiceStonePoint>(flattened.Length / 2);
        double length = 0;
        for (int i = 0; i < flattened.Length; i += 2)
        {
            var point = new VoiceStonePoint(flattened[i], flattened[i + 1]);
            if (!Finite(point) || Distance(origin, point) > 2d + budget + Epsilon) return false;
            if (accepted.Count == 0)
            {
                if (Distance(origin, point) > 2d + Epsilon) return false;
            }
            else
            {
                double segment = Distance(accepted[accepted.Count - 1], point);
                if (segment <= Epsilon) continue;
                length += segment;
                if (length > budget + LengthTolerance) return false;
            }
            accepted.Add(point);
        }
        if (accepted.Count < 2 || length + Epsilon < MinimumLength) return false;
        points = accepted.ToArray();
        return true;
    }

    public static VoiceStonePoint[] LetterCenters(IReadOnlyList<VoiceStonePoint> points, int count)
    {
        float length = Length(points);
        if (count < 1 || count > VoiceStoneRules.MaxCharacters || points == null || points.Count < 2 ||
            !float.IsFinite(length) || length + Epsilon < MinimumLength) return Array.Empty<VoiceStonePoint>();
        var centers = new VoiceStonePoint[count];
        int segment = 1;
        double consumed = 0, segmentLength = Distance(points[0], points[1]);
        for (int i = 0; i < count; i++)
        {
            double target = (i + .5d) * length / count;
            while (segment < points.Count - 1 && (segmentLength <= Epsilon || consumed + segmentLength < target))
            {
                consumed += segmentLength;
                segment++;
                segmentLength = Distance(points[segment - 1], points[segment]);
            }
            if (segmentLength <= Epsilon) return Array.Empty<VoiceStonePoint>();
            centers[i] = Lerp(points[segment - 1], points[segment], Math.Clamp((target - consumed) / segmentLength, 0, 1));
        }
        return centers;
    }

    // Return true whenever the displayed path changes. Straight continuations
    // replace their previous endpoint. Dense curves keep the first/last points
    // and drop the least significant interior point when the RPC budget is full.
    public static bool TryAppend(List<VoiceStonePoint> points, VoiceStonePoint point, float budget)
    {
        if (points == null || points.Count > MaximumPoints || !Finite(point) || !float.IsFinite(budget) ||
            budget < MinimumLength || budget > VoiceStoneRules.MaxCharacters * .8f) return false;
        float length = Length(points);
        if (!float.IsFinite(length) || length > budget + Epsilon) return false;
        if (points.Count == 0) { points.Add(point); return true; }
        var last = points[points.Count - 1];
        double distance = Distance(last, point), remaining = budget - length;
        if (distance <= Epsilon || remaining <= Epsilon) return false;
        if (distance > remaining) point = Lerp(last, point, remaining / distance);
        if (points.Count >= 2)
        {
            var previous = points[points.Count - 2];
            double ax = last.X - (double)previous.X, ay = last.Y - (double)previous.Y;
            double bx = point.X - (double)last.X, by = point.Y - (double)last.Y;
            double direct = Distance(previous, point);
            if (ax * bx + ay * by >= 0 && direct > Epsilon && Math.Abs(ax * by - ay * bx) / direct <= Epsilon)
            {
                points[points.Count - 1] = point;
                return true;
            }
        }
        if (points.Count == MaximumPoints)
        {
            int remove = 1;
            double minimumLoss = double.PositiveInfinity;
            for (int i = 1; i < points.Count - 1; i++)
            {
                // Prefer tiny redundant bends; keep endpoints and large corners.
                double loss = Distance(points[i - 1], points[i]) + Distance(points[i], points[i + 1]) -
                    Distance(points[i - 1], points[i + 1]);
                if (loss < minimumLoss) { minimumLoss = loss; remove = i; }
            }
            points.RemoveAt(remove);
        }
        points.Add(point);
        return true;
    }

    private static bool Finite(VoiceStonePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y) &&
        Math.Abs(point.X) <= MaximumCoordinate && Math.Abs(point.Y) <= MaximumCoordinate;
    private static double Distance(VoiceStonePoint a, VoiceStonePoint b)
    {
        double x = (double)b.X - a.X, y = (double)b.Y - a.Y;
        return Math.Sqrt(x * x + y * y);
    }
    private static VoiceStonePoint Lerp(VoiceStonePoint a, VoiceStonePoint b, double fraction) =>
        new((float)(a.X + ((double)b.X - a.X) * fraction), (float)(a.Y + ((double)b.Y - a.Y) * fraction));
}
