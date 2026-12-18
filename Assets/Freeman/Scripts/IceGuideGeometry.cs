using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // Tangent-space units are fractions of the original guide's circumradius.
    // Local +X points out of the player's view, +Z towards the eye.
    internal static class IceGuideGeometry
    {
        static readonly Vector3[] Corners =
        {
            Vector3.right, new Vector3(-.5f, .8660254f, 0), new Vector3(-.5f, -.8660254f, 0)
        };

        // The outer skirt supplies samples for antialiasing. The visible edge stays at 1.
        // Follow the raised outer lip down into the jade groove, then up to the inner lip.
        static readonly (float radius, float depth)[] Profile =
        {
            (1.14f, 0), (1, 0), (.926f, .092f), (.886f, .121f), (.849f, .121f),
            (.772f, .068f), (.697f, .055f), (.652f, .084f), (.622f, .084f), (.594f, .067f)
        };

        static Vector3 Point(int corner, int row)
        {
            var ring = Profile[row];
            // Slightly offset the crown, leaving the foot of each bevel on the original outline.
            return Corners[corner] * ring.radius + new Vector3(.10f, .14f, 1) * ring.depth;
        }

        internal static Mesh Create()
        {
            var points = new List<Vector3>();
            var data = new List<Vector3>();
            var indices = new List<int>();
            foreach (int side in new[] { -1, 1 })
            {
                void Vertex(Vector3 point, float radius, float surface)
                {
                    points.Add(point);
                    data.Add(new Vector3(side, radius, surface));
                }

                void Quad(int i)
                {
                    indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
                    indices.Add(i + 2); indices.Add(i + 3); indices.Add(i);
                }

                // Calibration uses its original straight strip, independent of the prism.
                int start = points.Count;
                Vertex(new Vector3(-1, -1), 0, -1);
                Vertex(new Vector3( 1, -1), 0, -1);
                Vertex(new Vector3( 1,  1), 0, -1);
                Vertex(new Vector3(-1,  1), 0, -1);
                Quad(start);

                int last = Profile.Length - 1;
                for (int a = 0; a < Corners.Length; a++)
                {
                    int b = (a + 1) % Corners.Length;
                    // Split vertices at every crease for flat normals and a continuous silhouette.
                    for (int k = 0; k < last; k++)
                    {
                        int index = points.Count;
                        Vertex(Point(a, k), Profile[k].radius, 0);
                        Vertex(Point(b, k), Profile[k].radius, 0);
                        Vertex(Point(b, k + 1), Profile[k + 1].radius, 0);
                        Vertex(Point(a, k + 1), Profile[k + 1].radius, 0);
                        Quad(index);
                    }

                    // A shallow, solid crown covers the centre even over a bright note.
                    int face = points.Count;
                    Vertex(Point(a, last), Profile[last].radius, 1);
                    Vertex(Point(b, last), Profile[last].radius, 1);
                    Vertex(new Vector3(-.068f, .045f, .118f), 0, 1);
                    indices.Add(face); indices.Add(face + 1); indices.Add(face + 2);
                }
            }

            var mesh = new Mesh { name = "Offscreen ice triangles" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, data);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            // The shader positions these vertices in the camera frustum. Keep
            // CPU culling from losing the shallow model behind the near plane.
            mesh.bounds = new Bounds(Vector3.forward, Vector3.one * 3);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
