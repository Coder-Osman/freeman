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
    }
}
