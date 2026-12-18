using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    internal sealed class HoldPath
    {
        readonly double[] times;
        readonly Vector3[] points;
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
        readonly Vector3[] centers;
        readonly double[] times;
        readonly bool[] struck;
        readonly float radiusSquared;
        int firstLive;
        public int Count => centers.Length;
        public int Consumed { get; private set; }
        public bool Complete => Consumed == Count;
        public bool Cleared => firstLive == Count;
        // Keep a short cap visible when the final point has not been struck.
        public double RibbonStart => Cleared ? times[Count - 1] : firstLive == Count - 1
            ? (times[Count - 2] + times[Count - 1]) * .5 : times[firstLive];
        internal Vector3 Center(int index) => centers[index];
        internal bool Struck(int index) => struck[index];

        public HoldFlicks(Vector3[] path, double[] stamps, double length, float radius)
        {
            radiusSquared = radius * radius;
            double spacing = radius / 6.0;
            int last = Math.Max(1, (int)Math.Ceiling(length / spacing - 1e-6));
            centers = new Vector3[last + 1];
            times = new double[last + 1];
            struck = new bool[last + 1];
            centers[0] = path[0];
            times[0] = stamps[0];
            // Measure along the sampled world curve, carrying the remainder
            // through every corner, tempo change and stationary interval.
            int next = 1;
            double distance = 0;
            for (int i = 1; i < path.Length && next < last; i++)
            {
                double segment = Vector3.Distance(path[i - 1], path[i]);
                if (segment == 0) continue;
                while (next < last && next * spacing <= distance + segment)
                {
                    double t = (next * spacing - distance) / segment;
                    centers[next] = Vector3.Lerp(path[i - 1], path[i], (float)t);
                    times[next] = stamps[i - 1] + (stamps[i] - stamps[i - 1]) * t;
                    next++;
                }
                distance += segment;
            }
            centers[last] = path[path.Length - 1];
            times[last] = stamps[stamps.Length - 1];
        }

        internal bool TryStrike(int index)
        {
            if (index < firstLive || index > Consumed || index >= Count) return false;
            struck[index] = true;
            Consumed = Math.Min(Count, Math.Max(Consumed, index + 3));
            firstLive = index + 1;
            return true;
        }

        public void Start(HandSample hand, double seconds, double lead)
        {
            if (!TryStrike(0)) return;
            // A single frame may contain both the head and the rest of a stroke.
            Vector3 span = hand.Position - hand.Previous;
            if (Cleared || hand.DeltaSeconds <= 0 || hand.DeltaSeconds >= .1f || span.sqrMagnitude < 1e-12f) return;
            float t = Mathf.Clamp01(Vector3.Dot(centers[0] - hand.Previous, span) / span.sqrMagnitude);
            Vector3 point = hand.Previous + t * span;
            Touch(new HandSample(true, point, point, 0), hand, seconds - (1 - t) * hand.DeltaSeconds, seconds, lead);
        }

        public void PlayUntil(double seconds)
        {
            while (!Cleared && times[firstLive] <= seconds) TryStrike(firstLive);
        }

        // Resolve closest approaches in travel order so a fast stroke can
        // cross several balls, but a single resting contact cannot cascade.
        public bool Touch(HandSample previous, HandSample hand, double start, double end, double lead)
        {
            if (!hand.Tracked || firstLive == 0 || Cleared) return false;
            bool sweep = previous.Tracked && hand.DeltaSeconds > 0 && hand.DeltaSeconds < .1f &&
                end > start && end - start < .1;
            Vector3 origin = sweep ? previous.Position : hand.Position;
            Vector3 motion = hand.Position - origin;
            float squared = motion.sqrMagnitude;
            if (previous.Tracked && (hand.Position - previous.Position).sqrMagnitude < 1e-12f) return false;

            int before = Consumed;
            float after = 0;
            while (!Cleared && after < 1)
            {
                int best = -1;
                float earliest = 1, nearest = float.PositiveInfinity;
                for (int i = firstLive; i < Count && i <= Consumed && times[i] <= end + lead; i++)
                {
                    Vector3 delta = centers[i] - origin;
                    float t = squared > 1e-12f ? Vector3.Dot(delta, motion) / squared : 1;
                    if (t > 1)
                    {
                        // Contact at the leading edge of a sphere. Already
                        // inside it? Wait for the center crossing, not jitter.
                        if (delta.sqrMagnitude <= radiusSquared) continue;
                        t = 1;
                    }
                    if (t <= after || t > earliest || times[i] > start + (end - start) * t + lead) continue;
                    float distance = (delta - motion * t).sqrMagnitude;
                    if (distance > radiusSquared || (t == earliest && distance >= nearest)) continue;
                    best = i;
                    earliest = t;
                    nearest = distance;
                }
                if (best < 0) break;
                TryStrike(best);
                after = earliest;
            }
            // Only new credit can transfer the scoring hand. Tail-only strikes
            // still advance firstLive after the Perfect has been earned.
            return Consumed > before;
        }

        public bool Near(HandSample hand) => hand.Tracked && !Complete &&
            (hand.Position - centers[Consumed]).sqrMagnitude <= radiusSquared;
    }
}
