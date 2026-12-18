using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using static Freeman.WorkshopProject;

namespace Freeman.Tests
{
    public sealed class WorkshopTests
    {
        static RhythmRoomArea Room()
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, Vector3.forward * 4, Vector3.right * 4, out var area), Is.True);
            return area;
        }

        static WorkshopProject Project(string title = "音乐", string audio = "audio.wav", double end = 3)
        {
            var project = NewSong(title, audio, new Vector3(1, 1.65f, 1), .7f);
            project.end = end;
            return project;
        }

        [Test]
        public void WorkshopGridFollowsTheSphereAndShrinksAfterDeletingKeys()
        {
            var project = Project();
            project.sphere.Set(1, new Vector3(-3, 1, -8), 0);
            project.sphere.Set(2, new Vector3(12, 1, 3), 0);
            var bounds = project.DisplayBounds();
            Assert.That(bounds.xMin, Is.EqualTo(-5.7f).Within(.001));
            Assert.That(bounds.yMin, Is.EqualTo(-10.7f).Within(.001));
            Assert.That(bounds.xMax, Is.EqualTo(14.7f).Within(.001));
            project.sphere.Keys.RemoveAt(2);
            Assert.That(project.DisplayBounds().xMax, Is.EqualTo(3.7f).Within(.001));
        }

        [Test]
        public void FreeWorkshopOnlyRemovesHorizontalBounds()
        {
            var field = RhythmRoomArea.FreeWorkshop(new Vector3(8, 2, -6), 90, .5f);
            Assert.That(field.Origin, Is.EqualTo(new Vector3(8, .5f, -6)));
            Assert.That(Vector3.Distance(field.ToWorld(Vector2.up), new Vector3(9, .5f, -6)), Is.LessThan(.0001f));
            Assert.That(Inside(field, new Vector3(-1000000, 0, 2000000)), Is.True);
            Assert.That(Inside(field, Vector3.down), Is.False);
            Assert.That(Inside(field, new Vector3(float.NaN, 1, 1)), Is.False);
            Assert.That(Inside(field, new Vector3(1, 1, float.PositiveInfinity)), Is.False);
            var project = Project();
            project.sphere.Set(.8, new Vector3(-38, 1, 24), 0);
            project.sphere.Set(2, new Vector3(120, 1, -140), 0);
            var hold = new Note { kind = NoteKind.Hold, time = .1, position = Vector3.one };
            hold.path.Add(new Point { time = .8, position = new Vector3(-38, 1, 24) });
            hold.path.Add(new Point { time = 2, position = new Vector3(120, 1, -140) });
            project.notes.Add(hold);
            project.notes.Add(new Note { kind = NoteKind.Flick, time = .8, parent = hold.id });
            var map = project.ToBeatmap(field, 3);
            Assert.That(map.WorldPosition(map.Notes[0], .8, .7f), Is.EqualTo(hold.path[0].position));
            Assert.That(map.Notes[1].Position, Is.EqualTo(hold.path[0].position));
            Assert.Throws<InvalidOperationException>(() => project.ToBeatmap(Room(), 3));
        }

        [Test]
        public void AuthorFacingUsesRoomUpAndWorksAboveBelowAndBehind()
        {
            var eye = new Vector3(1, 1.65f, 2);
            foreach (var delta in new[] { Vector3.up, Vector3.down, Vector3.back, new Vector3(-.4f, .6f, -.1f) })
            {
                var facing = FacingFrom(eye, eye + delta);
                Assert.That(Vector3.Distance(facing * Vector3.forward, delta.normalized), Is.LessThan(.0001f));
                Assert.That(Mathf.Abs((facing * Vector3.right).y), Is.LessThan(.0001f));
                Assert.That((facing * Vector3.up).y, Is.GreaterThanOrEqualTo(-.0001f));
            }
            Assert.That(FacingFrom(eye, eye), Is.EqualTo(Quaternion.identity));
        }

        [Test]
        public void WorkshopRequiresASphere()
        {
            Assert.Throws<FormatException>(() => WorkshopChart.Decode("{\"version\":1}"));
            Assert.False(new WorkshopProject { end = 3 }.Validate(3));
        }

        [Test]
        public void CroppedChartUsesMetresAndKeepsOrientationAndStrikeIndependent()
        {
            var project = Project();
            Assert.That(project.SetRange(8, 18, 30), Is.True);
            project.notes.Add(new Note { time = 3, position = Vector3.one });
            var pose = Quaternion.Euler(13, 32, 0);
            var strike = pose * Vector3.right;
            project.notes.Add(new Note { time = 11, angles = new Vector2(32, 13), swing = 90, kind = NoteKind.Flick });

            var map = project.ToBeatmap(Room(), 30);
            Assert.That(map.AudioStart, Is.EqualTo(8));
            Assert.That(map.AudioEnd, Is.EqualTo(18));
            Assert.That(map.EndBeat, Is.EqualTo(10));
            Assert.That(map.Notes.Length, Is.EqualTo(1));
            var note = map.Notes[0];
            Assert.That(map.BeatToSeconds(note.Beat), Is.EqualTo(3));
            Assert.That(map.WorldPosition(note, note.Beat, .3f, 2), Is.EqualTo(project.notes[1].position));
            Assert.That(Vector3.Distance(map.WorldSwingDirection(note), strike), Is.LessThan(.0001f));
            Assert.That(Vector3.Distance(RhythmNoteVisuals.Rotation(map, note, note.Beat, .3f) * Vector3.forward,
                pose * Vector3.forward), Is.LessThan(.0001f));
        }

        [Test]
        public void AttachedNotesFollowEditedSegmentsAndAreExcludedWithTheirTrimmedHold()
        {
            var project = Project(end: 9);
            project.start = 1;
            var hold = new Note { kind = NoteKind.Hold, time = 2 };
            hold.path.Add(new Point { time = 6, angles = new Vector2(60, 0) });
            var attached = new Note { time = 3, parent = hold.id };
            project.notes.Add(hold);
            project.notes.Add(attached);
            project.Resolve();
            Vector3 At(double time, float x, float y) => project.sphere.Position(time, new Vector2(x, y));
            Assert.That(hold.Sample(4), Is.EqualTo(At(4, 30, 0)));
            Assert.True(hold.SetPoint(4, At(4, 30, 30)));
            Assert.True(hold.SetPoint(3, At(3, 15, 30)));

            var map = project.ToBeatmap(Room(), 15);
            foreach (var note in map.Notes)
                Assert.Less(Vector3.Distance(map.WorldPosition(note, 2, .7f), At(3, 15, 30)), .0001f);
            Assert.Less(Vector3.Distance(hold.Sample(5), At(5, 45, 15)), .0001f);
            Assert.That(project.MoveTime(hold, 3), Is.True);
            Assert.That(attached.time, Is.EqualTo(4));
            Assert.That(project.SetRange(3.5, 12, 15), Is.True);
            Assert.Throws<InvalidOperationException>(() => project.ToBeatmap(Room(), 15));
        }

        [Test]
        public void LocalLibraryReopensLatestSavedProject()
        {
            string root = Path.Combine(Path.GetTempPath(), "freeman-workshop-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var library = new WorkshopLibrary(root);
                string folder = library.NewFolder();
                var project = Project("初版", "audio.mp3", 12);
                project.notes.Add(new Note { time = 4.25, position = Vector3.one });
                WorkshopLibrary.Save(folder, project);
                project.title = "新版";
                WorkshopLibrary.Save(folder, project);

                Assert.That(library.Projects(), Is.EqualTo(new[] { folder }));
                var loaded = WorkshopLibrary.Read(folder);
                Assert.That(loaded.Validate(12), Is.True);
                Assert.That(loaded.title, Is.EqualTo("新版"));
                Assert.That(loaded.notes[0].time, Is.EqualTo(4.25));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [UnityTest]
        public IEnumerator WindowStaysAnchoredFacingThePlayerAndScrubsAtTheVisibleTime()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var head = new GameObject("Head").transform;
            head.position = new Vector3(1, 1.6f, 1);
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Freeman/Materials/Guide.mat");
            var panel = new WorkshopPanel(head, material, Resources.Load<Font>("FreemanUI/NotoSansSC-Regular"));
            try
            {
                var root = GameObject.Find("Workshop controls").transform;
                var handle = root.Find("Drag handle");
                var original = root.position;
                var press = new WorkshopHandInput(true, true, true);
                var hold = new WorkshopHandInput(true, true, false);
                var release = new WorkshopHandInput(true, false, false);
                var origin = head.position + new Vector3(-.2f, -.28f, .23f);
                Ray Aim(Vector3 target) => new Ray(origin, target - origin);
                void NoSeek(float _) => Assert.Fail("Window drag unexpectedly scrubbed the timeline.");
                void CheckFacing()
                {
                    Assert.That(Vector3.Dot(root.forward, (root.position - head.position).normalized), Is.GreaterThan(.9999f));
                    Assert.That(Mathf.Abs(root.right.y), Is.LessThan(.0001f));
                }
                CheckFacing();
                var aim = Aim(handle.position);
                panel.Input(aim, press, 0, NoSeek, NoSeek);
                Assert.That(panel.Moving, Is.True);
                Assert.That(Vector3.Distance(original, root.position), Is.LessThan(.0001f));
                float depth = Vector3.Distance(handle.position, origin);
                var movedAim = Aim(handle.position + new Vector3(.6f, -.26f, 0));
                panel.Input(movedAim, hold, 0, NoSeek, NoSeek);
                Assert.That(Vector3.Distance(movedAim.GetPoint(depth), handle.position), Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(original, root.position), Is.GreaterThan(.4f));
                panel.Input(movedAim, hold, 1, NoSeek, NoSeek);
                Assert.That(Vector3.Distance(handle.position, origin), Is.GreaterThan(depth));
                panel.Input(movedAim, release, 0, NoSeek, NoSeek);
                var moved = root.position;
                head.position += Vector3.right;
                head.rotation = Quaternion.Euler(20, 64, 5);
                panel.Input(aim, hold, 0, NoSeek, NoSeek);
                Assert.That(root.position, Is.EqualTo(moved));
                Assert.That(panel.Moving, Is.False);
                CheckFacing();
                var front = head.position;
                head.position = moved + new Vector3(.13f, -.7f, .9f);
                panel.Input(default, default, 0, NoSeek, NoSeek);
                CheckFacing();
                Assert.That(root.position, Is.EqualTo(moved));
                head.position = front;
                panel.Input(default, default, 0, NoSeek, NoSeek);
                CheckFacing();

                panel.Input(Aim(handle.position), press, 0, NoSeek, NoSeek);
                panel.Input(aim, default, 0, NoSeek, NoSeek);
                panel.Input(aim, hold, 0, NoSeek, NoSeek);
                Assert.That(panel.Moving, Is.False);
                Assert.That(root.position, Is.EqualTo(moved));
                panel.Recenter();
                Assert.That(root.position.y, Is.EqualTo(head.position.y - .175f).Within(.001f));
                CheckFacing();
                Assert.That(Vector3.Dot(head.forward, root.forward), Is.GreaterThan(.8f));

                panel.SetWaveform(new float[] { .1f, .7f, .3f });
                panel.Display("测试", "", "", 0, 8, 0, 8, 8, 0);
                panel.SetPlayhead(0);
                var pinned = root.position;
                var timeline = root.Find("Editor/Timeline");
                origin = head.position;
                float fraction = -1;
                float shift = 0;
                panel.Input(Aim(timeline.position), press, 0, NoSeek, delta => shift += delta);
                panel.Input(Aim(timeline.position + root.right * .003f), hold, 0, NoSeek, delta => shift += delta);
                Assert.That(shift, Is.Zero);
                panel.Input(Aim(timeline.position), release, 0, value => fraction = value, NoSeek);
                Assert.That(fraction, Is.EqualTo(.5f).Within(.001f));
                panel.Input(Aim(timeline.position), press, 0, NoSeek, delta => shift += delta);
                panel.Input(Aim(timeline.position - root.right * .00105f * 219), hold, 0, NoSeek, delta => shift += delta);
                Assert.That(panel.Panning, Is.True);
                Assert.That(shift, Is.EqualTo(.25f).Within(.001f));
                panel.Input(Aim(timeline.position + root.right * .00105f * 219), hold, 0, NoSeek, delta => shift += delta);
                Assert.That(shift, Is.EqualTo(-.25f).Within(.001f));
                panel.Input(Aim(timeline.position), release, 0, NoSeek, NoSeek);
                Assert.That(panel.AdjustingTime, Is.False);
                var ruler = root.TransformPoint(new Vector3(0, 141, 0));
                panel.Input(Aim(ruler), press, 0, value => fraction = value, NoSeek);
                Assert.That(fraction, Is.EqualTo(.5f).Within(.001f));
                panel.Input(Aim(handle.position + root.right * .6f), hold, 0, value => fraction = value, NoSeek);
                Assert.That(fraction, Is.EqualTo(1));
                Assert.That(panel.Moving, Is.False);
                Assert.That(root.position, Is.EqualTo(pinned));
                panel.SetVisible(false);
                panel.SetVisible(true);
                panel.Input(Aim(timeline.position), hold, 0, NoSeek, NoSeek);
                Assert.That(panel.Dragging, Is.False);

                panel.Display("测试", "", "", 2, 85, 60, 65, 90, 2);
                panel.SetPlayhead(61.25);
                var tag = (RectTransform)root.Find("Editor/Time tag");
                var cursor = (RectTransform)root.Find("Editor/Playhead");
                Assert.That(tag.GetComponentInChildren<Text>().text, Is.EqualTo("01:01.25"));
                Assert.That(WorkshopPanel.Clock(59.999), Is.EqualTo("01:00.00"));
                Assert.That(cursor.anchoredPosition.x, Is.EqualTo(-219).Within(.001f));
                Assert.That(tag.anchoredPosition.x, Is.EqualTo(cursor.anchoredPosition.x));
                panel.SetPlayhead(60);
                Assert.That(tag.anchoredPosition.x + tag.rect.xMin, Is.EqualTo(cursor.anchoredPosition.x));
                panel.Input(Aim(tag.position), press, 0, value => fraction = value, NoSeek);
                Assert.That(fraction, Is.EqualTo(0).Within(.001f), "Grabbing a clamped time label should not jump.");
                panel.Input(Aim(tag.position + root.right * .00105f * 438), hold, 0, value => fraction = value, NoSeek);
                Assert.That(fraction, Is.EqualTo(.5f).Within(.001f));
                panel.Input(aim, default, 0, NoSeek, NoSeek);
                panel.SetPlayhead(65);
                Assert.That(tag.anchoredPosition.x + tag.rect.xMax, Is.EqualTo(cursor.anchoredPosition.x));
            }
            finally
            {
                panel.Dispose();
                UnityEngine.Object.Destroy(head.gameObject);
            }
            yield return new ExitPlayMode();
        }

        static RhythmGame CreatePreviewGame()
        {
            var owner = new GameObject("Workshop offline test");
            owner.SetActive(false);
            var game = owner.AddComponent<RhythmGame>();
            game.previewRoom = true;
            game.head = new GameObject("Head", typeof(Camera), typeof(AudioListener)).transform;
            game.head.SetParent(owner.transform);
            game.leftController = new GameObject("Left").transform;
            game.leftController.SetParent(owner.transform);
            game.rightController = new GameObject("Right").transform;
            game.rightController.SetParent(owner.transform);
            const string materials = "Assets/Freeman/Materials/";
            game.leftMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Left Cyan.mat");
            game.rightMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Right Coral.mat");
            game.neutralMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Guide.mat");
            game.floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Stage.mat");
            game.hitParticleMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Hit Geometry.mat");
            game.handDotShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Freeman/Shaders/HandDot.shader");
            owner.SetActive(true);
            return game;
        }

        internal static void WriteTestAudio(string path, int seconds = 2)
        {
            const int rate = 8000;
            int frames = rate * seconds;
            using var output = new BinaryWriter(File.Create(path));
            output.Write(new[] { 'R', 'I', 'F', 'F' }); output.Write(36 + frames * 2);
            output.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); output.Write(16);
            output.Write((short)1); output.Write((short)1); output.Write(rate); output.Write(rate * 2);
            output.Write((short)2); output.Write((short)16);
            output.Write(new[] { 'd', 'a', 't', 'a' }); output.Write(frames * 2);
            for (int i = 0; i < frames; i++) output.Write((short)(Math.Sin(i * .35) * 5000));
        }

        [Test]
        public void ScrubAudioResamplesTheTraversedIntervalInBothDirections()
        {
            // Encoded sample value is song time, with opposite signs on left/right.
            const int rate = 8000;
            var clip = AudioClip.Create("Stereo ramp", rate, 2, rate, false);
            try
            {
                var ramp = new float[rate * 2];
                for (int i = 0; i < rate; i++)
                {
                    ramp[i * 2] = i / (float)rate;
                    ramp[i * 2 + 1] = -ramp[i * 2];
                }
                Assert.That(clip.SetData(ramp, 0), Is.True);
                var audio = new WorkshopScrubBuffer(rate);
                audio.Bind(clip);
                var output = new float[320];
                void Sweep(double from, double to, double midpoint)
                {
                    Assert.That(audio.Write(from, to, .02), Is.True);
                    audio.Read(output, 2);
                    Assert.That(output[160], Is.EqualTo(midpoint).Within(.001));
                    Assert.That(output[161], Is.EqualTo(-midpoint).Within(.001));
                    Assert.That(Math.Sign(output[240] - output[80]), Is.EqualTo(Math.Sign(to - from)));
                }
                Sweep(.25, .27, .26);    // 1x
                Sweep(.27, .28, .275);   // 0.5x
                Sweep(.8, .76, .78);     // -2x
                Sweep(1, .98, .99);      // Reverse at the last sample must not wrap to the start.
                Sweep(.02, .94, .86);    // A fast sweep follows the destination at bounded pitch.
                Sweep(.94, .1, .18);
                Assert.That(audio.Write(.1, .1, .02), Is.False);
                audio.Read(output, 2);
                Assert.That(output.Skip(32), Is.All.EqualTo(0f));
                Assert.That(audio.Write(.1, .11, .02), Is.True);
                audio.Stop();
                audio.Read(output, 2);
                Assert.That(output, Is.All.EqualTo(0f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        [Test]
        public void ScrubMixerResamplesMonoAcrossUpdatesAndDropsOldAudioAfterInterrupts()
        {
            var clip = AudioClip.Create("Mono", 8000, 1, 8000, false);
            try
            {
                Assert.That(clip.SetData(Enumerable.Repeat(.4f, 8000).ToArray(), 0), Is.True);
                var audio = new WorkshopScrubBuffer(48000);
                audio.Bind(clip);
                var output = new float[2048];
                for (int i = 0; i < 48; i++)
                {
                    double from = i % 2 == 0 ? .1 : .3;
                    Assert.That(audio.Write(from, from + .01, 512d / 48000), Is.True);
                    Assert.That(audio.Write(from + .01, from + .02, 512d / 48000), Is.True);
                    audio.Read(output, 2);
                    Assert.That(output[512], Is.EqualTo(.4f).Within(.001));
                    Assert.That(output[513], Is.EqualTo(output[512]));
                    Assert.That(output[2047], Is.EqualTo(output[512]));
                }
                audio.Stop();
                audio.Read(output, 2);
                Assert.That(output, Is.All.EqualTo(0f));
                audio.Write(.1, .2, .03);
                audio.Bind(null);
                Assert.That(audio.Write(.1, .2, .03), Is.False);
                audio.Read(output, 2);
                Assert.That(output, Is.All.EqualTo(0f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        [Test]
        public void DragCrossingsIncludeArrivalOnlyOnceAndIgnoreStationaryPointers()
        {
            Assert.That(RhythmWorkshop.Crossed(2, 5, 5), Is.True);
            Assert.That(RhythmWorkshop.Crossed(5, 7, 5), Is.False);
            Assert.That(RhythmWorkshop.Crossed(7, 3, 5), Is.True);
            Assert.That(RhythmWorkshop.Crossed(3, 2, 3), Is.False);
            Assert.That(RhythmWorkshop.Crossed(2, 2, 2), Is.False);
            Assert.That(RhythmWorkshop.Crossed(2, 0, 0), Is.True);
        }

        [UnityTest]
        public IEnumerator TimelineDragMovesWaveformAndPreservesTheNewTimeAtEveryZoom()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return VerifyTimelineDrag();
            yield return new ExitPlayMode();
        }

        static IEnumerator VerifyTimelineDrag()
        {
            var temporary = Path.Combine(Path.GetTempPath(), "freeman-timeline-" + Guid.NewGuid().ToString("N"));
            var library = new WorkshopLibrary(temporary);
            var game = CreatePreviewGame();
            game.tapHitSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Freeman/Content/HitSounds/Tap.wav");
            game.flickHitSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Freeman/Content/HitSounds/Flick.wav");
            game.head.position = game.leftController.position = new Vector3(1, 1.6f, 1);
            var workshop = new RhythmWorkshop(game, Room(), null, library);
            try
            {
                var folder = library.NewFolder();
                var data = Project("时间轴", "audio.wav", 120);
                data.notes.Add(new Note { time = 20, position = Vector3.one });
                data.notes.Add(new Note { time = 73, position = Vector3.right });
                data.notes.Add(new Note { time = 79, kind = NoteKind.Flick, position = Vector3.left });
                var longNote = new Note { time = 85, kind = NoteKind.Hold, position = Vector3.one };
                longNote.path.Add(new Point { time = 95, position = Vector3.one * 2 });
                data.notes.Add(longNote);
                data.notes.Add(new Note { time = 88, kind = NoteKind.Flick, parent = longNote.id });
                data.notes.Add(new Note { time = 96.5, angles = new Vector2(73, -25) });
                WriteTestAudio(Path.Combine(folder, data.audio), 120);
                data.Resolve();
                WorkshopLibrary.Save(folder, data);
                var scene = GameObject.Find("Workshop preview");
                var dragAudio = GameObject.Find("Workshop drag audio").GetComponent<AudioSource>();
                var hits = scene.GetComponents<AudioSource>()[1];
                LineRenderer[] Flashes() => scene.GetComponentsInChildren<LineRenderer>()
                    .Where(line => line.enabled && line.transform.localScale.x > 1 &&
                        (line.name == "Workshop tap" || line.name == "Workshop flick")).ToArray();
                var root = GameObject.Find("Workshop controls").transform;
                var cursor = (RectTransform)root.Find("Editor/Playhead");
                var clock = root.Find("Editor/Time tag/Current time").GetComponent<Text>();
                var start = root.Find("Editor/Visible start").GetComponent<Text>();
                var press = new WorkshopHandInput(true, true, true);
                var hold = new WorkshopHandInput(true, true, false);
                var release = new WorkshopHandInput(true, false, false);
                void Aim(Vector3 target, WorkshopHandInput left)
                {
                    game.leftController.LookAt(target);
                    workshop.Update(left, default, true, false, false, Vector2.zero, false, false);
                }
                void Wave(float x, WorkshopHandInput input) => Aim(root.TransformPoint(new Vector3(x, 77, 0)), input);
                void Click(string path)
                {
                    var target = root.Find(path).position;
                    Aim(target, press);
                    Aim(target, release);
                }
                Click("Welcome/Library");
                double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (!workshop.CanLeave && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Wave(0, release);
                Assert.That(clock.text, Is.EqualTo("00:00.00"));
                Wave(0, press);
                Assert.That(clock.text, Is.EqualTo("00:00.00"));
                Wave(0, release);
                Assert.That(clock.text, Is.EqualTo("01:00.00"));
                Assert.That(Flashes(), Is.Empty);
                Assert.That(dragAudio.isPlaying || hits.isPlaying, Is.False);
                Wave(219, press);
                Wave(0, hold);
                Assert.That(clock.text, Is.EqualTo("01:30.00"));
                Assert.That(Flashes().Length, Is.EqualTo(4));
                Assert.That(Flashes().Count(line => line.name == "Workshop flick"), Is.EqualTo(2));
                Assert.That(Flashes().Any(line => Vector3.Distance(line.transform.localPosition, longNote.Sample(88)) < .001f), Is.True);
                Assert.That(GameObject.Find("Workshop position at time").transform.localPosition, Is.EqualTo(longNote.Sample(90)));
                Assert.That(dragAudio.isPlaying, Is.True);
                Assert.That(hits.isPlaying, Is.True);
                Assert.That(cursor.anchoredPosition.x, Is.EqualTo(0).Within(.01));
                Wave(0, release);
                Assert.That(cursor.anchoredPosition.x, Is.EqualTo(219).Within(.01));
                Assert.That(start.text, Is.EqualTo("00:00.00"));
                Click("Editor/Zoom");
                Wave(219, press);
                Wave(0, hold);
                Wave(0, release);
                Assert.That(clock.text, Is.EqualTo("01:37.50"));
                Assert.That(start.text, Is.EqualTo("01:22.50"));
                Assert.That(cursor.anchoredPosition.x, Is.EqualTo(0).Within(.01));
                Click("Editor/Zoom");
                double still = Time.unscaledTimeAsDouble + .22;
                while (Time.unscaledTimeAsDouble < still) yield return null;
                Assert.That(dragAudio.isPlaying, Is.False);
                Wave(-219, press);
                Wave(0, hold);
                Assert.That(Flashes().Single().transform.localPosition, Is.EqualTo(data.notes.Last().position));
                Assert.That(dragAudio.isPlaying, Is.True);
                Wave(0, release);
                Assert.That(clock.text, Is.EqualTo("01:36.25"));
                Assert.That(start.text, Is.EqualTo("01:33.75"));
                Click("Editor/Zoom");
                Wave(219, press);
                Wave(-720, hold);
                Assert.That(clock.text, Is.EqualTo("02:00.00"));
                Wave(-720, default); // A lost controller releases the temporary overscroll.
                Assert.That(start.text, Is.EqualTo("00:00.00"));
                Wave(-300, press);
                Wave(710, hold);
                Wave(710, release);
                Assert.That(clock.text, Is.EqualTo("00:00.00"));
                Assert.That(WorkshopLibrary.Read(folder).end, Is.EqualTo(120));
                Assert.That(WorkshopLibrary.Read(folder).notes.Count, Is.EqualTo(data.notes.Count));
                workshop.Suspend();
                Assert.That(dragAudio.isPlaying || hits.isPlaying, Is.False);
                Aim(root.TransformPoint(new Vector3(0, 141, 0)), press);
                Assert.That(dragAudio.isPlaying || hits.isPlaying, Is.False, "Pressing the ruler jumps silently.");
                Aim(root.TransformPoint(new Vector3(219, 141, 0)), hold);
                Assert.That(dragAudio.isPlaying && hits.isPlaying, Is.True);
                still = Time.unscaledTimeAsDouble + .22;
                while (Time.unscaledTimeAsDouble < still)
                {
                    yield return null;
                    Aim(root.TransformPoint(new Vector3(219, 141, 0)), hold);
                }
                Assert.That(dragAudio.isPlaying, Is.False, "Holding the trigger still should go quiet.");
                Assert.That(Flashes(), Is.Empty);
                Aim(root.TransformPoint(new Vector3(0, 141, 0)), hold);
                Assert.That(dragAudio.isPlaying && hits.isPlaying, Is.True);
                Aim(root.TransformPoint(new Vector3(0, 141, 0)), release);
                workshop.Update(release, default, true, true, false, Vector2.zero, false, false);
                Assert.That(dragAudio.isPlaying || hits.isPlaying, Is.False, "Normal play cancels pending drag audio.");
                Assert.That(scene.GetComponent<AudioSource>().isPlaying, Is.True);
                workshop.Suspend();
            }
            finally
            {
                workshop.Dispose();
                UnityEngine.Object.Destroy(game.gameObject);
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            }
        }

        [UnityTest]
        public IEnumerator ProjectDeletionRequiresASeparateConfirmationAndOnlyRemovesTheOpenDraft()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return VerifyProjectDeletion();
            yield return new ExitPlayMode();
        }

        static IEnumerator VerifyProjectDeletion()
        {
            string temporary = Path.Combine(Path.GetTempPath(), "freeman-delete-" + Guid.NewGuid().ToString("N"));
            var library = new WorkshopLibrary(Path.Combine(temporary, "Workshop"));
            var game = CreatePreviewGame();
            game.head.position = new Vector3(1, 1.6f, 1);
            game.leftController.position = game.head.position;
            game.rightController.position = game.head.position + Vector3.forward * .4f;
            var workshop = new RhythmWorkshop(game, Room(), null, library);
            try
            {
                var root = GameObject.Find("Workshop controls").transform;
                var dialog = root.Find("Delete confirmation");
                var press = new WorkshopHandInput(true, true, true);
                var release = new WorkshopHandInput(true, false, false);
                void Frame(WorkshopHandInput left, bool back = false, bool hide = false) =>
                    workshop.Update(left, default, true, false, hide, Vector2.zero, false, back);
                void Click(string path)
                {
                    var button = root.Find(path);
                    Assert.That(button.gameObject.activeInHierarchy, Is.True, path);
                    game.leftController.LookAt(button.position);
                    Frame(press);
                    Frame(release);
                }
                IEnumerator Open()
                {
                    Click("Welcome/Library");
                    double deadline = Time.realtimeSinceStartupAsDouble + 10;
                    while (!workshop.CanLeave && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    Frame(release);
                    Assert.That(root.Find("Editor").gameObject.activeInHierarchy, Is.True);
                    Click("Editor/Project");
                }

                var other = library.NewFolder();
                var current = library.NewFolder();
                var source = Path.Combine(temporary, "original.wav");
                WriteTestAudio(source);
                var data = Project("同名歌曲", "audio.wav", 1.5);
                File.Copy(source, Path.Combine(other, data.audio));
                File.Copy(source, Path.Combine(current, data.audio));
                WorkshopLibrary.Save(other, data);
                File.SetLastWriteTimeUtc(Path.Combine(other, "chart.json"), DateTime.UtcNow.AddDays(-1));
                data.notes.Add(new Note { time = .5, position = Vector3.one });
                WorkshopLibrary.Save(current, data);
                var foreign = new WorkshopLibrary(Path.Combine(temporary, "Other")).NewFolder();
                WorkshopLibrary.Save(foreign, data);
                Assert.Throws<IOException>(() => library.Delete(foreign, out _));
                Assert.That(WorkshopLibrary.Read(foreign).title, Is.EqualTo(data.title));

                yield return Open();
                game.leftController.LookAt(root.Find("Editor/Delete project").position);
                Frame(press);
                Assert.That(dialog.gameObject.activeSelf, Is.True);
                Assert.That(dialog.Find("Project name").GetComponent<Text>().text, Is.EqualTo(data.title));
                Assert.That(dialog.Find("Details").GetComponent<Text>().text, Does.Contain("1 个音符"));
                Assert.That(root.Find("Editor").gameObject.activeSelf, Is.False);
                game.leftController.LookAt(dialog.Find("Delete").position);
                Frame(press); // No release since the first press.
                Frame(release);
                Assert.That(dialog.gameObject.activeSelf, Is.True);
                workshop.Update(release, press, true, true, false, Vector2.right, false, false);
                Assert.That(WorkshopLibrary.Read(current).notes.Count, Is.EqualTo(1));
                Frame(press, back: true); // B takes precedence over a simultaneous confirmation.
                Assert.That(dialog.gameObject.activeSelf, Is.False);
                Assert.That(library.Projects(), Has.Length.EqualTo(2));
                Click("Editor/Delete project");
                Frame(press); // Second click at the original bin position.
                Assert.That(dialog.gameObject.activeSelf, Is.True);
                Click("Delete confirmation/Cancel");
                Assert.That(library.Projects(), Has.Length.EqualTo(2));
                Click("Editor/Delete project");
                Frame(release, hide: true);
                Frame(release, hide: true);
                Assert.That(dialog.gameObject.activeSelf, Is.False);
                Click("Editor/Delete project");
                File.SetLastWriteTimeUtc(Path.Combine(current, "chart.json"), DateTime.UtcNow.AddMinutes(-10));
                Click("Delete confirmation/Delete");
                Assert.That(Directory.Exists(current), Is.True, "A changed draft must not be deleted.");

                Click("Editor/Delete project");
                Click("Delete confirmation/Delete");
                Assert.That(Directory.Exists(current), Is.False);
                Assert.That(library.Projects(), Is.EqualTo(new[] { other }));
                Assert.That(File.ReadAllBytes(Path.Combine(other, data.audio)), Is.EqualTo(File.ReadAllBytes(source)));
                Assert.That(root.Find("Welcome").gameObject.activeSelf, Is.True);
                Assert.That(GameObject.Find("Workshop preview").GetComponent<AudioSource>().clip, Is.Null);
                yield return Open();
                Click("Editor/Delete project");
                Click("Delete confirmation/Delete");
                Assert.That(library.Projects(), Is.Empty);
                Assert.That(File.Exists(source), Is.True);
                Assert.That(root.Find("Welcome").gameObject.activeSelf, Is.True);
            }
            finally
            {
                workshop.Dispose();
                UnityEngine.Object.Destroy(game.gameObject);
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            }
        }

        [UnityTest]
        public IEnumerator LocalAudioCanBeOpenedAndTestedWithoutAHeadset()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = CreatePreviewGame();
            var owner = game.gameObject;

            string folder = Path.Combine(Path.GetTempPath(), "freeman-workshop-smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var project = NewSong("试听", "audio.wav", Vector3.up * 1.65f, .7f);
                WriteTestAudio(Path.Combine(folder, project.audio));

                const BindingFlags field = BindingFlags.NonPublic | BindingFlags.Instance;
                var room = (RhythmRoom)typeof(RhythmGame).GetField("room", field).GetValue(game);
                // The first Update anchors the menu. EnterPlayMode can tick once
                // before the nested coroutine begins, so place the head now.
                game.head.SetPositionAndRotation(new Vector3(-3, 1.6f, 8), Quaternion.Euler(12, 65, 7));
                yield return VerifyFreeWorkshop(game, room, folder, project.audio);
                game.head.SetPositionAndRotation(Vector3.up * 1.65f, Quaternion.identity);
                Assert.That(room.OpenWorkshop(), Is.True);
                var workshop = (RhythmWorkshop)typeof(RhythmRoom).GetField("workshop", field).GetValue(room);
                Assert.That(workshop.Area.IsUnbounded, Is.True);
                var root = GameObject.Find("Workshop controls").transform;
                Assert.That(root.Find("Welcome/Import/Icon").gameObject.activeInHierarchy, Is.True);
                Assert.That(root.Find("Editor").gameObject.activeInHierarchy, Is.False);
                typeof(RhythmWorkshop).GetMethod("LoadAudio", field).Invoke(workshop, new object[] { folder, project, true });
                var busy = typeof(RhythmWorkshop).GetField("busy", field);
                double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while ((bool)busy.GetValue(workshop) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That((bool)busy.GetValue(workshop), Is.False);
                Assert.That(project.end, Is.EqualTo(2).Within(.01));
                Assert.That(File.Exists(Path.Combine(folder, "chart.json")), Is.True);

                Assert.That(project.SetRange(.2, 1.6, 2), Is.True);
                room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false);
                var panel = root.Find("Editor");
                Assert.That(panel.gameObject.activeInHierarchy, Is.True);
                Assert.That(root.Find("Welcome").gameObject.activeInHierarchy, Is.False);
                var tap = panel.Find("Tap/Icon").GetComponent<Image>();
                Assert.That(tap.sprite, Is.Not.Null);
                Assert.That(tap.color.b, Is.GreaterThan(tap.color.r));
                Assert.That(panel.Find("Tap").GetComponentInChildren<Text>(), Is.Null);
                Assert.That(panel.Find("Flick/Icon").GetComponent<Image>().sprite, Is.Not.EqualTo(tap.sprite));
                var left = game.leftController;
                var right = game.rightController;
                left.position = game.head.position + new Vector3(-.25f, -.25f, .2f);
                right.position = game.head.position + new Vector3(.25f, -.25f, .4f);
                var press = new WorkshopHandInput(true, true, true);

                // The left trigger can scrub and pick a tool without stamping a note.
                left.LookAt(panel.Find("Timeline").position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                room.UpdateWorkshop(new WorkshopHandInput(true, false, false), default, false, false, Vector2.zero, false, false);
                left.LookAt(panel.Find("Flick").position);
                room.UpdateWorkshop(new WorkshopHandInput(true, false, false), default, false, false, Vector2.zero, false, false);
                Assert.That(root.Find("Status").GetComponent<Text>().text, Does.Contain("滑击"));
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                Assert.That(project.notes, Is.Empty);

                // Point the right controller through a different tool button. It must still stamp
                // the selected Flick on the sphere, without switching tools or creating a UI ray.
                right.LookAt(panel.Find("Tap").position);
                var tip = right.TransformPoint(Vector3.forward * .08f);
                room.UpdateWorkshop(default, press, false, false, Vector2.zero, false, false);
                Assert.That(project.notes.Count, Is.EqualTo(1));
                Assert.That(project.notes[0].kind, Is.EqualTo(NoteKind.Flick));
                Assert.That(root.Find("Status").GetComponent<Text>().text, Is.Empty);
                var cursor = GameObject.Find("Workshop right placement cursor").GetComponent<LineRenderer>();
                Assert.That(cursor.positionCount, Is.EqualTo(RhythmNoteVisuals.Outline(true).Length));
                Assert.That(project.notes[0].time, Is.EqualTo(1).Within(.001));
                Vector3 center = project.sphere.At(1).Center;
                Assert.That(Vector3.Distance(project.notes[0].position, center), Is.EqualTo(.7f).Within(.001f));
                var original = project.notes[0].facing;
                Assert.That(Vector3.Distance(original * Vector3.forward, (tip - center).normalized), Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(cursor.transform.forward, original * Vector3.forward), Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(project.notes[0].strike, original * Vector3.up), Is.LessThan(.0001f));
                Assert.That(GameObject.Find("Workshop left pointer").GetComponent<LineRenderer>().enabled, Is.False);
                left.LookAt(panel.Find("Path").position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                Assert.That(panel.Find("Draw").gameObject.activeInHierarchy, Is.True);
                Assert.That(panel.Find("Tap").gameObject.activeInHierarchy, Is.False);
                left.LookAt(panel.Find("Project").position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                Assert.That(panel.Find("Save").gameObject.activeInHierarchy, Is.True);
                Assert.That(panel.Find("Draw").gameObject.activeInHierarchy, Is.False);
                room.UpdateWorkshop(default, default, false, true, Vector2.zero, false, false);
                Assert.That(root.gameObject.activeSelf, Is.False);
                var previous = root.position;
                game.head.position += Vector3.right * .4f;
                room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false, recallPanel: true);
                Assert.That(root.gameObject.activeSelf, Is.True);
                Assert.That(root.position.x, Is.EqualTo(previous.x + .4f).Within(.001f));

                left.LookAt(panel.Find("Test").position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                Assert.That(game.State, Is.EqualTo(SessionState.Playing));
                Assert.That(game.Map.AudioStart, Is.EqualTo(.2));
                Assert.That(game.Map.Notes[0].Beat, Is.EqualTo(.8).Within(.001));
                var stage = (RhythmStage)typeof(RhythmGame).GetField("stage", field).GetValue(game);
                var glyph = stage.Root.Find("Note 0 L/Flick silhouette");
                stage.Render(default, default, .75);
                Assert.That(glyph.gameObject.activeInHierarchy, Is.True);
                Assert.That(Vector3.Distance(glyph.forward, original * Vector3.forward), Is.LessThan(.0001f));
                game.head.position += Vector3.right * .5f;
                stage.Render(default, default, .75);
                Assert.That(Vector3.Distance(glyph.forward, original * Vector3.forward), Is.LessThan(.0001f));
                room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, true);
                Assert.That(game.State, Is.EqualTo(SessionState.Ready));
                Assert.That(room.WorkshopActive, Is.True);
                VerifyPlacement(game, room, project, folder, panel);
                VerifyPlayback(room, workshop, project, panel);
            }
            finally
            {
                UnityEngine.Object.Destroy(owner);
                Directory.Delete(folder, true);
            }
            yield return new ExitPlayMode();
        }

        static IEnumerator VerifyFreeWorkshop(RhythmGame game, RhythmRoom room, string folder, string audio)
        {
            const BindingFlags field = BindingFlags.Instance | BindingFlags.NonPublic;
            var head = game.head;
            room.Update(false, false, false, Vector2.zero);
            var guide = head.Find("Boundary guide");
            Assert.That(guide.gameObject.activeSelf, Is.False);
            var entry = game.transform.Find("Freeman Room (Runtime)/Entry space");
            var button = entry.Find("Start menu/Workshop");
            var title = entry.Find("Start menu/Title").GetComponent<EntranceTitle>();
            title.ShowPose(4.85);
            var aim = new Ray(head.position, button.position - head.position);
            room.UpdateWithRays(false, false, false, Vector2.zero, new MenuRay(aim, true), default);
            Assert.That(room.WorkshopActive, Is.True);
            Assert.That(entry.gameObject.activeSelf, Is.False);
            Assert.IsFalse(title.GetComponent<AudioSource>().isPlaying);
            Assert.That(guide.gameObject.activeSelf, Is.False);
            var workshop = (RhythmWorkshop)typeof(RhythmRoom).GetField("workshop", field).GetValue(room);
            Assert.That(workshop.Area.IsUnbounded, Is.True);
            var outline = game.transform.Find("Freeman Room (Runtime)/Measured perimeter").GetComponent<LineRenderer>();
            Assert.That(outline.enabled, Is.False);
            var project = NewSong("自由测试曲", audio, new Vector3(-30, 1.65f, 32), .7f);
            typeof(RhythmWorkshop).GetMethod("LoadAudio", field).Invoke(workshop, new object[] { folder, project, true });
            var busy = typeof(RhythmWorkshop).GetField("busy", field);
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            while ((bool)busy.GetValue(workshop) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That((bool)busy.GetValue(workshop), Is.False);
            var press = new WorkshopHandInput(true, true, true);
            var controls = GameObject.Find("Workshop controls").transform;
            void Click(string path)
            {
                game.leftController.position = head.position;
                game.leftController.LookAt(controls.Find(path).position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                if (room.WorkshopActive)
                    room.UpdateWorkshop(new WorkshopHandInput(true, false, false), default, false, false, Vector2.zero, false, false);
            }

            head.position = workshop.Area.Origin + workshop.Area.Rotation * project.sphere.At(0).Center;
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false, recallPanel: true);
            Click("Editor/Timeline");
            var target = head.position + new Vector3(.2f, -.3f, .6f).normalized * project.sphere.Radius;
            game.rightController.position = target - Vector3.forward * .08f;
            room.UpdateWorkshop(default, press, false, false, Vector2.zero, false, false);
            var note = WorkshopLibrary.Read(folder).notes.Single();
            Assert.That(note.time, Is.EqualTo(1).Within(.001));
            Assert.That(Inside(Room(), note.position), Is.False);
            Assert.That(Vector3.Distance(workshop.Area.Origin + workshop.Area.Rotation * note.position, target), Is.LessThan(.001f));
            var grid = game.transform.Find("Workshop preview/Grid floor");
            var extent = WorkshopLibrary.Read(folder).DisplayBounds();
            Assert.That(grid.localScale.x, Is.EqualTo(extent.width).Within(.001f));
            Assert.That(grid.localScale.y, Is.EqualTo(extent.height).Within(.001f));
            Click("Editor/Test");
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            Assert.That(game.Map.WorkshopBounds, Is.EqualTo(extent));
            head.position += Vector3.right * 100;
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            Assert.That(outline.enabled, Is.False);
            var stage = (RhythmStage)typeof(RhythmGame).GetField("stage", field).GetValue(game);
            stage.Render(default, default, .95);
            Assert.That(Vector3.Distance(stage.Root.Find("Note 0 L").position, target), Is.LessThan(.001f));
            Assert.That(stage.Root.Find("Movement guide"), Is.Null, "Free play has no authored walking path.");
            room.UpdateWorkshop(default, default, true, false, Vector2.zero, false, false);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            room.UpdateWorkshop(default, default, true, false, Vector2.zero, false, false);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, true);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            head.rotation = Quaternion.Euler(0, 125, 0);
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false, recallPanel: true);
            foreach (var tab in new[] { "Project", "Path", "Notes", "Sphere" })
            {
                Click("Editor/" + tab);
                Assert.IsTrue(controls.Find("Editor/Home").gameObject.activeInHierarchy, tab);
            }
            var home = controls.Find("Editor/Home");
            game.leftController.LookAt(home.position);
            room.UpdateWorkshop(new WorkshopHandInput(true, false, false), default, false, false, Vector2.zero, false, false);
            Assert.That(controls.Find("Status").GetComponent<Text>().text, Is.EqualTo("返回主菜单"));
            Click("Editor/Home");
            Assert.That(room.WorkshopActive, Is.False);
            Assert.IsFalse(title.GetComponent<MeshRenderer>().enabled,
                "Returning from the workshop must reset the landed title.");
            yield return null;

            Assert.IsTrue(entry.gameObject.activeInHierarchy);
            var menu = entry.Find("Start menu");
            var position = menu.position;
            Assert.Less(Vector3.Distance(position, head.position + 1.65f * head.forward - .14f * Vector3.up), .001f);
            head.position += Vector3.right;
            room.Update(false, false, false, Vector2.zero);
            Assert.AreEqual(position, menu.position);
            Assert.IsFalse(guide.gameObject.activeSelf);
            Assert.IsFalse(outline.enabled);
            Assert.IsTrue(room.OpenWorkshop());
            controls = GameObject.Find("Workshop controls").transform;
            Click("Welcome/Home");
            Assert.IsFalse(room.WorkshopActive);
            yield return null;
            Assert.IsTrue(room.OpenWorkshop());
            typeof(RhythmRoom).GetField("originChanged", field).SetValue(room, true);
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false);
            room.Update(false, false, false, Vector2.zero);
            Assert.IsFalse(room.WorkshopActive);
            Assert.IsTrue(entry.gameObject.activeInHierarchy);
            Assert.IsFalse(guide.gameObject.activeSelf);
            yield return null;
        }

        static void VerifyPlayback(RhythmRoom room, RhythmWorkshop workshop, WorkshopProject project, Transform panel)
        {
            const BindingFlags field = BindingFlags.NonPublic | BindingFlags.Instance;
            var clock = panel.Find("Time tag/Current time").GetComponent<Text>();
            var playhead = (RectTransform)panel.Find("Playhead");
            var scene = GameObject.Find("Workshop preview");
            LineRenderer[] Cursors() => scene.GetComponentsInChildren<LineRenderer>()
                .Where(x => x.name == "Workshop position at time" && x.enabled).ToArray();
            void Update(bool play = false) => room.UpdateWorkshop(default, default, play, false, Vector2.zero, false, false);
            void Seek(double seconds)
            {
                typeof(RhythmWorkshop).GetMethod("Seek", field).Invoke(workshop, new object[] { seconds });
                Update();
            }

            var first = new Note { kind = NoteKind.Hold, time = .2, position = Vector3.one };
            first.path.Add(new Point { time = .6, position = new Vector3(2, 1, 1) });
            first.path.Add(new Point { time = .95, position = new Vector3(2, 2, 1) });
            var second = new Note { kind = NoteKind.Hold, time = .4, position = new Vector3(1, 2, 2) };
            second.path.Add(new Point { time = .9, position = new Vector3(2, 2, 2) });
            project.notes.Add(first);
            project.notes.Add(second);
            project.Resolve();
            Seek(.5);
            Assert.That(clock.text, Is.EqualTo("00:00.50"));
            var rings = Cursors();
            Assert.That(rings.Length, Is.EqualTo(2));
            Assert.That(rings[0].transform.localPosition, Is.EqualTo(first.Sample(.5)));
            Assert.That(rings[1].transform.localPosition, Is.EqualTo(second.Sample(.5)));
            Update(true);
            // Simulate elapsed audio time even in a batch editor without an audio output.
            typeof(RhythmWorkshop).GetField("playDsp", field).SetValue(workshop, AudioSettings.dspTime - .2);
            Update();
            var now = (double)typeof(RhythmWorkshop).GetField("time", field).GetValue(workshop);
            Assert.That(now, Is.InRange(.69, .89));
            Assert.That(clock.text, Is.EqualTo(WorkshopPanel.Clock(now)));
            Assert.That(playhead.anchoredPosition.x, Is.EqualTo((now / 2 - .5) * 876).Within(.01));
            Assert.That(rings[0].transform.localPosition, Is.EqualTo(first.Sample(now)));
            Assert.That(rings[1].transform.localPosition, Is.EqualTo(second.Sample(now)));
            Update(true);
            Assert.That(clock.text, Is.EqualTo(WorkshopPanel.Clock(now)));
            Seek(1.5);
            Assert.That(Cursors(), Is.Empty);
            Seek(.92);
            Assert.That(Cursors().Single(), Is.SameAs(rings[0]));
        }

        static void VerifyPlacement(RhythmGame game, RhythmRoom room, WorkshopProject project, string folder, Transform panel)
        {
            var press = new WorkshopHandInput(true, true, true);
            var release = new WorkshopHandInput(true, false, false);
            var left = game.leftController;
            var right = game.rightController;
            void Click(string name)
            {
                room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, false);
                var button = panel.Find(name);
                Assert.That(button.gameObject.activeInHierarchy, Is.True, name);
                left.LookAt(button.position);
                room.UpdateWorkshop(press, default, false, false, Vector2.zero, false, false);
                room.UpdateWorkshop(release, default, false, false, Vector2.zero, false, false);
            }
            void Stamp(Vector3 target, Quaternion rotation)
            {
                right.SetPositionAndRotation(target - rotation * Vector3.forward * .08f, rotation);
                room.UpdateWorkshop(default, press, false, false, Vector2.zero, false, false);
                room.UpdateWorkshop(default, release, false, false, Vector2.zero, false, false);
            }
            void CheckFacing(Note note, Vector3 eye)
            {
                var expected = (project.PositionOf(note) - eye).normalized;
                Assert.That(Vector3.Distance(note.facing * Vector3.forward, expected), Is.LessThan(.0001f));
            }

            Click("Notes");
            var eye = project.sphere.At(1).Center;
            var point = eye + new Vector3(.2f, -.3f, .5f);
            var sideways = Quaternion.Euler(0, 90, 0);
            Click("Tap");
            Click("Forward"); // The original Flick already occupies one hand at 1.00.
            Stamp(point, Quaternion.identity);
            Stamp(point, sideways);
            Stamp(point + Vector3.right, sideways);
            Assert.AreEqual(3, project.notes.Count, "Only two attacks fit at 1.01.");
            Assert.AreEqual(3, WorkshopLibrary.Read(folder).notes.Count);
            Assert.AreEqual(HandsFull, panel.parent.Find("Status").GetComponent<Text>().text);
            Click("Hold");
            Stamp(point, sideways);
            Click("Forward");
            Click("Tap");
            CheckFacing(project.notes[1], eye);
            CheckFacing(project.notes[2], eye);
            Click("Flick");
            Stamp(point, Quaternion.identity);
            Stamp(point, Quaternion.Euler(0, 0, -90));
            var flick = project.notes[4];
            CheckFacing(flick, eye);
            Assert.That(Vector3.Distance(project.notes[3].strike, flick.strike), Is.LessThan(.0001f));
            Assert.Zero(WorkshopLibrary.Read(folder).notes[4].swing);
            Click("Strike");
            Stamp(point, sideways);
            CheckFacing(flick, eye);
            game.head.position += Vector3.left * .5f;
            Click("Facing");
            CheckFacing(flick, eye);
            Click("Move");
            Stamp(point + Vector3.up * .4f, Quaternion.identity);
            CheckFacing(flick, eye);
            var saved = WorkshopLibrary.Read(folder).notes[4];
            Assert.AreNotEqual(0, saved.swing);
            Assert.Less(Mathf.Abs(Vector3.Dot(saved.strike, saved.facing * Vector3.forward)), .0001f);

            Click("Forward");
            Click("Hold");
            var firstEye = game.head.position;
            var start = firstEye + new Vector3(-.3f, .1f, .6f);
            Stamp(start, sideways);
            room.UpdateWorkshop(default, default, false, false, Vector2.zero, false, true);
            Assert.IsTrue(room.WorkshopActive, "B cancels an unfinished Hold first.");
            Assert.AreEqual(5, project.notes.Count);
            Stamp(start, sideways);
            game.head.position += Vector3.right * .2f;
            Click("Forward");
            Click("Forward");
            Stamp(start + Vector3.right, Quaternion.identity);
            var hold = project.notes[5];
            CheckFacing(hold, eye);
            Click("Path");
            Click("AttachFlick");
            var onPath = hold.Sample((hold.time + hold.End) / 2);
            Stamp(onPath, sideways);
            var attached = project.notes[6];
            Stamp(onPath, sideways);
            Assert.AreEqual(7, project.notes.Count, "The Hold and first attachment occupy both hands.");
            Assert.That(attached.parent, Is.EqualTo(hold.id));
            Assert.That(Vector3.Distance(project.PositionOf(attached), onPath), Is.LessThan(.0001f));
            CheckFacing(attached, eye);
            Click("Notes");
            Click("Select");
            Stamp(onPath, Quaternion.identity);
            Click("Strike");
            Stamp(onPath, sideways);
            Assert.That(Vector3.Distance(attached.strike, Vector3.ProjectOnPlane(Vector3.right, attached.facing * Vector3.forward).normalized), Is.LessThan(.0001f));
        }
    }
}
