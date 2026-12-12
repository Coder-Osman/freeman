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

        public HoldPath(Beatmap map, Beatmap.Note note, float reach, float stride)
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
        }

        int Segment(double time)
        {
            int index = Array.BinarySearch(times, time);
            return Mathf.Clamp(index >= 0 ? index : ~index - 1, 0, times.Length - 2);
        }

        Vector3 Position(int index, double time) => Vector3.Lerp(points[index], points[index + 1],
            (float)((time - times[index]) / (times[index + 1] - times[index])));

        public bool Near(HandSample hand, double from, double to, float radius)
        {
            if (!hand.Tracked) return false;
            for (int index = Segment(from); index < times.Length - 1 && times[index] <= to; index++)
                if (RhythmJudge.DistanceToSegment(hand.Position, Position(index, from), Position(index, to)) <= radius) return true;
            return false;
        }

        public void Draw(LineRenderer line, double from, double to, Vector3 origin)
        {
            int first = Segment(from), last = Segment(to);
            line.positionCount = last - first + 2;
            line.SetPosition(0, Position(first, from) - origin);
            for (int index = first + 1; index <= last; index++) line.SetPosition(index - first, points[index] - origin);
            line.SetPosition(last - first + 1, Position(last, to) - origin);
        }

        public readonly struct Sweep
        {
            readonly Vector3 start, motion;
            readonly bool valid;
            public Sweep(HandSample previous, HandSample current)
            {
                start = previous.Position;
                motion = current.Position - start;
                valid = previous.Tracked && current.Tracked && current.DeltaSeconds > 0 && current.DeltaSeconds < .1f;
            }

            public bool Intersect(Vector3 origin, Vector3 edge, double stamp, double duration, double lastTime,
                double elapsed, double approach, float radius, double after, out double from, out double to, out double used)
            {
                from = to = used = 0;
                float squared = edge.sqrMagnitude;
                if (!valid || squared < 1e-14f) return false;
                Vector3 offset = start - origin;
                double initial = Vector3.Dot(offset, edge) / squared, advance = Vector3.Dot(motion, edge) / squared;
                if (advance <= 1e-9) return false;
                double lo = Math.Max(after, -initial / advance), hi = Math.Min(1, (1 - initial) / advance);
                if (hi <= lo) return false;
                var lateral = offset - edge * (float)initial;
                var drift = motion - edge * (float)advance;
                double aa = drift.sqrMagnitude, bb = Vector3.Dot(lateral, drift), cc = lateral.sqrMagnitude - radius * radius;
                if (aa < 1e-14) { if (cc > 0) return false; }
                else
                {
                    double determinant = bb * bb - aa * cc;
                    if (determinant < 0) return false;
                    double root = Math.Sqrt(determinant);
                    lo = Math.Max(lo, (-bb - root) / aa);
                    hi = Math.Min(hi, (-bb + root) / aa);
                }
                double lag = stamp + initial * duration - lastTime - approach;
                double rate = advance * duration - elapsed;
                if (rate > 1e-10) hi = Math.Min(hi, -lag / rate);
                else if (rate < -1e-10) lo = Math.Max(lo, -lag / rate);
                else if (lag > 1e-9) return false;
                if (hi <= lo) return false;
                from = Math.Max(0, initial + advance * lo);
                to = Math.Min(1, initial + advance * hi);
                used = hi;
                return to > from;
            }
        }

        public double TraceHands(double frontier, Sweep left, Sweep right, double previous, double now, double approach,
            float radius, ref bool rightHand)
        {
            double leftUsed = 0, rightUsed = 0;
            for (int index = Segment(frontier); index < points.Length - 1 && times[index] < now + approach; index++)
            {
                double stamp = times[index], duration = times[index + 1] - stamp;
                Vector3 edge = points[index + 1] - points[index];
                if (edge.sqrMagnitude < 1e-14f)
                {
                    frontier = Math.Min(times[index + 1], now + approach);
                    continue;
                }
                bool leftHit = left.Intersect(points[index], edge, stamp, duration, previous, now - previous, approach,
                    radius, leftUsed, out double leftFrom, out double leftTo, out double leftEnd);
                bool rightHit = right.Intersect(points[index], edge, stamp, duration, previous, now - previous, approach,
                    radius, rightUsed, out double rightFrom, out double rightTo, out double rightEnd);
                if (!leftHit && !rightHit) break;
                bool? lastContributor = null;
                if (leftHit && rightHit && rightFrom < leftFrom)
                {
                    Add(rightFrom, rightTo, true);
                    Add(leftFrom, leftTo, false);
                }
                else
                {
                    if (leftHit) Add(leftFrom, leftTo, false);
                    if (rightHit) Add(rightFrom, rightTo, true);
                }
                if (leftHit) leftUsed = leftEnd;
                if (rightHit) rightUsed = rightEnd;
                rightHand = lastContributor ?? rightHand;
                if (frontier < times[index + 1]) break;

                void Add(double from, double to, bool rightContributor)
                {
                    double cursor = (frontier - stamp) / duration;
                    double fractionEpsilon = Math.Min(.05, .0001 / edge.magnitude);
                    if (from > cursor + fractionEpsilon || to <= cursor) return;
                    frontier = to >= 1 - fractionEpsilon && times[index + 1] <= now + approach
                        ? times[index + 1] : stamp + to * duration;
                    lastContributor = rightContributor;
                }
            }
            return frontier;
        }
    }
}
