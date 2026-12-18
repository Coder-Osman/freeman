using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    // A single world-space UI mesh, rebuilt from the same arcs as the room.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CalibrationPlanGraphic : Graphic
    {
        public CalibrationPlanGraphic() { useLegacyMeshGeneration = false; }

        readonly List<Vector2> confirmed = new List<Vector2>(64);
        readonly List<Vector2> pending = new List<Vector2>(64);
        Color tint;
        bool extendingWall;
        Vector2[] route;

        public void Set(CalibrationOutline outline, Vector2[] demonstration)
        {
            route = demonstration;
            tint = outline.Tint;
            extendingWall = outline.ExtendingWall;
            confirmed.Clear();
            pending.Clear();
            foreach (var point in outline.Confirmed) confirmed.Add(CalibrationDiagram.Project(point));
            foreach (var point in outline.Pending) pending.Add(CalibrationDiagram.Project(point));
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Shape(mesh, pending, tint, extendingWall);
            Shape(mesh, confirmed, CalibrationShell.Blue);
            if (route == null) return;
            for (int i = 1; i < route.Length; i++)
            {
                Vector2 edge = route[i] - route[i - 1];
                float length = edge.magnitude;
                Vector2 direction = edge.normalized;
                Vector2 normal = Vector2.Perpendicular(direction) * 1.5f;
                for (float d = 19; d < length - 18; d += 12)
                {
                    Vector2 a = route[i - 1] + direction * d;
                    Vector2 b = a + direction * 6;
                    int start = mesh.currentVertCount;
                    var dash = new Color(.78f, .87f, 1, .45f);
                    mesh.AddVert(a - normal, dash, Vector2.zero);
                    mesh.AddVert(a + normal, dash, Vector2.zero);
                    mesh.AddVert(b - normal, dash, Vector2.zero);
                    mesh.AddVert(b + normal, dash, Vector2.zero);
                    Quad(mesh, start, start + 2);
                }
            }
        }

        static void Shape(VertexHelper mesh, List<Vector2> points, Color color, bool extending = false)
        {
            int count = points.Count;
            if (count < 2) return;
            bool closed = (points[0] - points[count - 1]).sqrMagnitude < .001f;
            var fill = color;
            fill.a = .12f;
            if (extending)
            {
                // Sweep the moving cap back to the first rim. A triangle fan
                // here would tint half of the locked blue cylinder red or green.
                Vector2 shift = points[1] - points[0];
                for (int i = 1; i < count - 1; i++)
                {
                    int row = mesh.currentVertCount;
                    mesh.AddVert(points[i] - shift, fill, Vector2.zero);
                    mesh.AddVert(points[i], fill, Vector2.zero);
                    if (i > 1) Quad(mesh, row - 2, row);
                }
            }
            else
            {
                int start = mesh.currentVertCount;
                foreach (var point in points) mesh.AddVert(point, fill, Vector2.zero);
                for (int i = 2; i < count; i++) mesh.AddTriangle(start, start + i - 1, start + i);
            }

            var clear = color;
            clear.a = 0;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = points[i];
                Vector2 before = points[i > 0 ? i - 1 : closed ? count - 2 : 0];
                Vector2 after = points[i + 1 < count ? i + 1 : closed ? 1 : i];
                Vector2 normal = Vector2.Perpendicular(((p - before).normalized + (after - p).normalized).normalized);
                int row = mesh.currentVertCount;
                mesh.AddVert(p - 3.8f * normal, clear, Vector2.zero);
                mesh.AddVert(p - 2.4f * normal, color, Vector2.zero);
                mesh.AddVert(p + 2.4f * normal, color, Vector2.zero);
                mesh.AddVert(p + 3.8f * normal, clear, Vector2.zero);
                if (i == 0) continue;
                for (int j = 0; j < 3; j++) Quad(mesh, row - 4 + j, row + j);
            }
        }

        static void Quad(VertexHelper mesh, int a, int b)
        {
            mesh.AddTriangle(a, a + 1, b);
            mesh.AddTriangle(b, a + 1, b + 1);
        }
    }
}
