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

        [UnityTest]
        public IEnumerator MoveSphereScrubStampReopenAndPlay()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", flags).GetValue(game);
            game.head.position = Vector3.up * 1.65f;
            room.Update(false, false, false, Vector2.zero);
            Assert.True(room.OpenWorkshop());
            var workshop = (RhythmWorkshop)typeof(RhythmRoom).GetField("workshop", flags).GetValue(room);
            var p = (WorkshopProject)typeof(RhythmWorkshop).GetMethod("NewSong", flags).Invoke(workshop, new object[] { "巡游", "audio.wav" });
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                WorkshopTests.WriteTestAudio(Path.Combine(dir, "audio.wav"));
                typeof(RhythmWorkshop).GetMethod("LoadAudio", flags).Invoke(workshop, new object[] { dir, p, true });
                double limit = Time.realtimeSinceStartupAsDouble + 10;
                while (!workshop.CanLeave && Time.realtimeSinceStartupAsDouble < limit) yield return null;
                Assert.AreEqual(2, p.version);
                var panel = GameObject.Find("Workshop controls").transform.Find("Editor");
                var right = game.rightController;
                var press = new WorkshopHandInput(true, true, true);
                var held = new WorkshopHandInput(true, true, false);
                var release = new WorkshopHandInput(true, false, false);
                void Tick(WorkshopHandInput r = default, WorkshopHandInput l = default) =>
                    room.UpdateWorkshop(l, r, false, false, Vector2.zero, false, false);
                void Click(string name)
                {
                    var button = panel.Find(name);
                    Assert.True(button.gameObject.activeInHierarchy, name);
                    game.leftController.position = game.head.position;
                    game.leftController.LookAt(button.position);
                    Tick(default, press);
                    Tick(default, release);
                }
                void Seek(double t)
                {
                    typeof(RhythmWorkshop).GetMethod("Seek", flags).Invoke(workshop, new object[] { t });
                    Tick();
                }
                Seek(1);
                Click("Sphere");
                right.position = new Vector3(0, 1, .2f);
                Tick(press);
                right.position += Vector3.right;
                Tick(held);
                Tick(release);
                Assert.AreEqual(2, p.sphere.Keys.Count);
                Assert.AreEqual(1, p.sphere.At(1).Center.x);
                Click("Sphere Forward");
                Assert.AreEqual(15, p.sphere.At(1).Heading);
                Seek(.5);
                var globe = GameObject.Find("Note sphere").transform;
                Assert.That(globe.localPosition.x, Is.EqualTo(.5f).Within(.001));
                Tick(press);
                right.position += Vector3.forward;
                Tick(held);
                Tick(); // tracking lost
                Assert.AreEqual(2, p.sphere.Keys.Count);
                Click("Notes");
                Click("Flick");
                right.position = globe.position + .25f * Vector3.forward;
                Tick(press);
                Tick(release);
                var saved = WorkshopLibrary.Read(dir);
                var n = saved.notes.Single();
                Assert.That(n.angles.x, Is.EqualTo(-7.5f).Within(.01));
                Assert.That(Vector3.Distance(globe.localPosition, n.position), Is.EqualTo(saved.sphere.Radius).Within(.001));
                Assert.Less(Vector3.Distance(n.position, GameObject.Find("Workshop right placement cursor").transform.localPosition), .001);
                Click("Test");
                Assert.AreEqual(SessionState.Playing, game.State);
                Assert.Less(Vector3.Distance(n.position, game.Map.WorldPosition(game.Map.Notes.Single(), .5, 1)), .001);
                Assert.IsNotNull(game.Map.Sphere);
            }
            finally
            {
                UnityEngine.Object.Destroy(game.gameObject);
                Directory.Delete(dir, true);
            }
            yield return new ExitPlayMode();
        }
    }
}
