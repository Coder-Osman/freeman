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
    public class RhythmTutorialTests
    {
        [Test]
        public void SourceChartAndPracticeWindowsMatch()
        {
            var tutorial = new RhythmTutorial();
            var map = tutorial.Map;
            Assert.That(map.Bpm, Is.EqualTo(196));
            Assert.That(map.OffsetSeconds, Is.EqualTo(.466).Within(.00001));
            Assert.That(map.StartBeat, Is.EqualTo(-8));
            Assert.That(map.ApproachSeconds, Is.EqualTo(1.25));
            Assert.That(map.EndBeat, Is.EqualTo(511.5));
            Assert.That(tutorial.Music.length, Is.EqualTo(179.593).Within(.08));
            Assert.That(map.Notes.Length, Is.EqualTo(121));
            Assert.That(map.Notes.Count(n => n.Hold.Length > 1 && n.Swing.HasValue), Is.EqualTo(6));
            CollectionAssert.AreEqual(new[] { 0, 11, 6, 4, 4 },
                RhythmTutorial.Lessons.Select(l => map.Notes.Count(l.Includes)));
            foreach (var lesson in RhythmTutorial.Lessons.Skip(1))
            {
                var first = map.Notes.First(lesson.Includes);
                var last = map.Notes.Last(lesson.Includes);
                Assert.That(map.BeatToSeconds(first.Beat) - map.ApproachSeconds, Is.GreaterThan(map.BeatToSeconds(lesson.End)));
                Assert.That(lesson.SourceBeat(lesson.End), Is.GreaterThan(last.EndBeat));
                Assert.False(map.Notes.Any(n => n.Beat < lesson.End && n.EndBeat >= lesson.Start));
            }
            Assert.That(RhythmTutorial.At(102).SourceBeat(102), Is.EqualTo(126));
            Assert.IsNull(RhythmTutorial.At(118));
            Assert.IsNull(RhythmTutorial.At(124));
            Assert.IsNull(RhythmTutorial.At(330));
            Assert.IsNull(RhythmTutorial.At(352));
        }

        [TestCase(88)]
        [TestCase(92)]
        public void TutorialDemonstratesAPairOfTapsOnTheSameBeat(int beat)
        {
            var map = new RhythmTutorial().Map;
            var pair = map.Notes.Where(n => n.Beat == beat).ToArray();
            Assert.AreEqual(2, pair.Length);
            Assert.IsTrue(pair.All(n => !n.Swing.HasValue && n.Hold.Length == 0));
            Assert.AreNotEqual(pair[0].RightHand, pair[1].RightHand);
            var lesson = RhythmTutorial.Lessons.Single(l => l.Kind == RhythmTutorial.Skill.Tap);
            Assert.IsTrue(pair.All(lesson.Includes));
        }

        [TestCase(.4f)]
        [TestCase(.7f)]
        [TestCase(1.2f)]
        public void RouteAndTargetsFitCalibratedRoom(float reach)
        {
            var tutorial = new RhythmTutorial();
            foreach (float side in new[] { 2f, 9f })
            {
                Assert.True(RhythmRoomArea.TryMeasure(Vector3.zero, Vector3.forward * side, Vector3.right * side, out var area));
                Assert.True(tutorial.Place(area, .7f, reach, 2));
                Assert.That(tutorial.Stride, Is.GreaterThan(0));
                if (side == 9) Assert.That(tutorial.Stride, Is.EqualTo(.7f).Within(.0001f));
                else Assert.That(tutorial.Stride, Is.LessThan(.7f));
                var pose = area.PlayfieldPose(tutorial.Map, tutorial.Anchor, tutorial.Stride, 1.65f);
                bool Fits(Vector3 point) => area.ContainsLocal(area.ToRoom(pose.position + pose.rotation * point));
                for (int beat = 0; beat < 512; ++beat)
                    Assert.True(Fits(tutorial.Map.TrailPosition(beat, tutorial.Stride)));
                foreach (var n in tutorial.Map.Notes)
                    for (double beat = n.Beat; beat <= n.EndBeat; beat += .25)
                        Assert.True(Fits(tutorial.Map.WorldPosition(n, beat, reach, tutorial.Stride)), n.Beat.ToString());
                Assert.That(tutorial.Facing.eulerAngles.y, Is.EqualTo(80f).Within(.001f));
            }
        }

        [Test]
        public void CrossingsDoNotRetriggerOrCatchUpAfterSkips()
        {
            Assert.True(TutorialDemo.Crossed(63.9, 64, 64, 196));
            Assert.False(TutorialDemo.Crossed(64, 64.05, 64, 196));
            Assert.False(TutorialDemo.Crossed(60, 64.1, 64, 196));
            Assert.False(TutorialDemo.Crossed(double.NaN, 64.1, 64, 196));
        }

        [UnityTest]
        public IEnumerator InvitationOfficialChapterPosterPauseAndFullMissPlaythrough()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var settings = new RhythmRoomTests();
            settings.SetRoomSettingDefaults();
            try
            {
                PlayerPrefs.DeleteKey(RhythmTutorial.InvitationPreference);
                PlayerPrefs.SetInt("Freeman.Room.ScrollSpeedTenths", 20);
                var game = RhythmRoomTests.CreateRoomGame();
                var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
                var head = game.head;
                var root = game.transform.Find("Freeman Room (Runtime)");
                bool Tick(bool a = false, bool b = false, bool x = false) => room.Update(a, b, x, default);
                void Calibrate()
                {
                    head.position = Vector3.up * 1.65f;
                    RhythmRoomTests.SettleBackground(room);
                    Tick(true); // boundary
                    Tick(true);
                    head.position += Vector3.forward * 2;
                    Tick(true);
                    head.position += Vector3.right * 2;
                    Tick(true);
                    Tick(true);
                }
                head.position = Vector3.up * 1.65f;
                Tick(); Tick(true);
                Calibrate();
                Assert.That(head.Find("Room instructions/Heading").GetComponent<Text>().text, Does.Contain("练一下"));
                Assert.False(room.InLobby);
                Tick(b: true);
                Assert.True(room.InLobby);
                Assert.That(PlayerPrefs.GetInt(RhythmTutorial.InvitationPreference), Is.EqualTo(1));
                Tick(x: true);
                yield return null;
                Calibrate();
                Assert.True(room.InLobby);
                Tick();
                Assert.IsNull(root.Find("Selection hall/Tutorial poster"));
                var poster = root.Find("Song posters/TUTORIAL poster");
                Assert.False(poster.gameObject.activeInHierarchy);
                ChapterTests.Enter(game, room);
                Assert.True(poster.gameObject.activeInHierarchy);
                var beacon = root.Find("TUTORIAL position beacon");
                head.position = beacon.position + Vector3.up * 1.638f;
                head.LookAt(poster);
                Tick();
                Assert.True(poster.Find("Focus frame").gameObject.activeInHierarchy);
                Assert.AreEqual("新手教程", poster.Find("Song").GetComponent<Text>().text);
                Assert.AreEqual("A  进入教程", poster.Find("Poster actions").GetComponent<Text>().text);
                Assert.IsNull(poster.Find("Auto Play"));
                Assert.False(root.Find("Selection hall/Score history").gameObject.activeInHierarchy);
                Assert.False(root.Find("Selection hall/Performance settings").gameObject.activeInHierarchy);
                Assert.AreEqual("Tutorial", root.GetComponent<AudioSource>().clip.name);
                Tick(true);
                Assert.False(room.InLobby);
                Assert.False(poster.gameObject.activeInHierarchy);
                Assert.IsNull(root.GetComponent<AudioSource>().clip);
                Assert.AreEqual("新手教程", head.Find("Room instructions/Heading").GetComponent<Text>().text);
                var tutorial = (RhythmTutorial)room.GetType().GetField("tutorial", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(room);
                Assert.That(RhythmRoomArea.Extend(Vector3.zero, Vector3.forward * 2, new Vector3(2, 0, 2), out var area), Is.EqualTo(RhythmRoomArea.Check.Valid));
                var start = area.ToWorld(tutorial.Anchor, 1.65f);
                head.rotation = area.Rotation * tutorial.Facing;
                var inward = tutorial.Anchor.x > area.Area.center.x ? Vector2.left : Vector2.right;
                head.position = area.ToWorld(tutorial.Anchor + inward * (RhythmRoomArea.StartRadius + .1f), 1.65f);
                Assert.True(area.ContainsLocal(area.ToRoom(head.position)));
                Assert.False(Tick(true), "Outside the start circle");
                Assert.False(game.TutorialPlaying);
                head.position = start;
                Assert.True(Tick(true));
                Assert.True(game.TutorialPlaying);
                Assert.AreEqual(1.25, game.NoteApproachSeconds, .0001);
                Assert.That(game.SongSeconds, Is.LessThan(0));
                var stage = game.transform.Find("Freeman Playfield (Runtime)");
                var demo = stage.Find("Tutorial demonstration");
                var captions = demo.Find("Tutorial captions");
                var guide = stage.Find("Movement guide");
                var label = captions.Find("Caption").GetComponent<Text>();
                double previous = 0;
                void At(double beat)
                {
                    double target = game.Map.BeatToSeconds(beat);
                    while (previous + .125 < target)
                    {
                        previous += .125;
                        game.RecordingFrameSeconds = previous;
                        game.SendMessage("LateUpdate");
                    }
                    game.RecordingFrameSeconds = previous = target;
                    game.SendMessage("LateUpdate");
                }
                void CheckCaptionPlacement()
                {
                    var forward = Vector3.ProjectOnPlane(demo.position - head.position, Vector3.up).normalized;
                    var right = Vector3.Cross(Vector3.up, forward);
                    var corners = new Vector3[4];
                    ((RectTransform)captions).GetWorldCorners(corners);
                    foreach (var corner in corners)
                    {
                        Assert.Greater(Vector3.Dot(corner - demo.position, right), .7f * game.reach);
                        Assert.Greater(Vector3.Dot(corner - head.position, forward), game.reach);
                    }
                    Assert.Greater(Vector3.Dot(captions.forward, (captions.position - head.position).normalized), .9f);
                    Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height);
                }
                void CheckWallScores()
                {
                    var walls = stage.Find("Playfield walls");
                    Assert.AreEqual(4, walls.childCount);
                    foreach (Transform wall in walls)
                    {
                        Assert.True(wall.Find("Grid").gameObject.activeInHierarchy);
                        var board = wall.Find("Scoreboard");
                        Assert.True(board.gameObject.activeInHierarchy);
                        Assert.AreEqual(game.Judge.LiveResult.PercentText, board.Find("Score").GetComponent<Text>().text);
                        Assert.AreEqual(game.Judge.Combo.ToString("00"), board.Find("Combo").GetComponent<Text>().text);
                    }
                }
                var group = captions.GetComponent<CanvasGroup>();
                At(.5);
                float fadingIn = group.alpha;
                At(3);
                Assert.That(group.alpha, Is.InRange(.01f, .99f));
                Assert.That(fadingIn, Is.InRange(.01f, group.alpha - .01f));
                Assert.That(group.alpha * captions.GetComponent<Image>().color.a, Is.EqualTo(.5f).Within(.05f));
                CheckWallScores();
                Assert.That(label.text, Does.Contain("欢迎"));
                Assert.That(RhythmRoomArea.Horizontal(demo.position - head.position).magnitude, Is.EqualTo(2 * game.reach).Within(.001));
                CheckCaptionPlacement();
                At(15);
                Assert.AreEqual("欢迎来到 Freeman！", label.text);
                At(24);
                CheckCaptionPlacement();
                Assert.That(label.text, Does.Contain("Tap").And.Contain("冲拳穿过蓝环"));
                void CheckHand(string side, Color expected)
                {
                    var joint = demo.Find("Instructor/Screen " + side + " hand");
                    Assert.That(joint.localScale.x, Is.EqualTo(.0945f * game.reach).Within(.0001f));
                    var block = new MaterialPropertyBlock();
                    joint.GetComponent<Renderer>().GetPropertyBlock(block);
                    var color = block.GetColor("_BaseColor");
                    Assert.That(color.r, Is.EqualTo(expected.r).Within(.001f));
                    Assert.That(color.g, Is.EqualTo(expected.g).Within(.001f));
                    Assert.That(color.b, Is.EqualTo(expected.b).Within(.001f));
                }
                CheckHand("left", new Color(.36f, 1, .82f));
                CheckHand("right", new Color(1, .86f, .16f));
                var hand = demo.Find("Instructor/Screen left hand");
                Assert.Less(hand.localPosition.x, 0);
                Assert.Less(Vector3.Distance(hand.position, demo.Find("Tap circle").position), .001f);
                Assert.That(game.Judge.Score, Is.Zero);
                At(56);
                Assert.That(group.alpha, Is.Zero);
                CheckWallScores();
                Assert.False(demo.gameObject.activeSelf);
                At(101);
                Assert.That(label.text, Does.Contain("动起来").And.Contain("边走边打"));
                var hip = demo.Find("Instructor/Hips");
                CheckCaptionPlacement();
                var firstHip = hip.position;
                var captionStart = captions.position;
                At(110);
                Assert.Greater(Vector3.Distance(hip.position, firstHip), .1f);
                Assert.AreEqual(captionStart, captions.position);
                Assert.True(demo.gameObject.activeSelf);
                Assert.False(guide.gameObject.activeInHierarchy);
                head.position = start + Vector3.right * 5;
                At(110);
                Assert.AreEqual(SessionState.Paused, game.State);
                Assert.False(demo.gameObject.activeSelf);
                Assert.That(captions.GetComponent<CanvasGroup>().alpha, Is.Zero);
                head.position = start;
                Tick(x: true);
                At(110);
                Assert.True(demo.gameObject.activeSelf);
                At(119);
                Assert.False(demo.gameObject.activeSelf);
                Assert.True(guide.gameObject.activeInHierarchy);
                At(200);
                CheckCaptionPlacement();
                var arrow = demo.Find("Flick silhouette");
                Assert.True(arrow.gameObject.activeInHierarchy);
                Assert.Less(Vector3.Dot(arrow.up, demo.right), 0);
                Assert.Less(arrow.up.y, 0);
                At(265.5);
                CheckCaptionPlacement();
                CheckWallScores();
                Assert.That(label.text, Does.Contain("Hold").And.Contain("跟着白圈从头滑到尾。"));
                Assert.That(label.text, Does.Not.Contain("有箭头"));
                Assert.Less(Vector3.Distance(hand.position, demo.Find("Demo cursor").position), .001f);
                At(352);
                CheckWallScores();
                Assert.False(demo.gameObject.activeSelf);
                Assert.That(captions.GetComponent<CanvasGroup>().alpha, Is.Zero);
                At(512);
                Assert.AreEqual(SessionState.Playing, game.State);
                At(515);
                Assert.That(game.Judge.Misses, Is.EqualTo(121));
                Assert.That(game.State, Is.EqualTo(SessionState.Finished));
                Assert.That(game.SongSeconds, Is.LessThan(game.music.length - 20));
                var results = head.Find("Freeman Results");
                Assert.True(results.gameObject.activeInHierarchy);
                Assert.That(results.Find("Result heading").GetComponent<Text>().text, Is.EqualTo("新手教程完成"));
                Assert.That(results.Find("Result actions").GetComponent<Text>().text, Does.Not.Contain("重试"));
                Assert.That(results.Find("TAP miss").GetComponent<Text>().text, Is.EqualTo("58"));
                Assert.That(results.Find("FLICK miss").GetComponent<Text>().text, Is.EqualTo("29"));
                Assert.That(results.Find("HOLD miss").GetComponent<Text>().text, Is.EqualTo("34"));
                Tick(b: true);
                Assert.True(room.InLobby);
                Assert.False(game.TutorialPlaying);
                Assert.IsNull(game.Map);
                Tick();
                Assert.True(poster.gameObject.activeInHierarchy);
                Assert.False(root.Find("Selection hall/正式谱 poster").gameObject.activeInHierarchy);
                ChapterTests.WalkOut(game, room);
                Assert.True(root.Find("Selection hall/正式谱 poster").gameObject.activeInHierarchy);
                Assert.False(poster.gameObject.activeInHierarchy);
            }
            finally { settings.RestoreRoomSettings(); }
            yield return new ExitPlayMode();
        }
    }
}
