using System;
using System.Collections.Generic;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    // Positions are in metres in the workshop's floor frame. Angles follow
    // Freeman's convention: yaw to the right, pitch down, swing clockwise.
    internal sealed class WorkshopSphere
    {
        internal const int MaxKeys = 2048;
        internal const float MinRadius = .4f, MaxRadius = 1.2f;
        internal readonly struct Key
        {
            public readonly double Time;
            public readonly Vector3 Center;
            public readonly float Heading;
            public readonly bool PositionOnly;
            public Key(double time, Vector3 center, float heading, bool positionOnly = false)
            { Time = time; Center = center; Heading = heading; PositionOnly = positionOnly; }
        }

        internal readonly List<Key> Keys = new List<Key>();
        internal readonly float Height;
        internal float Radius;

        public WorkshopSphere(float height, float radius) { Height = height; Radius = radius; }

        internal int After(double time)
        {
            int lo = 0, hi = Keys.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Keys[mid].Time <= time) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public Key At(double time)
        {
            int index = After(time);
            if (index == 0) return Keys[0];
            var a = Keys[index - 1];
            if (index == Keys.Count) return a;
            var b = Keys[index];
            float u = (float)((time - a.Time) / (b.Time - a.Time));
            // Heading is continuous so authors can deliberately key a full revolution.
            return new Key(time, Vector3.Lerp(a.Center, b.Center, u), Mathf.Lerp(a.Heading, b.Heading, u));
        }

        internal int Find(double time)
        {
            int k = After(time);
            if (k > 0 && Math.Abs(Keys[k - 1].Time - time) <= MinimumGap) return k - 1;
            return k < Keys.Count && Keys[k].Time - time <= MinimumGap ? k : -1;
        }

        public bool Set(double time, Vector3 center, float heading)
        {
            int k = Find(time);
            center.y = Height;
            if (k >= 0) Keys[k] = new Key(Keys[k].Time, center, heading);
            else
            {
                if (Keys.Count == MaxKeys) return false;
                Keys.Insert(After(time), new Key(time, center, heading));
            }
            RefreshHeadings();
            return true;
        }

        // A recorded bend is a position sample, not an instruction to face
        // straight ahead. Only explicit heading keys constrain later turns.
        internal void RefreshHeadings()
        {
            int previous = -1;
            for (int i = 0; i <= Keys.Count; i++)
            {
                if (i < Keys.Count && Keys[i].PositionOnly) continue;
                if (previous < 0 && i == Keys.Count) return;
                for (int j = previous + 1; j < i; j++)
                {
                    var p = Keys[j];
                    float heading = previous < 0 ? Keys[i].Heading :
                        i == Keys.Count ? Keys[previous].Heading :
                        Mathf.Lerp(Keys[previous].Heading, Keys[i].Heading,
                            (float)((p.Time - Keys[previous].Time) / (Keys[i].Time - Keys[previous].Time)));
                    Keys[j] = new Key(p.Time, p.Center, heading, true);
                }
                previous = i;
            }
        }

        internal bool Valid(double duration)
        {
            if (!float.IsFinite(Height) || !float.IsFinite(Radius) || Height < Radius || Height > 4 ||
                Radius < MinRadius || Radius > MaxRadius || Keys.Count == 0 || Keys.Count > MaxKeys) return false;
            double previous = -1;
            foreach (var key in Keys)
            {
                if (!double.IsFinite(key.Time) || key.Time < 0 || key.Time > duration || key.Time - previous <= MinimumGap ||
                    !float.IsFinite(key.Center.x) || !float.IsFinite(key.Center.z) || !float.IsFinite(key.Heading) ||
                    key.Center.y != Height) return false;
                previous = key.Time;
            }
            return true;
        }

        public Vector2 Angles(double time, Vector3 target)
        {
            var key = At(time);
            var d = target - key.Center;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return new Vector2(Mathf.DeltaAngle(key.Heading, yaw),
                Mathf.Atan2(-d.y, Mathf.Sqrt(d.x * d.x + d.z * d.z)) * Mathf.Rad2Deg);
        }

        public Quaternion Rotation(double time, Vector2 angles) =>
            Quaternion.Euler(angles.y, At(time).Heading + angles.x, 0);

        public Vector3 Position(double time, Vector2 angles)
        {
            var key = At(time);
            return key.Center + Quaternion.Euler(angles.y, key.Heading + angles.x, 0) * Vector3.forward * Radius;
        }

        // Interpolating on the unfolded sphere keeps the cursor on its surface,
        // even across the back seam or with a turn midway through a Hold.
        internal static Vector2 AnglesAt(Note note, double time)
        {
            if (note.path.Count == 0 || time <= note.time) return note.angles;
            int lo = 0, hi = note.path.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (note.path[mid].time < time) lo = mid + 1;
                else hi = mid;
            }
            var a = lo == 0 ? note.angles : note.path[lo - 1].angles;
            var t = lo == 0 ? note.time : note.path[lo - 1].time;
            var b = note.path[lo];
            float u = (float)((time - t) / (b.time - t));
            return new Vector2(Mathf.LerpAngle(a.x, b.angles.x, u), Mathf.Lerp(a.y, b.angles.y, u));
        }

        internal void Resolve(Note note, Note parent)
        {
            note.curve?.Clear();
            note.sphere = this;
            if (parent != null) note.angles = AnglesAt(parent, note.time);
            note.position = Position(note.time, note.angles);
            note.facing = Rotation(note.time, note.angles);
            if (note.kind == NoteKind.Flick)
                note.strike = note.facing * Quaternion.AngleAxis(-note.swing, Vector3.forward) * Vector3.up;
            foreach (var p in note.path) p.position = Position(p.time, p.angles);
        }
    }
}
