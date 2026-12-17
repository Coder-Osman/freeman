using System.Collections.Generic;
using UnityEngine;
using static Freeman.WorkshopProject;
using Key = Freeman.WorkshopSphere.Key;

namespace Freeman
{
    // A take replaces the portion of the centre track actually played at 1x.
    // Keep authored heading keys separate from where the author happens to look.
    internal sealed class WorkshopFollow
    {
        internal const float Tolerance = .20f;
        internal const double HoldSeconds = .30;
        const float MaxError = .015f;
        readonly WorkshopSphere track;
        readonly Vector3 offset;
        readonly List<Key> samples = new List<Key>();
        readonly WorkshopSphere original;
        int anchor;
        Key last;
        internal double LastTime => last.Time;
        internal bool Recorded { get; private set; }

        internal static bool Centered(Vector3 eye, Vector3 center)
        {
            eye.y = center.y;
            return (eye - center).sqrMagnitude <= Tolerance * Tolerance;
        }

        internal WorkshopFollow(WorkshopSphere sphere, double time, Vector3 eye)
        {
            track = sphere;
            original = new WorkshopSphere(sphere.Height, sphere.Radius);
            original.Keys.AddRange(sphere.Keys);
            var start = sphere.At(time);
            offset = start.Center - eye;
            last = new Key(time, start.Center, start.Heading);
        }

        // Sample the pre-existing heading curve without feeding new positions back into it.
        internal bool Record(double time, Vector3 eye, out string error)
        {
            error = null;
            double elapsed = time - last.Time;
            if (elapsed <= MinimumGap) return true;
            var center = eye + offset;
            center.y = track.Height;
            if (!float.IsFinite(center.x) || !float.IsFinite(center.z) || elapsed > .35 ||
                Vector3.Distance(center, last.Center) > .08 + elapsed * 4)
            {
                error = "追踪中断，已停止跟随";
                return false;
            }

            float heading = original.At(time).Heading;
            bool keep = Recorded && NeedsKey(time, center, heading);
            int existing = Recorded ? -1 : track.Find(last.Time);
            if (existing >= 0 && time - track.Keys[existing].Time <= MinimumGap) return true;

            // The most recent endpoint stays provisional until the next sample.
            // Free the overwritten range before inserting, even on a full track.
            int at = Recorded ? anchor + (keep ? 2 : 1)
                : existing >= 0 ? existing + 1 : track.After(last.Time);
            int after = track.After(time + MinimumGap);
            bool insertStart = !Recorded && existing < 0;
            int count = at + (insertStart ? 2 : 1) + track.Keys.Count - after;
            if (count > WorkshopSphere.MaxKeys)
            {
                error = "球心关键帧已达上限，已停止跟随";
                return false;
            }

            track.Keys.RemoveRange(at, after - at);
            if (insertStart) track.Keys.Insert(at++, last);
            if (keep) samples.Clear();
            Recorded = true;
            anchor = at - 1;
            last = new Key(time, center, heading);
            track.Keys.Insert(at, last);
            samples.Add(last);
            return true;
        }

        // Check all intermediate samples against time-linear interpolation.
        // Straight walks require few keys, while stops and turns keep their timing.
        bool NeedsKey(double time, Vector3 center, float heading)
        {
            Key a = track.Keys[anchor];
            if (time - a.Time >= 1) return true;
            foreach (var point in samples)
            {
                float u = (float)((point.Time - a.Time) / (time - a.Time));
                if (Mathf.Abs(Mathf.Lerp(a.Heading, heading, u) - point.Heading) > .25f ||
                    (Vector3.Lerp(a.Center, center, u) - point.Center).sqrMagnitude > MaxError * MaxError)
                    return true;
            }
            return false;
        }
    }
}
