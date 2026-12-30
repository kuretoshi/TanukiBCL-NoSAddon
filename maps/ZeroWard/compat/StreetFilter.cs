using System;
using System.Numerics;
using System.Threading.Tasks;

namespace ZeroWard.Compat;

// Resampling for the distant skyline. Coordinates are measured from texel centres.
internal static class StreetFilter
{
    private static Vector4 Read(uint c) => new(c & 255, (c >> 8) & 255, (c >> 16) & 255, c >> 24);

    private static uint Pack(Vector4 v)
    {
        v = Vector4.Clamp(v + new Vector4(.5f), Vector4.Zero, new Vector4(255));
        return (uint)v.X | (uint)v.Y << 8 | (uint)v.Z << 16 | (uint)v.W << 24;
    }

    // Interpolate a continuous contour first, then recover local contrast
    // from the surrounding colours. Avoid snapping diagonals to the texel grid.
    private static Vector4 Sample(Vector4 a, Vector4 b, Vector4 c, Vector4 d, float t)
    {
        return b + .5f * t * ((c - a) + t * ((2*a - 5*b + 4*c - d) + t * (3*(b-c) + d-a)));
    }

    internal static uint[] Render(uint[] source, int width, int height, int factor)
    {
        int w = checked(width * factor), h = checked(height * factor);
        var output = new uint[checked(w * h)];
        var pixels = new Vector4[source.Length];
        var low = new Vector4[source.Length];
        var high = new Vector4[source.Length];
        var limits = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };
        Parallel.For(0, height, limits, y =>
        {
            int row = y * width, below = Math.Max(0, y - 1) * width, above = Math.Min(y + 1, height - 1) * width;
            for (int x = 0; x < width; x++)
            {
                var center = Read(source[row+x]);
                var l = Read(source[row+Math.Max(x-1, 0)]);
                var r = Read(source[row+Math.Min(x+1, width-1)]);
                var t = Read(source[above+x]);
                var b = Read(source[below+x]);
                var cross = l + r + t + b;
                var detail = center - cross * .25f;
                low[row+x] = Vector4.Min(center, Vector4.Min(Vector4.Min(l,r),Vector4.Min(t,b)));
                high[row+x] = Vector4.Max(center, Vector4.Max(Vector4.Max(l,r),Vector4.Max(t,b)));
                if (center.W == 255 && cross.W == 1020)
                    center += Vector4.Clamp(detail * .27f, new Vector4(-12), new Vector4(12));
                pixels[row+x] = center;
            }
        });
        // Each worker only needs one column-interpolated scanline.
        Parallel.For(0, h, limits, () => new Vector4[width], (y, _, line) =>
        {
            float sy = (y + .5f) / factor - .5f;
            int i = (int)MathF.Floor(sy);
            int a = Math.Max(i-1, 0)*width, b = Math.Max(i, 0)*width;
            int c = Math.Min(i+1, height-1)*width, d = Math.Min(i+2, height-1)*width;
            for (int x = 0; x < width; x++)
                line[x] = Sample(pixels[a+x], pixels[b+x], pixels[c+x], pixels[d+x], sy-i);
            for (int x = 0; x < w; x++)
            {
                float sx = (x + .5f) / factor - .5f;
                int j = (int)MathF.Floor(sx);
                var pixel = Sample(line[Math.Max(j-1, 0)], line[Math.Max(j, 0)],
                    line[Math.Min(j+1, width-1)], line[Math.Min(j+2, width-1)], sx-j);
                int l = Math.Max(j, 0), r = Math.Min(j+1, width-1);
                Vector4 Local(Vector4[] v) => Vector4.Lerp(
                    Vector4.Lerp(v[b+l], v[b+r], sx-j), Vector4.Lerp(v[c+l], v[c+r], sx-j), sy-i);
                var min = Local(low);
                var max = Local(high);
                var mid = (min + max) * .5f;
                var shift = (pixel - mid) * .82f;
                var sharp = Vector4.Clamp(pixel + shift, min, max);
                pixel = Vector4.Lerp(pixel, sharp, .85f);
                output[y*w+x] = Pack(pixel);
            }
            return line;
        }, _ => { });
        return output;
    }
}
