using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static Freeman.WorkshopProject;

namespace Freeman.Tests
{
    public class WorkshopSphereTests
    {
        static WorkshopProject Example() => WorkshopChart.Read("Tools/Freeman/example.chart.json");

        [Test]
        public void ProjectResolvesAtNoteTimeIncludingTrimmedAndAttachedNotes()
        {
            var p = Example();
            p.start = 2;
            var map = p.ToBeatmap(RhythmRoomArea.FreeWorkshop(Vector3.zero, 0, 0), 24);
            var center = p.sphere.At(9).Center;
            Assert.That(center, Is.EqualTo(new Vector3(1.2f, 1.6f, 2.5f)));
            Assert.That(map.TrailPosition(7, 1), Is.EqualTo(new Vector3(1.2f, 0, 2.5f)));
            Assert.AreEqual(65, map.TrailAt(7).Heading);
            var hold = map.Notes.Single(n => n.Beat == 6);
            for (double beat = 6; beat <= 8.5; beat += .025)
                Assert.That(Vector3.Distance(map.WorldPosition(hold, beat, 1, 0), p.sphere.At(beat + 2).Center),
                    Is.EqualTo(.7f).Within(.00001f));
            var attached = map.Notes.Single(n => n.Beat == 7.5);
            Assert.AreEqual(map.WorldPosition(hold, 7.5, 1), map.WorldPosition(attached, 7.5, 1));
            var flick = map.Notes.First();
            Assert.That(Vector3.Angle(map.WorldSwingDirection(flick),
                Quaternion.Euler(-27, 51, -40) * Vector3.up), Is.LessThan(.05f));
            var target = p.notes.First(n => n.id == "n6");
            var old = target.position;
            p.sphere.Set(9, center + Vector3.left, 65);
            p.Resolve();
            Assert.Less(Vector3.Distance(old + Vector3.left, target.position), .00001f);
            Assert.True(p.MoveTime(target, 11));
            Assert.That(Vector3.Distance(target.position, p.sphere.At(11).Center), Is.EqualTo(.7f).Within(.00001f));
        }

        [Test]
        public void HoldTakesShortWayAcrossSeamAndStaysOnSurfaceAfterSplit()
        {
            var p = NewSong("球面", "audio.wav", Vector3.up * 1.65f, .7f);
            p.end = 4;
            var hold = new Note { kind = NoteKind.Hold, time = 1, angles = new Vector2(170, 0) };
            hold.path.Add(new Point { time = 3, angles = new Vector2(-170, 0) });
            p.notes.Add(hold);
            p.Resolve();
            var mid = hold.Sample(2);
            Assert.That(mid.z, Is.EqualTo(-.7f).Within(.00001f));
            Assert.True(hold.SetPoint(2, mid));
            p.Resolve();
            Assert.Greater(hold.Curve.Count, 2);
            Assert.That(Vector3.Distance(hold.Sample(2), mid), Is.LessThan(.00001f));
            Assert.That(hold.Curve.All(pt => pt.position.z < -.68f), Is.True);
        }

        [TestCase("\"radius\": 0.70", "\"radius\": 0")]
        [TestCase("\"t\": 4,", "\"t\": 0,")]
        [TestCase("\"parent\": \"h1\"", "\"parent\": \"n1\"")]
        [TestCase("\"y\": 20", "\"y\": -91")]
        [TestCase("\"type\": \"tap\"", "\"type\": \"oops\"")]
        [TestCase("\"x\": -20", "\"xx\": -20")]
        [TestCase("audio.wav", "../audio.wav")]
        public void MalformedExchangeIsRejected(string value, string bad)
        {
            var text = File.ReadAllText("Tools/Freeman/example.chart.json");
            Assert.That(text, Does.Contain(value));
            Assert.Throws<FormatException>(() => WorkshopChart.Decode(text.Replace(value, bad)));
        }

        [Test]
        public void ManualChangeAndImportAreSeparateFromTheOriginalAudioAndChart()
        {
            var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var library = new WorkshopLibrary(root);
            string original = library.NewFolder();
            try
            {
                var p = Example();
                string audio = Path.Combine(original, "audio.wav");
                WorkshopTests.WriteTestAudio(audio, 25);
                WorkshopLibrary.Save(original, p);
                string saved = File.ReadAllText(Path.Combine(original, "chart.json"));
                Assert.That(saved, Does.Not.Contain("facing").And.Not.Contain("position"));
                var changed = WorkshopChart.Decode(saved.Replace("星际漫步","手工编辑").Replace("\"swing\": 40.0", "\"swing\": 125.0"));
                Assert.Throws<FormatException>(() => library.ImportCopy(original, "audio.wav", changed, 1));
                Assert.AreEqual(1, library.Projects().Length);
                string copy = library.ImportCopy(original, "audio.wav", changed, 25);
                Assert.AreNotEqual(copy, original);
                CollectionAssert.AreEqual(File.ReadAllBytes(audio), File.ReadAllBytes(Path.Combine(copy, "audio.wav")));
                Assert.AreEqual(saved, File.ReadAllText(Path.Combine(original, "chart.json")));
                var reopened = WorkshopLibrary.Read(copy);
                Assert.AreEqual("手工编辑", reopened.title);
                Assert.AreEqual(125, reopened.notes[1].swing);
                Assert.AreEqual(40, WorkshopLibrary.Read(original).notes[1].swing);
                Assert.True(reopened.Validate(25));
                Assert.AreEqual(reopened.notes.Count, reopened.ToBeatmap(RhythmRoomArea.FreeWorkshop(Vector3.zero, 0, 0), 25).Notes.Length);
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
