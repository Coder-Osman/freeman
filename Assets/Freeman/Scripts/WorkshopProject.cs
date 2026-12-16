using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freeman
{
    [Serializable]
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

        [Serializable]
        internal sealed class Point
        {
            public double time;
            public Vector3 position;
        }

        [Serializable]
        internal sealed class Note
        {
            public string id = Guid.NewGuid().ToString("N");
            public NoteKind kind;
            public double time;
            public Vector3 position;
            public Quaternion facing = Quaternion.identity;
            public Vector3 strike = Vector3.up;
            // Absent on older charts, whose saved 3D strike must be preserved.
            public bool useDefaultStrike;
            public string parent;
            public List<Point> path = new List<Point>();

            public double End => path.Count == 0 ? time : path[path.Count - 1].time;

            public void SetFacing(Quaternion orientation)
            {
                facing = orientation;
                if (kind == NoteKind.Flick && useDefaultStrike) strike = facing * Vector3.up;
            }

            public Vector3 Sample(double stamp)
            {
                Vector3 before = position;
                double from = time;
                foreach (var point in path)
                {
                    if (stamp <= point.time)
                        return Vector3.Lerp(before, point.position, (float)((stamp - from) / (point.time - from)));
                    before = point.position;
                    from = point.time;
                }
                return before;
            }

            public bool SetPoint(double stamp, Vector3 target)
            {
                if (kind != NoteKind.Hold || stamp < time - MinimumGap || stamp > End + MinimumGap) return false;
                if (Math.Abs(stamp - time) <= MinimumGap)
                {
                    position = target;
                    return true;
                }

                for (int index = 0; index < path.Count; index++)
                {
                    var point = path[index];
                    if (Math.Abs(stamp - point.time) <= MinimumGap)
                    {
                        point.position = target;
                        return true;
                    }
                    if (stamp > point.time) continue;
                    if (path.Count >= MaximumPoints) return false;
                    path.Insert(index, new Point { time = stamp, position = target });
                    return true;
                }
                return false;
            }
        }

        public int version = 1;
        public string title;
        public string audio;
        public double start, end;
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

        public bool MoveTime(Note note, double time)
        {
            var parent = ParentOf(note);
            double shift = time - note.time;
            if (time < start || note.End + shift > end ||
                (parent != null && (time < parent.time || time > parent.End))) return false;

            note.time = time;
            foreach (var point in note.path) point.time += shift;
            foreach (var child in notes)
                if (child.parent == note.id) child.time += shift;
            return true;
        }

        public bool SetHoldEnd(Note note, double time)
        {
            if (note.kind != NoteKind.Hold || note.path.Count == 0 || time > end ||
                time <= (note.path.Count == 1 ? note.time : note.path[note.path.Count - 2].time) + MinimumGap ||
                notes.Any(child => child.parent == note.id && child.time > time)) return false;
            note.path[note.path.Count - 1].time = time;
            return true;
        }

        public bool Validate(double duration)
        {
            if (version != 1 || !SetRange(start, end, duration) || notes == null || notes.Count > MaximumNotes) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var note in notes)
            {
                if (note == null || string.IsNullOrEmpty(note.id) || !ids.Add(note.id) || !Enum.IsDefined(typeof(NoteKind), note.kind) ||
                    !Finite(note.time) || note.time < 0 || note.time > duration || !ValidPosition(note.position) ||
                    !ValidPosition(new Vector3(note.facing.x, note.facing.y, note.facing.z)) || !Finite(note.facing.w) ||
                    !ValidPosition(note.strike) || note.path == null || note.path.Count > MaximumPoints ||
                    (note.kind == NoteKind.Hold) != (note.path.Count > 0)) return false;
                double stamp = note.time;
                foreach (var point in note.path)
                {
                    if (point == null || !Finite(point.time) || point.time <= stamp || point.time > duration ||
                        !ValidPosition(point.position)) return false;
                    stamp = point.time;
                }
            }

            return notes.All(note => string.IsNullOrEmpty(note.parent) ||
                (note.kind != NoteKind.Hold && ParentOf(note) is Note hold && hold.kind == NoteKind.Hold &&
                 note.time >= hold.time && note.time <= hold.End));
        }

        // Local zero is the author's starting point. Attached heads lie on a
        // Hold, so their cached positions must not inflate the room after edits.
        internal Rect DisplayBounds()
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var note in notes)
            {
                if (!string.IsNullOrEmpty(note.parent)) continue;
                bounds.Encapsulate(note.position);
                foreach (var point in note.path) bounds.Encapsulate(point.position);
            }
            const float margin = 2;
            return Rect.MinMaxRect(bounds.min.x - margin, bounds.min.z - margin, bounds.max.x + margin, bounds.max.z + margin);
        }

        public Beatmap ToBeatmap(RhythmRoomArea area, double audioDuration)
        {
            if (!Validate(audioDuration))
                throw new InvalidOperationException("谱面数据无效");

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
                    Position = position,
                    Orientation = note.facing.normalized,
                    StrikeDirection = note.kind == NoteKind.Flick ? note.strike.normalized : (Vector3?)null,
                    Swing = note.kind == NoteKind.Flick ? 0 : (float?)null
                };
                if (note.kind == NoteKind.Hold)
                {
                    var path = new List<Beatmap.Point> { new Beatmap.Point { Beat = rendered.Beat, Position = position } };
                    path.AddRange(note.path.Select(point => new Beatmap.Point { Beat = point.time - start, Position = point.position }));
                    rendered.Hold = path.ToArray();
                }
                playable.Add(rendered);
            }
            if (playable.Count == 0) throw new InvalidOperationException("当前裁剪区间内没有可试玩的音符");
            return Beatmap.ForWorkshop(title, start, end, playable.OrderBy(note => note.Beat).ToArray(), DisplayBounds());
        }

        internal static bool Inside(RhythmRoomArea area, Vector3 point) => Finite(point.y) && point.y >= 0 &&
            area.ContainsLocal(RhythmRoomArea.Horizontal(point));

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

        public static WorkshopProject Read(string folder) => JsonUtility.FromJson<WorkshopProject>(File.ReadAllText(ChartPath(folder)));

        public DateTime LastSaved(string folder) => File.GetLastWriteTime(ChartPath(ProjectDirectory(folder)));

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

        public static void Save(string folder, WorkshopProject project)
        {
            var file = ChartPath(folder);
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(project));
            if (File.Exists(file)) File.Replace(temporary, file, null);
            else File.Move(temporary, file);
        }

        static string ChartPath(string folder) => Path.Combine(folder, "chart.json");
    }
}
