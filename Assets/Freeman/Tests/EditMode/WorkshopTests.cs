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
            var project = new WorkshopProject { start = 0, end = 3 };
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
        public void LegacyFlickKeepsItsStrikeWhenRealigned()
        {
            var old = JsonUtility.FromJson<Note>(@"{""kind"":1,""strike"":{""x"":1,""y"":0,""z"":0},""facing"":{""x"":0,""y"":0,""z"":0,""w"":1}}");
            Assert.That(old.kind, Is.EqualTo(NoteKind.Flick));
            Assert.That(old.facing, Is.EqualTo(Quaternion.identity));
            old.SetFacing(FacingFrom(Vector3.zero, new Vector3(.3f, .8f, 1)));
            Assert.That(old.strike, Is.EqualTo(Vector3.right));
        }

        [Test]
        public void CroppedChartUsesMetresAndKeepsOrientationAndStrikeIndependent()
        {
            var project = new WorkshopProject { title = "音乐", audio = "audio.wav" };
            Assert.That(project.SetRange(8, 18, 30), Is.True);
            project.notes.Add(new Note { time = 3, position = Vector3.one });
            var pose = Quaternion.Euler(13, 32, 0);
            var strike = new Vector3(1, 2, 3).normalized;
            project.notes.Add(new Note { time = 11, position = new Vector3(1, 1.4f, 2), facing = pose, strike = strike, kind = NoteKind.Flick });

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
            var project = new WorkshopProject { start = 1, end = 9 };
            var hold = new Note { kind = NoteKind.Hold, time = 2, position = Vector3.one };
            hold.path.Add(new Point { time = 6, position = new Vector3(3, 1, 1) });
            var attached = new Note { time = 3, parent = hold.id };
            project.notes.Add(hold);
            project.notes.Add(attached);
            Assert.That(hold.Sample(4), Is.EqualTo(new Vector3(2, 1, 1)));
            Assert.That(hold.SetPoint(4, new Vector3(2, 2, 1)), Is.True);
            Assert.That(hold.SetPoint(3, new Vector3(1.5f, 2, 1)), Is.True);

            var map = project.ToBeatmap(Room(), 15);
            Assert.That(map.WorldPosition(map.Notes[0], 2, .7f), Is.EqualTo(new Vector3(1.5f, 2, 1)));
            Assert.That(map.WorldPosition(map.Notes[1], 2, .7f), Is.EqualTo(new Vector3(1.5f, 2, 1)));
            Assert.That(hold.Sample(5), Is.EqualTo(new Vector3(2.5f, 1.5f, 1)));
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
                var project = new WorkshopProject { title = "初版", audio = "audio.mp3", end = 12 };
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
    }
}
