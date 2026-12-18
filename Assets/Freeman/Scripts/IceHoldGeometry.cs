using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // Profile the entire path once. Trimming either end must not rotate a joint or restart the water.
    internal sealed class IceHoldGeometry
    {
        struct Section
        {
            public double Time;
            public float Distance;
            public Vector3 Center, Side, Up;

            public static Section Between(Section a, Section b, float t) => new Section
            {
                Time = a.Time + (b.Time - a.Time) * t,
                Distance = Mathf.Lerp(a.Distance, b.Distance, t),
                Center = Vector3.Lerp(a.Center, b.Center, t),
                Side = Vector3.Lerp(a.Side, b.Side, t),
                Up = Vector3.Lerp(a.Up, b.Up, t)
            };
        }

        // A real knot occupies one sample. A turn between frames uses both
        // neighbours plus a tip with the interpolated song time and distance.
        readonly struct Joint
        {
            public readonly int First, Last;
            public readonly Section Tip;
            public Joint(int sample) { First = Last = sample; Tip = default; }
            public Joint(int first, int last, Section tip) { First = first; Last = last; Tip = tip; }
        }

        readonly Section[] sections;
        readonly float radius, bevelLength;
        public float Length => sections[sections.Length - 1].Distance;

        public IceHoldGeometry(IReadOnlyList<Vector3> points, IReadOnlyList<double> times, Vector3 normal, float radius)
        {
            this.radius = radius;
            var samples = new Section[points.Count];
            float length = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) length += Vector3.Distance(points[i - 1], points[i]);
                samples[i] = new Section { Time = times[i], Center = points[i] - points[0], Distance = length };
            }

            var joints = Joints(samples, radius, Mathf.Min(.18f * radius, .08f * length));
            var along = Vector3.right;
            var side = Vector3.zero;
            var runs = new (Vector3 side, Vector3 up, float reach)[joints.Count];
            for (int k = 0; k < joints.Count; k++)
            {
                int first = joints[k].First, last = joints[k].Last;
                var next = k + 1 < joints.Count
                    ? (samples[joints[k + 1].First].Center - samples[last].Center).normalized : along;
                if (next == Vector3.zero) next = along;
                if (k == 0)
                {
                    along = next;
                    if (Mathf.Abs(Vector3.Dot(normal, along)) > .98f) normal = Vector3.up;
                    if (Mathf.Abs(Vector3.Dot(normal, along)) > .98f) normal = Vector3.right;
                    side = Vector3.Cross(normal, along).normalized;
                }

                // Carry the diamond around the bend without spinning it about the path.
                var tangent = (along + next).normalized;
                if (tangent == Vector3.zero) tangent = next;
                var across = Quaternion.FromToRotation(along, tangent) * side;
                var bend = (next - along).normalized;
                float cosine = Mathf.Clamp01(Vector3.Dot(along, tangent));
                // A mitre stretches by sec(turn/2). Limit the spike near a U-turn.
                float stretch = 1 / Mathf.Max(.45f, cosine) - 1;
                Vector3 Stretch(Vector3 v) => v + bend * (stretch * Vector3.Dot(v, bend));
                var x = Stretch(across);
                var y = Stretch(Vector3.Cross(tangent, across));
                for (int j = first; j <= last; j++)
                {
                    samples[j].Side = x;
                    samples[j].Up = y;
                }

                float reach = k == 0 || k == joints.Count - 1 ? 0 :
                    radius * Mathf.Max(1.56f, 1.25f * Mathf.Sqrt(1 - cosine * cosine) / Mathf.Max(.001f, cosine));
                runs[k] = (side, Vector3.Cross(along, side), reach);
                if (k > 1 && k < joints.Count - 1)
                {
                    // On two consecutive sharp turns the back of one cut can pierce
                    // the other one. Trim just the offending profile before blending.
                    var previous = joints[k - 1];
                    if (runs[k - 1].reach + reach > samples[first].Distance - samples[previous.Last].Distance)
                    {
                        Limit(samples, previous, first, radius);
                        Limit(samples, joints[k], previous.Last, radius);
                    }
                }
                side = Quaternion.FromToRotation(tangent, next) * across;
                along = next;
            }

            var result = new List<Section>(samples.Length);
            for (int k = 1; k < joints.Count; k++)
            {
                int previous = joints[k - 1].Last;
                int first = joints[k].First, last = joints[k].Last;
                var run = runs[k];
                Blend(samples, previous, first, run.side, run.up, runs[k - 1].reach, run.reach);
                for (int i = previous; i < first; i++) result.Add(samples[i]);
                if (first == last) continue;
                result.Add(samples[first]);
                var tip = joints[k].Tip;
                tip.Side = samples[first].Side;
                tip.Up = samples[first].Up;
                result.Add(tip);
            }
            result.Add(samples[samples.Length - 1]);
            // Keep the first third of the taper, anchored to the authored end.
            // A short last arm must finish its bend before the bevel starts.
            float lastRun = length - samples[joints[joints.Count - 2].Last].Distance;
            bevelLength = Mathf.Min(2 * radius, Mathf.Min(.45f * length, .8f * lastRun)) / 3f;
            float shoulder = length - bevelLength;
            for (int i = result.Count - 1; i > 0; i--)
            {
                var a = result[i - 1];
                var b = result[i];
                if (a.Distance > shoulder) continue;
                if (a.Distance + 1e-6f < shoulder && shoulder + 1e-6f < b.Distance)
                    result.Insert(i, Section.Between(a, b, (shoulder - a.Distance) / (b.Distance - a.Distance)));
                break;
            }
            sections = result.ToArray();
        }

        static void Limit(Section[] samples, Joint joint, int other, float radius)
        {
            var plane = samples[other];
            var axis = Vector3.Cross(plane.Side, plane.Up);
            var p = samples[other < joint.First ? joint.First : joint.Last];
            float gap = Mathf.Abs(Vector3.Dot(p.Center - plane.Center, axis));
            float extent = radius * Mathf.Max(Mathf.Abs(Vector3.Dot(p.Side, axis)), .83f * Mathf.Abs(Vector3.Dot(p.Up, axis)));
            if (extent <= .85f * gap) return;
            float scale = .85f * gap / extent;
            for (int i = joint.First; i <= joint.Last; i++)
            {
                samples[i].Side *= scale;
                samples[i].Up *= scale;
            }
        }

        // Find straight runs, keeping all original samples for travel and clipping.
        static List<Joint> Joints(Section[] samples, float radius, float tolerance)
        {
            var knots = new List<int> { 0 };
            var stack = new Stack<int>();
            stack.Push(samples.Length - 1);
            while (stack.Count > 0)
            {
                int a = knots[knots.Count - 1], b = stack.Peek(), split = -1;
                var chord = samples[b].Center - samples[a].Center;
                float lengthSq = Mathf.Max(1e-12f, chord.sqrMagnitude);
                float max = tolerance * tolerance;
                for (int i = a + 1; i < b; i++)
                {
                    var delta = samples[i].Center - samples[a].Center;
                    float t = Mathf.Clamp01(Vector3.Dot(delta, chord) / lengthSq);
                    float error = (delta - t * chord).sqrMagnitude;
                    if (error > max) { max = error; split = i; }
                }
                if (split < 0) knots.Add(stack.Pop());
                else stack.Push(split);
            }

            // Inner edge retreat = radius * tan(turn/2). If adjacent cuts overlap,
            // share one plane across the short link instead of folding the inside rail.
            var groups = new List<Joint> { new Joint(0) };
            float lastCut = 0;
            for (int i = 1; i < knots.Count - 1; i++)
            {
                var start = samples[knots[i]].Center;
                var incoming = start - samples[knots[i - 1]].Center;
                var outgoing = samples[knots[i + 1]].Center - start;
                float angle = Vector3.Angle(incoming, outgoing) * Mathf.Deg2Rad;
                float cut = radius * Mathf.Tan(Mathf.Min(angle * .5f, 1.57f));
                int last = groups.Count - 1;
                // Never merge two distinct reversals. Only a single sampled interval
                // whose two arms meet nearby can be replaced by a common cut.
                if (i > 1 && groups[last].First == knots[i - 1] && knots[i] == knots[i - 1] + 1 &&
                    incoming.magnitude < lastCut + cut &&
                    TryTip(samples[knots[i - 1]], samples[knots[i]],
                        (samples[knots[i - 1]].Center - samples[knots[i - 2]].Center).normalized,
                        outgoing.normalized, radius, out var tip))
                    groups[last] = new Joint(groups[last].First, knots[i], tip);
                else groups.Add(new Joint(knots[i]));
                lastCut = cut;
            }
            groups.Add(new Joint(samples.Length - 1));
            return groups;
        }

        static bool TryTip(Section a, Section b, Vector3 incoming, Vector3 outgoing, float radius, out Section tip)
        {
            tip = default;
            var chord = b.Center - a.Center;
            var normal = Vector3.Cross(incoming, outgoing);
            float denominator = normal.sqrMagnitude;
            if (denominator < 1e-6f) return false;
            float u = Vector3.Dot(Vector3.Cross(chord, outgoing), normal) / denominator;
            float v = Vector3.Dot(Vector3.Cross(incoming, chord), normal) / denominator;
            if (u <= 0 || v <= 0) return false;
            var p = a.Center + u * incoming;
            var q = b.Center - v * outgoing;
            if (Vector3.Distance(p, q) > .07f * radius) return false;
            tip = Section.Between(a, b, u / (u + v));
            var apex = (p + q) * .5f;
            if (Vector3.Distance(tip.Center, apex) > .5f * radius ||
                tip.Time <= a.Time || tip.Time >= b.Time) return false;
            tip.Center = apex;
            return true;
        }

        // Short arms retain some tilt at the cap, so it cannot cut back through the bend.
        static void Blend(Section[] samples, int start, int end, Vector3 side, Vector3 up, float left, float right)
        {
            var a = samples[start];
            var b = samples[end];
            float length = Mathf.Max(1e-9f, b.Distance - a.Distance);
            if (left > 0 && right > 0 && left + right > length) left = right = length;
            for (int i = start; i <= end; i++)
            {
                if ((i == start && left > 0) || (i == end && right > 0)) continue;
                float offset = samples[i].Distance - a.Distance;
                float l = left > 0 ? Mathf.Max(0, 1 - offset / left) : 0;
                float r = right > 0 ? Mathf.Max(0, 1 - (length - offset) / right) : 0;
                samples[i].Side = side * (1 - l - r) + a.Side * l + b.Side * r;
                samples[i].Up = up * (1 - l - r) + a.Up * l + b.Up * r;
            }
        }

        Section At(double time, out int index)
        {
            int lo = 0, hi = sections.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (hi + lo) / 2;
                if (sections[mid].Time <= time) lo = mid;
                else hi = mid;
            }
            index = lo;
            var a = sections[lo];
            var b = sections[hi];
            return Section.Between(a, b, Mathf.Clamp01((float)((time - a.Time) / (b.Time - a.Time))));
        }

        // One scratch buffer per stage. Both passes read the same uploaded mesh.
        internal sealed class Buffer
        {
            readonly List<Vector3> vertices = new List<Vector3>(256);
            readonly List<Vector3> radial = new List<Vector3>(256);
            readonly List<Vector3> axes = new List<Vector3>(256);
            readonly List<Vector3> section = new List<Vector3>(256);
            readonly List<int> indices = new List<int>(1200);
            const int Stride = 5; // fourth face ends at a duplicate of the first corner

            void Vertex(Section s, float radius, Vector3 offset, Vector3 tangent, int face, float scale)
            {
                offset *= scale;
                vertices.Add(s.Center + offset * radius);
                radial.Add(offset);
                axes.Add(tangent);
                section.Add(new Vector3(s.Distance / radius, scale, face));
            }

            void Ring(Section s, IceHoldGeometry path)
            {
                float radius = path.radius;
                // The original slope takes two radii to reach a point. Stop at
                // 2/3 width, or wider when the last arm limits the bevel.
                float inset = Mathf.Max(0, path.bevelLength - (path.Length - s.Distance)) * .5f;
                float scale = 1 - inset / radius;
                int first = vertices.Count;
                var tangent = Vector3.Cross(s.Side, s.Up).normalized;
                Vertex(s, radius, s.Side, tangent, 0, scale);
                Vertex(s, radius, s.Up * .83f, tangent, 1, scale);
                Vertex(s, radius, -s.Side, tangent, 2, scale);
                Vertex(s, radius, s.Up * -.83f, tangent, 3, scale);
                Vertex(s, radius, s.Side, tangent, 4, scale);
                for (int i = first; i < first + 4; i++)
                {
                    if (first == 1) Triangle(0, i + 1, i);
                    else
                    {
                        Triangle(i - Stride, i + 1 - Stride, i);
                        Triangle(i + 1 - Stride, i + 1, i);
                    }
                }
            }

            void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            public Vector2 Write(Mesh mesh, IceHoldGeometry path, double from, double to)
            {
                var a = path.At(from, out int first);
                var b = path.At(to, out int last);
                float radius = path.radius;
                var span = new Vector2(a.Distance / radius, b.Distance / radius);
                if (span.y - span.x < .001f) return default;

                vertices.Clear();
                radial.Clear();
                axes.Clear();
                section.Clear();
                indices.Clear();
                Vertex(a, radius, Vector3.zero, Vector3.zero, 0, 0);
                Ring(a, path);
                float distance = a.Distance;
                for (int i = first + 1; i <= last; i++)
                {
                    var s = path.sections[i];
                    if (s.Distance - distance < 1e-6f || b.Distance - s.Distance < 1e-6f) continue;
                    Ring(s, path);
                    distance = s.Distance;
                }
                Ring(b, path);
                int end = vertices.Count;
                Vertex(b, radius, Vector3.zero, Vector3.zero, 0, 0);
                for (int i = end - Stride; i < end - 1; i++) Triangle(i, i + 1, end);

                mesh.Clear();
                if (end >= 65534) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, section);
                mesh.SetUVs(1, radial);
                mesh.SetUVs(2, axes);
                mesh.SetTriangles(indices, 0);
                return span;
            }
        }
    }
}
