using System;
using System.Collections.Generic;
using UnityEngine;

namespace RollAndStain
{
    // A small density field local to the impact. Surface nets give the pool and
    // airborne drops a single mesh, including the holes left as the film breaks.
    internal sealed class GelSurface
    {
        // The grid follows the sliding pool. Leave an empty border around the
        // farthest drop so every surface edge has four neighbouring cells.
        const float Spacing = 1f / 28f;
        const float Threshold = .25f;
        const int Width = 105, Layer = Width * Width, Height = 37;
        const int Centre = Width / 2, Floor = 2;
        readonly float[] field = new float[Layer * Height];
        readonly ushort[] cells = new ushort[Layer * Height];
        readonly List<Vector3> points = new(9216);
        readonly List<int> samples = new(9216);
        readonly List<Vector2> uv = new(9216);
        readonly List<int> triangles = new(55296);
        int layerEnd;

        public Mesh Mesh { get; } = new() { name = "Liquid gel surface" };

        public GelSurface() => Mesh.MarkDynamic();

        public void Clear()
        {
            Array.Clear(field, 0, layerEnd);
            Array.Clear(cells, 0, layerEnd);
            layerEnd = 0;
            points.Clear();
            samples.Clear();
            uv.Clear();
            triangles.Clear();
        }

        // A unit-strength drop crosses the isosurface at its specified radii.
        // Its influence falls to zero at sqrt(2) radii. Negative drops erode the film.
        public void Add(Vector3 centre, Vector3 radii, float strength, float box = 0f)
        {
            if (strength == 0f)
                return;

            Vector3 c = centre / Spacing + new Vector3(Centre, Floor, Centre);
            Vector3 reach = radii * (1.415f / Spacing);
            Vector3 scale = new(Spacing / radii.x, Spacing / radii.y, Spacing / radii.z);
            int x0 = Mathf.Max(1, Mathf.CeilToInt(c.x - reach.x));
            int x1 = Mathf.Min(Width - 2, Mathf.FloorToInt(c.x + reach.x));
            int y0 = Mathf.Max(Floor, Mathf.CeilToInt(c.y - reach.y));
            int y1 = Mathf.Min(Height - 2, Mathf.FloorToInt(c.y + reach.y));
            int z0 = Mathf.Max(1, Mathf.CeilToInt(c.z - reach.z));
            int z1 = Mathf.Min(Width - 2, Mathf.FloorToInt(c.z + reach.z));
            layerEnd = Mathf.Max(layerEnd, (y1 + 1) * Layer);
            for (int y = y0; y <= y1; y++)
            {
                float dy = (y - c.y) * scale.y;
                for (int z = z0; z <= z1; z++)
                {
                    float dz = (z - c.z) * scale.z;
                    float yz = dy * dy + dz * dz;
                    float yz8 = box > 0f ? EighthPower(dy) + EighthPower(dz) : 0f;
                    int row = y * Layer + z * Width;
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = (x - c.x) * scale.x;
                        float distance = dx * dx + yz;
                        if (box > 0f)
                        {
                            // Interpolate the rounded cube's L8 norm into a liquid ellipsoid.
                            float rounded = Mathf.Sqrt(Mathf.Sqrt(EighthPower(dx) + yz8));
                            distance += box * (rounded - distance);
                        }
                        float weight = 1f - .5f * distance;
                        if (weight > 0f)
                            field[row + x] += strength * weight * weight;
                    }
                }
            }
        }

        static float EighthPower(float x)
        {
            float fourth = x * x * x * x;
            return fourth * fourth;
        }

        public void Build(Matrix4x4 toLocal)
        {
            // Visit each crossing once, from the denser end of the edge.
            for (int i = Floor * Layer; i < layerEnd; i++)
            {
                if (field[i] < Threshold)
                    continue;
                Vector3 p = new(i % Width - Centre, i / Layer - Floor, i % Layer / Width - Centre);
                if (field[i + 1] < Threshold) Face(i, i + 1, i, Layer, Width, p, Vector3.right);
                if (field[i - 1] < Threshold) Face(i, i - 1, i - 1, Width, Layer, p, Vector3.left);
                if (field[i + Layer] < Threshold) Face(i, i + Layer, i, Width, 1, p, Vector3.up);
                if (field[i - Layer] < Threshold) Face(i, i - Layer, i - Layer, 1, Width, p, Vector3.down);
                if (field[i + Width] < Threshold) Face(i, i + Width, i, 1, Layer, p, Vector3.forward);
                if (field[i - Width] < Threshold) Face(i, i - Width, i - Width, Layer, 1, p, Vector3.back);
            }
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 point = points[i] * (Spacing / samples[i]);
                points[i] = toLocal.MultiplyPoint3x4(point);
                uv.Add(new Vector2(point.x, point.z));
            }
            Mesh.Clear();
            if (points.Count == 0)
                return;
            Mesh.SetVertices(points);
            Mesh.SetUVs(0, uv);
            Mesh.SetTriangles(triangles, 0);
            Mesh.RecalculateNormals();
        }

        void Face(int inside, int outside, int cell, int u, int v, Vector3 p, Vector3 direction)
        {
            float fraction = (field[inside] - Threshold) / (field[inside] - field[outside]);
            Vector3 crossing = p + direction * fraction;
            int a = Vertex(cell, crossing);
            int b = Vertex(cell - u, crossing);
            int c = Vertex(cell - u - v, crossing);
            int d = Vertex(cell - v, crossing);
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        // Each cell shares one vertex at the mean of its edge intersections.
        int Vertex(int cell, Vector3 crossing)
        {
            int index = cells[cell] - 1;
            if (index < 0)
            {
                index = points.Count;
                cells[cell] = (ushort)(index + 1);
                points.Add(crossing);
                samples.Add(1);
            }
            else
            {
                points[index] += crossing;
                samples[index]++;
            }
            return index;
        }
    }
}
