using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // A translucent, open shell below the viewer's eyes. Blue geometry is
    // committed. The second mesh can change colour without tinting the first.
    internal sealed class CalibrationShell
    {
        internal const float Radius = .18f;
        const int Semicircle = 24;
        internal static readonly Color Blue = new Color(.19f, .57f, 1);
        internal static readonly Color Green = new Color(.14f, 1, .55f);
        internal static readonly Color Red = new Color(1, .22f, .25f);
        readonly Material material;
        readonly Mesh confirmed, preview;
        readonly MeshRenderer fixedWall, extension;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly List<Vector3> points = new List<Vector3>(128);
        readonly List<Vector2> uv = new List<Vector2>(128);
        readonly List<int> triangles = new List<int>(384);
        float height;
        bool reviewing;

        public CalibrationShell(Transform parent)
        {
            material = new Material(Resources.Load<Shader>("Freeman/CalibrationShell"));
            confirmed = Create("Marked boundary", out fixedWall);
            preview = Create("Pending boundary", out extension);

            Mesh Create(string name, out MeshRenderer renderer)
            {
                var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(parent, true);
                var mesh = new Mesh { name = name };
                mesh.MarkDynamic();
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                renderer = obj.GetComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return mesh;
            }
        }

        public void Hide() => reviewing = fixedWall.enabled = extension.enabled = false;

        public void Render(int count, Vector3 first, Vector3 second, Vector3 position, RhythmRoomArea area,
            bool valid, bool rejected, float eyes)
        {
            if (count == 3 && reviewing) return;
            Hide();
            reviewing = count == 3;
            height = Mathf.Clamp(eyes * .64f, .65f, 1.12f);
            Color tint = valid ? Green : Red;
            if (count == 0)
            {
                Cylinder(position, Radius);
                Finish(extension, preview, Green);
            }
            else if (count == 1)
            {
                Cylinder(first, Radius);
                Finish(fixedWall, confirmed, Blue);
                if (Vector3.Distance(first, position) > Radius)
                {
                    Capsule(first, position, false);
                    Finish(extension, preview, tint);
                }
                else if (rejected)
                {
                    Cylinder(position, Radius * 1.45f);
                    Finish(extension, preview, Red);
                }
            }
            else if (count == 2 && area.Area.width < Radius * 2)
            {
                Capsule(first, second, true);
                Finish(fixedWall, confirmed, Blue);
                if (rejected || Mathf.Min(Vector3.Distance(first, position), Vector3.Distance(second, position)) > Radius)
                {
                    Cylinder(position, Radius * 1.45f);
                    Finish(extension, preview, Red);
                }
            }
            else
            {
                // In the local frame, the first two points are the edge x = 0.
                int side = area.Area.xMin < 0 ? 1 : 3;
                Sides(area, side, count == 3 ? 4 : 1);
                Finish(fixedWall, confirmed, Blue);
                if (count == 2)
                {
                    Sides(area, side + 1, 3);
                    Finish(extension, preview, tint);
                }
            }
        }

        void Sides(RhythmRoomArea area, int start, int count)
        {
            for (int i = 0; i < count; i++)
                for (int j = i == 0 ? 0 : 1; j < RhythmRoomArea.SideSamples; j++)
                    Add(area.PerimeterPoint((start + i) % 4, j));
        }

        void Cylinder(Vector3 center, float radius)
        {
            for (int i = 0; i <= 2 * Semicircle; i++)
            {
                float angle = Mathf.PI * i / Semicircle;
                Add(center + radius * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
            }
        }

        void Capsule(Vector3 start, Vector3 end, bool closed)
        {
            Vector3 forward = (end - start).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Add(start + right * Radius);
            Cap(end, 1);
            if (closed) Cap(start, -1);
            else Add(start - right * Radius);

            void Cap(Vector3 center, float sign)
            {
                for (int i = 0; i <= Semicircle; i++)
                {
                    float angle = Mathf.PI * i / Semicircle;
                    Add(center + sign * Radius * (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)));
                }
            }
        }

        void Add(Vector3 p)
        {
            int n = points.Count;
            float distance = 0;
            if (n > 0)
            {
                distance = uv[n - 2].x + Vector3.Distance(points[n - 2], p);
                triangles.Add(n - 2); triangles.Add(n - 1); triangles.Add(n);
                triangles.Add(n); triangles.Add(n - 1); triangles.Add(n + 1);
            }
            points.Add(p);
            points.Add(p + Vector3.up * height);
            uv.Add(new Vector2(distance, 0));
            uv.Add(new Vector2(distance, 1));
        }

        void Finish(MeshRenderer renderer, Mesh mesh, Color color)
        {
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            points.Clear();
            uv.Clear();
            triangles.Clear();
            properties.SetColor("_Tint", color);
            renderer.SetPropertyBlock(properties);
            renderer.enabled = true;
        }

        public void Dispose()
        {
            Object.Destroy(confirmed);
            Object.Destroy(preview);
            Object.Destroy(material);
        }
    }
}
