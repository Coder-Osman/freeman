using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // The two edges cover different distances in a bend. Anchor each mark to
    // the song once, so looking around, seeking or changing frame rate cannot
    // slide the pattern along the route.
    internal sealed class GuideMarkers
    {
        internal readonly struct Mark
        {
            public readonly double Seconds;
            public readonly Vector3 Position, Forward;
            public readonly float Speed;
            public readonly int Side, Pivot;

            public Mark(double seconds, Vector3 position, Vector3 forward, float speed, int side, int pivot)
            {
                Seconds = seconds; Position = position; Forward = forward;
                Speed = speed; Side = side; Pivot = pivot;
            }
        }

        readonly List<Mark> marks = new List<Mark>();
        internal IReadOnlyList<Mark> Marks => marks;

        public GuideMarkers(Beatmap map, float stride, float reach)
        {
            double spacing = .25 * reach;
            if (spacing <= 0) return;
            float radius = MovementCorridor.HalfWidth(reach);
            for (int side = -1; side <= 1; side += 2)
            {
                double remaining = 0;
                if (map.Sphere != null)
                {
                    // Workshop translations may be sideways relative to the keyed yaw.
                    var keys = map.Sphere.Keys;
                    for (int i = 1; i < keys.Count; i++)
                    {
                        double start = Math.Max(0, keys[i - 1].Time - map.AudioStart);
                        double end = Math.Min(map.EndBeat, keys[i].Time - map.AudioStart);
                        if (end <= start) continue;
                        var delta = map.TrailPosition(end, stride) - map.TrailPosition(start, stride);
                        double speed = delta.magnitude / (end - start);
                        double turn = speed > 0 ? 0 : (map.TrailAt(end).Heading - map.TrailAt(start).Heading) / (end - start);
                        Span(start, end, speed, 0, turn, delta.normalized);
                    }
                }
                else foreach (var segment in map.Trail)
                {
                    double start = Math.Max(segment.Start, Math.Min(0, map.StartBeat));
                    double end = Math.Min(segment.Start + segment.Duration, map.EndBeat);
                    if (end <= start) continue;
                    double a = segment.Acceleration * stride;
                    double v = segment.Velocity * stride + (start - segment.Start) * a;
                    if (v * (v + a * (end - start)) < 0)
                    {
                        double reversal = start - v / a;
                        Span(start, reversal, v, a, segment.Turn, default);
                        start = reversal; v = 0; remaining = 0;
                    }
                    Span(start, end, v, a, segment.Turn, default);
                }

                void Span(double start, double end, double v, double a, double turn, Vector3 travel)
                {
                    // Signed speed at the offset edge is v - omega * offset.
                    // Integrate only the part travelling forwards, even when
                    // acceleration makes the inside edge reverse mid-segment.
                    double duration = end - start;
                    int sign = v + a * duration * .5 < 0 ? -1 : 1;
                    int pivot = v == 0 && a == 0 ? Math.Sign(turn) : 0;
                    double initial = sign * (v - side * radius * turn * Math.PI / 180);
                    a *= sign;
                    double final = initial + a * duration;
                    if (initial < 0) remaining = 0;
                    if (initial <= 0 && final <= 0) return;
                    if (initial < 0) { start -= initial / a; initial = 0; }
                    if (final < 0) { end -= final / a; final = 0; }
                    double length = (initial + final) * .5 * (end - start);
                    // Imported keys can span arbitrarily large distances. Never
                    // allocate an unbounded number of marks for an invalid jump.
                    if (!(length > 0) || length > 16384 * spacing) return;
                    while (remaining < length && marks.Count < 65536)
                    {
                        double speed = Math.Sqrt(Math.Max(0, initial * initial + 2 * a * remaining));
                        double beat = start + (remaining == 0 ? 0 : 2 * remaining / (initial + speed));
                        var pose = map.TrailAt(beat);
                        var section = new MovementCorridor.Section(pose, stride, radius, 0, 1, travel);
                        marks.Add(new Mark(map.BeatToSeconds(beat), side < 0 ? section.Left : section.Right,
                            sign * section.Forward, (float)(speed * map.Bpm / 60), side, pivot));
                        remaining += spacing;
                    }
                    remaining = Math.Max(0, remaining - length);
                }
            }
            marks.Sort((a, b) => a.Seconds.CompareTo(b.Seconds));
        }

        internal int FirstAfter(double seconds)
        {
            int lo = 0, hi = marks.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (marks[mid].Seconds <= seconds) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        internal static float Fade(double until, double noteLead, bool pivot)
        {
            if (noteLead <= 0) return 0;
            double d = until / noteLead;
            double entry = pivot ? 2 * (1 - d) : 2 - d;
            return Mathf.Clamp01((float)Math.Min(entry, 4 * d - 1));
        }
    }
}
