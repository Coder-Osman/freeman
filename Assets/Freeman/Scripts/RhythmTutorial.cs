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
        internal float Stride { get; private set; }
        internal Vector2 Anchor { get; private set; }
        internal Quaternion Facing => Quaternion.Euler(0, (float)Map.TrailAt(Map.StartBeat).Heading, 0);

        internal RhythmTutorial()
        {
            Map = Beatmap.Parse(Load<TextAsset>("index").text, Load<TextAsset>("chart").text);
            Music = Load<AudioClip>("Tutorial");
            if (Music.loadState == AudioDataLoadState.Unloaded) Music.LoadAudioData();
        }

        static T Load<T>(string name) where T : UnityEngine.Object =>
            Resources.Load<T>(Path + name) ?? throw new InvalidOperationException("Missing tutorial resource: " + name);

        // The authored start is off-centre. Fit the actual route and targets relative to it.
        internal bool Place(RhythmRoomArea area, float preferredStride, float reach, double countdown)
        {
            Stride = 0;
            var first = Math.Min(Map.StartBeat, Map.SecondsToBeat(-countdown));
            float radius = RhythmRoomArea.StartRadius;
            int steps = Mathf.RoundToInt((preferredStride > 0 ? preferredStride : .70f) / .05f);
            for (; steps > 0; --steps)
            {
                float stride = steps * .05f;
                var bounds = Map.HorizontalFootprint(stride, reach, first);
                bounds.Expand(2 * RhythmRoom.NoteRadius);
                var start = Map.TrailPosition(Map.StartBeat, stride);
                var min = RhythmRoomArea.Horizontal(bounds.min - start);
                var max = RhythmRoomArea.Horizontal(bounds.max - start);
                var footprint = RhythmRoomArea.Union(new Rect(min, max - min),
                    new Rect(-radius * Vector2.one, 2 * radius * Vector2.one));
                var anchor = area.Interior.center - footprint.center;
                if (!area.Fits(RhythmRoomArea.Translate(footprint, anchor))) continue;
                Anchor = anchor;
                Stride = stride;
                return true;
            }
            return false;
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
            internal string Caption(double beat) => Kind == Skill.Welcome && beat >= 7 ?
                "先看我示范，\n等我退场就轮到你。" : Text;
        }

        // Presentation windows and source ranges are in beats. Move starts walking
        // four beats before its first hit, exactly like the playable chart.
        internal static readonly Lesson[] Lessons =
        {
            new Lesson(Skill.Welcome, 0, 16, "欢迎来到 Freeman！"),
            new Lesson(Skill.Tap, 16, 56, "<color=#73C2FF>Tap</color>\n外圈收拢时打中蓝环。\n左右手都可以。", 24, 64, 92),
            new Lesson(Skill.Move, 96, 118, "<color=#75F5CF>移动 Tap</color>\n沿着通道走，\n边走边打。", 104, 128, 140),
            new Lesson(Skill.Flick, 196, 216, "<color=#FF819E>Flick</color>\n跟着粉色箭头，\n快速划过。", 200, 224, 235.5),
            new Lesson(Skill.Hold, 260, 281, "<color=#D4DDF2>Hold</color>\n跟着白圈从头滑到尾。\n有箭头就先顺着划。", 264, 288, 303)
        };

        internal static Lesson At(double beat)
        {
            foreach (var lesson in Lessons)
                if (beat >= lesson.Start && beat < lesson.End) return lesson;
            return null;
        }
    }
}
