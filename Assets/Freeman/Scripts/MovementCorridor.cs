using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // One world-anchored, open-top mesh. Music time determines both its extent and
    // the opacity of every cross-section, including during a seek or replay.
    internal sealed class MovementCorridor
    {
        const int Intervals = 96;
        const float RailHeight = 1.38f;
        const float FloorLift = .012f;
        const float WidthInReaches = 2.5f;
        const int RowSize = 10;
        readonly Beatmap map;
        readonly float stride, halfWidth;
        readonly double lead;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> vertices = new List<Vector3>(RowSize * 128);
        readonly List<Vector4> attributes = new List<Vector4>(RowSize * 128);
        readonly List<int> indices = new List<int>(30 * 128);

        internal static double LeadSeconds(double noteApproachSeconds) => 4 * noteApproachSeconds;
        internal static bool Visible(SessionState state, bool unbounded) => state == SessionState.Playing && !unbounded;

        internal readonly struct Section
        {
            public readonly Vector3 Center, Left, Right, Forward;
            public readonly float Opacity;

            public Section(Beatmap.TrailPose pose, float stride, float halfWidth, double until, double lead)
            {
                Center = pose.Position(stride);
                // d(position)/dt = speed * (sin heading, 0, cos heading). Its normal
                // also has a continuous limit at a stop, reversal or turn in place.
                double yaw = pose.Heading * Math.PI / 180;
                Forward = new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw));
                Vector3 side = new Vector3(Forward.z, 0, -Forward.x) * halfWidth;
                Left = Center - side;
                Right = Center + side;
                Opacity = RhythmNoteVisuals.Opacity(until, lead);
            }
        }

        public MovementCorridor(Transform parent, Beatmap map, float stride, float reach, double noteApproachSeconds)
        {
            this.map = map;
            this.stride = stride;
            halfWidth = reach * WidthInReaches * .5f;
            lead = LeadSeconds(noteApproachSeconds);
            root = new GameObject("Movement corridor", typeof(MeshFilter), typeof(MeshRenderer));
            root.transform.SetParent(parent, false);
            root.SetActive(false);
            mesh = new Mesh { name = "Walking trail" };
            mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Resources.Load<Shader>("Freeman/MovementCorridor"));
            material.SetFloat("_HalfWidth", halfWidth);
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Place(float floor, Rect? room)
        {
            // Changing the note height must not lift the corridor off the floor.
            root.transform.localPosition = Vector3.up * (floor + FloorLift - root.transform.parent.position.y);
            material.SetVector("_ClipRect", room is Rect r
                ? new Vector4(r.xMin, r.yMin, r.xMax, r.yMax)
                : new Vector4(-10000, -10000, 10000, 10000));
        }

        public void Render(double seconds, SessionState state, bool unbounded)
        {
            double first = map.SecondsToBeat(seconds);
            double last = Math.Min(map.EndBeat, map.SecondsToBeat(seconds + lead));
            if (!Visible(state, unbounded) || first >= last)
            {
                root.SetActive(false);
                return;
            }

            vertices.Clear();
            attributes.Clear();
            indices.Clear();
            double step = (last - first) / Intervals;
            float distance = 0, turnDistance = 0;
            int turnSign = 0;
            bool reversed = false;
            int cursor = 0;
            Section previous = default;
            for (double beat = first; ;)
            {
                var pose = map.SampleTrail(beat, ref cursor, out double change);
                var current = new Section(pose, stride, halfWidth, map.BeatToSeconds(beat) - seconds, lead);
                if (vertices.Count != 0)
                {
                    Vector3 delta = current.Center - previous.Center;
                    bool walking = delta.sqrMagnitude > 1e-12f;
                    bool turning = (current.Forward - previous.Forward).sqrMagnitude > 1e-10f;
                    if (walking || turning)
                    {
                        int row = vertices.Count - RowSize;
                        Connect(row, 0); // left wall
                        Connect(row, 6); // right wall
                        if (walking)
                        {
                            distance += delta.magnitude;
                            turnSign = 0;
                            reversed = false;
                            turnDistance = 0;
                            // On a tight bend the inner offset can run backwards.
                            // Keep the central arrows intact and skip just that outer strip.
                            if (Vector3.Dot(current.Left - previous.Left, delta) > 0) Connect(row, 2);
                            Connect(row, 3);
                            if (Vector3.Dot(current.Right - previous.Right, delta) > 0) Connect(row, 4);
                        }
                        else
                        {
                            // Several consecutive turns may retrace the same arc. Keep the
                            // entire corridor, but only show arrows for the next turn here.
                            int sign = Math.Sign(Vector3.Cross(previous.Forward, current.Forward).y);
                            if (turnSign == 0) turnSign = sign;
                            if (sign != turnSign) reversed = true;
                            if (!reversed)
                            {
                                turnDistance += (current.Forward - previous.Forward).magnitude * halfWidth;
                                Connect(row, 8);
                            }
                        }
                    }
                }
                AddRow(current, distance, turnDistance);
                if (beat >= last) break;
                previous = current;
                // Snap to motion boundaries even when the next regular sample would skip one.
                double next = Math.Min(Math.Min(beat + step, change), last);
                beat = next > beat ? next : last;
            }

            root.SetActive(indices.Count != 0);
            if (indices.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, attributes);
            mesh.SetTriangles(indices, 0);
        }

        // UV channels: lateral position, surface/height, distance and time fade.
        // Duplicate the floor seams so the shader can shade each surface separately.
        void AddRow(Section s, float distance, float turnDistance)
        {
            Vector3 up = Vector3.up * RailHeight;
            Add(s.Left + up, -1, 2, distance, s.Opacity);
            Add(s.Left, -1, 1, distance, s.Opacity);
            Add(s.Left, -1, 0, distance, s.Opacity);
            float inset = .18f / halfWidth;
            Add(Vector3.Lerp(s.Center, s.Left, inset), -inset, 0, distance, s.Opacity);
            Add(Vector3.Lerp(s.Center, s.Right, inset), inset, 0, distance, s.Opacity);
            Add(s.Right, 1, 0, distance, s.Opacity);
            Add(s.Right, 1, 1, distance, s.Opacity);
            Add(s.Right + up, 1, 2, distance, s.Opacity);
            Vector3 front = s.Center + s.Forward * halfWidth;
            Add(front + Vector3.up * .93f, 0, -1, turnDistance, s.Opacity);
            Add(front + Vector3.up * 1.08f, 0, -2, turnDistance, s.Opacity);
        }

        void Add(Vector3 position, float side, float surface, float distance, float alpha)
        {
            vertices.Add(position);
            attributes.Add(new Vector4(side, surface, distance, alpha));
        }

        void Connect(int row, int offset)
        {
            int a = row + offset, b = a + RowSize;
            indices.Add(a); indices.Add(b); indices.Add(b + 1);
            indices.Add(a); indices.Add(b + 1); indices.Add(a + 1);
        }

        public void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
