using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Freeman
{
    // Source x/y are yaw/elevation in degrees, t is beats, offset/ar are milliseconds.
    public sealed class Beatmap
    {
        public sealed class Point
        {
            public double Beat;
            public float Yaw, Pitch;
        }

        public sealed class Note
        {
            public double Beat;
            public float Yaw, Pitch;
            public bool RightHand;
            public float? Swing;
            internal Vector3? Position, StrikeDirection;
            internal Quaternion Orientation;
            internal WorkshopProject.Note SphereHold;
            public Point[] Hold = Array.Empty<Point>();
            public double EndBeat => Hold.Length == 0 ? Beat : Hold[Hold.Length - 1].Beat;
        }

        public readonly struct TrailPose
        {
            public readonly double X, Y, Heading;
            public TrailPose(double x, double y, double heading) { X = x; Y = y; Heading = heading; }
            internal Vector3 Position(float stride) => new Vector3((float)Y, 0, (float)X) * stride;
        }

        internal sealed class TrailSegment
        {
            public double Start, Duration, Velocity, Acceleration, Turn;
            public TrailPose Origin;

            public TrailPose At(double beat)
            {
                double t = beat - Start, angle = Origin.Heading * Math.PI / 180;
                double w = Turn * Math.PI / 180, end = angle + w * t;
                double dx, dy;
                if (Math.Abs(w) < 1e-8)
                {
                    double distance = Velocity * t + .5 * Acceleration * t * t;
                    dx = distance * Math.Cos(angle); dy = distance * Math.Sin(angle);
                }
                else
                {
                    double v = Velocity + Acceleration * t, a = Acceleration / (w * w);
                    dx = (v * Math.Sin(end) - Velocity * Math.Sin(angle)) / w + a * (Math.Cos(end) - Math.Cos(angle));
                    dy = (-v * Math.Cos(end) + Velocity * Math.Cos(angle)) / w + a * (Math.Sin(end) - Math.Sin(angle));
                }
                return new TrailPose(Origin.X + dx, Origin.Y + dy, Origin.Heading + Turn * t);
            }
        }

        public string Title { get; private set; }
        public string Name { get; private set; }
        internal string DifficultyName { get; set; }
        public double Bpm { get; private set; }
        public double OffsetSeconds { get; private set; }
        public double ApproachSeconds { get; private set; }
        public Note[] Notes { get; private set; }
        public double EndBeat { get; private set; }
        public double StartBeat { get; private set; }
        public double? PreviewBeat { get; private set; }
        internal double AudioStart { get; private set; }
        internal double? AudioEnd { get; private set; }
        internal Rect WorkshopBounds { get; private set; }
        internal WorkshopSphere Sphere { get; private set; }
        readonly List<TrailSegment> trail = new List<TrailSegment>();
        internal IReadOnlyList<TrailSegment> Trail => trail;

        // Both chart loaders sort by start beat. Only simultaneous heads form a chord,
        // regardless of hand, swing direction or a hold ending on the same beat.
        internal bool IsChordHead(int index)
        {
            double beat = Notes[index].Beat;
            return (index > 0 && Notes[index - 1].Beat == beat)
                || (index + 1 < Notes.Length && Notes[index + 1].Beat == beat);
        }

        // A Tap or Flick can sit between two Hold heads at the same beat.
        // Check the entire group once at stage creation, ignoring overlapping tails.
        internal bool IsPairedHold(int index)
        {
            var note = Notes[index];
            if (note.Hold.Length < 2) return false;
            for (int i = index - 1; i >= 0 && Notes[i].Beat == note.Beat; i--)
                if (Notes[i].Hold.Length > 1) return true;
            for (int i = index + 1; i < Notes.Length && Notes[i].Beat == note.Beat; i++)
                if (Notes[i].Hold.Length > 1) return true;
            return false;
        }

        public double BeatToSeconds(double beat) => OffsetSeconds + beat * 60 / Bpm;
        public double SecondsToBeat(double seconds) => (seconds - OffsetSeconds) * Bpm / 60;

        internal static Beatmap ForWorkshop(string title, double first, double last, Note[] notes, Rect bounds, WorkshopSphere sphere)
        {
            return new Beatmap
            {
                Title = title, Name = "创意工坊", Bpm = 60, ApproachSeconds = 1,
                AudioStart = first, AudioEnd = last, EndBeat = last - first, Notes = notes, WorkshopBounds = bounds, Sphere = sphere
            };
        }

        public static Beatmap Parse(string songJson, string chartJson)
        {
            var song = JObject.Parse(songJson);
            var chart = JObject.Parse(chartJson);
            var map = new Beatmap
            {
                Title = (string)song["title"] ?? "Freeman",
                Name = (string)chart["name"] ?? "Prototype",
                Bpm = Required(song, "bpm"),
                OffsetSeconds = Required(song, "offset") / 1000,
                ApproachSeconds = Required(chart, "ar") / 1000,
                StartBeat = (double?)song["start"] ?? 0,
                PreviewBeat = OptionalNumber(song["preview"])
            };
            if (map.Bpm <= 0 || map.ApproachSeconds <= 0) throw new FormatException("BPM and approach duration must be positive.");
            map.BuildTrail(song, chart["trail"] as JArray ?? new JArray());
            var notes = new List<Note>();
            var sourceNotes = chart["notes"] as JArray ?? throw new FormatException("Chart has no notes array.");
            foreach (JObject raw in sourceNotes)
            {
                var note = new Note
                {
                    Beat = Required(raw, "t"), Yaw = (float)Required(raw, "x"), Pitch = (float)Required(raw, "y"),
                    RightHand = (bool?)raw["rh"] ?? false,
                    Swing = raw["swing"]?.Type == JTokenType.Null ? null : (float?)raw["swing"]
                };
                if (note.Swing.HasValue && (float.IsNaN(note.Swing.Value) || float.IsInfinity(note.Swing.Value)))
                    throw new FormatException("Swing angle must be finite.");
                if (raw["hold"] is JArray holds && holds.Count > 0)
                {
                    var points = new List<Point> { new Point { Beat = note.Beat, Yaw = note.Yaw, Pitch = note.Pitch } };
                    foreach (JObject p in holds)
                    {
                        var point = new Point { Beat = Required(p, "t"), Yaw = (float)Required(p, "x"), Pitch = (float)Required(p, "y") };
                        if (point.Beat <= points[points.Count - 1].Beat) throw new FormatException("Hold points must have increasing beats.");
                        points.Add(point);
                    }
                    note.Hold = points.ToArray();
                }
                notes.Add(note);
                map.EndBeat = Math.Max(map.EndBeat, note.EndBeat);
            }
            if (notes.Count == 0) throw new FormatException("Chart is empty.");
            // Stable ordering preserves simultaneous left/right note order from the source JSON.
            map.Notes = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OrderBy(notes, n => n.Beat));
            return map;
        }

        static double Required(JObject obj, string key)
        {
            var token = obj[key];
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
                throw new FormatException("Missing or non-numeric field: " + key);
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new FormatException("Non-finite field: " + key);
            return value;
        }

        static double? OptionalNumber(JToken token)
        {
            if (token?.Type != JTokenType.Integer && token?.Type != JTokenType.Float) return null;
            double value = (double)token;
            return double.IsNaN(value) || double.IsInfinity(value) ? null : value;
        }

        void BuildTrail(JObject song, JArray nodes)
        {
            var pose = new TrailPose((double?)song["x"] ?? 0, (double?)song["y"] ?? 0, (double?)song["o"] ?? 0);
            double start = -10000, v = 0, turn = 0;
            foreach (JObject node in nodes)
            {
                double end = Required(node, "t"), nextV = node["v"] == null ? v : Required(node, "v");
                if (end < start) throw new FormatException("Trail nodes must not go backwards.");
                if (end - start > 1e-8)
                {
                    var segment = new TrailSegment { Start = start, Duration = end - start, Origin = pose, Velocity = v,
                        Acceleration = ((bool?)node["a"] ?? false) ? (nextV - v) / (end - start) : 0, Turn = turn };
                    trail.Add(segment);
                    pose = segment.At(end); start = end;
                }
                v = nextV;
                if (node["w"] != null) turn = Required(node, "w");
            }
            // A final sentinel freezes the trail. The browser's final o-as-w argument was a bug.
            trail.Add(new TrailSegment { Start = start, Duration = double.PositiveInfinity, Origin = pose });
        }

        public TrailPose TrailAt(double beat)
        {
            if (Sphere != null)
            {
                var key = Sphere.At(AudioStart + Math.Clamp(beat, 0, EndBeat));
                return new TrailPose(key.Center.z, key.Center.x, key.Heading);
            }
            foreach (var segment in trail)
                if (beat <= segment.Start + segment.Duration) return segment.At(beat);
            return trail[trail.Count - 1].At(beat);
        }

        static Vector3 Direction(double yaw, double pitch)
        {
            double a = yaw * Math.PI / 180, b = pitch * Math.PI / 180;
            // render.ts projects with canvasY = 360 + f * z / x: source +z is
            // screen-down. Unity +Y is up, so authored positive pitch points down.
            return new Vector3((float)(Math.Sin(a) * Math.Cos(b)), (float)-Math.Sin(b), (float)(Math.Cos(a) * Math.Cos(b)));
        }

        public Vector3 TrailPosition(double beat, float scale) => TrailAt(beat).Position(scale);

        // Fixed chart-space coordinates. Player movement must never be subtracted here:
        // the camera and tracked hands move through this world, just as in the source.
        public Vector3 WorldPosition(Note note, double sampleBeat, float reach, float? stride = null)
        {
            if (note.SphereHold != null) return note.SphereHold.Sample(AudioStart + sampleBeat);
            if (note.Position is Vector3 position) return position;
            var stamp = TrailAt(note.Beat);
            var direction = Direction(stamp.Heading + note.Yaw, note.Pitch);
            if (note.Hold.Length > 1)
            {
                double t = Math.Max(note.Beat, Math.Min(note.EndBeat, sampleBeat));
                int i = 0;
                while (i + 2 < note.Hold.Length && t > note.Hold[i + 1].Beat) i++;
                var a = note.Hold[i]; var b = note.Hold[i + 1];
                direction = Vector3.Lerp(Direction(TrailAt(a.Beat).Heading + a.Yaw, a.Pitch),
                    Direction(TrailAt(b.Beat).Heading + b.Yaw, b.Pitch), (float)((t - a.Beat) / (b.Beat - a.Beat)));
                stamp = TrailAt(t);
            }
            return TargetPosition(new Vector3((float)stamp.Y, 0, (float)stamp.X), direction, stride ?? reach, reach);
        }

        internal static Vector3 TargetPosition(Vector3 trailCells, Vector3 direction, float stride, float reach) =>
            trailCells * stride + direction * reach;

        public Bounds HorizontalFootprint(float stride, float reach, double firstBeat)
        {
            var first = TrailPosition(firstBeat, stride);
            var bounds = new Bounds(first, Vector3.zero);
            IncludeCurve(ref bounds, firstBeat, EndBeat, beat => TrailPosition(beat, stride), stride);
            foreach (var note in Notes)
            {
                var target = WorldPosition(note, note.Beat, reach, stride);
                target.y = 0;
                bounds.Encapsulate(target);
                for (int index = 1; index < note.Hold.Length; index++)
                    IncludeCurve(ref bounds, note.Hold[index - 1].Beat, note.Hold[index].Beat,
                        beat => WorldPosition(note, beat, reach, stride), stride);
            }
            return bounds;
        }

        void IncludeCurve(ref Bounds bounds, double first, double last, Func<double, Vector3> position, float stride)
        {
            foreach (var segment in trail)
            {
                double from = Math.Max(first, segment.Start), to = Math.Min(last, segment.Start + segment.Duration);
                if (from >= to) continue;
                double speed = Math.Max(Math.Abs(segment.Velocity + segment.Acceleration * (from - segment.Start)),
                    Math.Abs(segment.Velocity + segment.Acceleration * (to - segment.Start)));
                double acceleration = Math.Abs(segment.Acceleration) + Math.Abs(segment.Turn * Math.PI / 180) * speed;
                int steps = (int)Math.Ceiling((to - from) * 8);
                double interval = (to - from) / steps;
                float error = (float)(stride * acceleration * interval * interval / 8);
                var padding = new Vector3(error, 0, error);
                for (int step = 0; step <= steps; step++)
                {
                    var point = position(from + step * interval);
                    point.y = 0;
                    bounds.Encapsulate(point - padding);
                    bounds.Encapsulate(point + padding);
                }
            }
        }

        // Browser-style projection helper only; never use it for scene placement or judging.
        public Vector3 Position(Note note, double sampleBeat, double viewBeat, float reach) =>
            Quaternion.Euler(0, (float)-TrailAt(viewBeat).Heading, 0) *
            (WorldPosition(note, sampleBeat, reach) - TrailPosition(viewBeat, reach));

        // Rendering and the standalone Flick box share the exact authored pose.
        internal Quaternion HeadRotation(Note note)
        {
            if (note.Position.HasValue)
            {
                if (!note.StrikeDirection.HasValue) return note.Orientation;
                var direction = Quaternion.Inverse(note.Orientation) * note.StrikeDirection.Value;
                return note.Orientation * Quaternion.AngleAxis(-Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg, Vector3.forward);
            }
            // The authored head is a fixed plane, independent of the moving hold cursor.
            float heading = (float)TrailAt(note.Beat).Heading + note.Yaw;
            return Quaternion.Euler(note.Pitch,heading,0) *
                Quaternion.AngleAxis(-(note.Swing ?? 0),Vector3.forward);
        }

        public Vector3 WorldSwingDirection(Note note)
        {
            if (note.StrikeDirection is Vector3 direction) return direction;
            float heading = (float)TrailAt(note.Beat).Heading + note.Yaw;
            float angle = (note.Swing ?? 0) * Mathf.Deg2Rad;
            // Authored flick angles are clockwise on screen: 0 up, 90 right,
            // 180 down, 270 left. Pitch uses the same down-positive chart basis.
            return Quaternion.Euler(note.Pitch, heading, 0) * new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0);
        }

        public Vector3 SwingDirection(Note note, double viewBeat)
        {
            return Quaternion.Euler(0, (float)-TrailAt(viewBeat).Heading, 0) * WorldSwingDirection(note);
        }
    }
}
