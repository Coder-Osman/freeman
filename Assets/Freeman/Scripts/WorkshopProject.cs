using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freeman
{
    internal sealed class WorkshopProject
    {
        internal const double MinimumGap = .001;
        internal const int MaximumNotes = 2000, MaximumPoints = 256;

        internal enum NoteKind { Tap, Flick, Hold }

        // As in the bundled charts, local +Z runs from the author to the target.
        // Build a level frame in room space, even for a note directly above or below the head.
        internal static Quaternion FacingFrom(Vector3 eye, Vector3 target)
        {
            var delta = target - eye;
            if (delta.sqrMagnitude < 1e-8f) return Quaternion.identity;
            float horizontal = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            float yaw = horizontal < .0001f ? 0 : Mathf.Atan2(delta.x, delta.z);
            float pitch = Mathf.Atan2(-delta.y, horizontal);
            return Quaternion.Euler(pitch * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg, 0);
        }

        internal sealed class Point
        {
            public double time;
            internal Vector2 angles;
            public Vector3 position;
        }

        internal sealed class Note
        {
            public string id = Guid.NewGuid().ToString("N");
            public NoteKind kind;
            public double time;
            internal Vector2 angles;
            public Vector3 position;
            internal WorkshopSphere sphere;
            internal float swing;
            internal bool flickHead;
            internal bool IsFlick => kind == NoteKind.Flick || (kind == NoteKind.Hold && flickHead);
            public Quaternion facing = Quaternion.identity;
            public Vector3 strike = Vector3.up;
            public string parent;
            public List<Point> path = new List<Point>();

            internal List<Point> curve;
            public List<Point> Curve
            {
                get
                {
                    if (path.Count == 0) return path;
                    if (curve == null) curve = new List<Point>();
                    if (curve.Count > 0) return curve;
                    double from = time;
                    int key = sphere.After(time);
                    foreach (var to in path)
                    {
                        while (key < sphere.Keys.Count && sphere.Keys[key].Time < to.time)
                            Append(sphere.Keys[key++].Time);
                        Append(to.time);
                    }
                    return curve;

                    void Append(double until)
                    {
                        if (until <= from) return;
                        // Bound the angular chord error even for short, quick sweeps.
                        var a = WorkshopSphere.AnglesAt(this, from);
                        var b = WorkshopSphere.AnglesAt(this, until);
                        float arc = Mathf.Abs(Mathf.DeltaAngle(a.x, b.x)) + Mathf.Abs(a.y - b.y)
                            + Mathf.Abs(sphere.At(until).Heading - sphere.At(from).Heading);
                        int steps = Mathf.Clamp(Mathf.CeilToInt(arc / 4), 1, 180);
                        for (int i = 1; i <= steps; i++)
                        {
                            double t = i == steps ? until : from + (until - from) * i / steps;
                            curve.Add(new Point { time = t, position = Sample(t) });
                        }
                        from = until;
                    }
                }
            }

            public double End => path.Count == 0 ? time : path[path.Count - 1].time;

            public Vector3 Sample(double stamp)
            {
                stamp = Math.Clamp(stamp, time, End);
                return sphere.Position(stamp, WorkshopSphere.AnglesAt(this, stamp));
            }

            public bool SetPoint(double stamp, Vector3 target)
            {
                if (kind != NoteKind.Hold || stamp < time - MinimumGap || stamp > End + MinimumGap) return false;
                if (Math.Abs(stamp - time) <= MinimumGap)
                {
                    angles = sphere.Angles(time, target);
                    position = target;
                    return true;
                }

                for (int index = 0; index < path.Count; index++)
                {
                    var point = path[index];
                    if (Math.Abs(stamp - point.time) <= MinimumGap)
                    {
                        point.angles = sphere.Angles(point.time, target);
                        point.position = target;
                        return true;
                    }
                    if (stamp > point.time) continue;
                    if (path.Count >= MaximumPoints) return false;
                    path.Insert(index, new Point { time = stamp, position = target, angles = sphere.Angles(stamp, target) });
                    return true;
                }
                return false;
            }
        }

        internal WorkshopSphere sphere;

        internal static WorkshopProject NewSong(string name, string file, Vector3 eye, float radius)
        {
            var track = new WorkshopSphere(Mathf.Clamp(eye.y - .05f, radius, 4), radius);
            track.Set(0, eye, 0);
            return new WorkshopProject { title = name, audio = file, sphere = track };
        }

        internal void Resolve()
        {
            foreach (var note in notes) sphere.Resolve(note, ParentOf(note));
        }

        public string title;
        public string audio;
        public double start, end;
        internal double bpm, beatZero;
        internal int division;
        internal double Snap(double t)
        {
            if (division == 0 || bpm <= 0) return t;
            double step = 60 / (bpm * division);
            return beatZero + Math.Round((t - beatZero) / step, MidpointRounding.AwayFromZero) * step;
        }
        public List<Note> notes = new List<Note>();

        public bool SetRange(double first, double last, double duration)
        {
            if (!Finite(first) || !Finite(last) || first < 0 || last > duration || last - first < .1) return false;
            start = first;
            end = last;
            return true;
        }

        public Note ParentOf(Note note) => string.IsNullOrEmpty(note.parent) ? null :
            notes.Find(candidate => candidate.id == note.parent);

        public Vector3 PositionOf(Note note) => ParentOf(note)?.Sample(note.time) ?? note.position;

        public void Remove(Note note)
        {
            notes.RemoveAll(candidate => candidate == note || candidate.parent == note.id);
        }

        internal const string HandsFull = "双手已占用，换个时间或移走一个音符";
        // A Hold occupies one hand until its end. At the exact tail a new head
        // can use that hand. Its editable path points never count as attacks.
        internal int HandsAt(double stamp)
        {
            int count = 0;
            foreach (var n in notes)
                if (Math.Abs(n.time - stamp) < MinimumGap ||
                    n.time < stamp && stamp < n.End - 1e-7) count++;
            return count;
        }

        // Test the proposed intervals before modifying the selected note, its
        // waypoints or any attached heads. A long Hold can cross a later chord.
        internal bool FitsHands(Note add = null, Note moving = null, double shift = 0, double? tail = null)
        {
            var spans = new List<(double start, double end)>(notes.Count + 1);
            foreach (var n in notes)
            {
                double delta = moving != null && (n == moving || n.parent == moving.id) ? shift : 0;
                spans.Add((n.time + delta, n == moving && tail.HasValue ? tail.Value : n.End + delta));
            }
            if (add != null) spans.Add((add.time, add.End));
            spans.Sort();
            double a = double.NegativeInfinity, b = a;
            foreach (var span in spans)
            {
                double free = Math.Max(span.start + MinimumGap, span.end);
                if (a <= span.start + 1e-7) a = free;
                else if (b <= span.start + 1e-7) b = free;
                else return false;
            }
            return true;
        }

        public bool MoveTime(Note note, double time)
        {
            var parent = ParentOf(note);
            double shift = time - note.time;
            if (!Finite(time) || time < start || note.End + shift > end || !FitsHands(moving: note, shift: shift) ||
                (parent != null && (time < parent.time || time > parent.End))) return false;

            note.time = time;
            foreach (var point in note.path) point.time += shift;
            foreach (var child in notes)
                if (child.parent == note.id) child.time += shift;
            Resolve();
            return true;
        }

        public bool SetHoldEnd(Note note, double time)
        {
            if (!Finite(time) || note.kind != NoteKind.Hold || note.path.Count == 0 || time > end || !FitsHands(moving: note, tail: time) ||
                time <= (note.path.Count == 1 ? note.time : note.path[note.path.Count - 2].time) + MinimumGap ||
                notes.Any(child => child.parent == note.id && child.time > time)) return false;
            note.path[note.path.Count - 1].time = time;
            Resolve();
            return true;
        }

        public bool Validate(double duration, bool allowCrowdedDraft = false)
        {
            if (sphere == null || !sphere.Valid(duration)) return false;
            if (!Finite(bpm) || !Finite(beatZero) || bpm < 0 || bpm > 999 ||
                (division != 0 && (bpm <= 0 || division is not (1 or 2 or 4)))) return false;
            if (!SetRange(start, end, duration) || notes == null || notes.Count > MaximumNotes) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var note in notes)
            {
                if (note == null || string.IsNullOrEmpty(note.id) || !ids.Add(note.id) || !Enum.IsDefined(typeof(NoteKind), note.kind) ||
                    !Finite(note.time) || note.time < 0 || note.time > duration || !ValidPosition(note.position) ||
                    !ValidPosition(new Vector3(note.facing.x, note.facing.y, note.facing.z)) || !Finite(note.facing.w) ||
                    !ValidPosition(note.strike) || note.path == null || note.path.Count > MaximumPoints ||
                    (note.kind == NoteKind.Hold) != (note.path.Count > 0)) return false;
                if (!ValidAngles(note.angles) || !float.IsFinite(note.swing)) return false;
                double stamp = note.time;
                foreach (var point in note.path)
                {
                    if (point == null || !Finite(point.time) || point.time <= stamp || point.time > duration ||
                        !ValidPosition(point.position) || !ValidAngles(point.angles)) return false;
                    stamp = point.time;
                }
            }

            return (allowCrowdedDraft || FitsHands()) && notes.All(note => string.IsNullOrEmpty(note.parent) ||
                (note.kind != NoteKind.Hold && ParentOf(note) is Note hold && hold.kind == NoteKind.Hold &&
                 note.time >= hold.time && note.time <= hold.End));
        }

        // Enclose the origin and every swept sphere, including empty stretches.
        internal Rect DisplayBounds()
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var key in sphere.Keys)
            {
                bounds.Encapsulate(key.Center - Vector3.one * sphere.Radius);
                bounds.Encapsulate(key.Center + Vector3.one * sphere.Radius);
            }
            const float margin = 2;
            return Rect.MinMaxRect(bounds.min.x - margin, bounds.min.z - margin, bounds.max.x + margin, bounds.max.z + margin);
        }

        public Beatmap ToBeatmap(RhythmRoomArea area, double audioDuration)
        {
            if (!Validate(audioDuration))
                throw new InvalidOperationException("谱面数据无效");

            Resolve();
            var playable = new List<Beatmap.Note>();
            var activeHolds = new HashSet<string>(notes.Where(note => note.kind == NoteKind.Hold &&
                note.time >= start && note.End <= end).Select(note => note.id), StringComparer.Ordinal);
            foreach (var note in notes)
            {
                if (note.time < start || note.End > end ||
                    (!string.IsNullOrEmpty(note.parent) && !activeHolds.Contains(note.parent))) continue;

                var position = PositionOf(note);
                if (!Inside(area, position) || note.path.Any(point => !Inside(area, point.position)))
                    throw new InvalidOperationException(area.IsUnbounded ? "有音符或轨迹点低于地面" : "有音符超出当前校准范围");

                var rendered = new Beatmap.Note
                {
                    Beat = note.time - start,
                    SphereHold = note.kind == NoteKind.Hold ? note : null,
                    Position = position,
                    Orientation = note.facing.normalized,
                    StrikeDirection = note.IsFlick ? note.strike.normalized : (Vector3?)null,
                    Swing = note.IsFlick ? 0 : (float?)null
                };
                if (note.kind == NoteKind.Hold)
                {
                    var path = new List<Beatmap.Point> { new Beatmap.Point { Beat = rendered.Beat } };
                    path.AddRange(note.path.Select(point => new Beatmap.Point { Beat = point.time - start }));
                    rendered.Hold = path.ToArray();
                }
                playable.Add(rendered);
            }
            if (playable.Count == 0) throw new InvalidOperationException("当前裁剪区间内没有可试玩的音符");
            return Beatmap.ForWorkshop(title, start, end, playable.OrderBy(note => note.Beat).ToArray(), DisplayBounds(), sphere);
        }

        internal static bool Inside(RhythmRoomArea area, Vector3 point) => Finite(point.y) && point.y >= 0 &&
            area.ContainsLocal(RhythmRoomArea.Horizontal(point));

        static bool ValidAngles(Vector2 a) => float.IsFinite(a.x) && a.y >= -90 && a.y <= 90;
        static bool ValidPosition(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal sealed class WorkshopLibrary
    {
        readonly string root;

        public WorkshopLibrary(string root) { this.root = root; }

        public string NewFolder()
        {
            var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        public string[] Projects() => !Directory.Exists(root) ? Array.Empty<string>() : Directory.GetDirectories(root)
            .Where(folder => File.Exists(ChartPath(folder))).OrderByDescending(folder => File.GetLastWriteTimeUtc(ChartPath(folder))).ToArray();

        public static WorkshopProject Read(string folder) => WorkshopChart.Read(ChartPath(folder), allowCrowdedDraft: true);

        public DateTime LastSaved(string folder) => File.GetLastWriteTime(ChartPath(ProjectDirectory(folder)));

        // Importing never rewrites the source draft or follows an incoming path.
        public string ImportCopy(string source, string audio, WorkshopProject incoming, double duration)
        {
            if (audio != "audio.mp3" && audio != "audio.ogg" && audio != "audio.wav")
                throw new FormatException("当前音乐文件无效");
            if (incoming == null || !incoming.Validate(duration))
                throw new FormatException("谱面格式无效或时间超出当前音乐");
            incoming.audio = audio;
            var folder = NewFolder();
            try
            {
                File.Copy(Path.Combine(source, audio), Path.Combine(folder, audio));
                Save(folder, incoming);
                return folder;
            }
            catch
            {
                File.Delete(Path.Combine(folder, audio));
                File.Delete(ChartPath(folder) + ".tmp");
                Directory.Delete(folder);
                throw;
            }
        }

        string ProjectDirectory(string folder)
        {
            var directory = new DirectoryInfo(folder);
            if (directory.Parent?.FullName != new DirectoryInfo(root).FullName ||
                !Guid.TryParseExact(directory.Name, "N", out _) || !directory.Exists ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0 || !File.Exists(ChartPath(directory.FullName)))
                throw new IOException("找不到指定的工坊谱面");
            return directory.FullName;
        }

        // chart.json is the library entry. Never follow a user-supplied audio path or delete a tree.
        public void Delete(string folder, out bool cleanedUp)
        {
            var path = ProjectDirectory(folder);
            File.Delete(ChartPath(path));
            try
            {
                foreach (var name in new[] { "chart.json.tmp", "audio.mp3", "audio.wav", "audio.ogg" })
                    File.Delete(Path.Combine(path, name));
                Directory.Delete(path);
                cleanedUp = true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                cleanedUp = false;
                Debug.LogWarning(error.Message);
            }
        }

        public static string Save(string folder, WorkshopProject project, bool allowCrowdedDraft = false)
        {
            var file = ChartPath(folder);
            var temporary = file + ".tmp";
            string json = WorkshopChart.Encode(project, allowCrowdedDraft);
            File.WriteAllText(temporary, json);
            if (File.Exists(file)) File.Replace(temporary, file, null);
            else File.Move(temporary, file);
            return json;
        }

        static string ChartPath(string folder) => Path.Combine(folder, "chart.json");
    }
}
