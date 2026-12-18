using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Both the room mesh and the panel use these ground-plane polylines.
    // Pending segments never replace the already confirmed part of a boundary.
    internal sealed class CalibrationOutline
    {
        const float Radius = RhythmRoomArea.CornerRadius;
        const float MarkTolerance = CalibrationShell.MarkTolerance;
        const int Semicircle = 24;
        public readonly List<Vector3> Confirmed = new List<Vector3>(64);
        public readonly List<Vector3> Pending = new List<Vector3>(64);
        public Color Tint { get; private set; }
        public bool ExtendingWall { get; private set; }

        public void Build(int count, Vector3 first, Vector3 second, Vector3 position, RhythmRoomArea area,
            bool valid, bool rejected)
        {
            Confirmed.Clear();
            Pending.Clear();
            ExtendingWall = false;
            Tint = valid ? CalibrationShell.Green : CalibrationShell.Red;
            if (count == 0)
            {
                Cylinder(Pending, position, Radius);
                Tint = CalibrationShell.Green;
            }
            else if (count == 1)
            {
                Cylinder(Confirmed, first, Radius);
                if (Vector3.Distance(first, position) > MarkTolerance)
                {
                    ExtendingWall = true;
                    Capsule(Pending, first, position, false);
                }
                else if (rejected)
                {
                    Cylinder(Pending, position, Radius + .025f);
                    Tint = CalibrationShell.Red;
                }
            }
            else if (count == 2 && area.Area.width <= Radius * 2 + MarkTolerance)
            {
                Capsule(Confirmed, first, second, true);
                if (rejected || Mathf.Min(Vector3.Distance(first, position), Vector3.Distance(second, position)) > MarkTolerance)
                {
                    Cylinder(Pending, position, Radius + .025f);
                    Tint = CalibrationShell.Red;
                }
            }
            else
            {
                // In the local frame, the first two points are the edge x = 0.
                int side = area.Area.center.x < 0 ? 1 : 3;
                Sides(Confirmed, area, side, count == 3 ? 4 : 1);
                if (count == 2)
                {
                    Sides(Pending, area, side + 1, 3);
                }
            }
        }

        static void Sides(List<Vector3> line, RhythmRoomArea area, int start, int count)
        {
            for (int i = 0; i < count; i++)
                for (int j = i == 0 ? 0 : 1; j < RhythmRoomArea.SideSamples; j++)
                    line.Add(area.PerimeterPoint((start + i) % 4, j));
        }

        static void Cylinder(List<Vector3> line, Vector3 center, float radius)
        {
            for (int i = 0; i <= 2 * Semicircle; i++)
            {
                float angle = Mathf.PI * i / Semicircle;
                line.Add(center + radius * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
            }
        }

        static void Capsule(List<Vector3> line, Vector3 start, Vector3 end, bool closed)
        {
            Vector3 forward = (end - start).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            line.Add(start + right * Radius);
            Cap(end, 1);
            if (closed) Cap(start, -1);
            else line.Add(start - right * Radius);

            void Cap(Vector3 center, float sign)
            {
                for (int i = 0; i <= Semicircle; i++)
                {
                    float angle = Mathf.PI * i / Semicircle;
                    line.Add(center + sign * Radius * (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)));
                }
            }
        }
    }

    // A translucent, open shell with the top rail above eye level. Blue geometry is
    // committed. The second mesh can change colour without tinting the first.
    internal sealed class CalibrationShell
    {
        internal const float Radius = RhythmRoomArea.CornerRadius;
        internal const float MarkTolerance = .18f;
        readonly CalibrationOutline outline = new CalibrationOutline();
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
            height = Mathf.Max(2.4f, eyes + .5f);
            outline.Build(count, first, second, position, area, valid, rejected);
            Draw(outline.Confirmed, fixedWall, confirmed, Blue);
            Draw(outline.Pending, extension, preview, outline.Tint);
        }

        void Add(Vector3 p)
        {
            int n = points.Count;
            if (n > 0)
            {
                triangles.Add(n - 2); triangles.Add(n - 1); triangles.Add(n);
                triangles.Add(n); triangles.Add(n - 1); triangles.Add(n + 1);
            }
            points.Add(p);
            points.Add(p + Vector3.up * height);
            uv.Add(Vector2.zero);
            uv.Add(Vector2.up);
        }

        void Draw(List<Vector3> line, MeshRenderer renderer, Mesh mesh, Color color)
        {
            if (line.Count == 0) return;
            foreach (var point in line) Add(point);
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
