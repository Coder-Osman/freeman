using System.Collections.Generic;
using UnityEngine;
using Key = Freeman.WorkshopSphere.Key;

namespace Freeman
{
    // Fit only the current take. The result uses ordinary timed keys so the
    // editor, the movement guide and exported charts all replay the same path.
    internal static class WorkshopRoute
    {
        const float LineTolerance = .05f;

        // Test where the player should be at the sample's music time.
        // A stop or reversal needs a key even on a straight path.
        static IEnumerable<int> Simplify(IReadOnlyList<Key> points, float tolerance)
        {
            int last = points.Count - 1;
            var pending = new Stack<(int from, int to)>();
            pending.Push((0, last));
            while (pending.Count > 0)
            {
                var (from, to) = pending.Pop();
                var a = points[from];
                var b = points[to];
                int split = -1;
                float worst = tolerance * tolerance;
                for (int i = from + 1; i < to; i++)
                {
                    float t = (float)((points[i].Time - a.Time) / (b.Time - a.Time));
                    float error = (points[i].Center - Vector3.Lerp(a.Center, b.Center, t)).sqrMagnitude;
                    if (error <= worst) continue;
                    worst = error;
                    split = i;
                }
                if (split < 0) yield return from;
                else
                {
                    pending.Push((split, to));
                    pending.Push((from, split));
                }
            }
            yield return last;
        }

        internal static List<Key> Fit(WorkshopSphere raw, WorkshopSphere original)
        {
            // Find major changes before averaging. Never use samples from the
            // other side of a stop or corner to smooth the approach to it.
            var points = raw.Keys.ToArray();
            int from = 0;
            foreach (int to in Simplify(raw.Keys, 2 * LineTolerance))
            {
                for (int i = from + 1; i < to; i++)
                {
                    var p = points[i];
                    var center = Smooth(raw, p, points[from].Time, points[to].Time);
                    points[i] = new Key(p.Time, center, p.Heading);
                }
                from = to;
            }
            var result = new WorkshopSphere(raw.Height, raw.Radius);
            foreach (int i in Simplify(points, LineTolerance))
            {
                var p = points[i];
                int index = original.Find(p.Time);
                result.Keys.Add(new Key(p.Time, p.Center, p.Heading,
                    index < 0 || original.Keys[index].PositionOnly));
            }

            // Restore independent rotation keys on the fitted route. A turn
            // must not reintroduce a head bob as a positional waypoint.
            for (int i = 0; i < original.Keys.Count; i++)
            {
                var key = original.Keys[i];
                if (key.PositionOnly || key.Time <= points[0].Time || key.Time >= points[points.Length - 1].Time) continue;
                bool incoming = i > 0 && key.Heading != original.Keys[i - 1].Heading;
                bool outgoing = i + 1 < original.Keys.Count && key.Heading != original.Keys[i + 1].Heading;
                if ((!incoming && !outgoing) || result.Find(key.Time) >= 0) continue;
                // Check the key budget for the complete take in Finish().
                var turn = new Key(key.Time, result.At(key.Time).Center, key.Heading);
                result.Keys.Insert(result.After(key.Time), turn);
            }
            return result.Keys;
        }

        static Vector3 Smooth(WorkshopSphere raw, Key sample, double start, double end)
        {
            // A symmetric time window has no phase delay, even at uneven frame
            // rates. Shrink it near the endpoints and protect sharp corners.
            double half = System.Math.Min(.4, System.Math.Min(sample.Time - start, end - sample.Time));
            Vector3 sum = sample.Center;
            for (int i = 1; i <= 4; i++)
            {
                double dt = i * half / 4;
                sum += raw.At(sample.Time - dt).Center + raw.At(sample.Time + dt).Center;
            }
            var mean = sum / 9;
            mean.y = raw.Height;
            return mean;
        }
    }
}
