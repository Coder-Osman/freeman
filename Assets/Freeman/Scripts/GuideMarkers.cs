using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // Match fnHoj/freeman source/beatmap.ts in chart units. Walking distance,
    // turn radius and arrow geometry must all use the same scale.
    internal sealed class GuideMarkers
    {
        const double Radius = 1.2, Spacing = .25;
        internal readonly float Unit;
        internal readonly struct Mark
        {
            public readonly double Seconds;
            public readonly Vector3 Position, Forward;
            public readonly float Speed; // Grid units per beat, including rotation of this edge.
            public readonly int Side;

            public Mark(double seconds, Vector3 position, Vector3 forward, float speed, int side)
            {
                Seconds = seconds; Position = position; Forward = forward;
                Speed = speed; Side = side;
            }
        }

        readonly List<Mark> marks = new List<Mark>();
        internal IReadOnlyList<Mark> Marks => marks;

        public GuideMarkers(Beatmap map, float stride, float reach)
        {
            // A workshop trail already uses metres. With a zero walking step,
            // only rotation remains and still needs a nonzero visual radius.
            Unit = map.Sphere != null ? map.Sphere.Radius : stride > 0 ? stride : reach;
            if (Unit <= 0) return;
            for (int side = -1; side <= 1; side += 2)
            {
                double distance = 0;
                if (map.Sphere != null)
                {
                    var keys = map.Sphere.Keys;
                    for (int i = 1; i < keys.Count; i++)
                    {
                        double start = Math.Max(0, keys[i - 1].Time - map.AudioStart);
                        double end = Math.Min(map.EndBeat, keys[i].Time - map.AudioStart);
                        if (end <= start) continue;
                        var delta = map.TrailPosition(end, 1) - map.TrailPosition(start, 1);
                        double speed = delta.magnitude / Unit / (end - start);
                        // Authors can walk sideways independently of their yaw.
                        // Use the line of travel, or the keyed facing during a pivot.
                        double turn = speed > 0 ? 0 : (map.TrailAt(end).Heading - map.TrailAt(start).Heading) / (end - start);
                        Span(start, end - start, speed, speed, turn, null, delta.normalized);
                    }
                }
                else foreach (var segment in map.Trail)
                {
                    if (!double.IsFinite(segment.Duration)) break;
                    double v0 = stride > 0 ? segment.Velocity : 0;
                    double v1 = stride > 0 ? segment.Velocity + segment.Acceleration * segment.Duration : 0;
                    Span(segment.Start, segment.Duration, v0, v1, segment.Turn, segment, default);
                }

                void Span(double start, double duration, double v0, double v1, double turn,
                    Beatmap.TrailSegment segment, Vector3 travel)
                {
                    double edge = side * (turn * Math.PI / 180) * Radius;
                    double from = v0 - edge, to = v1 - edge;
                    if (from < 0 && to < 0) return;

                    // Integrate the advancing portion of each edge separately.
                    // Carry its fractional spacing across stops and segment boundaries.
                    double end = distance + duration * (from + to) / 2;
                    if (from < 0)
                    {
                        distance = 0;
                        end = to * to * duration / (2 * (to - from));
                    }
                    else if (to < 0) end = distance + from * from * duration / (2 * (from - to));
                    if (!double.IsFinite(end) || end - distance > 16384 * Spacing) return;
                    for (double x = Math.Ceiling(distance / Spacing) * Spacing; x < end && marks.Count < 65536; x += Spacing)
                    {
                        double length = x - distance;
                        double dt = from == to ? length / from : duration / (to - from) *
                            (Math.Sqrt(Math.Max(0, from * from + 2 * length * (to - from) / duration)) - from);
                        double beat = start + dt;
                        var pose = segment != null ? segment.At(beat) : map.TrailAt(beat);
                        double yaw = pose.Heading * Math.PI / 180;
                        var forward = travel != Vector3.zero ? travel : new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw));
                        var offset = Vector3.Cross(Vector3.up, forward) * (float)(side * Radius * Unit);
                        var center = pose.Position(segment != null ? stride : 1);
                        // The web renderer weights the start speed by elapsed time for the slide.
                        double speed = (from * dt + to * (duration - dt)) / duration;
                        marks.Add(new Mark(map.BeatToSeconds(beat), center + offset, forward, (float)speed, side));
                    }
                    distance = to < 0 ? 0 : end;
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

        internal static double LeadSeconds(double noteLead) => 2 * noteLead;

        internal static float Fade(double until, double noteLead)
        {
            if (noteLead <= 0) return 0;
            double d = until / noteLead;
            return Mathf.Clamp01((float)Math.Min(2 - d, 4 * d - 1));
        }
    }
}
