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
        const float AboveEyes = .46f;
        const float FloorLift = .012f;
        const float WidthInReaches = 2.5f;
        const int RowSize = 8;
        float eyeHeight;
        readonly Beatmap map;
        readonly float stride, halfWidth;
        readonly double lead, noteLead;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> vertices = new List<Vector3>(RowSize * 128);
        readonly List<Vector4> attributes = new List<Vector4>(RowSize * 128);
        readonly List<Vector2> wallArrows = new List<Vector2>(RowSize * 128);
        readonly List<int> indices = new List<int>(30 * 128);

        internal static double LeadSeconds(double noteApproachSeconds) => 4 * noteApproachSeconds;
        internal static bool Visible(SessionState state, bool unbounded) => state == SessionState.Playing && !unbounded;

        internal readonly struct Section
        {
            public readonly Vector3 Center, Left, Right, Forward;
            public readonly float Opacity;

            public Section(Beatmap.TrailPose pose, float stride, float halfWidth, double until, double lead, Vector3? travel = null)
            {
                Center = pose.Position(stride);
                // d(position)/dt = speed * (sin heading, 0, cos heading). Its normal
                // also has a continuous limit at a stop, reversal or turn in place.
                double yaw = pose.Heading * Math.PI / 180;
                Forward = new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw));
                if (travel.HasValue && travel.Value.sqrMagnitude > 1e-10f) Forward = travel.Value.normalized;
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
            noteLead = noteApproachSeconds;
            lead = LeadSeconds(noteLead);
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

        public void Place(float floor, float eyeY, Rect? room)
        {
            // Changing the note height must not lift the corridor off the floor.
            root.transform.localPosition = Vector3.up * (floor + FloorLift - root.transform.parent.position.y);
            eyeHeight = eyeY - floor - FloorLift;
            material.SetFloat("_EyeHeight", eyeHeight);
            material.SetFloat("_WallHeight", eyeHeight + AboveEyes);
            material.SetFloat("_CornerRadius", room.HasValue ? RhythmRoomArea.CornerRadius : 0);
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
            wallArrows.Clear();
            indices.Clear();
            double step = (last - first) / Intervals;
            float distance = 0, leftDistance = 0, rightDistance = 0;
            double previousHeading = 0, previousUntil = 0, turnDegrees = 0;
            float turnOpacity = 0;
            bool turnComplete = false;
            int pivotDirection = 0;
            bool retracing = false;
            int cursor = 0;
            Section origin = default, previous = default;
            for (double beat = first; ;)
            {
                var pose = map.SampleTrail(beat, ref cursor, out double change);
                double until = map.BeatToSeconds(beat) - seconds;
                // A workshop player can walk sideways without turning.
                Vector3? travel = null;
                if (map.Sphere != null && cursor > 0 && cursor < map.Sphere.Keys.Count && beat >= 0)
                    travel = map.Sphere.Keys[cursor].Center - map.Sphere.Keys[cursor - 1].Center;
                else if (map.Sphere != null && cursor == map.Sphere.Keys.Count && vertices.Count > 0 && previousHeading == pose.Heading)
                    travel = previous.Forward;
                var current = new Section(pose, stride, halfWidth, until, lead, travel);
                bool pivot = false;
                if (vertices.Count == 0) origin = current;
                else
                {
                    Vector3 delta = current.Center - previous.Center;
                    bool walking = delta.sqrMagnitude > 1e-12f;
                    double yaw = pose.Heading - previousHeading;
                    bool turning = Math.Abs(yaw) > 1e-6;
                    pivot = turning && !walking;
                    // Use the first continuous change of heading, even during a step.
                    // A subsequent reversal must never cancel it or show opposing arrows.
                    if (!turnComplete)
                    {
                        if (turning && turnDegrees * yaw >= 0)
                        {
                            if (turnDegrees == 0)
                                turnOpacity = pivot ? RhythmNoteVisuals.Opacity(previousUntil, noteLead) : previous.Opacity;
                            turnDegrees += yaw;
                        }
                        else if (turnDegrees != 0) turnComplete = true;
                    }
                    // At a pivot the walls sweep back over the very same surface.
                    // Hide the return sweep until the music reaches it.
                    if (walking)
                    {
                        pivotDirection = 0;
                        retracing = false;
                    }
                    else if (turning)
                    {
                        if (pivotDirection == 0) pivotDirection = Math.Sign(yaw);
                        else if (pivotDirection != Math.Sign(yaw)) retracing = true;
                    }
                    if (walking || (turning && !retracing))
                    {
                        int row = vertices.Count - RowSize;
                        // The outer wall travels farther on curves. Each side has its
                        // own distance so its chevrons keep their shape during turns.
                        leftDistance += (current.Left - previous.Left).magnitude;
                        rightDistance += (current.Right - previous.Right).magnitude;
                        Connect(row, 0);
                        Connect(row, 6);
                        if (walking)
                        {
                            distance += delta.magnitude;
                            // On a tight bend the inner offset can run backwards.
                            // Keep the central arrows intact and skip just that outer strip.
                            if (Vector3.Dot(current.Left - previous.Left, delta) > 0) Connect(row, 2);
                            Connect(row, 3);
                            if (Vector3.Dot(current.Right - previous.Right, delta) > 0) Connect(row, 4);
                        }
                    }
                }
                AddRow(current, distance, leftDistance, rightDistance);
                // Keep the wall itself on the four-note clock. Only its directional
                // marks and the forward cue use the shorter lead at a stationary pivot.
                if (pivot)
                {
                    SetPivotArrows(vertices.Count - 2 * RowSize, previousUntil);
                    SetPivotArrows(vertices.Count - RowSize, until);
                }
                previousUntil = until;
                previousHeading = pose.Heading;
                if (beat >= last) break;
                previous = current;
                // A regular sample can fall just short of a change by roundoff.
                // Use one shared row there so both sides of a pivot get its arrow fade.
                double next = Math.Min(beat + step, last);
                if (change <= last && change - next <= 1e-9) next = change;
                beat = next > beat ? next : last;
            }

            turnOpacity *= Mathf.SmoothStep(0, 1, Mathf.Abs((float)turnDegrees) / 3f);
            if (turnOpacity > .00001f) AddTurn(origin, (float)turnDegrees, turnOpacity, seconds);
            root.SetActive(indices.Count != 0);
            if (indices.Count == 0) return;
            // In perspective the inner wall points back toward the centre. Let
            // the outer chevrons reinforce the direction of the overhead sign.
            material.SetVector("_WallData", new Vector4(leftDistance, rightDistance,
                turnDegrees < 0 ? 1 - turnOpacity : 1, turnDegrees > 0 ? 1 - turnOpacity : 1));
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, attributes);
            mesh.SetUVs(1, wallArrows);
            mesh.SetTriangles(indices, 0);
        }

        void SetPivotArrows(int row, double until)
        {
            var opacity = new Vector2(RhythmNoteVisuals.Opacity(until, noteLead), 0);
            wallArrows[row] = wallArrows[row + 1] = wallArrows[row + 6] = wallArrows[row + 7] = opacity;
        }

        // UV channels: lateral position, surface/height, distance and time fade.
        // Duplicate the floor seams so the shader can shade each surface separately.
        void AddRow(Section s, float distance, float leftDistance, float rightDistance)
        {
            Vector3 up = Vector3.up * (eyeHeight + AboveEyes);
            Add(s.Left + up, -1, 2, leftDistance, s.Opacity);
            Add(s.Left, -1, 1, leftDistance, s.Opacity);
            Add(s.Left, -1, 0, distance, s.Opacity);
            float inset = .18f / halfWidth;
            Add(Vector3.Lerp(s.Center, s.Left, inset), -inset, 0, distance, s.Opacity);
            Add(Vector3.Lerp(s.Center, s.Right, inset), inset, 0, distance, s.Opacity);
            Add(s.Right, 1, 0, distance, s.Opacity);
            Add(s.Right, 1, 1, rightDistance, s.Opacity);
            Add(s.Right + up, 1, 2, rightDistance, s.Opacity);
        }

        // Draw a curved sign along the next turn, above the note field. Angular
        // sizing keeps even the last few degrees of a turn legible at any reach.
        void AddTurn(Section origin, float degrees, float opacity, double seconds)
        {
            float radius = Mathf.Max(.82f, halfWidth);
            Vector3 side = Vector3.Cross(Vector3.up, origin.Forward) * Mathf.Sign(degrees);
            float length = Mathf.Clamp(Mathf.Abs(degrees) * Mathf.Deg2Rad, .61f, 1.55f);
            int segments = Mathf.CeilToInt(length / .05f);
            for (int i = 0; i <= segments; i++)
            {
                float angle = length * i / segments;
                Vector3 front = origin.Center + radius * (origin.Forward * Mathf.Cos(angle) + side * Mathf.Sin(angle));
                float wave = .9f + .1f * Mathf.Cos((float)seconds * 8 - angle * 12);
                float fade = opacity * wave * Mathf.SmoothStep(0, 1, (length - angle) / .105f);
                if (i != 0) Connect(vertices.Count - 2, 0, 2);
                Add(front + Vector3.up * (eyeHeight + radius * .12f), 0, -1, angle, fade);
                Add(front + Vector3.up * (eyeHeight + radius * .35f), 0, -2, angle, fade);
            }
        }

        void Add(Vector3 position, float side, float surface, float distance, float alpha)
        {
            vertices.Add(position);
            attributes.Add(new Vector4(side, surface, distance, alpha));
            wallArrows.Add(new Vector2(alpha, 0));
        }

        void Connect(int row, int offset, int rowSize = RowSize)
        {
            int a = row + offset, b = a + rowSize;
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
