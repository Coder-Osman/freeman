using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // Coordinates in target radii. A negative Z faces the player.
    // UV.x measures distance around the rim. UV.y selects the soft profile (-2), outer highlight (-1),
    // glass (0), halo (1), closing rail (2) or rail halo (3). RGB is in display space.
    internal sealed class IceNoteGeometry
    {
        public readonly List<Vector3> Points = new List<Vector3>();
        public readonly List<Color32> Colors = new List<Color32>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        readonly List<Vector2> edge = new List<Vector2>(), normal = new List<Vector2>();
        public int SolidIndexCount { get; private set; }
        readonly float[] phase;
        readonly bool flick;
        readonly int tint, ice, deep, light;
        readonly System.Random rng;

        public IceNoteGeometry(bool flick, bool rail)
        {
            this.flick = flick;
            tint = flick ? 0xff2575 : 0x05acff;
            ice = flick ? 0xffacdb : 0x9ff6ff;
            deep = flick ? 0x700635 : 0x053575;
            light = flick ? 0xffeffa : 0xecffff;
            rng = new System.Random(flick ? 71 : 17);
            if (flick) Arrow(); else Circle();
            phase = new float[edge.Count + 1];
            for (int i = 0; i < edge.Count; i++)
                phase[i + 1] = phase[i] + Length(edge[(i + 1) % edge.Count] - edge[i]);
            for (int i = 0; i <= edge.Count; i++) phase[i] /= phase[edge.Count];
            if (rail) Rail(); else Body();
        }

        static float Length(Vector2 p) => (float)Math.Sqrt(p.x * p.x + p.y * p.y);
        static Vector2 Unit(Vector2 p) => p / Length(p);
        static Vector2 Polar(double angle) => new Vector2((float)Math.Sin(angle), (float)Math.Cos(angle));
        void Circle()
        {
            for (int i = 0; i < 96; i++)
            {
                var p = Polar(Math.PI * 2 * i / 96);
                edge.Add(p); normal.Add(-p);
            }
        }

        void Arrow()
        {
            // Use the same six corners as the chart glyph, starting at the tip.
            var outline = RhythmNoteVisuals.Outline(true);
            var p = new Vector2[6];
            var n = new Vector2[6];
            for (int i = 0; i < 6; i++) p[i] = (Vector2)outline[(9 - i) % 6] * 10;
            for (int i = 0; i < 6; i++)
            {
                var a = Unit(p[i] - p[(i + 5) % 6]);
                var b = Unit(p[(i + 1) % 6] - p[i]);
                n[i] = new Vector2(a.y + b.y, -a.x - b.x) / (1 + Vector2.Dot(a, b));
            }
            // Both ends of each cut share the original miter, so inner bevels
            // do not cross at either of the sharp lower corners.
            for (int i = 0; i < 6; i++)
            {
                int j = (i + 1) % 6;
                var dir = Unit(p[j] - p[i]);
                var start = p[i] + dir * (i % 3 == 0 ? .026f : .056f);
                var end = p[j] - dir * (j % 3 == 0 ? .026f : .056f);
                int count = i % 3 == 1 ? 16 : 9;
                for (int k = 0; k <= count; k++)
                {
                    float t = (float)k / count;
                    edge.Add(start + (end - start) * t);
                    normal.Add(n[i] + (n[j] - n[i]) * t);
                }
            }
        }

        Vector3 Point(int index, float inset, float z)
        {
            int i = index % edge.Count;
            var p = edge[i] + normal[i] * inset;
            return new Vector3(p.x, p.y, -z);
        }

        int Vertex(Vector3 p, int rgb, int alpha = 255, float u = 0, int layer = 0)
        {
            Points.Add(p);
            Colors.Add(new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)alpha));
            UV.Add(new Vector2(u, layer));
            return Points.Count - 1;
        }

        void Tri(int a, int b, int c) { Triangles.Add(a); Triangles.Add(b); Triangles.Add(c); }
        void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(c, d, a); }

        void Band(float a, float b, float za, float zb, int ca, int cb,
            int alphaA = 255, int alphaB = 255, int layer = 0)
        {
            int start = Points.Count;
            for (int i = 0; i <= edge.Count; i++)
            {
                int v = Vertex(Point(i, a, za), ca, alphaA, phase[i], layer);
                Vertex(Point(i, b, zb), cb, alphaB, phase[i], layer);
                if (v > start) Quad(v - 2, v, v + 1, v - 1);
            }
        }

        void Rail()
        {
            // The web contour is at +.132 towards the viewer. Its two soft
            // shoulders replace the camera bloom without introducing moving points.
            Band(-.055f, .002f, .132f, .132f, tint, tint, 0, 70, 3);
            Band(.019f, .074f, .132f, .132f, tint, tint, 70, 0, 3);
            Band(-.002f, .011f, .132f, .132f, tint, ice, 255, 255, 2);
            Band(.011f, .019f, .132f, .132f, ice, tint, 255, 232, 2);
            Band(.006f, .013f, .063f, .063f, tint, tint, 78, 78, 2);
        }

        // Pure's closed profile, in note radii. Keep the .11 strike plane fixed
        // while extending the back of the glass for oblique views.
        static float Depth(float z) => .11f + (z - .11f) * 1.45f;

        void Shell(float a, float b, float za, float zb, int ca, int cb) =>
            Band(a, b, Depth(za), Depth(zb), ca, cb);

        void Body()
        {
            // One continuous, depth-writing rim with separate front and rear bevels.
            Shell(.075f, 0, -.145f, -.083f, ice, tint);
            Shell(0, 0, -.083f, -.036f, tint, deep);
            Shell(0, 0, -.036f, -.029f, ice, tint);
            Shell(0, 0, -.029f, .035f, deep, tint);
            Shell(0, .048f, .035f, .09f, tint, ice);
            Shell(.048f, .078f, .09f, .108f, ice, light);
            Shell(.078f, .113f, .108f, .096f, ice, deep);
            Shell(.113f, .205f, .096f, .096f, deep, deep);
            Shell(.205f, .248f, .096f, .11f, deep, light);
            Shell(.248f, .291f, .11f, .06f, light, tint);
            Shell(.291f, .291f, .06f, -.08f, deep, tint);
            Shell(.291f, .236f, -.08f, -.145f, tint, ice);
            Shell(.236f, .075f, -.145f, -.145f, ice, deep);
            if (!flick) PulsePoint();
            SolidIndexCount = Triangles.Count;

            // Clear lens, low-contrast grain and luminous edges use the
            // transparent submesh. All bands are built once per skin.
            int centre = Vertex(new Vector3(0, 0, .012f), deep, 45);
            for (int i = 0; i < edge.Count; i++)
                Tri(centre, Vertex(Point(i, .289f, .005f), deep, 86),
                    Vertex(Point(i + 1, .289f, .005f), deep, 86));
            const float grain = .14f;
            for (int j = 0; j < 125; j++)
            {
                int i = rng.Next(edge.Count);
                float d = .10f + .119f * (float)rng.NextDouble();
                float e = .086f + .116f * (float)rng.NextDouble();
                float width = .002f + .024f * (float)Math.Pow(rng.NextDouble(), 4);
                Tri(Vertex(Point(i, d, .103f), ice, (int)(255 * .54f * grain)),
                    Vertex(Point(i, d + width, .103f), tint, 8),
                    Vertex(Point(i + rng.Next(1, 4), e, .103f), deep, 0));
            }

            // Blue/pink bloom is confined to the rim, including its inner lip.
            Band(-.35f, -.075f, .032f, .082f, tint, tint, 0, 28, 1);
            Band(-.075f, .048f, .082f, .116f, tint, ice, 28, 145, 1);
            Band(.048f, .152f, .116f, .116f, tint, tint, 203, 54, 1);
            Band(.152f, .248f, .116f, .116f, tint, tint, 54, 168, 1);
            Band(.248f, .32f, .116f, .085f, ice, tint, 138, 66, 1);
            Band(.32f, .58f, .085f, .02f, tint, tint, 66, 0, 1);
            Band(.024f, .062f, .118f, .118f, ice, light, layer: -1);
            Band(.062f, .078f, .118f, .118f, light, ice, layer: -1);
            Band(.232f, .254f, .118f, .118f, ice, light);
            Band(.254f, .268f, .118f, .118f, light, ice);
            if (flick)
            {
                Chevron(.37f, .125f, light);
                Chevron(.062f, .065f, ice);
            }
            else TapCentre();
            SoftProfile();
        }

        // The headset has no full-screen blur pass. Sample the softened cross section
        // once, in target radii, on the same 3D contour as the bevel. The two broad
        // peaks follow its outer and inner lips. Keep these strips on the lens submesh.
        void SoftProfile()
        {
            const float sigma = .043f;
            float Gaussian(float d) => Mathf.Exp(-.5f * d * d / (sigma * sigma));
            int Opacity(float x) => Mathf.RoundToInt(255 * (
                .62f * Gaussian(x - .054f) + .23f * Gaussian(x - .15f) + .76f * Gaussian(x - .245f)));
            // Adjacent bands share samples. The blurred contour needs only half
            // the angular resolution of the hard Tap edge. Keep Flick corners intact.
            int stride = flick ? 1 : 2;
            int row = edge.Count / stride;
            for (int i = -2; i <= 10; ++i)
            {
                float x = i * .04f;
                int alpha = Opacity(x);
                int first = Points.Count;
                for (int j = 0; j < row; ++j)
                    Vertex(Point(j * stride, x, .119f), ice, alpha, layer: -2);
                if (i == -2) continue;
                for (int j = 0; j < row; ++j)
                {
                    int a = first + j, b = first + (j + 1) % row;
                    Quad(a - row, b - row, b, a);
                }
            }
            if (flick)
            {
                SoftChevron(.37f, .125f, light);
                SoftChevron(.062f, .065f, ice);
            }
            else
            {
                int centre = Vertex(new Vector3(0, 0, -.172f), light, layer: -2);
                for (int i = 0; i <= edge.Count; i += 4)
                {
                    int v = Vertex(Point(i, .90f, .172f), ice, 112, layer: -2);
                    Vertex(Point(i, .80f, .172f), ice, 0, layer: -2);
                    if (i == 0) continue;
                    Tri(centre, v - 2, v);
                    Quad(v - 2, v - 1, v + 1, v);
                }
            }
        }

        void SoftChevron(float top, float height, int color)
        {
            // Feather the arrow in its own plane so a tilted Flick stays legible.
            foreach (int side in new[] { -1, 1 })
            {
                int start = Points.Count;
                for (int i = -2; i <= 2; ++i)
                {
                    float y = top - .5f * height + i * (.25f * height + .032f);
                    int alpha = i == 0 ? 220 : Math.Abs(i) == 1 ? 95 : 0;
                    int a = Vertex(new Vector3(0, y, -.092f), color, alpha, layer: -2);
                    int b = Vertex(new Vector3(side * .39f, y - .235f, -.063f), color, alpha, layer: -2);
                    int c = Vertex(new Vector3(side * .46f, y - .277f, -.058f), color, 0, layer: -2);
                    if (a == start) continue;
                    Quad(a - 3, b - 3, b, a);
                    Quad(b - 3, c - 3, c, b);
                }
            }
        }

        // Depth-test the centre with the rim so the rear facets stay hidden
        // when viewing the Tap straight on.
        void PulsePoint()
        {
            int front = Vertex(new Vector3(0, 0, -.171f), light);
            int back = Vertex(new Vector3(0, 0, .021f), deep);
            for (int i = 0; i < edge.Count; i += 8)
            {
                int a = Vertex(Point(i, .932f, .143f), ice);
                int b = Vertex(Point(i + 8, .932f, .143f), light);
                int c = Vertex(Point(i, .904f, .075f), tint);
                int d = Vertex(Point(i + 8, .904f, .075f), ice);
                int e = Vertex(Point(i, .932f, .007f), deep);
                int f = Vertex(Point(i + 8, .932f, .007f), tint);
                Tri(front, a, b);
                Quad(a, c, d, b);
                Quad(c, e, f, d);
                Tri(back, f, e);
            }
        }

        void TapCentre()
        {
            Band(.868f, .875f, .02f, .02f, ice, light, 185, 200);
            Band(.76f, .91f, .026f, .026f, tint, ice, 0, 128, 1);
            for (int i = 0; i < 48; i++)
            {
                bool major = i % 12 == 0;
                double angle = i * Math.PI / 24, w = major ? .015 : .0035;
                float r = major ? .635f : i % 3 == 0 ? .65f : .674f;
                Vector3 a = Polar(angle - w), b = Polar(angle + w);
                var z = Vector3.back * .062f;
                Quad(Vertex(a * r + z, ice), Vertex(b * r + z, ice),
                    Vertex(b * .692f + z, light), Vertex(a * .692f + z, light));
            }
        }

        void Chevron(float y, float h, int c)
        {
            foreach (int s in new[] { -1, 1 })
                Quad(Vertex(new Vector3(0, y, -.092f), c), Vertex(new Vector3(s * .391f, y - .235f, -.063f), c),
                    Vertex(new Vector3(s * .391f, y - .235f - h, -.063f), tint), Vertex(new Vector3(0, y - h, -.092f), c));
        }
    }
}
