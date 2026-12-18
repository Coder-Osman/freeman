using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class IceHoldTests
    {
        const float Radius = .065f * 1.2f * .46f;

        [TestCase(38)]
        [TestCase(4)]
        public void GekkouInsideRailsNeverDoubleBackWhenTheCornerFallsBetweenSamples(int count)
        {
            // The preview at 22.335 s sampled this V across two frames 9.8 mm apart.
            // Unity also samples exact knots, so keep the straddling case independently.
            var points = new Vector3[count];
            var times = new double[count];
            for (int i = 0; i < count; i++)
            {
                float offset = i - (count - 1) * .5f;
                float step = Mathf.Abs(offset) - .5f;
                points[i] = new Vector3(step * .00820347f, -offset * .00979315f, step * .01391039f);
                times[i] = 22.5 + offset * (60d / 195 * 2 / 37);
            }
            var normal = Quaternion.Euler(-15, -247.5f, 0) * Vector3.forward;
            var profile = new IceHoldGeometry(points, times, normal, Radius);
            var buffer = new IceHoldGeometry.Buffer();
            var mesh = new Mesh();
            try
            {
                foreach (double from in new[] { 22.335, 22.451, 22.493, 22.5, 22.501 })
                {
                    var span = buffer.Write(mesh, profile, from, times[count - 1]);
                    Assert.Greater(span.y, span.x);
                    var vertices = mesh.vertices;
                    var radial = new List<Vector3>();
                    mesh.GetUVs(1, radial);
                    foreach (float inset in new[] { 0f, .094f })
                    {
                        float Height(int i) => vertices[i].y - radial[i].y * Radius * inset;
                        // Skip the two end centers. Each cross-section has four rails plus the seam.
                        for (int i = 1; i + 5 < vertices.Length - 1; i++)
                            Assert.LessOrEqual(Height(i + 5), Height(i) + 1e-6f, $"rail {i} at {from}");
                    }
                    if (from < 22.48)
                    {
                        Assert.That(vertices.Length, Is.GreaterThanOrEqualTo(5 * 5 + 2));
                        float min = float.PositiveInfinity;
                        for (int i = 1; i < vertices.Length - 1; i += 5)
                            min = Mathf.Min(min, (vertices[i].x + vertices[i + 2].x) * .5f);
                        Assert.AreEqual(-.00820347f * ((count - 1) * .5f), min, 1e-5f, "Missing visual tip");
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [TestCase("WarningWarningWarning", "ver4", 35, .065f)]
        [TestCase("WarningWarningWarning", "ver4", 35, .13f)]
        [TestCase("UmiyuriKaiteitan", "constraint", 136, .13f)]
        public void ConsecutiveBendsKeepDistinctOutwardFaces(string song, string chart, int beat, float setting)
        {
            string path = "FreemanSongs/" + song + "/";
            var map = Beatmap.Parse(Resources.Load<TextAsset>(path + "index").text,
                Resources.Load<TextAsset>(path + chart).text);
            var note = System.Array.Find(map.Notes, n => n.Beat == beat && n.Hold.Length > 1);
            Assert.NotNull(note);
            var track = new HoldPath(map, note, .7f, .7f, .3f);
            var normal = RhythmNoteVisuals.Rotation(map, note, beat, .7f) * Vector3.forward;
            var profile = new IceHoldGeometry(track.Points, track.Times, normal,
                note.Swing.HasValue ? setting * .53f : setting * 1.2f * .46f);
            var mesh = new Mesh();
            try
            {
                new IceHoldGeometry.Buffer().Write(mesh, profile, track.Start, track.End);
                var points = mesh.vertices;
                var triangles = mesh.triangles;
                var radial = new List<Vector3>();
                mesh.GetUVs(1, radial);
                Assert.Greater(triangles.Length, 24);
                // Both flat caps are perpendicular to the radial vectors.
                for (int i = 12; i < triangles.Length - 12; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    var face = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                    Assert.Greater(Vector3.Dot(face, radial[a]), 0, $"Inverted face {i / 3}");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void ShortBevelKeepsAFlatEndEvenAfterClipping()
        {
            const float radius = .05f;
            var profile = new IceHoldGeometry(new[] { Vector3.zero, Vector3.right },
                new[] { 0d, 1d }, Vector3.forward, radius);
            var buffer = new IceHoldGeometry.Buffer();
            var mesh = new Mesh();
            try
            {
                const double midBevel = 1 - radius / 3d;
                buffer.Write(mesh, profile, 0, midBevel);
                var partial = mesh.vertices;
                Assert.AreEqual(5 * radius / 6, partial[partial.Length - 2].y, 1e-6f);

                foreach (double start in new[] { 0d, midBevel })
                {
                    buffer.Write(mesh, profile, start, 1);
                    var vertices = mesh.vertices;
                    int end = vertices.Length - 1;
                    Assert.AreEqual(Vector3.right, vertices[end]);
                    int shoulder = end - 10;
                    if (start == 0) Assert.AreEqual(2 * radius / 3, 1 - vertices[shoulder].x, 1e-6f);
                    Assert.AreEqual(start == 0 ? radius : 5 * radius / 6, vertices[shoulder].y, 1e-6f);
                    Assert.AreEqual(2 * radius / 3, vertices[end - 5].y, 1e-6f);
                    Assert.AreEqual(.83f * 2 * radius / 3, vertices[end - 4].z, 1e-6f);
                    var triangles = mesh.triangles;
                    for (int i = triangles.Length - 12; i < triangles.Length; i += 3)
                    {
                        var a = vertices[triangles[i]];
                        var b = vertices[triangles[i + 1]];
                        Assert.AreEqual(end, triangles[i + 2]);
                        Assert.AreEqual(1, a.x, 1e-6f);
                        Assert.AreEqual(1, b.x, 1e-6f);
                        Assert.Greater(Vector3.Cross(b - a, vertices[end] - a).x, 0);
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void ClippingUsesChartTimeAndDistanceEvenAcrossAStationarySection()
        {
            var points = new[] { Vector3.zero, Vector3.right, Vector3.right, Vector3.right * 2 };
            var times = new[] { 0d, .1, .6, 1d };
            var profile = new IceHoldGeometry(points, times, Vector3.forward, Radius);
            var buffer = new IceHoldGeometry.Buffer();
            var mesh = new Mesh();
            try
            {
                var span = buffer.Write(mesh, profile, .05, .9);
                Assert.AreEqual(.5f, span.x * Radius, 1e-5f);
                Assert.AreEqual(1.75f, span.y * Radius, 1e-5f);
                Assert.AreEqual(.5f, mesh.vertices[0].x, 1e-5f);
                Assert.AreEqual(1.75f, mesh.vertices[mesh.vertexCount - 1].x, 1e-5f);
                Assert.AreEqual(2 * Radius, mesh.bounds.size.y, 1e-5f);
                Assert.AreEqual(1.66f * Radius, mesh.bounds.size.z, 1e-5f);
                Assert.AreEqual(Vector2.zero, buffer.Write(mesh, profile, .2, .4));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void StationaryHoldShowsOnlyTheContactMarker()
        {
            var map = Beatmap.Parse(@"{'bpm':120,'offset':0}",
                @"{'ar':700,'notes':[{'t':1,'x':0,'y':0,'hold':[{'t':3,'x':0,'y':0}]}]}");
            var path = new HoldPath(map, map.Notes[0], .7f, 0, .3f);
            var root = new GameObject("Stationary Hold");
            using var skin = IceHoldSkin.Create();
            using var hold = new IceHold(skin, root.transform, .078f, false, false);
            try
            {
                hold.Prepare(path, Vector3.forward);
                hold.Cursor.enabled = true;
                var block = new MaterialPropertyBlock();
                hold.Draw(path.Start, path.End, .1f, .7f, 1, .6f, block);
                foreach (var part in root.GetComponentsInChildren<Renderer>())
                    Assert.AreEqual(part == hold.Cursor, part.enabled);
                hold.Cursor.GetPropertyBlock(block);
                Assert.AreEqual(.6f, block.GetColor("_BaseColor").a, 1e-6f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(false, false, 0)]
        [TestCase(true, false, 1)]
        [TestCase(false, true, 2)]
        [TestCase(true, true, 2)]
        public void HoldLayersStayInSyncAcrossPausesAndRewinds(bool flick, bool gold, int palette)
        {
            var map = Beatmap.Parse(@"{'bpm':120,'offset':0}",
                @"{'ar':700,'notes':[{'t':1,'x':-30,'y':0,'hold':[{'t':3,'x':30,'y':0}]}]}");
            var path = new HoldPath(map, map.Notes[0], .7f, .7f, .3f);
            var root = new GameObject("Hold test");
            using var skin = IceHoldSkin.Create();
            Assert.NotNull(skin);
            using var hold = new IceHold(skin, root.transform, IceNoteSkin.DisplayRadius(.065f, flick), flick, gold);
            try
            {
                hold.Prepare(path, Vector3.forward);
                hold.Cursor.enabled = true;
                var block = new MaterialPropertyBlock();
                var body = root.transform.Find("Hold ribbon").GetComponent<MeshRenderer>();
                var water = root.transform.Find("Hold water").GetComponent<MeshRenderer>();
                Assert.AreSame(body.GetComponent<MeshFilter>().sharedMesh, water.GetComponent<MeshFilter>().sharedMesh);
                Vector4 Draw(float elapsed)
                {
                    hold.Draw(path.Start + elapsed, path.End, elapsed, .7f, 1, 1, block);
                    water.GetPropertyBlock(block);
                    return block.GetVector("_Flow");
                }
                var flow = Draw(.1f);
                Assert.IsTrue(body.enabled && water.enabled);
                Assert.AreEqual(flick ? .065f * .53f : Radius, flow.x, 1e-6f);
                foreach (var layer in new[] { body, water, hold.Cursor })
                {
                    layer.GetPropertyBlock(block);
                    Assert.AreEqual(palette, block.GetFloat("_Palette"));
                }
                Assert.AreEqual(flow, Draw(.1f));
                Assert.AreEqual(.265f, Draw(.2f).z - flow.z, 1e-5f);
                Assert.AreEqual(flow, Draw(.1f));
                Draw(1);
                Assert.IsFalse(body.enabled || water.enabled);
                Assert.IsTrue(hold.Cursor.enabled);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
