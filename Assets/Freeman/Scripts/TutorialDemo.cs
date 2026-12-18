using System;
using UnityEngine;
using Lesson = Freeman.RhythmTutorial.Lesson;
using Skill = Freeman.RhythmTutorial.Skill;

namespace Freeman
{
    // A purely visual replay. Positions and audio crossings are sampled from the song clock;
    // no synthetic hands, hits or notes enter the player's judge.
    internal sealed class TutorialDemo
    {
        readonly RhythmGame game;
        readonly Beatmap map;
        readonly Transform stage, root, captions;
        readonly TutorialFigure figure;
        readonly ChartHandPath[] paths;
        readonly AudioSource sound;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Glyph[] glyphs;
        readonly float size, stride;
        Lesson current;
        Quaternion unturn;
        Vector3 origin;
        double previousBeat = double.NaN;

        sealed class Glyph
        {
            internal readonly Beatmap.Note Note;
            internal readonly RhythmNoteVisuals.Head Head;
            internal readonly LineRenderer Ribbon, Cursor, Halo;

            internal Glyph(Beatmap.Note note, Transform parent, Material tap, Material flick, Material neutral, float radius)
            {
                Note = note;
                Head = new RhythmNoteVisuals.Head(parent, RhythmNoteVisuals.MaterialFor(note, tap, flick),
                    note.Swing.HasValue, radius, null);
                Head.Glyph.gameObject.SetActive(false);
                if (!note.Swing.HasValue)
                    Halo = RhythmNoteVisuals.Shape("Soft edge", Head.Glyph, tap, false, radius * .70f, radius);
                if (note.Hold.Length == 0) return;
                Ribbon = RhythmStage.MakeLine("Demo ribbon", neutral, parent, RhythmNoteVisuals.HoldRibbonWidthAt(radius), 2);
                Cursor = RhythmNoteVisuals.Shape("Demo cursor", parent, neutral, false, .009f, radius);
                Ribbon.enabled = Cursor.enabled = false;
            }

            internal void Hide()
            {
                Head.Glyph.gameObject.SetActive(false);
                if (Ribbon) Ribbon.enabled = Cursor.enabled = false;
            }
        }

        internal TutorialDemo(RhythmGame game, Transform stage, Material tap, Material flick, Material neutral, Transform captions)
        {
            this.game = game;
            this.stage = stage;
            map = game.Map;
            size = game.reach;
            // Compress the instructor's walk in small viewing cones, keeping the
            // strike distance and music tempo unchanged.
            stride = Mathf.Min(game.Stride, size * .55f);
            root = new GameObject("Tutorial demonstration").transform;
            root.SetParent(stage, false);
            root.gameObject.SetActive(false);
            this.captions = captions;
            captions.SetParent(root, false);
            captions.localScale = Vector3.one * (.002f * size);
            sound = root.gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0;
            figure = new TutorialFigure(root, neutral, size);
            paths = new[] { new ChartHandPath(map, false, size, stride), new ChartHandPath(map, true, size, stride) };
            var notes = new System.Collections.Generic.List<Glyph>();
            float radius = Mathf.Clamp(RhythmRoom.NoteRadius, size * .065f, size * .11f);
            foreach (var lesson in RhythmTutorial.Lessons)
                foreach (var note in map.Notes)
                    if (lesson.Includes(note)) notes.Add(new Glyph(note, root, tap, flick, neutral, radius));
            glyphs = notes.ToArray();
        }

        // Preserve screen X/Y. Reflect depth, including the depth component of
        // the flick vector, so the instructor reaches towards the viewer.
        Vector3 Mirror(Vector3 offset)
        {
            var p = unturn * offset;
            p.z = -p.z;
            return p;
        }

        Vector3 Local(Vector3 point) => Mirror(point - origin);
        Vector3 Target(Beatmap.Note note, double beat) => Local(map.WorldPosition(note, beat, size, stride));

        void Place(Lesson lesson)
        {
            double first = lesson.Kind == Skill.Move ? 124 : lesson.SourceStart;
            origin = map.TrailPosition(first, stride);
            var heading = Quaternion.Euler(0, (float)map.TrailAt(first).Heading, 0);
            unturn = Quaternion.Inverse(heading);
            var forward = stage.rotation * heading;
            var center = game.head.position + forward * (Vector3.forward * (2 * size));
            center.y = stage.position.y;
            var tilt = lesson.Kind == Skill.Move ? Quaternion.Euler(0, -55, 0) : Quaternion.identity;
            root.SetPositionAndRotation(center, forward * tilt);

            // Keep the text beside the whole demonstration, independent of the
            // walking pose and the instructor's turn in the movement lesson.
            var facing = forward * Quaternion.Euler(0, 35, 0);
            var offset = (facing * Vector3.forward - forward * Vector3.forward) * (2 * size);
            captions.SetPositionAndRotation(center + offset + Vector3.up * (.29f * size), facing);
        }

