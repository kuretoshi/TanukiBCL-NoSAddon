using System;
using System.Collections.Generic;
using Nebula.Modules.Cosmetics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TanukiBCL.Roles;

// The shell, painted visor and spin trails share one material. Only the
// transforms move each frame. The player's outfit supplies the two shell inks.
internal sealed class TopModel : IDisposable
{
    private static readonly Color Ink = new Color32(30, 22, 40, 255);
    private static readonly Color Gold = new Color32(255, 184, 43, 255);
    private static readonly Color Shine = new Color32(255, 245, 167, 255);
    private readonly Material material = new(Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
    private readonly Mesh shell = new(), visor = new(), trails = new();
    private readonly Transform face, orbit;
    private Color paint, shade;
    private bool painted;

    internal TopModel(Transform parent)
    {
        Layer(parent, "Shell", shell, 0);
        face = Layer(parent, "PaintedVisor", visor, 1);
        var plane = new GameObject("RimPlane").transform;
        plane.SetParent(parent, false);
        plane.localScale = new Vector3(1, .32f, 1);
        orbit = Layer(plane, "SpinTrails", trails, -1);

        var glass = new Drawing();
        glass.Oval(Ink, 0, 0, 32, 17, 16);
        glass.Oval(new Color32(54, 82, 109, 255), 0, 0, 27, 12, 15);
        glass.Oval(new Color32(144, 219, 239, 255), 2, 3, 24, 9, 12);
        glass.Oval(Color.white, 8, 6, 11, 3.4f, 6);
        glass.Oval(Color.white, -7, 6, 2.3f, 2.3f);
        glass.Apply(visor);

        var spin = new Drawing();
        for (int i = 0; i < 3; i++)
        {
            spin.Streak(Color.white, 120 * i, 70, 9, 85);
            spin.Streak(Gold, 120 * i + 38, 78, 6, 58);
        }
        spin.Apply(trails);
    }

    private Transform Layer(Transform parent, string name, Mesh mesh, int order)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = order;
        return obj.transform;
    }

    private void PaintShell()
    {
        var d = new Drawing();
        // Brass point, tapered skirt, and the broad player-coloured side.
        d.Polygon(Ink, (-12,-29), (12,-29), (8,-46), (0,-57), (-8,-46));
        d.Polygon(Gold, (-6,-33), (6,-33), (4,-44), (0,-50), (-4,-44));
        d.Polygon(Ink, (-52,0), (52,0), (44,-18), (15,-37), (0,-40), (-15,-37), (-44,-18));
        d.Polygon(shade, (-45,-4), (45,-4), (39,-15), (12,-32), (0,-35), (-12,-32), (-39,-15));
        d.Oval(Gold, 0, -12, 44, 18);
        d.Oval(Ink, 0, 5, 57, 32, 11);
        d.Oval(shade, 0, 5, 52, 27, 11);
        d.Oval(paint, -2, 9, 50, 25, 11);
        // Upper rim in perspective, concentric inlay and a short spindle.
        d.Oval(Ink, 0, 19, 56, 18);
        d.Oval(paint, 0, 20, 51, 13);
        d.Oval(Gold, 0, 20, 39, 10);
        d.Oval(shade, 0, 20, 32, 7);
        d.Oval(Color.Lerp(paint, Color.white, .65f), -35, 25, 8, 2);
        d.Oval(Ink, 0, 20, 13, 6);
        d.Polygon(Ink, (-11,20), (11,20), (11,44), (-11,44));
        d.Polygon(Gold, (-6,20), (6,20), (6,44), (-6,44));
        d.Polygon(Shine, (-6,21), (-2,21), (-2,43), (-6,43));
        d.Oval(Ink, 0, 44, 11, 7);
        d.Oval(Shine, 0, 44, 6, 3);
        d.Apply(shell);
    }

    internal void Draw(int colorId, bool spinning, float angle)
    {
        var main = (Color)DynamicPalette.PlayerColors[colorId];
        var shadow = (Color)DynamicPalette.ShadowColors[colorId];
        if (!painted || main != paint || shadow != shade)
        {
            paint = main;
            shade = shadow;
            PaintShell();
            painted = true;
        }
        // Follow the curved rim, keeping the visor legible even side-on.
        float turn = Mathf.Sin(angle * Mathf.Deg2Rad);
        face.localPosition = new Vector3(.17f * turn, -.085f + .035f * turn * turn, 0);
        face.localScale = new Vector3(1 - .24f * turn * turn, 1, 1);
        if (orbit.gameObject.activeSelf != spinning) orbit.gameObject.SetActive(spinning);
        if (spinning) orbit.localRotation = Quaternion.Euler(0, 0, -angle);
    }

    public void Dispose()
    {
        Object.Destroy(shell);
        Object.Destroy(visor);
        Object.Destroy(trails);
        Object.Destroy(material);
    }

    // All dimensions are hundredths of a local unit. Draw the opaque layers
    // back to front in a single triangle list, without one renderer per shape.
    internal sealed class Drawing
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Color> colors = new();
        private readonly List<int> indices = new();

        private void Point(Color color, float x, float y)
        {
            vertices.Add(new Vector3(x * .01f, y * .01f, 0));
            colors.Add(color);
        }

        private void Triangle(int a, int b, int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        internal void Polygon(Color color, params (float x, float y)[] points)
        {
            int start = vertices.Count;
            foreach (var point in points) Point(color, point.x, point.y);
            for (int i = 2; i < points.Length; i++) Triangle(start, start + i - 1, start + i);
        }

        internal void Oval(Color color, float x, float y, float rx, float ry, float flat = 0)
        {
            int start = vertices.Count;
            for (int i = 0; i < 34; i++)
            {
                float a = (i % 17 - 8) * Mathf.PI / 16 + (i < 17 ? 0 : Mathf.PI);
                float side = i < 17 ? flat : -flat;
                Point(color, x + side + (rx - flat) * Mathf.Cos(a), y + ry * Mathf.Sin(a));
                if (i >= 2) Triangle(start, start + i - 1, start + i);
            }
        }

        internal void Streak(Color color, int from, float radius, float width, float sweep)
        {
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f, a = (from + t * sweep) * Mathf.Deg2Rad;
                float x = Mathf.Cos(a), y = Mathf.Sin(a);
                int n = vertices.Count;
                Point(color, x * radius, y * radius);
                Point(color, x * (radius - width * t), y * (radius - width * t));
                if (i == 0) continue;
                Triangle(n - 2, n - 1, n);
                Triangle(n, n - 1, n + 1);
            }
        }

        internal void Apply(Mesh mesh)
        {
            mesh.vertices = vertices.ToArray();
            mesh.colors = colors.ToArray();
            mesh.triangles = indices.ToArray();
            mesh.RecalculateBounds();
        }
    }
}
