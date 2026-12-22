using System;

namespace TanukiBCL.Roles;

// A font-independent rock surface over the glyph's actual alpha mask.
// This also works when the game only includes the mobile TMP shader.
public static class VoiceStoneRockPixels
{
    private static float Noise(int x, int y)
    {
        uint n = unchecked((uint)(x * 374761393 + y * 668265263 + 17431));
        n = unchecked((n ^ (n >> 13)) * 1274126177); n ^= n >> 16;
        return (n & 65535) / 65535f;
    }
    private static float[] Distance(byte[] alpha, int w, int h, bool inside)
    {
        var d = new float[alpha.Length];
        for (int i = 0; i < d.Length; i++) d[i] = (alpha[i] >= 128) == inside ? 0 : w + h;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = x + y * w;
            if (x > 0) d[i] = Math.Min(d[i], d[i - 1] + 1);
            if (y > 0) d[i] = Math.Min(d[i], d[i - w] + 1);
            if (x > 0 && y > 0) d[i] = Math.Min(d[i], d[i - w - 1] + 1.414214f);
            if (x + 1 < w && y > 0) d[i] = Math.Min(d[i], d[i - w + 1] + 1.414214f);
        }
        for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--)
        {
            int i = x + y * w;
            if (x + 1 < w) d[i] = Math.Min(d[i], d[i + 1] + 1);
            if (y + 1 < h) d[i] = Math.Min(d[i], d[i + w] + 1);
            if (x > 0 && y + 1 < h) d[i] = Math.Min(d[i], d[i + w - 1] + 1.414214f);
            if (x + 1 < w && y + 1 < h) d[i] = Math.Min(d[i], d[i + w + 1] + 1.414214f);
        }
        return d;
    }
    public static byte[] Generate(byte[] alpha, int width, int height)
    {
        if (width < 8 || height < 8 || width > 256 || height > 256 || alpha.Length != width * height) throw new ArgumentException("Invalid glyph mask.");
        var toInside = Distance(alpha, width, height, true);
        var toOutside = Distance(alpha, width, height, false);
        var distance = new float[alpha.Length];
        for (int i = 0; i < distance.Length; i++) distance[i] = toOutside[i] - toInside[i];
        var result = new byte[alpha.Length * 4];
        byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255), 0, 255);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int i = x + y * width;
            if (x == 0 || y == 0 || x == width - 1 || y == height - 1) continue;
            float edge = (Noise(x / 2, y / 2) - .45f) * 2.3f;
            float opacity = Math.Clamp((distance[i] + edge) * .8f + .5f, 0, 1);
            if (opacity == 0) continue;
            // Large uneven planar faces, separated by dark shallow fractures.
            int cx = x / 15, cy = y / 15, ownerX = cx, ownerY = cy;
            float nearest = float.MaxValue, second = float.MaxValue;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                int sx = cx + dx, sy = cy + dy;
                float px = (sx + .15f + Noise(sx, sy) * .7f) * 15;
                float py = (sy + .15f + Noise(sx + 311, sy - 71) * .7f) * 15;
                float d = (px - x) * (px - x) + (py - y) * (py - y);
                if (d < nearest) { second = nearest; nearest = d; ownerX = sx; ownerY = sy; }
                else if (d < second) second = d;
            }
            float facet = MathF.Round(Noise(ownerX + 17, ownerY + 29) * 5) / 5;
            float brightness = .37f + facet * .38f + (Noise(x, y) - .5f) * .1f;
            if (MathF.Sqrt(second) - MathF.Sqrt(nearest) < .48f) brightness *= .57f;
            float nx = distance[i - 1] - distance[i + 1], ny = distance[i - width] - distance[i + width];
            float bevel = Math.Clamp((4 - Math.Abs(distance[i])) / 4, 0, 1);
            brightness += bevel * Math.Clamp((-nx + ny) * .15f, -.27f, .3f);
            result[i * 4] = Byte(brightness * 1.015f);
            result[i * 4 + 1] = Byte(brightness * 1.005f);
            result[i * 4 + 2] = Byte(brightness * .98f);
            result[i * 4 + 3] = Byte(opacity);
        }
        return result;
    }
}
