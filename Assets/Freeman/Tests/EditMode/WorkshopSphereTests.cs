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
        [Test]
        public void TwoHandsIncludeSustainedHoldsAndRejectRetimingWithoutChangingTheDraft()
        {
            var p = NewSong("双押", "audio.wav", Vector3.up * 1.65f, .7f);
            p.end = 8;
            var hold = new Note { kind = NoteKind.Hold, time = 1 };
            hold.path.Add(new Point { time = 2 });
            hold.path.Add(new Point { time = 3 });
            var attached = new Note { kind = NoteKind.Flick, time = 2, parent = hold.id };
            var later = new Note { time = 4 };
            p.notes.AddRange(new[] { hold, attached, new Note { time = 3 }, later, new Note { time = 4 } });
            Assert.True(p.Validate(8));
            Assert.AreEqual(2, p.HandsAt(2));
            Assert.AreEqual(1, p.HandsAt(3), "The tail releases one hand.");
            Assert.False(p.FitsHands(new Note { time = 2 }));
            Assert.True(p.FitsHands(new Note { time = 2.01 }));
            Assert.True(p.FitsHands(new Note { time = 3 }));
            Assert.False(p.SetHoldEnd(hold, 5), "Cannot span the double at 4.");
            Assert.False(p.MoveTime(later, 2));
            Assert.False(p.MoveTime(hold, 2), "Its attached Flick would coincide with the Tap at 3.");
            Assert.AreEqual(1, hold.time);
            Assert.AreEqual(2, attached.time);
            Assert.AreEqual(3, hold.End);
            Assert.AreEqual(4, later.time);
            Assert.True(p.MoveTime(hold, 5));
            Assert.AreEqual(6, attached.time);
        }

        [Test]
        public void CrowdedLegacyDraftCanBeRepairedButNotImportedOrTestedAsIs()
        {
            var p = Example();
            p.notes.Add(new Note { time = 9.5 });
            Assert.False(p.Validate(25));
            Assert.Throws<FormatException>(() => WorkshopChart.Encode(p));
            var legacy = WorkshopChart.Encode(p, allowCrowdedDraft: true);
            Assert.Throws<FormatException>(() => WorkshopChart.Decode(legacy));
            var draft = WorkshopChart.Decode(legacy, allowCrowdedDraft: true);
            Assert.Throws<InvalidOperationException>(() => draft.ToBeatmap(
                RhythmRoomArea.FreeWorkshop(Vector3.zero, 0, 0), 25));
            draft.Remove(draft.notes.Last());
            Assert.True(draft.Validate(25));
        }

        [Test]
        public void RecordedWaypointsDoNotOverrideTurnsAndFlickHoldsSurviveReopening()
        {
            var p = NewSong("滑击起手", "audio.wav", Vector3.up * 1.65f, .7f);
            p.end = 20;
            p.bpm = 195;
            p.beatZero = 2.5;
            p.division = 2;
            double expected = 2.5 + 17.5 * 60 / 195;
            Assert.AreEqual(expected, p.Snap(expected + .033), 1e-8);
            Assert.AreEqual(expected, p.Snap(expected - .033), 1e-8);
            var take = new WorkshopFollow(p.sphere, 0, Vector3.zero);
            for (int i = 1; i <= 144; i++)
            {
                float t = i / 72f;
                Assert.True(take.Record(t, new Vector3(Mathf.Min(t, 1), 0, Mathf.Max(0, t - 1)), out _));
            }
            take.Finish();
            var note = new Note { time = 3, kind = NoteKind.Hold, flickHead = true, swing = 120 };
            note.path.Add(new Point { time = 4, angles = new Vector2(15, 5) });
            p.notes.Add(note);
            p = WorkshopChart.Decode(WorkshopChart.Encode(p));
            Assert.True(p.sphere.Keys.Any(k => k.PositionOnly));
            p.sphere.Set(2, p.sphere.At(2).Center, -90);
            Assert.AreEqual(-45, p.sphere.At(1).Heading, .01);
            Assert.AreEqual(expected, p.Snap(expected + .04), 1e-8);
            var map = p.ToBeatmap(RhythmRoomArea.FreeWorkshop(Vector3.zero, 0, 0), 20);
            Assert.True(map.Notes.Single().Swing.HasValue);
            Assert.AreEqual(2, map.Notes.Single().Hold.Length);
            Assert.Less(Vector3.Angle(map.WorldSwingDirection(map.Notes.Single()),
                Quaternion.Euler(0, -90, -120) * Vector3.up), .1f);
            Assert.IsNull(RhythmWorkshop.StickAngle(new Vector2(.14f, -.16f)));
            Assert.AreEqual(180, RhythmWorkshop.StickAngle(new Vector2(.03f, -.9f)));
            Assert.AreEqual(240, RhythmWorkshop.StickAngle(new Vector2(-.866f, -.5f)));
        }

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

        [Test]
        public void WalkingPreservesHeightOffsetTurnsAndUnrecordedKeys()
        {
            var sphere = NewSong("行走", "audio.wav", Vector3.up * 1.65f, .7f).sphere;
            sphere.Set(2, Vector3.right, 45);
            sphere.Set(4, Vector3.right * 2, 90);
            var eye = new Vector3(.6f, 1.55f, 0);
            Assert.True(WorkshopFollow.Centered(eye, sphere.At(1).Center));
            Assert.False(WorkshopFollow.Centered(eye + .11f * Vector3.right, sphere.At(1).Center));
            var take = new WorkshopFollow(sphere, 1, eye);
            for (int i = 0; i <= 144; i++)
            {
                float dt = i / 72f;
                Vector3 step = new Vector3(Mathf.Min(dt, 1), .2f * Mathf.Sin(dt), Mathf.Max(0, dt - 1));
                Assert.True(take.Record(1 + dt, eye + step, out string error), error);
            }
            Assert.False(take.Record(3.02, eye + Vector3.right * 9, out _));
            take.Finish();
            Assert.True(sphere.Valid(4));
            Assert.Less(sphere.Keys.Count, 12);
            Assert.That(sphere.At(.5).Center.x, Is.EqualTo(.25f).Within(.001));
            Assert.That(sphere.At(2).Center.x, Is.EqualTo(1.5f).Within(.016));
            Assert.That(sphere.At(2).Heading, Is.EqualTo(45).Within(.01));
            Assert.That(sphere.At(3).Center, Is.EqualTo(new Vector3(1.5f, sphere.Height, 1)));
            Assert.That(sphere.At(4).Center.x, Is.EqualTo(2));
            Assert.AreEqual(3, sphere.Keys[sphere.Keys.Count - 2].Time);
        }

        [TestCase(36)]
        [TestCase(72)]
        [TestCase(90)]
        public void SideToSideHeadSwayBecomesOneTimedLine(int fps)
        {
            var sphere = NewSong("行走", "audio.wav", Vector3.up * 1.65f, .7f).sphere;
            var take = new WorkshopFollow(sphere, 0, Vector3.zero);
            double input = 0, live = 0;
            for (int i = 1; i <= 5 * fps; i++)
            {
                float t = (i - (i % 2) * .3f) / fps;
                float x = .045f * Mathf.Sin(t * 2 * Mathf.PI * 1.2f);
                Assert.True(take.Record(t, new Vector3(x, 0, t), out string error), error);
                var tip = sphere.At(t).Center;
                input += x * x;
                live += tip.x * tip.x;
                Assert.That(tip.z, Is.EqualTo(t).Within(.061));
            }
            TestContext.WriteLine($"Live lateral RMS {100 * Math.Sqrt(live / (5 * fps)):F2} cm, raw {100 * Math.Sqrt(input / (5 * fps)):F2} cm");
            Assert.Less(live, .35 * input);
            take.Finish();
            Assert.True(sphere.Valid(5));
            Assert.AreEqual(2, sphere.Keys.Count);
            Assert.That(sphere.At(2.5).Center.x, Is.EqualTo(0).Within(.001));
            Assert.That(sphere.At(2.5).Center.z, Is.EqualTo(2.5).Within(.001));
        }

        [Test]
        public void PausesSpeedChangesAndReversalsStayOnBeatWithIndependentTurns()
        {
            var sphere = NewSong("折返", "audio.wav", Vector3.up * 1.65f, .7f).sphere;
            sphere.Set(1, Vector3.zero, 0);
            sphere.Set(1.5, Vector3.zero, 360);
            sphere.Set(2, Vector3.zero, 360);
            sphere.Set(2.5, Vector3.zero, 0);
            var take = new WorkshopFollow(sphere, 0, Vector3.zero);
            float Distance(float t) => t <= 1 ? t : t <= 2 ? 1 : t <= 3 ? 1 + .5f * (t - 2) : 1.5f * (4 - t);
            for (int i = 1; i <= 288; i++)
            {
                float t = i / 72f;
                Assert.True(take.Record(t, new Vector3(.03f * Mathf.Sin(2 * Mathf.PI * t), 0, Distance(t)), out string error), error);
            }
            take.Finish();
            Assert.True(sphere.Valid(4));
            Assert.Less(sphere.Keys.Count, 12);
            var stop = sphere.At(1).Center;
            Assert.That(stop.z, Is.EqualTo(1).Within(.001));
            for (int i = 0; i <= 288; i++)
            {
                float t = i / 72f;
                float yaw = 360 * Mathf.Clamp01(Mathf.Min(t - 1, 2.5f - t) * 2);
                Assert.That(sphere.At(t).Heading, Is.EqualTo(yaw).Within(.001));
                if (t >= 1 && t <= 2)
                    Assert.Less(Vector3.Distance(sphere.At(t).Center, stop), .001f, $"Drift during pause at {t}");
                Assert.That(sphere.At(t).Center.z, Is.EqualTo(Distance(t)).Within(.055), $"t={t}");
            }
        }

        [Test]
        public void CurvedWalkKeepsItsBendWithoutWeavingInAndOut()
        {
            var sphere = NewSong("转弯", "audio.wav", Vector3.up * 1.65f, .7f).sphere;
            var take = new WorkshopFollow(sphere, 0, Vector3.zero);
            Vector3 Arc(float t, float sway = 0) => Vector3.right * 2 +
                Quaternion.Euler(0, t * 30, 0) * Vector3.left * (2 + sway);
            for (int i = 1; i <= 216; i++)
            {
                float t = i / 72f;
                Assert.True(take.Record(t, Arc(t, .035f * Mathf.Sin(t * Mathf.PI * 2)), out string error), error);
            }
            take.Finish();
            Assert.True(sphere.Valid(3));
            Assert.That(sphere.Keys.Count, Is.InRange(4, 10));
            for (int i = 2; i < sphere.Keys.Count; i++)
            {
                var a = sphere.Keys[i - 1].Center - sphere.Keys[i - 2].Center;
                var b = sphere.Keys[i].Center - sphere.Keys[i - 1].Center;
                Assert.Greater(Vector3.Cross(a, b).y, 0);
            }
            for (int i = 0; i <= 216; i++)
            {
                float t = i / 72f;
                var center = sphere.At(t).Center - sphere.Height * Vector3.up;
                Assert.Less(Vector3.Distance(center, Arc(t)), .075f, $"t={t}");
            }
        }

        [Test]
        public void ReplacingPartOfAWalkRetainsTheHeadingWithoutKeepingOldDetours()
        {
            var sphere = NewSong("局部重录", "audio.wav", Vector3.up * 1.65f, .7f).sphere;
            sphere.Set(1, Vector3.zero, 0);
            sphere.Set(1.5, Vector3.right, 0);
            sphere.Set(2, Vector3.right * 2, 90);
            sphere.Set(2.5, Vector3.right, 90);
            sphere.Set(3, Vector3.zero, 90);
            sphere.Set(4, Vector3.back, 180);
            var take = new WorkshopFollow(sphere, 1, Vector3.zero);
            for (int i = 1; i <= 144; i++)
            {
                float t = i / 72f;
                Assert.True(take.Record(1 + t, new Vector3(.035f * Mathf.Sin(3 * Mathf.PI * t), 0, t), out string error), error);
            }
            take.Finish();
            Assert.True(sphere.Valid(4));
            Assert.AreEqual(0, sphere.At(1.5).Heading);
            Assert.AreEqual(45, sphere.At(1.75).Heading);
            Assert.AreEqual(90, sphere.At(2).Heading);
            Assert.That(sphere.At(1.5).Center.x, Is.EqualTo(0).Within(.001));
            Assert.That(sphere.At(2).Center.z, Is.EqualTo(1).Within(.001));
            Assert.AreEqual(-1, sphere.Find(2.5));
            Assert.AreEqual(-1, sphere.At(4).Center.z);
        }

        [Test]
        public void UnstartedAndFullTakesLeaveTheChartIntact()
        {
            var sphere = new WorkshopSphere(1.5f, .6f);
            for (int i = 0; i < WorkshopSphere.MaxKeys; i++) sphere.Set(i, Vector3.zero, i);
            var take = new WorkshopFollow(sphere, .5, Vector3.zero);
            Assert.True(take.Record(.5, Vector3.zero, out _));
            Assert.False(take.Record(.51, Vector3.right * .01f, out _));
            take.Finish();
            Assert.False(take.Recorded);
            Assert.True(sphere.Valid(WorkshopSphere.MaxKeys));
            Assert.AreEqual(1, sphere.Keys[1].Time);

            // Replacing two dense keys on a full track must keep the prefix.
            sphere.Keys[2] = new WorkshopSphere.Key(1.01, sphere.Keys[2].Center, 2);
            take = new WorkshopFollow(sphere, .95, Vector3.zero);
            Assert.True(take.Record(1.05, .1f * Vector3.right, out _));
            take.Finish();
            Assert.AreEqual(0, sphere.Keys[0].Time);
            Assert.AreEqual(.95, sphere.Keys[1].Time);
            Assert.AreEqual(1.05, sphere.Keys[2].Time);
            Assert.AreEqual(3, sphere.Keys[3].Time);
            Assert.True(sphere.Valid(WorkshopSphere.MaxKeys));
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
                Assert.NotNull(p.sphere);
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
                FieldInfo Field(string name) => typeof(RhythmWorkshop).GetField(name, flags);
                void Hold() => room.UpdateWorkshop(default, release, false, false, Vector2.zero, false, false, followHeld: true);
                void LongPress()
                {
                    Hold();
                    Field("followPressed").SetValue(workshop, Time.unscaledTimeAsDouble - .4);
                    Hold();
                }
                var globe = GameObject.Find("Note sphere").transform;
                Color ColorOfRing()
                {
                    var block = new MaterialPropertyBlock();
                    globe.Find("Latitude").GetComponent<LineRenderer>().GetPropertyBlock(block);
                    return block.GetColor("_BaseColor");
                }
                var preview = (AudioSource)Field("preview").GetValue(workshop);
                Seek(0);
                Assert.Greater(ColorOfRing().b, ColorOfRing().g);
                game.head.position += Vector3.right * .4f;
                LongPress();
                Assert.Greater(ColorOfRing().g, ColorOfRing().b);
                Assert.Null(Field("follow").GetValue(workshop));
                game.head.position -= Vector3.right * .4f;
                Hold();
                Assert.Null(Field("follow").GetValue(workshop));
                Tick(release);
                Click("Speed");
                Click("Speed");
                Click("Play");
                Assert.AreEqual(.5f, preview.pitch);
                Field("playDsp").SetValue(workshop, AudioSettings.dspTime - .4);
                Tick();
                Assert.That((double)Field("time").GetValue(workshop), Is.EqualTo(.2).Within(.05));
                Seek(0);
                Hold();
                Tick();
                Assert.Null(Field("follow").GetValue(workshop));
                LongPress();
                Assert.NotNull(Field("follow").GetValue(workshop));
                Assert.AreEqual(1, preview.pitch);
                game.head.position += Vector3.right * .2f;
                Field("playDsp").SetValue(workshop, AudioSettings.dspTime - .2);
                room.UpdateWorkshop(press, press, true, false, Vector2.left, false, false, followHeld: true);
                Assert.AreEqual(0, p.notes.Count);
                Assert.AreEqual(1, preview.pitch);
                Assert.That(globe.localPosition.x, Is.EqualTo(.2f).Within(.001));
                Tick(release);
                Assert.False((bool)Field("playing").GetValue(workshop));
                Assert.AreEqual(.5f, preview.pitch);
                Assert.AreEqual(.2f, WorkshopLibrary.Read(dir).sphere.Keys.Last().Center.x, .001f);
                Seek(1);
                Click("Sphere");
                right.position = new Vector3(0, 1, .2f);
                Tick(press);
                right.position += Vector3.right;
                Tick(held);
                Tick(release);
                Assert.AreEqual(.2f, p.sphere.At(1).Center.x, .001f);
                Click("Sphere Forward");
                Assert.AreEqual(15, p.sphere.At(1).Heading);
                Seek(.5);
                float heading = p.sphere.At(.5).Heading;
                LongPress();
                Tick(); // tracking lost
                Assert.Null(Field("follow").GetValue(workshop));
                Assert.False((bool)Field("playing").GetValue(workshop));
                LongPress();
                Assert.Null(Field("follow").GetValue(workshop), "Reacquiring a held stick must not restart recording.");
                Tick(release);

                // A take can also start during slow preview. Stop exactly on the trim boundary.
                Seek(1.8);
                Click("Play");
                LongPress();
                Assert.AreEqual(1, preview.pitch);
                Field("playDsp").SetValue(workshop, AudioSettings.dspTime - .25);
                Hold();
                Assert.IsNull(Field("follow").GetValue(workshop));
                Assert.AreEqual(p.end, Field("time").GetValue(workshop));
                Assert.AreEqual(.5f, preview.pitch);
                Assert.AreEqual(p.end, WorkshopLibrary.Read(dir).sphere.Keys.Last().Time);
                Tick(release);
                Seek(.5);
                Click("Notes");
                Click("Flick");
                right.position = globe.position + .25f * Vector3.forward;
                Tick(press);
                Tick(release);
                var saved = WorkshopLibrary.Read(dir);
                var n = saved.notes.Single();
                Assert.That(n.angles.x, Is.EqualTo(-heading).Within(.01));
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
