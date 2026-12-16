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
        const float FloorLift = .012f;
        const int RowSize = 4;
        readonly GuideMarkers markers;
        readonly Vector4[] targets = new Vector4[32]; // Matches _Targets in MovementCorridor.shader
        int headCount, ribbonCount;
        static readonly int Targets = Shader.PropertyToID("_Targets");
        static readonly int TargetCount = Shader.PropertyToID("_TargetCount");
        float eyeHeight;
        readonly Beatmap map;
        readonly float stride, halfWidth, reach;
        readonly double lead, noteLead;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> vertices = new List<Vector3>(RowSize * 128);
        readonly List<Vector4> attributes = new List<Vector4>(RowSize * 128);
        readonly List<int> indices = new List<int>(30 * 128);

        internal static float HalfWidth(float reach) => 1.2f * reach;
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
            this.reach = reach;
            halfWidth = HalfWidth(reach);
            markers = new GuideMarkers(map, stride, reach);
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
            material.SetFloat("_CornerRadius", room.HasValue ? RhythmRoomArea.CornerRadius : 0);
            material.SetVector("_ClipRect", room is Rect r
                ? new Vector4(r.xMin, r.yMin, r.xMax, r.yMax)
                : new Vector4(-10000, -10000, 10000, 10000));
        }

        public void BeginFrame() => headCount = ribbonCount = 0;

        public void ProtectHead(Vector3 position, float radius, bool flick, RhythmNoteVisuals.Frame frame)
        {
            if (!frame.Visible || frame.Alpha <= .01f) return;
            // Include the shrinking contour as it brightens. A flick's two
            // rear corners extend sqrt(1 + 1.4^2) radii from the centre.
            float extent = flick ? 2.1f : 1.5f;
            if (frame.ApproachVisible)
            {
                float outline = frame.ApproachScale * (flick ? 1.73f : 1) + .16f;
                extent = Mathf.Max(extent, outline * Mathf.SmoothStep(0, 1, frame.Alpha));
            }
            Protect(position, radius * extent);
        }

        // Keep note centres clear even when the viewer moves away from the
        // authored position. Store in world space for per-eye projection.
        public void Protect(Vector3 position, float radius)
        {
            if (headCount >= targets.Length)
            {
                // On extremely dense custom charts, hide the guide for this
                // frame instead of drawing through unprotected note heads.
                headCount = targets.Length + 1;
                return;
            }
            Vector3 p = root.transform.parent.TransformPoint(position);
            targets[headCount++] = new Vector4(p.x, p.y, p.z, radius);
            ribbonCount = Mathf.Min(ribbonCount, targets.Length - headCount);
        }

        // Sample the visible, already trimmed ribbon. Fill from the end so
        // long holds never displace note heads and cursors.
        public void ProtectRibbon(LineRenderer line, Vector3 origin, float radius)
        {
            Vector3 previous = default;
            for (int i = 0; i < line.positionCount && headCount + ribbonCount < targets.Length; i++)
            {
                Vector3 point = line.GetPosition(i);
                if (i > 0 && (previous - point).sqrMagnitude < radius * radius) continue;
                previous = point;
                Vector3 p = root.transform.parent.TransformPoint(origin + point);
                targets[targets.Length - ++ribbonCount] = new Vector4(p.x, p.y, p.z, radius);
            }
        }

        public void Render(double seconds, SessionState state, bool unbounded)
        {
            double first = map.SecondsToBeat(seconds);
            double last = Math.Min(map.EndBeat, map.SecondsToBeat(seconds + lead));
            if (!Visible(state, unbounded) || first >= last || headCount > targets.Length)
            {
                root.SetActive(false);
                return;
            }

            vertices.Clear();
            attributes.Clear();
            indices.Clear();
            double step = (last - first) / Intervals;
            float distance = 0;
            double previousHeading = 0, previousUntil = 0, turnDegrees = 0;
            float turnOpacity = 0;
            bool turnComplete = false;
            double turnEnd = double.PositiveInfinity;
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
                if (vertices.Count == 0) origin = current;
                else
                {
                    Vector3 delta = current.Center - previous.Center;
                    bool walking = delta.sqrMagnitude > 1e-12f;
                    double yaw = pose.Heading - previousHeading;
                    bool turning = Math.Abs(yaw) > 1e-6;
                    bool pivot = turning && !walking;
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
                        else if (turnDegrees != 0)
                        {
                            turnComplete = true;
                            turnEnd = seconds + previousUntil;
                        }
                    }
                    if (walking)
                    {
                        int row = vertices.Count - RowSize;
                        distance += delta.magnitude;
                        // On a tight bend only the outside strip advances.
                        if (Vector3.Dot(current.Left - previous.Left, delta) > 0) Connect(row, 0);
                        Connect(row, 1);
                        if (Vector3.Dot(current.Right - previous.Right, delta) > 0) Connect(row, 2);
                    }
                }
                AddRow(current, distance);
                previousUntil = until;
                previousHeading = pose.Heading;
                if (beat >= last) break;
                previous = current;
                // A regular sample can fall just short of a change by roundoff.
                double next = Math.Min(beat + step, last);
                if (change <= last && change - next <= 1e-9) next = change;
                beat = next > beat ? next : last;
            }

            AddMarkers(seconds, turnEnd);
            turnOpacity *= Mathf.SmoothStep(0, 1, Mathf.Abs((float)turnDegrees) / 3f);
            if (turnOpacity > .00001f) AddTurn(origin, (float)turnDegrees, turnOpacity, seconds);
            root.SetActive(indices.Count != 0);
            mesh.Clear();
            if (indices.Count == 0) return;
            if (ribbonCount > 0) Array.Copy(targets, targets.Length - ribbonCount, targets, headCount, ribbonCount);
            material.SetInt(TargetCount, headCount + ribbonCount);
            if (headCount + ribbonCount > 0) material.SetVectorArray(Targets, targets);
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, attributes);
            mesh.SetTriangles(indices, 0);
        }

        // UV.y distinguishes floor (0), side chevrons (positive) and the
        // upcoming turn (negative). No continuous surfaces at eye level.
        void AddRow(Section s, float distance)
        {
            Add(s.Left, -1, 0, distance, s.Opacity);
            float inset = Mathf.Min(.18f / halfWidth, .8f);
            Add(Vector3.Lerp(s.Center, s.Left, inset), -inset, 0, distance, s.Opacity);
            Add(Vector3.Lerp(s.Center, s.Right, inset), inset, 0, distance, s.Opacity);
            Add(s.Right, 1, 0, distance, s.Opacity);
        }

        void AddMarkers(double seconds, double turnEnd)
        {
            // Only emit quads for marks currently in view of the song clock.
            int first = markers.FirstAfter(seconds + .25 * noteLead);
            for (int i = first; i < markers.Marks.Count && i < first + 128; i++)
            {
                var mark = markers.Marks[i];
                double until = mark.Seconds - seconds;
                if (until >= 2 * noteLead) break;
                bool pivot = mark.Pivot != 0;
                if (pivot && mark.Seconds >= turnEnd - 1e-6) continue;
                float fade = GuideMarkers.Fade(until, noteLead, pivot);
                if (fade <= 0) continue;

                // Ease each stroke forward as it appears. Limit travel to
                // keep adjacent marks in order on fast and accelerating turns.
                double age = (pivot ? noteLead : 2 * noteLead) - until;
                float slide = Mathf.Min(.24f * reach, .18f * mark.Speed) * (float)Math.Exp(-6 * age);
                Vector3 basePoint = mark.Position + Vector3.up * eyeHeight + mark.Forward * (.3f * reach - slide);
                Vector3 up = Vector3.up * (.24f * reach);
                Vector3 back = basePoint - mark.Forward * (.04f * reach);
                Vector3 front = basePoint + mark.Forward * (.14f * reach);
                Connect(vertices.Count, 0, 2);
                Add(back - up, mark.Side, .76f, -.04f, fade);
                Add(back + up, mark.Side, 1.24f, -.04f, fade);
                Add(front - up, mark.Side, .76f, .14f, fade);
                Add(front + up, mark.Side, 1.24f, .14f, fade);
            }
        }

        // Draw a curved sign along the next turn, above the note field. Angular
        // sizing keeps even the last few degrees of a turn legible at any reach.
        void AddTurn(Section origin, float degrees, float opacity, double seconds)
        {
            float radius = Mathf.Max(.82f, halfWidth);
            Vector3 side = Vector3.Cross(Vector3.up, origin.Forward) * Mathf.Sign(degrees);
            const float length = .61f;
            int segments = Mathf.CeilToInt(length / .05f);
            for (int i = 0; i <= segments; i++)
            {
                float angle = length * i / segments;
                // Leave the central field for the approaching notes.
                float azimuth = angle + .365f;
                Vector3 front = origin.Center + radius * (origin.Forward * Mathf.Cos(azimuth) + side * Mathf.Sin(azimuth));
                float wave = .9f + .1f * Mathf.Cos((float)seconds * 8 - angle * 12);
                float fade = opacity * wave * Mathf.SmoothStep(0, 1, (length - angle) / .105f);
                if (i != 0) Connect(vertices.Count - 2, 0, 2);
                Add(front + Vector3.up * (eyeHeight + radius * .05f), 0, -1, angle, fade);
                Add(front + Vector3.up * (eyeHeight + radius * .28f), 0, -2, angle, fade);
            }
        }

        void Add(Vector3 position, float side, float surface, float distance, float alpha)
        {
            vertices.Add(position);
            attributes.Add(new Vector4(side, surface, distance, alpha));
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
