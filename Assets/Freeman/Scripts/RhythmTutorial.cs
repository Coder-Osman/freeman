using System;
using UnityEngine;

namespace Freeman
{
    internal sealed class RhythmTutorial
    {
        internal const string InvitationPreference = "Freeman.Tutorial.InvitationSeen";
        const string Path = "FreemanSongs/Tutorial/";
        internal const string Song = "You spin my world  ·  happy30";

        internal readonly Beatmap Map;
        internal readonly AudioClip Music;
        internal Quaternion Facing => Quaternion.Euler(0, (float)Map.TrailAt(Map.StartBeat).Heading, 0);

        internal RhythmTutorial()
        {
            Map = Beatmap.Parse(Load<TextAsset>("index").text, Load<TextAsset>("chart").text);
            Music = Load<AudioClip>("Tutorial");
            if (Music.loadState == AudioDataLoadState.Unloaded) Music.LoadAudioData();
        }

        static T Load<T>(string name) where T : UnityEngine.Object =>
            Resources.Load<T>(Path + name) ?? throw new InvalidOperationException("Missing tutorial resource: " + name);

        // Keep the route, note extents and starting stance inside the calibrated walls.
        Rect Footprint(float stride, float reach, double countdown)
        {
            double first = Math.Min(Map.StartBeat, Map.SecondsToBeat(-countdown));
            var bounds = Map.HorizontalFootprint(stride, reach, first);
            bounds.Expand(2 * RhythmRoom.NoteRadius);
            var start = Map.TrailPosition(Map.StartBeat, stride);
            var min = RhythmRoomArea.Horizontal(bounds.min - start);
            var max = RhythmRoomArea.Horizontal(bounds.max - start);
            float radius = RhythmRoomArea.StartRadius;
            return RhythmRoomArea.Union(new Rect(min, max - min),
                new Rect(-radius * Vector2.one, 2 * radius * Vector2.one));
        }

        // The chart starts at 80 degrees. Turn it left with the poster so the poster
        // faces the aisle and the first demonstration appears straight ahead.
        internal float FitPoster(RhythmRoomArea area, Vector2 offset, float preferred, float reach,
            double countdown, out Rect footprint)
        {
            footprint = default;
            for (int steps = Mathf.RoundToInt(preferred / .05f); steps > 0; --steps)
            {
                float stride = steps * .05f;
                footprint = RhythmRoomArea.RotateLeft(Footprint(stride, reach, countdown));
                if (area.TryGetAnchorBounds(footprint, offset, out _)) return stride;
            }
            return 0;
        }

        // The invitation can be accepted beside any corner. Use the player's feet
        // as the start, choosing the closest fitting heading without moving the walls.
        internal (RhythmRoomArea Field, Vector2 Anchor, float Stride) FitInvitation(
            RhythmRoomArea area, Transform head, float preferred, float reach, double countdown)
        {
            var left = area.TurnLeft();
            var fields = new[] { area, left, area.Opposite(), left.Opposite() };
            var forward = Facing * Vector3.forward;
            // With long arms the corners of one bounding box can cross a rounded
            // wall even when no note reaches that corner. A second safe bound is
            // the walking route inset by a full arm length plus the note radius.
            double first = Math.Min(Map.StartBeat, Map.SecondsToBeat(-countdown));
            var route = Map.HorizontalFootprint(1, 0, first);
            var start = Map.TrailPosition(Map.StartBeat, 1);
            var min = RhythmRoomArea.Horizontal(route.min - start);
            var max = RhythmRoomArea.Horizontal(route.max - start);
            var inset = Vector2.one * Mathf.Max(RhythmRoomArea.CornerRadius, reach + RhythmRoom.NoteRadius);
            for (int steps = Mathf.RoundToInt(preferred / .05f); steps > 0; --steps)
            {
                float stride = steps * .05f;
                Rect footprint = Footprint(stride, reach, countdown);
                float best = float.NegativeInfinity;
                (RhythmRoomArea Field, Vector2 Anchor, float Stride) choice = default;
                foreach (var field in fields)
                {
                    Vector2 feet = field.ToRoom(head.position);
                    Vector2 anchor = feet;
                    if (!field.Fits(RhythmRoomArea.Translate(footprint, feet)))
                    {
                        var low = field.Interior.min + inset - min * stride;
                        var high = field.Interior.max - inset - max * stride;
                        if (low.x > high.x || low.y > high.y) continue;
                        anchor = RhythmRoomArea.ClampToBounds((low, high), feet);
                        if (Vector2.Distance(anchor, feet) > RhythmRoomArea.StartRadius) continue;
                    }
                    float score = Vector3.Dot(head.forward, field.Rotation * forward);
                    if (score <= best) continue;
                    best = score;
                    choice = (field, anchor, stride);
                }
                if (choice.Stride > 0) return choice;
            }
            return default;
        }

        internal enum Skill { Welcome, Tap, Move, Flick, Hold }

        internal sealed class Lesson
        {
            internal readonly Skill Kind;
            internal readonly int Start, End, SourceStart, FirstHit;
            internal readonly double SourceEnd;
            internal readonly string Text;
            internal Lesson(Skill kind, int start, int end, string text, int firstHit = 0, int sourceStart = 0, double sourceEnd = 0)
            {
                Kind = kind; Start = start; End = end; Text = text;
                FirstHit = firstHit; SourceStart = sourceStart; SourceEnd = sourceEnd;
            }
            internal double SourceBeat(double beat) => beat - FirstHit + SourceStart;
            internal bool Includes(Beatmap.Note note) => Kind != Skill.Welcome &&
                note.Beat >= SourceStart && note.EndBeat <= SourceEnd;
            internal float Opacity(double beat) => Mathf.SmoothStep(0, 1, (float)Math.Min(beat - Start, End - beat));
        }

        // Presentation windows and source ranges are in beats. Move starts walking
        // four beats before its first hit, exactly like the playable chart.
        internal static readonly Lesson[] Lessons =
        {
            new Lesson(Skill.Welcome, 0, 16, "欢迎来到 Freeman！"),
            new Lesson(Skill.Tap, 16, 56, "<color=#73C2FF>Tap</color>\n外圈收拢时，\n冲拳穿过蓝环。", 24, 64, 92),
            new Lesson(Skill.Move, 96, 118, "<color=#75F5CF>动起来</color>\n边走边打。", 104, 128, 140),
            new Lesson(Skill.Flick, 196, 216, "<color=#FF819E>Flick</color>\n跟着粉色箭头，\n快速划过。", 200, 224, 235.5),
            new Lesson(Skill.Hold, 260, 281, "<color=#D4DDF2>Hold</color>\n跟着白圈从头滑到尾。", 264, 288, 303)
        };

        internal static Lesson At(double beat)
        {
            foreach (var lesson in Lessons)
                if (beat >= lesson.Start && beat < lesson.End) return lesson;
            return null;
        }
    }
}
