using System.Collections;
using System.Linq;
using System.IO;
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Freeman.Tests
{
    public class LobbyTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static string Scratch() => Path.Combine(Application.temporaryCachePath, "LobbyTests-" + Guid.NewGuid().ToString("N"));

        [Test]
        public void HistorySurvivesReloadAndKeepsChartsAndPlayersSeparate()
        {
            string path = Scratch();
            try
            {
                var scores = new ScoreHistory(path);
                var time = DateTime.UtcNow;
                scores.Add("A","easy",1,new ChartScore(100,1000),4,time);
                scores.Add("B","easy",2,new ChartScore(400,1000),5,time);
                scores.Add("A","hard",1,new ChartScore(800,1000),6,time);
                scores.Add("A","easy",2,new ChartScore(300,1000),2,time.AddMinutes(1));
                File.AppendAllText(Directory.GetFiles(path).Single(), "\n{\"truncated\":");
                scores.Add("A","easy",1,new ChartScore(200,1000),5,time.AddMinutes(2));
                var disk = new ScoreHistory(path);
                int[] Values(ScoreHistory.Order order) => disk.Read("A","easy",order,1000).Select(e => e.score).ToArray();
                Assert.That(Values(ScoreHistory.Order.Score), Is.EqualTo(new[] { 300, 200, 100 }));
                Assert.That(Values(ScoreHistory.Order.Time), Is.EqualTo(new[] { 200, 300, 100 }));
                Assert.That(Values(ScoreHistory.Order.Player), Is.EqualTo(new[] { 200, 300 }));
                Assert.That(disk.ReadError, Is.True);
                Assert.That(disk.Read("A","hard",ScoreHistory.Order.Score,1000).Single().combo, Is.EqualTo(6));
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }

        [UnityTest]
        public IEnumerator PracticeScoresOnlyMovingHandsAndJudgesBothSidesOfTheBeat()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VerifyPractice();
            yield return new ExitPlayMode();
        }

        sealed class PracticeHaptics : IRhythmHapticOutput
        {
            public void Stop(bool rightHand) { }
            public int Count;
            public bool Right;
            public float Amplitude, Duration;
            public bool Send(bool right, float amplitude, float duration)
            {
                Count++;
                Right = right;
                Amplitude = amplitude;
                Duration = duration;
                return true;
            }
        }

        static void VerifyPractice()
        {
            var game = RhythmRoomTests.CreateRoomGame();
            var output = new PracticeHaptics();
            game.Haptics = output;
            game.hitFeedbackSettings.masterStrength = 1;
            game.hitFeedbackSettings.hapticsEnabled = true;
            game.hitSoundVolume = 0;
            game.tapHitSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Freeman/Content/HitSounds/Tap.wav");
            Assert.That(game.tapHitSound, Is.Not.Null);
            game.head.position = Vector3.up * 1.65f;
            using var trial = new RhythmSettingsPreview(game, game.transform, new Pose(game.head.position, Quaternion.identity),
                Beatmap.Parse("{\"bpm\":120,\"offset\":1000}", "{\"ar\":1000,\"trail\":[],\"notes\":[{\"t\":60,\"x\":0,\"y\":0}]}"), .065f, 0);
            trial.Configure(.7f,.065f,-.15f,1);
            var root = trial.Root;
            var target = root.Find("Corner 0 Tap 0");
            var timing = root.Find("Practice feedback/Timing").GetComponent<Text>();
            var ring = root.Find("Practice pulse").GetComponent<LineRenderer>();
            int index = 0;
            void Hit(Transform hand, double offset, string expected, bool moving = true)
            {
                int before = output.Count;
                double start = index++ * 4;
                double when = start + 1 + offset;
                void At(double seconds) => trial.Render(seconds, game.head, seconds);
                game.head.rotation = Quaternion.identity;
                At(start - .1);
                game.head.rotation = root.rotation;
                At(start);
                var end = target.position - hand.forward * .08f;
                hand.position = moving ? end - root.forward * .20f : end;
                At(when - .02);
                hand.position = end;
                At(when);
                if (offset < 0) At(start + 1 - offset + .001);
                Assert.That(timing.gameObject.activeInHierarchy, Is.EqualTo(expected != null));
                Assert.That(ring.enabled, Is.EqualTo(expected != null));
                if (expected != null) Assert.That(timing.text, Is.EqualTo(expected));
                At(when + .83);
                Assert.That(timing.gameObject.activeInHierarchy, Is.False);
                Assert.That(ring.enabled, Is.False);
                bool pulse = expected != null && game.hitFeedbackSettings.hapticsEnabled && game.hitFeedbackSettings.masterStrength > 0;
                Assert.That(output.Count, Is.EqualTo(before + (pulse ? 1 : 0)));
                if (!pulse) return;
                Assert.That(output.Right, Is.EqualTo(hand == game.rightController));
                Assert.That(output.Amplitude, Is.EqualTo(expected == "Perfect" ? .6f : .45f).Within(.0001f));
                Assert.That(output.Duration, Is.EqualTo(.035f));

            }
            Hit(game.leftController, 0, null, false);
            Hit(game.leftController, -.08, "Early");
            Hit(game.rightController, 0, "Perfect");
            Hit(game.rightController, .065, "Perfect");
            Hit(game.leftController, .09, "Late");
            Hit(game.rightController, .12, null);
            game.hitFeedbackSettings.masterStrength = 0;
            Hit(game.rightController, 0, "Perfect");
            game.hitFeedbackSettings.hapticsEnabled = false;
            game.hitFeedbackSettings.masterStrength = 1;
            Hit(game.leftController, 0, "Perfect");
            Assert.That(game.Judge, Is.Null);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
        }

        [UnityTest]
        public IEnumerator ExitDoorsSwingOutwardInsideTheFrameAndReturnAtTheThreshold()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VerifyHingedExit();
            yield return new ExitPlayMode();
        }

        static void VerifyHingedExit()
        {
            var game = RhythmRoomTests.CreateRoomGame();
            var head = game.head;
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", Private).GetValue(game);
            void Tick(bool confirm = false) => room.Update(confirm, false, false, default);
            var rotation = Quaternion.Euler(0, 37, 0);
            head.SetPositionAndRotation(new Vector3(3, 1.65f, -4), rotation);
            Tick(); Tick(true);
            RhythmRoomTests.SettleBackground(room);
            Tick(true); Tick(true);
            head.position += rotation * Vector3.forward * 2;
            Tick(true);
            head.position += rotation * Vector3.right * 2;
            Tick(true); Tick(true); RhythmRoomTests.ConfirmView(room, skipInvitation: true); Tick();
            Assert.That(room.InLobby, Is.True);
            var door = game.transform.Find("Freeman Room (Runtime)/Selection hall/Return to menu");
            var destination = door.Find("Home").GetComponent<CanvasGroup>();
            var left = door.Find("Left leaf");
            var right = door.Find("Right leaf");
            var leftHinge = left.localPosition;
            var rightHinge = right.localPosition;
            Assert.That(leftHinge.x, Is.LessThan(0));
            Assert.That(rightHinge.x, Is.EqualTo(-leftHinge.x));
            Assert.That(leftHinge.z, Is.InRange(-600f, -500f));
            Assert.That(rightHinge.z, Is.EqualTo(leftHinge.z));

            float Opening(float depth, float side = 0, float height = .59f)
            {
                head.position = door.position + Vector3.up * height - door.forward * depth + door.right * side;
                Tick();
                Assert.That(left.localPosition, Is.EqualTo(leftHinge));
                Assert.That(right.localPosition, Is.EqualTo(rightHinge));
                float angle = Mathf.DeltaAngle(0, right.localEulerAngles.y);
                Assert.That(Mathf.DeltaAngle(0, left.localEulerAngles.y), Is.EqualTo(-angle).Within(.001f));
                return angle;
            }

            // Sample all eight corners of every moving part, including the projecting push rails.
            void CheckSweep(Transform leaf)
            {
                foreach (var mesh in leaf.GetComponentsInChildren<MeshFilter>(true))
                {
                    var bounds = mesh.sharedMesh.bounds;
                    var toFrame = door.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                            (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                        var p = toFrame.MultiplyPoint3x4(corner);
                        Assert.That(p.z, Is.InRange(-600f, 0f), mesh.name);
                        Assert.That(p.x * Mathf.Sign(leaf.localPosition.x), Is.InRange(0f, 468f), mesh.name);
                    }
                }
            }

            Assert.That(Opening(2.7f), Is.Zero);
            Assert.That(destination.alpha, Is.Zero);
            float previous = 0;
            for (int i = 0; i <= 20; i++)
            {
                float angle = Opening(Mathf.Lerp(2.6f, .61f, i / 20f));
                Assert.That(angle, Is.GreaterThanOrEqualTo(previous));
                CheckSweep(left);
                CheckSweep(right);
                previous = angle;
            }
            Assert.That(destination.alpha, Is.EqualTo(1f));
            Assert.That(Opening(1.6f, 0, .1f), Is.EqualTo(45).Within(.01f));
            foreach (var leaf in new[] { left, right })
            {
                var edge = leaf.Find("Leading edge");
                Assert.That(Vector3.Dot(edge.position - leaf.position, door.forward), Is.GreaterThan(.28f));
            }
            Assert.That(Opening(2.7f), Is.Zero);
            Assert.That(Opening(.55f, .48f), Is.LessThan(90), "Standing at a jamb cannot trigger the exit");
            Assert.That(Opening(-.1f), Is.Zero);
            Assert.That(Opening(1.19f), Is.LessThan(90), "Former canopy edge");
            Assert.That(Opening(.61f), Is.LessThan(90));
            Assert.That(room.InLobby, Is.True);
            Assert.That(Opening(.59f, .35f), Is.EqualTo(90).Within(.001f));
            CheckSweep(left);
            CheckSweep(right);
            Assert.That(room.MenuVisible, Is.True);
        }

        [UnityTest]
        public IEnumerator WalkAndShortcutExitsAndLookFocusAreIndependent()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return VerifyExits();
            yield return new ExitPlayMode();
        }

        static IEnumerator VerifyExits()
        {
            var testSettings = new RhythmRoomTests();
            testSettings.SetRoomSettingDefaults();
            string path = Scratch();
            var game = RhythmRoomTests.CreateRoomGame();
            var head = game.head;
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", Private).GetValue(game);
            Assert.That(room.ImportedMusicTitle("UmiyuriKaiteitan"), Is.EqualTo("ウミユリ海底譚"));
            Assert.That(room.ImportedMusicTitle("GEKKOU"), Is.EqualTo("月光"));
            Assert.That(room.ImportedMusicTitle("Meinichi"), Is.EqualTo("命日"));
            Assert.That(room.ImportedMusicTitle("自创歌曲"), Is.EqualTo("自创歌曲"));
            var store = new ScoreHistory(path);
            typeof(RhythmRoom).GetField("scores", Private).SetValue(room, store);
            for (int i = 0; i < 7; i++)
                store.Add("Gekkou","freedom",1,new ChartScore(9400 + 100 * i,10000),i, DateTime.UtcNow.AddMinutes(i));
            try
            {
                void Tick(bool confirm = false) => room.Update(confirm, false, false, default);
                void Aim(Transform target, bool left, bool click)
                {
                    var hand = new MenuRay(new Ray(head.position, (target.position - head.position).normalized), click);
                    room.UpdateWithRays(false, false, false, default, left ? hand : default, left ? default : hand);
                }
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (attempt != 1) head.SetPositionAndRotation(new Vector3(0,1.65f,0), Quaternion.identity);
                    Tick();
                    Tick(true);
                    if (attempt == 0)
                    {
                        RhythmRoomTests.SettleBackground(room);
                        Tick(true); Tick(true);
                        head.position += new Vector3(12,0,0);
                        Tick(true);
                        head.position += new Vector3(0,0,12);
                        Tick(true); Tick(true);
                        RhythmRoomTests.ConfirmView(room, skipInvitation: true);
                    }
                    Assert.True(room.InLobby, "A confirmed room is reused after walking out");
                    Tick();
                    var root = game.transform.Find("Freeman Room (Runtime)");
                    var hall = root.Find("Selection hall");
                    Assert.That(room.InLobby, Is.True);
                    Assert.That(head.Find("Room instructions").gameObject.activeSelf, Is.False);
                    Assert.That(hall.GetComponentsInChildren<Text>().Count(t => t.text == "选择章节"), Is.EqualTo(4));
                    Assert.That(hall.Find("Return zone"), Is.Null);
                    var door = hall.Find("Return to menu");
                    Assert.That(door.Find("Title").GetComponent<Text>().text, Is.EqualTo("安全出口"));
                    Assert.That(door.Find("Left jamb").lossyScale.y, Is.GreaterThan(1.9f));
                    Assert.That(door.Find("Threshold").position.y, Is.LessThan(.03f));
                    Assert.That(door.Find("Canopy"), Is.Null);
                    Assert.That(door.Find("Track"), Is.Null);
                    foreach (string name in new[] { "Left jamb", "Right jamb", "Lintel" })
                        Assert.That(door.Find(name).lossyScale.z, Is.EqualTo(.6f).Within(.001f));
                    Assert.That(door.Find("Left leaf/Push rail"), Is.Not.Null);
                    Assert.That(door.Find("Right leaf/Push rail"), Is.Not.Null);
                    void Stand(float depth, float offset = 0)
                    {
                        head.position = door.position + Vector3.up * .59f - door.forward * depth + door.right * offset;
                        Tick();
                    }
                    if (attempt == 0)
                    {
                        ChapterTests.Enter(game, room);
                        var poster = root.Find("Song posters/GEKKOU poster");
                        var fixedPose = new Pose(poster.position, poster.rotation);
                        var fixedScale = poster.localScale;
                        var group = poster.GetComponent<CanvasGroup>();
                        var wash = poster.Find("Start flash").GetComponent<Image>();
                        Assert.That(poster.Find("Back hint"), Is.Null);
                        Assert.That(door.Find("Hint"), Is.Null);
                        Assert.IsFalse(hall.GetComponentsInChildren<Text>().Any(t => t.text == "走进圆心" || t.text == "看向海报"));
                        head.SetPositionAndRotation(poster.position + poster.forward, Quaternion.LookRotation(-poster.forward));
                        Tick(true);
                        Assert.That(poster.localScale, Is.EqualTo(fixedScale));
                        Assert.That(poster.position, Is.EqualTo(fixedPose.position));
                        Assert.That(poster.rotation, Is.EqualTo(fixedPose.rotation));
                        Assert.That(group.alpha, Is.EqualTo(.5f));
                        Assert.That(wash.color, Is.EqualTo(new Color(1, 1, 1, .5f)));
                        var cover = poster.Find("Cover").GetComponent<RawImage>();
                        Assert.That((1 - group.alpha * cover.color.a) * (1 - group.alpha * wash.color.a),
                            Is.EqualTo(.5f).Within(.0001f));
                        Assert.That(game.State, Is.EqualTo(SessionState.Ready));
                        var mark = root.Find("GEKKOU position beacon");
                        head.SetPositionAndRotation(mark.position + Vector3.up * 1.638f, poster.rotation);
                        Tick();
                        Assert.That(poster.localScale.x, Is.GreaterThan(0));
                        Assert.That(group.alpha, Is.EqualTo(1));
                        Assert.That(cover.color.a, Is.EqualTo(1));
                        Assert.That(wash.color.a, Is.Zero);
                        var settings = hall.Find("Performance settings");
                        var history = hall.Find("Score history");
                        Assert.That(settings.GetComponent<CanvasGroup>().alpha, Is.Zero);
                        typeof(RhythmRoom).GetField("openedAt", Private).SetValue(room, Time.unscaledTimeAsDouble - 1);
                        Tick();
                        Assert.That(settings.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
                        Assert.That(poster.InverseTransformPoint(history.position).x, Is.LessThan(0));
                        Assert.That(poster.InverseTransformPoint(settings.position).x, Is.GreaterThan(0));
                        foreach (var card in new[] { history, settings })
                        {
                            Assert.That(Quaternion.Angle(poster.rotation, card.rotation), Is.EqualTo(90).Within(.01f));
                            Assert.That(Vector3.Dot(card.position - mark.position, poster.forward), Is.EqualTo(0).Within(.001f));
                        }
                        var add = settings.Find("Increase 2");
                        var before = RhythmRoom.NoteRadius;
                        Aim(add, false, true);
                        Assert.That(RhythmRoom.NoteRadius, Is.EqualTo(before), "Poster owns input");
                        head.LookAt(settings);
                        Tick(true);
                        Assert.That(game.State, Is.EqualTo(SessionState.Ready));
                        Assert.That(poster.Find("Focus frame").gameObject.activeSelf, Is.False);
                        Assert.That(settings.Find("Edge").GetComponent<Image>().color.g, Is.GreaterThan(.9f));
                        Aim(add, true, true);
                        Assert.That(RhythmRoom.NoteRadius, Is.EqualTo(before + .005f).Within(1e-5));
                        Aim(settings.Find("Decrease 2"), false, true);
                        Assert.That(RhythmRoom.NoteRadius, Is.EqualTo(before).Within(1e-5));
                        var lead = settings.Find("Value 3").GetComponent<Text>();
                        Assert.AreEqual("提前 556 毫秒", lead.text);
                        Aim(settings.Find("Decrease 3"), false, true);
                        Assert.AreEqual("提前 546 毫秒", lead.text);
                        Aim(settings.Find("Increase 3"), true, true);
                        Assert.AreEqual("提前 556 毫秒", lead.text);
                        head.LookAt(history);
                        Tick(true);
                        Assert.That(history.Find("Edge").GetComponent<Image>().color.g, Is.GreaterThan(.9f));
                        Assert.That(settings.Find("Edge").GetComponent<Image>().color.g, Is.LessThan(.9f));
                        var record = history.Find("Cell 0 2").GetComponent<Text>();
                        var grade = history.Find("Cell 0 3").GetComponent<Text>();
                        Assert.That(record.text, Is.EqualTo("100.00%"));
                        Assert.That(grade.text, Is.EqualTo("牛"));
                        var icon = grade.GetComponentInChildren<RawImage>();
                        Assert.IsTrue(icon.enabled);
                        Assert.AreEqual(new Rect(.5f, .0625f, .5f, .1875f), icon.uvRect);
                        for (int c = 0; c < 6; c++)
                        {
                            var cell = history.Find($"Cell 0 {c}").GetComponent<Text>();
                            Assert.That(cell.preferredWidth, Is.LessThanOrEqualTo(cell.rectTransform.rect.width), cell.text);
                        }
                        Assert.That(history.Find("Player").GetComponent<Text>().text, Does.Contain("02"));
                        room.Update(false, false, false, Vector2.right);
                        var rank = typeof(RhythmRoom).GetField("rankBoard", Private).GetValue(room);
                        void Elapse(double time)
                        {
                            rank.GetType().GetField("began", Private).SetValue(rank, Time.unscaledTimeAsDouble - time);
                            Tick();
                        }
                        var angle = history.rotation;
                        Elapse(.10);
                        Assert.That(Quaternion.Angle(angle,history.rotation), Is.GreaterThan(15));
                        Assert.That(record.text, Is.EqualTo("100.00%"));
                        Elapse(.24);
                        Assert.That(record.text, Is.EqualTo("94.00%"));
                        Assert.That(grade.text, Is.EqualTo("AAA"));
                        Assert.AreEqual(new Rect(.5f, .4375f, .5f, .1875f), icon.uvRect);
                        Assert.That(history.Find("Cell 1 5").GetComponent<Text>().enabled, Is.False);
                        Elapse(.4);
                        Assert.That(Quaternion.Angle(angle,history.rotation), Is.LessThan(.05f));
                        Assert.That(history.Find("Page").GetComponent<Text>().text, Does.Contain("2 / 2"));
                        room.Update(false, false, false, Vector2.down);
                        Elapse(.4);
                        Assert.That(history.Find("Order 1").GetComponent<Text>().color.r, Is.LessThan(.1f));
                        head.LookAt(poster);
                        Tick(true);
                        Assert.That(game.State, Is.EqualTo(SessionState.Playing));
                        var end = game.Map.BeatToSeconds(game.Map.EndBeat) + .7;
                        var advance = typeof(RhythmGame).GetMethod("AdvanceStage",Private);
                        void Finish() => advance.Invoke(game,new object[] { default(HandSample), default(HandSample), end });
                        Finish();
                        Assert.That(game.State, Is.EqualTo(SessionState.Finished));
                        Finish(); Tick(); Tick();
                        var runs = new ScoreHistory(path).Read("Gekkou","freedom",ScoreHistory.Order.Time,game.Judge.MaxScore);
                        Assert.That(runs.Length, Is.EqualTo(8));
                        Assert.That(runs.Count(r => r.player == 2), Is.EqualTo(1));
                        Assert.That(runs.Single(r => r.player == 2).maxScore, Is.EqualTo(game.Judge.MaxScore));
                        Tick(true);
                        Finish();
                        Assert.That(store.Read("Gekkou","freedom",ScoreHistory.Order.Time,game.Judge.MaxScore).Length, Is.EqualTo(9));
                        room.Update(false, true, false, default);
                        Stand(2.8f);
                        Stand(.59f);
                        Assert.True(room.InLobby);
                        Assert.IsTrue(hall.Find("正式谱 poster").gameObject.activeInHierarchy);
                        Assert.IsFalse(root.Find("Song posters").gameObject.activeInHierarchy);
                        Assert.That(door.Find("Home/Destination").GetComponent<Text>().text, Is.EqualTo("返回主菜单"));
                        Stand(.61f);
                        Stand(.59f);
                        Assert.IsFalse(room.MenuVisible, "Standing by the threshold may only exit one level");
                        Stand(1.6f);
                        Stand(.59f);
                    }
                    else if (attempt == 1)
                    {
                        // The player hasn't moved since walking out. Re-enter, then leave and walk back in.
                        Assert.That(door.InverseTransformPoint(head.position).z, Is.EqualTo(-590).Within(.1f));
                        Assert.That(door.Find("Right leaf").localEulerAngles.y, Is.EqualTo(90).Within(.001f));
                        Stand(.61f);
                        Stand(.59f);
                        Assert.That(room.InLobby, Is.True);
                        Stand(1.6f);
                        Stand(.58f, -.36f);
                    }
                    else
                    {
                        Stand(1.9f);
                        foreach (bool left in new[] { true, false })
                        {
                            Aim(door, left, false);
                            Aim(door, left, true);
                            Aim(door.Find("Title"), left, true);
                            Assert.That(room.InLobby, Is.True);
                            Assert.That(hall.Find("Lobby ray").GetComponent<LineRenderer>().enabled, Is.False);
                            Assert.That(hall.Find("Lobby cursor").gameObject.activeSelf, Is.False);
                        }
                        Assert.That(room.ModeShortcut(), Is.False);
                        Assert.True(room.InLobby);
                        Stand(.59f);
                    }
                    Assert.That(room.MenuVisible, Is.True);
                    Assert.That(room.InLobby, Is.False);
                    Assert.That(hall.gameObject.activeSelf, Is.False);
                    var menu = root.Find("Entry space/Start menu");
                    Assert.That(menu.gameObject.activeInHierarchy, Is.True, "No blank frame when leaving");
                    Assert.That(menu.Find("Start label").GetComponent<Text>().text, Is.EqualTo("选择章节"));
                    Assert.That(menu.Find("Start caption").GetComponent<Text>().text, Is.EqualTo("C H A P T E R S"));
                    Assert.IsFalse(menu.Find("Title").GetComponent<MeshRenderer>().enabled,
                        "The title must replay from its empty first frame when leaving the lobby.");
                    Assert.That(root.GetComponent<AudioSource>().clip, Is.Null);
                    yield return null;
                }
                // A recenter at the menu invalidates even a previously confirmed area.
                typeof(RhythmRoom).GetField("originChanged", Private).SetValue(room, true);
                Tick();
                Tick(true);
                Assert.IsFalse(room.InLobby);
                Assert.IsTrue(head.Find("Boundary guide").gameObject.activeSelf);
            }
            finally
            {
                testSettings.RestoreRoomSettings();
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }
    }
}