        internal static bool Crossed(double previous, double now, double hit, double bpm) =>
            previous < hit && now >= hit && (now - previous) * 60 / bpm <= .10;

        internal void Render(Lesson lesson, double beat, bool playing, float floorY)
        {
            if (lesson != current)
            {
                foreach (var g in glyphs) g.Hide();
                current = lesson;
                previousBeat = double.NaN;
                if (lesson != null) Place(lesson);
            }
            bool visible = playing && lesson != null;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible) { previousBeat = double.NaN; return; }

            double source = lesson.SourceBeat(beat);
            float alpha = lesson.Opacity(beat);
            var center = lesson.Kind == Skill.Move ? Local(map.TrailPosition(source, stride)) : Vector3.zero;
            var left = center + figure.Rest(-1);
            var right = center + figure.Rest(1);
            if (lesson.Kind == Skill.Welcome)
            {
                float wave = Mathf.Sin((float)beat * Mathf.PI);
                right = Vector3.Lerp(right, new Vector3(.42f + .14f * wave, .42f, -.15f) * size,
                    Mathf.SmoothStep(0, 1, (float)Math.Min(beat, 7 - beat)));
            }
            else
            {
                float leftWeight = 0, rightWeight = 0;
                foreach (var glyph in glyphs)
                {
                    var note = glyph.Note;
                    if (!lesson.Includes(note)) continue;
                    double until = (note.Beat - source) * 60 / map.Bpm;
                    double after = (source - note.EndBeat) * 60 / map.Bpm;
                    if (until > map.ApproachSeconds || after > .45) { glyph.Hide(); continue; }
                    float weight = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(.105f, .43f, (float)Math.Max(until, after)));
                    if (note.RightHand) rightWeight = Mathf.Max(rightWeight, weight);
                    else leftWeight = Mathf.Max(leftWeight, weight);
                    Draw(glyph, source, until, alpha);
                    if (Crossed(previousBeat, source, note.Beat, map.Bpm) && game.hitSoundVolume > 0)
                    {
                        var clip = game.HitSoundFor(note, note.Hold.Length > 1 ? Judgement.HoldStart : Judgement.Perfect);
                        if (clip) sound.PlayOneShot(clip, game.hitSoundVolume * .4f);
                    }
                }
                if (leftWeight > 0 && paths[0].TryPosition(source, 1, out var p)) left = Vector3.Lerp(left, Local(p), leftWeight);
                if (rightWeight > 0 && paths[1].TryPosition(source, 1, out var q)) right = Vector3.Lerp(right, Local(q), rightWeight);
            }
            figure.Pose(center, center.magnitude, floorY - root.position.y, left, right, alpha);
            previousBeat = source;
        }

        void Draw(Glyph glyph, double source, double until, float alpha)
        {
            var note = glyph.Note;
            bool flick = note.Swing.HasValue;
            var pos = Target(note, note.Beat);
            var transform = glyph.Head.Glyph;
            transform.localPosition = pos;
            var normal = Mirror(RhythmNoteVisuals.Rotation(map, note, note.Beat, size) * Vector3.forward);
            transform.localRotation = Quaternion.LookRotation(-normal,
                flick ? Mirror(map.WorldSwingDirection(note)) : Vector3.up);
            var anim = new RhythmNoteVisuals.Animation();
            if (until <= 0) anim.OnJudged(Judgement.Perfect, 0);
            var f = RhythmNoteVisuals.Evaluate(until, map.ApproachSeconds, -until, anim, flick);
            float opacity = f.Alpha * alpha;
            glyph.Head.Draw(new RhythmNoteVisuals.Frame(f.Visible, f.ApproachVisible, f.White,
                opacity * (flick ? .72f : .35f), f.ApproachScale, f.WidthScale, 0), block);
            if (glyph.Halo) RhythmNoteVisuals.SetOpacity(glyph.Halo, IceNoteSkin.Blue, opacity * .09f, block);
            if (!glyph.Ribbon) return;
            // These four source Holds are straight, each with exactly two points.
            glyph.Cursor.enabled = until <= 0 && source < note.EndBeat;
            glyph.Ribbon.enabled = source < note.EndBeat;
            var cursor = Target(note, source);
            glyph.Ribbon.SetPosition(0, cursor);
            glyph.Ribbon.SetPosition(1, Target(note, note.EndBeat));
            glyph.Cursor.transform.localPosition = cursor;
            glyph.Cursor.transform.rotation = game.head.rotation;
            RhythmNoteVisuals.SetOpacity(glyph.Ribbon, Color.white, alpha * .4f *
                RhythmNoteVisuals.Opacity(until, map.ApproachSeconds), block);
            RhythmNoteVisuals.SetOpacity(glyph.Cursor, Color.white, alpha, block);
        }
    }
}
