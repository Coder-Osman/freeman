using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    internal sealed class HoldPath
    {
        readonly double[] times;
        readonly Vector3[] points;
        // Read-only samples for the ice mesh. Keep authored knots and nonuniform time steps.
        internal IReadOnlyList<Vector3> Points => points;
        internal IReadOnlyList<double> Times => times;
        public readonly double Length;
        public double Start => times[0];
        public double End => times[times.Length - 1];
        public bool Stationary => Length < .0001;

        public readonly HoldFlicks Flicks;

        public HoldPath(Beatmap map, Beatmap.Note note, float reach, float stride, float flickRadius)
        {
            var stamps = new List<double> { map.BeatToSeconds(note.Beat) };
            var positions = new List<Vector3> { map.WorldPosition(note, note.Beat, reach, stride) };
            for (int index = 1; index < note.Hold.Length; index++)
            {
                double from = stamps[stamps.Count - 1], to = map.BeatToSeconds(note.Hold[index].Beat);
                int steps = Math.Max(1, (int)Math.Ceiling((to - from) * 60));
                for (int step = 1; step <= steps; step++)
                {
                    double stamp = step == steps ? to : from + (to - from) * step / steps;
                    var point = map.WorldPosition(note, map.SecondsToBeat(stamp), reach, stride);
                    Length += Vector3.Distance(positions[positions.Count - 1], point);
                    stamps.Add(stamp);
                    positions.Add(point);
                }
            }
            points = positions.ToArray();
            times = stamps.ToArray();
            if (!Stationary) Flicks = new HoldFlicks(points, times, Length, flickRadius);
        }

        int Segment(double time)
        {
            int index = Array.BinarySearch(times, time);
            return Mathf.Clamp(index >= 0 ? index : ~index - 1, 0, times.Length - 2);
        }

        Vector3 Position(int index, double time) => Vector3.Lerp(points[index], points[index + 1],
            (float)((time - times[index]) / (times[index + 1] - times[index])));

        public bool NearStart(HandSample hand, float radius) =>
            hand.Tracked && (hand.Position - points[0]).sqrMagnitude <= radius * radius;

        public void Draw(LineRenderer line, double from, double to, Vector3 origin)
        {
            int first = Segment(from), last = Segment(to);
            line.positionCount = last - first + 2;
            line.SetPosition(0, Position(first, from) - origin);
            for (int index = first + 1; index <= last; index++) line.SetPosition(index - first, points[index] - origin);
            line.SetPosition(last - first + 1, Position(last, to) - origin);
        }
    }

    // Consumed counts points credited for scoring. firstLive tracks the point
    // after the last physical strike. Only that strike trims the ribbon.
    internal sealed class HoldFlicks
    {
        readonly Vector3[] centers, strikeAxes;
        readonly double[] times;
        readonly bool[] struck;
        readonly float radiusSquared, halfDepth;
        const float DepthEpsilon = 1e-6f; // Allow for rounding in the projection onto the strike direction.
        int firstLive;
        public int Count => centers.Length;
        public int Consumed { get; private set; }
        // One hand can cross several points per frame. Credit alone never sets these flags.
        internal bool LeftStruck { get; private set; }
        internal bool RightStruck { get; private set; }
        public bool Complete => Consumed == Count;
        public bool Cleared => firstLive == Count;
        // The first uncredited point is the last one reachable without a gap.
        int LastEligible => Math.Min(Consumed, Count - 1);
        // Cut between the last strike and the next center, keeping that next
        // point's ribbon even when it already counts toward the score.
        public double RibbonStart => firstLive == 0 ? times[0] : Cleared ? times[Count - 1]
            : (times[firstLive - 1] + times[firstLive]) * .5;
        internal Vector3 Center(int index) => centers[index];
        internal bool Struck(int index) => struck[index];

        public HoldFlicks(Vector3[] path, double[] stamps, double length, float radius)
        {
            radiusSquared = radius * radius;
            halfDepth = radius / 3f + DepthEpsilon;
            double spacing = radius / 6.0;
            int last = Math.Max(1, (int)Math.Ceiling(length / spacing - 1e-6));
            centers = new Vector3[last + 1];
            strikeAxes = new Vector3[last + 1];
            times = new double[last + 1];
            struck = new bool[last + 1];
            centers[0] = path[0];
            times[0] = stamps[0];
            // Measure along the sampled world curve, carrying the remainder
            // through every corner, tempo change and stationary interval.
            int next = 1;
            double distance = 0;
            // An implicit Flick points along the authored path in increasing
            // time. Use the sampled segment itself, not a chord across a corner.
            Vector3 tangent = default;
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 step = path[i] - path[i - 1];
                float segment = step.magnitude;
                if (segment == 0) continue;
                tangent = step / segment;
                if (distance == 0) strikeAxes[0] = tangent;
                while (next < last && next * spacing <= distance + segment)
                {
                    double t = (next * spacing - distance) / segment;
                    centers[next] = Vector3.Lerp(path[i - 1], path[i], (float)t);
                    strikeAxes[next] = tangent;
                    times[next] = stamps[i - 1] + (stamps[i] - stamps[i - 1]) * t;
                    next++;
                }
                distance += segment;
            }
            // A stationary tail retains the last nonzero travel direction.
            strikeAxes[last] = tangent;
            centers[last] = path[path.Length - 1];
            times[last] = stamps[stamps.Length - 1];
        }

        internal bool TryStrike(int index)
        {
            if (index < firstLive || index > LastEligible) return false;
            struck[index] = true;
            // Credit only the contiguous prefix, including the strike itself.
            // Already credited points use up their place in the group of three.
            Consumed = Math.Max(Consumed, Math.Min(index + 3, Count));
            firstLive = index + 1;
            return true;
        }

        public void Start(HandSample hand, double seconds, double lead, bool rightHand = false)
        {
            if (!TryStrike(0)) return;
            // A single frame may contain both the head and the rest of a stroke.
            Vector3 span = hand.Position - hand.Previous;
            if (Cleared || hand.DeltaSeconds <= 0 || hand.DeltaSeconds >= .1f || span.sqrMagnitude < 1e-12f) return;
            float t = Mathf.Clamp01(Vector3.Dot(centers[0] - hand.Previous, span) / span.sqrMagnitude);
            Vector3 point = hand.Previous + t * span;
            var from = new HandSample(true, point, point, 0);
            double begin = seconds - (1 - t) * hand.DeltaSeconds;
            if (rightHand) Touch(default, default, from, hand, begin, seconds, lead);
            else Touch(from, hand, default, default, begin, seconds, lead);
        }

        public void PlayUntil(double seconds)
        {
            while (!Cleared && times[firstLive] <= seconds) TryStrike(firstLive);
        }

        internal bool Contains(int index, Vector3 position)
        {
            Vector3 offset = position - centers[index];
            return offset.sqrMagnitude <= radiusSquared &&
                Mathf.Abs(Vector3.Dot(offset, strikeAxes[index])) <= halfDepth;
        }

        public bool Near(HandSample hand, double visibleUntil)
        {
            if (!hand.Tracked || firstLive == 0 || Complete) return false;
            // A credited point ahead of the last strike is still playable.
            for (int i = firstLive; i <= LastEligible && times[i] <= visibleUntil; i++)
                if (Contains(i, hand.Position)) return true;
            return false;
        }

        readonly struct Stroke
        {
            public readonly Vector3 Origin, Motion;
            public readonly float LengthSquared;
            public readonly bool Active;

            public Stroke(HandSample previous, HandSample hand, bool continuous)
            {
                Active = hand.Tracked && (!previous.Tracked ||
                    (hand.Position - previous.Position).sqrMagnitude >= 1e-12f);
                bool sweep = continuous && previous.Tracked && hand.DeltaSeconds > 0 && hand.DeltaSeconds < .1f;
                Origin = sweep ? previous.Position : hand.Position;
                Motion = hand.Position - Origin;
                LengthSquared = Motion.sqrMagnitude;
            }
        }

        // Local +Y is this Flick's strike direction. Clip the hand segment
        // to the two planes normal to that axis, then test the sphere.
        bool Contact(in Stroke stroke, int index, out float t, out float distanceSquared)
        {
            Vector3 delta = centers[index] - stroke.Origin;
            t = 1;
            distanceSquared = delta.sqrMagnitude;
            if (stroke.LengthSquared < 1e-12f) return Contains(index, stroke.Origin);

            float enter = 0, leave = 1;
            Vector3 axis = strikeAxes[index];
            float localY = Vector3.Dot(delta, axis);
            float dy = Vector3.Dot(stroke.Motion, axis);
            if (Mathf.Abs(dy) < 1e-8f)
            {
                if (Mathf.Abs(localY) > halfDepth) return false;
            }
            else
            {
                float a = (localY - halfDepth) / dy;
                float b = (localY + halfDepth) / dy;
                enter = Mathf.Max(0, Mathf.Min(a, b));
                leave = Mathf.Min(1, Mathf.Max(a, b));
                if (enter > leave) return false;
            }

            float closest = Vector3.Dot(delta, stroke.Motion) / stroke.LengthSquared;
            t = Mathf.Clamp(closest, enter, leave);
            distanceSquared = (delta - stroke.Motion * t).sqrMagnitude;
            return distanceSquared <= radiusSquared;
        }

        // Freeze each hand's reference before either hand unlocks more points.
        // A stroke that starts before the next point appears uses that first point.
        Vector3 FrameAxis(in Stroke stroke, double visibleUntil)
        {
            if (!stroke.Active) return default;
            int nearest = firstLive;
            float distance = (centers[nearest] - stroke.Origin).sqrMagnitude;
            for (int i = firstLive + 1; i <= LastEligible && times[i] <= visibleUntil; i++)
            {
                float candidate = (centers[i] - stroke.Origin).sqrMagnitude;
                if (candidate >= distance) continue;
                nearest = i;
                distance = candidate;
            }
            return strikeAxes[nearest];
        }

        (int Index, float At) Next(in Stroke stroke, Vector3 frameAxis, float after, double start, double end, double lead)
        {
            int best = -1;
            float earliest = float.PositiveInfinity, nearest = float.PositiveInfinity;
            if (stroke.Active)
            {
                for (int i = firstLive; i <= LastEligible && times[i] <= end + lead; i++)
                {
                    // Include 90 degrees, allowing for round-off in the unit tangents.
                    if (Vector3.Dot(frameAxis, strikeAxes[i]) < -1e-6f) continue;
                    if (!Contact(stroke, i, out float t, out float distance)) continue;
                    if (t <= after || t > earliest || times[i] > start + (end - start) * t + lead) continue;
                    if (t == earliest && distance >= nearest) continue;
                    best = i;
                    earliest = t;
                    nearest = distance;
                }
            }
            // Apply the resting-contact rule after choosing the nearest point.
            // Otherwise a small movement inside one point can skip it and strike
            // a farther point just because its clipped volume was entered this frame.
            if (best >= 0 && stroke.LengthSquared > 0)
            {
                Vector3 delta = centers[best] - stroke.Origin;
                if (Vector3.Dot(delta, stroke.Motion) > stroke.LengthSquared && Contains(best, stroke.Origin))
                    return (-1, float.PositiveInfinity);
            }
            return (best, earliest);
        }

        // Both hands share a time cursor. A point unlocked midway through the
        // frame cannot retroactively use the other hand's earlier contact.
        public bool? Touch(HandSample previousLeft, HandSample left, HandSample previousRight, HandSample right,
            double start, double end, double lead)
        {
            LeftStruck = RightStruck = false;
            if (firstLive == 0 || Cleared) return null;
            bool continuous = end > start && end - start < .1;
            var a = new Stroke(previousLeft, left, continuous);
            var b = new Stroke(previousRight, right, continuous);
            Vector3 leftAxis = FrameAxis(a, start + lead);
            Vector3 rightAxis = FrameAxis(b, start + lead);
            bool? scoringHand = null;
            float after = 0;
            while (!Cleared && after < 1)
            {
                var l = Next(a, leftAxis, after, start, end, lead);
                var r = Next(b, rightAxis, after, start, end, lead);
                if (l.Index < 0 && r.Index < 0) break;
                after = Mathf.Min(l.At, r.At);
                // Resolve simultaneous contacts against the same eligibility
                // snapshot, in path order, without unlocking another at this time.
                bool rightFirst = r.At < l.At || (r.At == l.At && r.Index < l.Index);
                int first = rightFirst ? r.Index : l.Index;
                int second = rightFirst ? l.Index : r.Index;
                Strike(first, rightFirst);
                if (l.At == r.At && second != first) Strike(second, !rightFirst);
            }
            return scoringHand;

            void Strike(int index, bool isRight)
            {
                bool active = !Complete;
                if (!TryStrike(index) || !active) return;
                scoringHand = isRight;
                if (isRight) RightStruck = true;
                else LeftStruck = true;
            }
        }
    }
}
