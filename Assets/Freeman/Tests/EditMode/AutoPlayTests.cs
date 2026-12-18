using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Freeman.Tests
{
    public class AutoPlayTests
    {
        [TestCase("Gekkou", "freedom")]
        [TestCase("UmiyuriKaiteitan", "constraint")]
        [TestCase("UmiyuriKaiteitan", "freedom")]
        [TestCase("Meinichi", "debug")]
        [TestCase("WarningWarningWarning", "ver4")]
        [TestCase("Mousou", "freedom")]
        public void AutomaticHitsFollowAudioTimeAcrossFrameDrops(string song, string chart)
        {
            string path = "FreemanSongs/" + song + "/";
            var map = Beatmap.Parse(Resources.Load<TextAsset>(path + "index").text, Resources.Load<TextAsset>(path + chart).text);
            var judge = new RhythmJudge(map, .75f, .5f);
            int events = 0;
            judge.Judged += (index, result) =>
            {
                var note = map.Notes[index];
                double beat = result == Judgement.HoldComplete ? note.EndBeat : note.Beat;
                Assert.That(judge.JudgementSeconds, Is.EqualTo(map.BeatToSeconds(beat)).Within(1e-8));
                Assert.That(judge.LastContactWasRight(index), Is.EqualTo(note.RightHand));
                events++;
            };
            for (double t = -2; t < map.BeatToSeconds(map.EndBeat); t += .173) judge.StepAutoplay(t);
            judge.StepAutoplay(map.BeatToSeconds(map.EndBeat) + 1);
            judge.StepAutoplay(map.BeatToSeconds(map.EndBeat) + 2);
            int holds = map.Notes.Count(n => n.Hold.Length > 1);
            Assert.That(events, Is.EqualTo(map.Notes.Length + holds));
            Assert.That(judge.Score, Is.EqualTo(map.Notes.Length * 1000 + holds * 500));
            Assert.That(judge.Result.PercentText, Is.EqualTo("100.00%"));
            Assert.That(judge.Result.Grade, Is.EqualTo("牛"));
            Assert.That(judge.Perfect, Is.EqualTo(map.Notes.Length));
            Assert.That(judge.MaxCombo, Is.EqualTo(map.Notes.Length));
            Assert.That(judge.HoldsCompleted, Is.EqualTo(holds));
            Assert.That(judge.Misses + judge.HoldsBroken, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FreeViewMovesAndHitsWithoutTurningTheStage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var entry = game.transform.Find("Freeman Room (Runtime)/Entry space");
            var head = game.head;
            head.SetPositionAndRotation(new Vector3(-3, 1.65f, 2), Quaternion.Euler(8, -20, 0));
            room.Update(false, false, false, Vector2.zero);
            void Click(string name, bool left)
            {
                var ray = new MenuRay(new Ray(head.position, entry.Find(name).position - head.position), true);
                room.UpdateWithRays(false, false, false, Vector2.zero, left ? ray : default, left ? default : ray);
            }
            Click("Start menu/Auto Play", false);
            var selection = entry.Find("Auto play selection");
            var songTitle = selection.Find("Title").GetComponent<Text>();
            var difficulty = selection.Find("Difficulty").GetComponent<Text>();
            Click("Auto play selection/Previous", false);
            Assert.That(songTitle.text, Is.EqualTo("妄想感傷代償連盟"));
            Assert.That(difficulty.text, Does.Contain("FREEDOM"));
            Click("Auto play selection/Previous", false);
            Assert.That(songTitle.text, Is.EqualTo("WARNING×WARNING×WARNING"));
            Assert.That(difficulty.text, Does.Contain("VER4"));
            Click("Auto play selection/Harder", false);
            Assert.That(difficulty.text, Does.Contain("VER4"));
            Click("Auto play selection/Next", false);
            Click("Auto play selection/Next", false);
            Assert.That(songTitle.text, Is.EqualTo("月光"));
            Click("Auto play selection/Free", true);
            Click("Auto play selection/Play", false);
            Assert.IsTrue(game.FreeView && game.AutoPlaying);
            Assert.IsFalse(entry.gameObject.activeInHierarchy);
            var field = game.transform.Find("Freeman Playfield (Runtime)");
            var facing = field.rotation;
            var start = field.position;
            foreach (double beat in new[] { 0d, 16, 17, 34, 41 })
            {
                head.rotation = Quaternion.Euler(0, (float)beat * 2, 0);
                var turn = head.rotation;
                game.RecordingFrameSeconds = game.Map.BeatToSeconds(beat);
                game.SendMessage("LateUpdate");
                Assert.That(Quaternion.Angle(facing, field.rotation), Is.LessThan(.01f));
                Assert.That(head.rotation, Is.EqualTo(turn));
                var pos = field.TransformPoint(game.Map.TrailPosition(beat, game.Stride));
                Assert.That(Vector2.Distance(RhythmRoomArea.Horizontal(head.position), RhythmRoomArea.Horizontal(pos)), Is.LessThan(.0001));
                if (beat == 16) Assert.That(Vector3.Distance(start, field.position), Is.GreaterThan(.1f));
            }
            Assert.That(game.Judge.Perfect, Is.GreaterThan(0));
            Assert.That(game.Judge.Misses, Is.Zero);
            room.Update(false, true, false, Vector2.zero);
            Assert.IsFalse(game.FreeView);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SpectateWithoutMeasuringOrMovingThenReturnToStartMenu()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var head = game.head;
            var initial = new Vector3(3, 1.23f, -4);
            head.SetPositionAndRotation(initial, Quaternion.Euler(0, 61, 0));
            bool Tick(bool a = false, bool b = false, bool x = false, Vector2 stick = default) => room.Update(a,b,x,stick);
            void Render(double beat)
            {
                game.RecordingFrameSeconds = game.Map.BeatToSeconds(beat);
                game.SendMessage("LateUpdate");
            }
            Tick();
            var guide = head.Find("Boundary guide");
            var entry = game.transform.Find("Freeman Room (Runtime)/Entry space");
            var home = entry.Find("Start menu");
            Assert.IsTrue(home.gameObject.activeInHierarchy);
            Assert.That(home.Find("Title").GetComponent<Text>().text, Is.EqualTo("FREEMAN"));
            Assert.That(home.Find("Controls"), Is.Null);
            Assert.That(home.Find("Tracking").GetComponent<Text>().enabled, Is.False);
            Assert.That(Vector3.Distance(home.position, initial + head.forward * 1.65f - Vector3.up * .14f), Is.LessThan(.0001));
            var originalPose = new Pose(home.position, home.rotation);
            head.SetPositionAndRotation(initial + Vector3.right, Quaternion.Euler(15, 108, 10));
            Tick();
            Assert.That(home.position, Is.EqualTo(originalPose.position));
            Assert.That(home.rotation, Is.EqualTo(originalPose.rotation));
            head.SetPositionAndRotation(initial, Quaternion.Euler(0, 61, 0));
            var ray = new MenuRay(new Ray(initial, home.Find("Start").position - initial), false);
            room.UpdateWithRays(false, false, false, Vector2.zero, default, ray);
            room.UpdateWithRays(false, false, false, Vector2.down, default, ray);
            room.UpdateWithRays(false, false, false, Vector2.down, default, ray);
            room.UpdateWithRays(true, false, false, Vector2.zero, default, ray);
            Assert.IsTrue(room.AutoPlayActive, "A stationary pointer cannot steal focus from the stick.");
            Assert.That(room.OpenWorkshop(), Is.False);
            Assert.That(guide.gameObject.activeSelf, Is.False);
            var menu = entry.Find("Auto play selection");
            void Step(Vector2 direction) { Tick(); Tick(stick: direction); }
            Assert.That(menu.Find("Title").GetComponent<Text>().text, Is.EqualTo("月光"));
            Step(Vector2.down); Tick(a:true); // Next song
            var level = menu.Find("Difficulty").GetComponent<Text>();
            Assert.That(level.text, Does.Contain("6"));
            Step(Vector2.down); Tick(a:true); // Harder chart
            Assert.That(level.text, Does.Contain("13"));
            foreach (var label in menu.GetComponentsInChildren<Text>())
                Assert.That(label.preferredWidth, Is.LessThanOrEqualTo(label.rectTransform.rect.width), label.name);
            Step(Vector2.up); Step(Vector2.left); Tick(a:true); // Previous song
            Step(Vector2.right); Step(Vector2.up); Tick();
            Assert.That(Tick(a:true), Is.True);
            Assert.That(game.AutoPlaying, Is.True);
            Assert.That(game.RecordingAutoplay, Is.False);
            Assert.That(menu.gameObject.activeSelf, Is.False);
            Assert.That(room.OpenWorkshop(), Is.False);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            var field = game.transform.Find("Freeman Playfield (Runtime)");
            var walls = field.Find("Playfield walls");
            var prompts = head.Find("Playback prompts");
            Assert.That(head.Find("Freeman HUD"), Is.Null);
            Assert.That(prompts.Find("Score"), Is.Null);
            void VerifyBoards()
            {
                Assert.IsTrue(walls.gameObject.activeInHierarchy);
                Assert.That(walls.childCount, Is.EqualTo(4));
                foreach (Transform wall in walls)
                {
                    var board = wall.Find("Scoreboard");
                    Assert.That(board.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
                    Assert.That(board.Find("Score").GetComponent<Text>().text, Is.EqualTo(game.Judge.LiveResult.PercentText));
                    Assert.That(board.Find("Grade/Letter 0").GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("牛"));
                    Assert.That(board.Find("Combo").GetComponent<Text>().text, Is.EqualTo(game.Judge.Combo.ToString("00")));
                    Assert.That(Vector3.Dot(board.forward, (wall.position - walls.position).normalized), Is.GreaterThan(.999f));
                }
            }
            Render(0);
            Assert.That(game.Judge.Perfect, Is.GreaterThan(0));
            Assert.IsFalse(prompts.gameObject.activeSelf);
            VerifyBoards();
            var note = game.Map.Notes[0];
            var hand = field.Find(note.RightHand ? "Auto right hand" : "Auto left hand");
            Assert.That(hand.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(hand.localPosition,game.Map.WorldPosition(note,0,game.reach,game.Stride)), Is.LessThan(.0001f));
            Assert.That(game.HitFeedback.ActiveBursts, Is.GreaterThan(0));
            Assert.That(game.HitFeedback.HapticAccepted, Is.Zero);
            var first = field.position;
            Render(16);
            Assert.That(Vector3.Distance(first, field.position), Is.GreaterThan(.01));
            var facing = field.rotation;
            head.rotation = Quaternion.Euler(0, 81, 0);
            Render(17);
            VerifyBoards();
            Assert.That(Quaternion.Angle(facing, field.rotation), Is.EqualTo(45).Within(.01f));
            Assert.That(head.position, Is.EqualTo(initial));
            Assert.That(head.eulerAngles.y, Is.EqualTo(81).Within(.001));
            var hold = game.Map.Notes.Single(n => n.Beat == 16 && !n.RightHand);
            Assert.That(hold.EndBeat, Is.GreaterThan(17));
            var expected = game.Map.WorldPosition(hold, 17, game.reach, game.Stride);
            Assert.That(Vector3.Distance(field.Find("Auto left hand").localPosition, expected), Is.LessThan(.0001f));
            var trail = field.TransformPoint(game.Map.TrailPosition(17,game.Stride));
            Assert.That(Vector2.Distance(RhythmRoomArea.Horizontal(trail),RhythmRoomArea.Horizontal(initial)), Is.LessThan(.0001f));
            Tick(x:true);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            var paused = field.rotation;
            Render(24);
            VerifyBoards();
            Assert.IsTrue(prompts.gameObject.activeSelf);
            Assert.That(Quaternion.Angle(paused,field.rotation), Is.LessThan(.01));
            Tick(x:true);
            Render(game.Map.EndBeat + 8);
            Assert.That(game.State, Is.EqualTo(SessionState.Finished));
            Assert.IsFalse(walls.gameObject.activeSelf);
            Assert.That(game.Judge.Perfect, Is.EqualTo(game.Map.Notes.Length));
            Assert.That(head.Find("Freeman Results/Final score").GetComponent<Text>().text, Is.EqualTo("100.00%"));
            Assert.That(head.Find("Freeman Results/Final grade/Letter 0").GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("牛"));
            Assert.That(head.Find("Freeman Results/Max combo").GetComponent<Text>().text, Is.EqualTo(game.Judge.MaxCombo.ToString("00")));
            Assert.That(head.Find("Freeman Results/Result actions").GetComponent<Text>().text, Does.Contain("再播一次"));
            var results = head.Find("Freeman Results");
            var background = results.Find("Background").GetComponent<Image>().material;
            Assert.That(background.shader.name, Is.EqualTo("Freeman/Result Panel"));
            Assert.IsTrue(background.shader.isSupported);
            Assert.That(results.Find("Run summary").GetComponent<Text>().text, Is.EqualTo("ALL PERFECT"));
            // The animated result must finish even when playback time is frozen.
            var stage = (RhythmStage)typeof(RhythmGame).GetField("stage", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            double end = Time.unscaledTimeAsDouble;
            stage.AnimateResults(end + .73);
            var impact = results.Find("Final grade/Impact 0").GetComponent<MeshRenderer>();
            Assert.IsTrue(impact.enabled);
            Assert.AreEqual(Vector3.one, results.Find("Final grade/Letter 0").localScale);
            stage.AnimateResults(end + 2);
            Assert.IsFalse(impact.enabled);
            Assert.AreEqual(Vector3.one, results.Find("Final grade/Letter 0").localScale);
            Assert.AreEqual("100.00%", results.Find("Final score").GetComponent<Text>().text);
            game.RecordingFrameSeconds = null;
            Tick(a:true);
            Assert.That(game.Judge.Perfect, Is.Zero);
            Assert.IsFalse(head.Find("Freeman Results").gameObject.activeSelf);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            game.SendMessage("LateUpdate");
            VerifyBoards();
            game.SendMessage("OnApplicationFocus", false);
            game.SendMessage("OnApplicationFocus", true);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            Tick(b:true);
            Assert.That(game.AutoPlaying, Is.False);
            Assert.That(game.Map, Is.Null);
            Assert.That(menu.gameObject.activeSelf, Is.True);
            Tick(b:true); Tick();
            Assert.That(guide.gameObject.activeSelf, Is.False);
            Assert.IsTrue(home.gameObject.activeInHierarchy);
            Assert.That(home.position, Is.EqualTo(originalPose.position));
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Step(Vector2.up); Tick(a:true);
            Assert.That(guide.gameObject.activeSelf, Is.True);
            Tick(a:true);
            Assert.That(head.Find("Room instructions/Heading").GetComponent<Text>().text, Does.Contain("1 / 3"));
            yield return new ExitPlayMode();
        }
    }
}
