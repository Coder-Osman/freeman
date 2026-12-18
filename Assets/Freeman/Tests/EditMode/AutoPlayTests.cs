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
        [TestCase("Meinichi", "liberity")]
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

        internal static Transform OpenPoster(RhythmGame game, RhythmRoom room)
        {
            var head = game.head;
            void Tick(bool confirm = false) => room.Update(confirm, false, false, default);
            Tick(); Tick(true);
            RhythmRoomTests.SettleBackground(room);
            Tick(true); Tick(true);
            head.position += Vector3.forward * 12;
            Tick(true);
            head.position += Vector3.right * 12;
            Tick(true);
            var invitation = RhythmTutorial.InvitationPreference;
            int previous = PlayerPrefs.GetInt(invitation, -1);
            PlayerPrefs.SetInt(invitation, 1);
            try { Tick(true); RhythmRoomTests.ConfirmView(room); room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds); }
            finally
            {
                if (previous < 0) PlayerPrefs.DeleteKey(invitation);
                else PlayerPrefs.SetInt(invitation, previous);
            }
            Assert.IsTrue(room.InLobby);
            var root = game.transform.Find("Freeman Room (Runtime)");
            ChapterTests.Enter(game, room);
            var poster = root.Find("Song posters/GEKKOU poster");
            var beacon = root.Find("GEKKOU position beacon");
            head.SetPositionAndRotation(beacon.position + Vector3.up * (head.position.y - .012f), poster.rotation);
            Tick();
            Assert.IsTrue(poster.Find("Auto Play/Master").gameObject.activeInHierarchy);
            Assert.IsFalse(poster.Find("Auto Play/Options").gameObject.activeInHierarchy);
            return poster;
        }

        static void Step(RhythmRoom room, Vector2 stick)
        {
            Assert.False(room.Update(false, false, false, stick));
            Assert.False(room.Update(false, false, false, default));
            Assert.True(room.InLobby);
        }

        internal static void Toggle(RhythmRoom room, AutoPlayOptions.Switch control = AutoPlayOptions.Switch.Master)
        {
            Step(room, Vector2.right);
            for (int i = 0; i < (int)control; i++) Step(room, Vector2.down);
            Assert.False(room.Update(true, false, false, default), control.ToString());
            for (int i = 0; i < (int)control; i++) Step(room, Vector2.up);
            Step(room, Vector2.left);
        }

        [UnityTest]
        public IEnumerator StickSelectsOneAutoPlayRowAndSetsItsValueWithoutChangingDifficulty()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = ChapterTests.Calibrate(game, 12, 0);
            ChapterTests.Enter(game, room);
            var head = game.head;
            var root = game.transform.Find("Freeman Room (Runtime)");
            var poster = root.Find("Song posters/UMIYURI KAITEITAN poster");
            head.SetPositionAndRotation(root.Find("UMIYURI KAITEITAN position beacon").position + Vector3.up * 1.638f, poster.rotation);
            room.Update(false, false, false, default);
            var menu = poster.Find("Auto Play");
            var master = menu.Find("Master");
            var options = menu.Find("Options");
            var card = (RectTransform)poster;
            var button = (RectTransform)master;
            var corner = card.InverseTransformPoint(button.TransformPoint(button.rect.min));
            Assert.That(corner.x, Is.EqualTo(card.rect.xMax).Within(.01f));
            Assert.That(corner.y, Is.EqualTo(card.rect.yMin).Within(.01f));
            Assert.AreEqual(button.rect.width, button.rect.height);
            Assert.True(button.rect.Contains(button.InverseTransformPoint(master.Find("Switch").position)));
            var difficulty = poster.Find("Difficulty options/Difficulty 6/Selected").GetComponent<Image>();
            bool On(string row) => menu.Find(row + "/Switch/Knob").localPosition.x > 0;
            void Active(string row) => Assert.Greater(menu.Find(row).GetComponent<Image>().color.g, .9f, row);
            void Move(Vector2 stick)
            {
                Step(room, stick);
                Assert.True(difficulty.enabled, "Auto Play must not consume a difficulty step");
            }

            var frame = poster.Find("Focus frame").gameObject;
            var actions = poster.Find("Poster actions").GetComponent<Text>();
            Assert.True(frame.activeInHierarchy);
            Move(Vector2.right);
            Active("Master");
            Assert.False(frame.activeInHierarchy);
            Assert.That(actions.text, Does.Contain("开启"));
            Move(Vector2.down);
            Move(Vector2.right);
            Assert.False(On("Master"), "Entering Auto Play only changes focus.");
            Assert.False(options.gameObject.activeInHierarchy);
            Assert.False(room.Update(true, false, false, default));
            Assert.That(actions.text, Does.Contain("关闭"));
            Assert.True(On("Master"));
            Assert.True(options.gameObject.activeInHierarchy);
            room.Update(false, false, false, Vector2.down);
            room.Update(false, false, false, Vector2.down);
            room.Update(false, false, false, default);
            Active("Options/Turn");
            Move(Vector2.left);
            Move(Vector2.left);
            Assert.False(On("Options/Turn"));
            Assert.True(On("Options/Hit"));
            Move(Vector2.down);
            Active("Options/Hit");
            Move(Vector2.left);
            Assert.False(On("Options/Hit"));
            Move(Vector2.down);
            Move(Vector2.down);
            Active("Options/Third person");
            Move(Vector2.right);
            Move(Vector2.up);
            Move(Vector2.left);
            Assert.True(On("Options/Third person"), "Turning off an already-off switch must not change modes");
            Move(Vector2.right);
            Assert.True(On("Options/Hit"));
            Assert.False(On("Options/Third person"));
            Move(Vector2.down);
            Move(Vector2.right);
            Assert.False(On("Options/Hit"));
            Move(Vector2.up);
            Move(Vector2.up);
            Move(Vector2.right);
            Assert.True(On("Options/Turn"));
            Assert.False(On("Options/Third person"));
            Move(Vector2.up);
            Active("Master");
            Assert.False(room.Update(true, false, false, default));
            Assert.False(On("Master"));
            Assert.False(options.gameObject.activeInHierarchy);
            Assert.False(room.Update(true, false, false, default));
            Assert.True(On("Options/Turn"));
            Assert.False(On("Options/Hit"));
            Move(Vector2.left);
            Assert.True(frame.activeInHierarchy);
            Assert.True(On("Master"), "Returning to difficulty must preserve Auto Play.");
            Assert.False(options.gameObject.activeInHierarchy);
            room.Update(false, false, false, Vector2.down);
            Assert.IsFalse(difficulty.enabled);
            room.Update(false, false, false, default);
            Assert.True(room.Update(true, false, false, default));
            Assert.True(game.AutoPlaying && game.AutomaticTurn);
            Assert.False(game.AutomaticHits || game.ThirdPerson);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AutoPlaySelectionIgnoresHeadMotionAndClearsWhenLeavingTheSong()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = ChapterTests.Calibrate(game, 12, 0);
            ChapterTests.Enter(game, room);
            var head = game.head;
            var root = game.transform.Find("Freeman Room (Runtime)");
            var poster = root.Find("Song posters/UMIYURI KAITEITAN poster");
            var mark = root.Find("UMIYURI KAITEITAN position beacon").position + Vector3.up * 1.638f;
            head.SetPositionAndRotation(mark, poster.rotation);
            room.Update(false, false, false, default);
            Step(room, Vector2.down);
            var difficulty = poster.Find("Difficulty options/Difficulty 13/Selected").GetComponent<Image>();
            var master = poster.Find("Auto Play/Master");
            var options = poster.Find("Auto Play/Options");
            var turn = options.Find("Turn");
            bool On(Transform row) => row.Find("Switch/Knob").localPosition.x > 0;
            Assert.True(difficulty.enabled);
            head.LookAt(master);
            Assert.False(room.Update(true, false, false, default));
            Assert.False(On(master), "Looking at the switch must not select it.");
            head.rotation = Quaternion.LookRotation(-poster.forward);
            Assert.False(room.Update(true, false, false, Vector2.right));
            Assert.False(On(master), "Confirm cannot leak through a focus change.");
            room.Update(false, false, false, default);
            Assert.False(room.Update(true, false, false, default));
            Assert.True(On(master));
            Step(room, Vector2.down);
            typeof(RhythmRoom).GetField("openedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(room, Time.unscaledTimeAsDouble - 1);
            foreach (var target in new[] { options.Find("Hit"), root.Find("Selection hall/Performance settings"),
                root.Find("Selection hall/Score history"), poster })
            {
                head.LookAt(target);
                room.Update(false, false, false, default);
                Assert.True(options.gameObject.activeInHierarchy);
                Assert.Greater(turn.GetComponent<Image>().color.g, .9f);
            }
            Assert.False(room.Update(true, false, false, default));
            Assert.False(On(turn));
            Assert.True(On(options.Find("Hit")));
            Assert.False(room.Update(false, true, false, default));
            Assert.False(options.gameObject.activeInHierarchy);
            Assert.True(poster.Find("Focus frame").gameObject.activeSelf);
            Step(room, Vector2.right);
            Assert.False(room.Update(true, false, false, Vector2.left));
            Assert.True(room.InLobby);
            room.Update(false, false, false, default);
            Step(room, Vector2.right);
            Assert.True(options.gameObject.activeInHierarchy);
            head.position = mark + poster.right * .65f;
            room.Update(false, false, false, default);
            Assert.False(master.gameObject.activeInHierarchy);
            head.SetPositionAndRotation(mark, poster.rotation);
            room.Update(false, false, false, default);
            Assert.True(poster.Find("Focus frame").gameObject.activeInHierarchy);
            Assert.False(options.gameObject.activeInHierarchy);
            Assert.True(difficulty.enabled && On(master) && !On(turn));
            yield return new ExitPlayMode();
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
            var poster = OpenPoster(game, room);
            Toggle(room);
            Toggle(room, AutoPlayOptions.Switch.Turn);
            head.LookAt(poster);
            Assert.IsTrue(room.Update(true, false, false, default));
            Assert.IsTrue(!game.AutomaticTurn && game.AutoPlaying && game.AutomaticHits);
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
            Assert.IsFalse(game.AutoPlaying);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PosterSwitchesKeepTheStageFixedForAWalkingSpectator()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var head = game.head;
            head.position = Vector3.up * 1.65f;
            var poster = OpenPoster(game, room);
            var controls = poster.Find("Auto Play");
            var drawer = controls.Find("Options");
            bool On(string name) => controls.Find(name + "/Switch/Knob").localPosition.x > 0;
            void PressA() => Assert.False(room.Update(true, false, false, default));
            void Check(bool turn, bool hit, bool third)
            {
                Assert.IsTrue(drawer.gameObject.activeInHierarchy);
                Assert.AreEqual(turn, On("Options/Turn"));
                Assert.AreEqual(hit, On("Options/Hit"));
                Assert.AreEqual(third, On("Options/Third person"));
            }
            Assert.IsFalse(On("Master"));
            Step(room, Vector2.right);
            PressA();
            Check(true, true, false);
            PressA();
            Assert.IsFalse(drawer.gameObject.activeSelf);
            PressA();
            var master = (RectTransform)controls.Find("Master");
            var panel = (RectTransform)drawer;
            var edge = master.TransformPoint(Vector3.right * master.rect.xMax);
            Assert.Less(panel.InverseTransformPoint(edge).x, panel.rect.xMin);
            Step(room, Vector2.down);
            Step(room, Vector2.down);
            Step(room, Vector2.down);
            PressA();
            Check(false, false, true);
            Step(room, Vector2.up);
            PressA();
            Check(false, true, false);
            Step(room, Vector2.down);
            PressA();
            Step(room, Vector2.up);
            Step(room, Vector2.up);
            PressA();
            Check(true, false, false);
            Step(room, Vector2.down);
            Step(room, Vector2.down);
            PressA();
            Check(false, false, true);
            room.Update(false, true, false, default);
            Assert.IsFalse(drawer.gameObject.activeSelf);
            Assert.IsTrue(On("Master"));
            Step(room, Vector2.right);
            Check(false, false, true);
            Step(room, Vector2.left);
            Assert.IsTrue(room.Update(true, false, false, default));
            Assert.IsTrue(game.ThirdPerson && game.AutomaticHits);
            var field = game.transform.Find("Freeman Playfield (Runtime)");
            var actor = field.Find("Auto player");
            var original = new Pose(field.position, field.rotation);
            void Render(double beat)
            {
                game.RecordingFrameSeconds = game.Map.BeatToSeconds(beat);
                game.SendMessage("LateUpdate");
                Assert.AreEqual(original.position, field.position);
                Assert.AreEqual(original.rotation, field.rotation);
                Assert.That(RhythmRoomArea.Horizontal(actor.localPosition),
                    Is.EqualTo(RhythmRoomArea.Horizontal(game.Map.TrailPosition(beat, game.Stride))));
            }
            Render(0);
            var start = actor.position;
            Assert.IsTrue(actor.Find("Performer/Head").gameObject.activeInHierarchy);
            head.SetPositionAndRotation(head.position + Vector3.right * 1.2f, Quaternion.Euler(-15, 131, 0));
            var spectator = new Pose(head.position, head.rotation);
            Render(16);
            var facing = actor.rotation;
            Assert.Greater(Vector3.Distance(start, actor.position), .1f);
            Render(17);
            Assert.That(Quaternion.Angle(facing, actor.rotation), Is.EqualTo(45).Within(.01));
            Assert.AreEqual(spectator.position, head.position);
            Assert.AreEqual(spectator.rotation, head.rotation);
            var hold = game.Map.Notes.Single(n => n.Beat == 16 && !n.RightHand);
            var expected = field.TransformPoint(game.Map.WorldPosition(hold, 17, game.reach, game.Stride));
            Assert.Less(Vector3.Distance(expected, actor.Find("Performer/Screen left hand").position), .001f);
            Assert.Greater(game.Judge.Perfect, 0);
            Assert.Zero(game.Judge.Misses);
            room.Update(false, true, false, default);
            Assert.IsTrue(room.InLobby);
            Assert.IsFalse(game.ThirdPerson || game.AutomaticHits || game.AutoPlaying);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ManualStrikesWithAndWithoutAutomaticTurning()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var game = RhythmRoomTests.CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", flags).GetValue(game);
            var scores = new ScoreHistory(System.IO.Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid().ToString("N")));
            typeof(RhythmRoom).GetField("scores", flags).SetValue(room, scores);
            var head = game.head;
            head.position = Vector3.up * 1.65f;
            var poster = OpenPoster(game, room);
            Toggle(room);
            Toggle(room, AutoPlayOptions.Switch.Hit);
            foreach (bool turn in new[] { true, false })
            {
                if (!turn)
                {
                    head.LookAt(poster);
                    room.Update(false, false, false, default);
                    Toggle(room, AutoPlayOptions.Switch.Turn);
                }
                head.LookAt(poster);
                Assert.True(room.Update(true, false, false, default));
                Assert.True(game.AutoPlaying);
                Assert.AreEqual(turn, game.AutomaticTurn);
                Assert.False(game.ThirdPerson || game.AutomaticHits);
                var field = game.transform.Find("Freeman Playfield (Runtime)");
                Assert.IsNull(field.Find("Auto player"));
                Assert.IsNull(field.Find("Auto left hand"));
                void Render(double beat)
                {
                    game.RecordingFrameSeconds = game.Map.BeatToSeconds(beat);
                    game.SendMessage("LateUpdate");
                }
                Render(0);
                Assert.Zero(game.Judge.Perfect);
                var note = game.Map.Notes[0];
                var target = game.Map.WorldPosition(note, note.Beat, game.reach, game.Stride);
                var sample = new HandSample(true, target, target - Vector3.forward * .02f, .01f);
                typeof(RhythmGame).GetMethod("AdvanceStage", flags).Invoke(game,
                    new object[] { sample, default(HandSample), game.Map.BeatToSeconds(0) });
                Render(16);
                Assert.AreEqual(NoteState.Hit, game.Judge.States[0]);
                Assert.Greater(game.Judge.Misses, 0);
                var facing = field.rotation;
                var stage = (RhythmStage)typeof(RhythmGame).GetField("stage", flags).GetValue(game);
                var realTip = head.position + head.forward * .5f;
                game.SampleHand(0, realTip, true, .02f, 0, false);
                stage.FollowPlayer(17);
                var still = game.SampleHand(0, realTip, true, .02f, .02, false);
                Assert.AreEqual(Vector3.zero, still.Velocity);
                Assert.AreEqual(still.Previous, still.Position);
                var actual = game.SampleHand(0, realTip + .04f * field.right, true, .02f, .04, false);
                Assert.Less(Vector3.Distance(actual.Velocity, Vector3.right), .001);
                Render(17);
                Assert.That(Quaternion.Angle(facing, field.rotation), Is.EqualTo(turn ? 45 : 0).Within(.02));
                var position = field.TransformPoint(game.Map.TrailPosition(17, game.Stride));
                Assert.Less(RhythmRoomArea.Horizontal(position - head.position).magnitude, .001f);
                Render(game.Map.EndBeat + 8);
                Assert.AreEqual(SessionState.Finished, game.State);
                Assert.IsEmpty(scores.Read("Gekkou", "freedom", ScoreHistory.Order.Time, game.Judge.MaxScore));
                game.RecordingFrameSeconds = null;
                room.Update(false, true, false, default);
                Assert.IsTrue(room.InLobby);
                yield return null;
            }
            head.LookAt(poster);
            Toggle(room);
            Assert.IsTrue(room.Update(true, false, false, default));
            Assert.IsFalse(game.AutoPlaying || game.AutomaticHits || game.ThirdPerson);
            yield return new ExitPlayMode();
        }

        [Test]
        public void GyroscopeRisesFromHalfHeightWithTwiceTheTimeAndKeepsItsFastFall()
        {
            static float Height(float seconds) =>
                GyroMotion.Tip(seconds*GyroMotion.TravelSpeed).y-GyroMotion.Rest.y;
            const float fall=.25f, apex=GyroMotion.Contact-fall;
            float lift=apex-2*fall*Mathf.Sqrt(.5f);
            float peak=Height(apex);
            Assert.AreEqual(152.88f,peak,.001f);
            Assert.Greater(Height(0),peak);
            Assert.Greater(Height(0)-Height(.25f),35f,"The opening drop must be visible in the first quarter second");
            Assert.Less(Height(lift),Height(0));
            Assert.AreEqual(.5f*peak,Height(lift),.001f);
            Assert.AreEqual(.5f*(Height(0)+Height(lift)),Height(.5f*lift),.001f);
            Assert.AreEqual(.75f*peak,Height(apex-fall),.001f);
            Assert.AreEqual(.75f*peak,Height(apex+.5f*fall),.001f);
            Assert.AreEqual(0,Height(GyroMotion.Contact),.001f);
            Assert.AreEqual(0,Height(GyroMotion.Contact+.1f),.001f);
        }

        [UnityTest]
        public IEnumerator EntrancePlaysOncePerVisitAndHoldsTheLandedWord()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            void Tick(bool confirm = false) => room.Update(confirm, false, false, Vector2.zero);
            Tick();
            var home = game.transform.Find("Freeman Room (Runtime)/Entry space/Start menu");
            var title = home.Find("Title").GetComponent<EntranceTitle>();
            var visual = title.GetComponent<MeshRenderer>();
            var sound = title.GetComponent<AudioSource>();
            var mesh = title.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(visual.sharedMaterial.shader.name, Is.EqualTo("Freeman/Entrance"));
            Assert.That(visual.sharedMaterial.mainTexture, Is.Not.Null);
            Assert.That(sound.clip.length, Is.EqualTo(6.35f).Within(.02f));
            Assert.IsFalse(sound.loop);
            Assert.IsFalse(visual.enabled);
            title.ShowPose(1.5);
            Assert.IsTrue(visual.enabled);
            title.ShowPose(1.8);
            Assert.IsFalse(visual.enabled, "The last EE fragments should have cleared before MAN.");
            title.ShowPose(2.25);
            Assert.IsTrue(visual.enabled);
            title.ShowPose(3.75);
            Assert.IsTrue(visual.enabled);
            title.ShowPose(4.85);
            // The buffer is sized for the busiest frame. Unused vertices are uninitialized.
            Vector3[] DrawnVertices()
            {
                var draw = mesh.GetSubMesh(0);
                Assert.Greater(draw.vertexCount, 0);
                var points = mesh.vertices.Skip(draw.firstVertex).Take(draw.vertexCount).ToArray();
                Assert.AreEqual(draw.vertexCount, points.Length);
                Assert.IsTrue(points.All(v => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)));
                return points;
            }
            var settled = DrawnVertices();
            // Front quads carry the six glyph IDs (E is used twice). Check both
            // the arc and its inward normals, independent of the menu's world yaw.
            var data = new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(0, data);
            int faces = 0;
            for (int i = 0; i < settled.Length; i += 4)
            {
                if (Mathf.RoundToInt(data[mesh.GetSubMesh(0).firstVertex + i].z * 255) > 5) continue;
                var centre = (settled[i] + settled[i+1] + settled[i+2] + settled[i+3]) / 4;
                var toPlayer = game.head.position - title.transform.TransformPoint(centre);
                var normal = title.transform.TransformDirection(
                    Vector3.Cross(settled[i+1] - settled[i], settled[i+3] - settled[i]));
                toPlayer.y = normal.y = 0;
                Assert.That(toPlayer.magnitude, Is.EqualTo(1.65f).Within(.003f));
                Assert.Less(Vector3.Angle(normal, toPlayer), 1f, "Letter faces away from the player.");
                faces++;
            }
            Assert.AreEqual(7, faces);
            title.ShowPose(60);
            Tick();
            Assert.IsTrue(visual.enabled, "A visible menu must not restart on each tick.");
            CollectionAssert.AreEqual(settled, DrawnVertices());

            Tick(true);
            Assert.IsFalse(home.gameObject.activeInHierarchy);
            Assert.IsFalse(sound.isPlaying);
            room.Update(false, true, false, Vector2.zero);
            Assert.IsTrue(home.gameObject.activeInHierarchy);
            Assert.IsFalse(visual.enabled, "Re-entering should replay from the first frame.");
            Assert.AreSame(mesh, title.GetComponent<MeshFilter>().sharedMesh);
            Object.Destroy(game.gameObject);
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CompactMenuKeysKeepAStableRayTargetDuringFocusChanges()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", fields).GetValue(game);
            room.Update(false, false, false, Vector2.zero);
            var input = (StartMenu)typeof(RhythmRoom).GetField("home", fields).GetValue(room);
            var menu = game.transform.Find("Freeman Room (Runtime)/Entry space/Start menu");
            var start = (RectTransform)menu.Find("Start");
            var workshop = (RectTransform)menu.Find("Workshop");
            Assert.That(start.rect.width, Is.LessThan(menu.GetComponent<RectTransform>().rect.width * .5f));
            Assert.AreEqual(start.rect.size, workshop.rect.size);
            float resting = workshop.localScale.x;
            Assert.Less(resting, start.localScale.x);
            input.Read(Vector2Int.down, false, default, default, .08f);
            Assert.That(workshop.localScale.x, Is.InRange(resting + .001f, .999f));
            input.Read(Vector2Int.up, false, default, default, .08f);
            Assert.AreEqual(resting, workshop.localScale.x);

            int Point(RectTransform key, float offset)
            {
                var target = menu.TransformPoint(key.anchoredPosition + Vector2.right * offset);
                var origin = game.head.position;
                return input.Read(Vector2Int.zero, false, default,
                    new MenuRay(new Ray(origin, target - origin), true), .02f);
            }
            Assert.AreEqual(-1, Point(workshop, 250), "The old long tail must not respond.");
            Assert.AreEqual(StartMenu.Workshop, Point(workshop, workshop.rect.xMax - 4));
            Assert.AreEqual(StartMenu.Start, Point(start, -126));
            input.SetTracking(true, true);
            Assert.AreEqual("选择章节", menu.Find("Start label").GetComponent<Text>().text);
            Assert.AreEqual(StartMenu.Start, Point(start, 0));
            Object.Destroy(game.gameObject);
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FollowFromThePosterThenReturnToTheSameLobby()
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
            Assert.That(home.Find("Title").GetComponent<EntranceTitle>(), Is.Not.Null);
            Assert.IsNull(home.Find("Wave"));
            Assert.That(home.Find("Start caption").GetComponent<Text>().text, Is.EqualTo("G A M E   S T A R T"));
            Assert.That(home.Find("Workshop caption").GetComponent<Text>().text, Is.EqualTo("W O R K S H O P"));
            Assert.That(home.Find("Controls"), Is.Null);
            Assert.That(home.Find("Tracking").GetComponent<Text>().enabled, Is.False);
            Assert.That(Vector3.Distance(home.position, initial + head.forward * 1.65f - Vector3.up * .14f), Is.LessThan(.0001));
            var originalPose = new Pose(home.position, home.rotation);
            head.SetPositionAndRotation(initial + Vector3.right, Quaternion.Euler(15, 108, 10));
            Tick();
            Assert.That(home.position, Is.EqualTo(originalPose.position));
            Assert.That(home.rotation, Is.EqualTo(originalPose.rotation));
            head.SetPositionAndRotation(initial, Quaternion.Euler(0, 61, 0));
            var startKey = home.Find("Start").GetComponent<Image>();
            var workshopKey = home.Find("Workshop").GetComponent<Image>();
            Assert.That(startKey.material.shader.name, Is.EqualTo("Freeman/Entrance Key"));
            Assert.That(workshopKey.material, Is.SameAs(startKey.material));
            Assert.That(startKey.color.a, Is.GreaterThan(workshopKey.color.a));
            var ray = new MenuRay(new Ray(initial, startKey.transform.position - initial), false);
            room.UpdateWithRays(false, false, false, Vector2.zero, default, ray);
            room.UpdateWithRays(false, false, false, Vector2.down, default, ray);
            room.UpdateWithRays(false, false, false, Vector2.down, default, ray);
            Assert.IsNull(home.Find("Auto Play"));
            Assert.IsNull(entry.Find("Auto play selection"));
            Assert.IsFalse(room.ModeShortcut(), "Y cannot bypass calibration from the main menu.");
            Assert.That(workshopKey.color.a, Is.GreaterThan(startKey.color.a),
                "A resting pointer must not steal stick focus.");
            Tick(); Tick(stick:Vector2.up); Tick();
            var poster = OpenPoster(game, room);
            initial = head.position;
            Toggle(room);
            Assert.IsFalse(room.OpenWorkshop());
            Assert.IsFalse(guide.gameObject.activeSelf);
            var menu = poster.Find("Auto Play");
            foreach (var label in menu.GetComponentsInChildren<Text>(true))
                Assert.That(label.preferredWidth, Is.LessThanOrEqualTo(label.rectTransform.rect.width), label.name);
            head.LookAt(poster);
            Assert.IsTrue(Tick(a:true));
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
                    Assert.That(board.Find("Grade/Letter 0").GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("SSS"));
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
            Assert.IsFalse(head.Find("Freeman Results/Final grade").gameObject.activeSelf);
            Assert.IsNotNull(head.Find("Freeman Results/Perfect gyroscope"));
            Assert.That(head.Find("Freeman Results/Max combo").GetComponent<Text>().text, Is.EqualTo(game.Judge.MaxCombo.ToString("00")));
            Assert.That(head.Find("Freeman Results/Result actions").GetComponent<Text>().text, Does.Contain("再播一次"));
            var results = head.Find("Freeman Results");
            var background = results.Find("Background").GetComponent<Image>().material;
            Assert.That(background.shader.name, Is.EqualTo("Freeman/Result Panel"));
            Assert.IsTrue(background.shader.isSupported);
            Assert.That(results.Find("Run summary").GetComponent<Text>().text, Is.EqualTo("全完美"));
            // The animated result must finish even when playback time is frozen.
            var stage = (RhythmStage)typeof(RhythmGame).GetField("stage", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            double end = Time.unscaledTimeAsDouble;
            var gyro=results.Find("Perfect gyroscope");
            var impact=results.Find("Landing wave");
            var echo=results.Find("Impact echo");
            stage.AnimateResults(end);
            Assert.False(echo.gameObject.activeSelf);
            static Vector3[] Vertices(Transform panel, string name="Final score")
            {
                Canvas.ForceUpdateCanvases();
                return panel.Find(name).GetComponent<CanvasRenderer>().GetMesh().vertices;
            }
            var restingScore = Vertices(results);
            var restingRow = Vertices(results,"TAP row");
            var restingRule = Vertices(results,"Stats rule");
            var restingCover = Vertices(results,"Song jacket");
            Assert.GreaterOrEqual(restingScore.Length, 28);
            var wheel=gyro.Find("Upright frame/X cradle/Z carriage/Spindle/Flywheel");
            var spokes=wheel.Cast<Transform>().Where(t=>t.name=="Swept spoke").Select(t=>
                t.localRotation*t.GetComponent<MeshFilter>().sharedMesh.bounds.center).ToArray();
            Assert.AreEqual(3,spokes.Length);
            for (int i=0;i<3;i++)
                Assert.AreEqual(120f,Vector3.Angle(spokes[i],spokes[(i+1)%3]),.01f);
            Assert.AreEqual(2,wheel.Cast<Transform>().Count(t=>t.name=="Spin index"));
            float entryY = gyro.localPosition.y;
            Assert.Greater(entryY-GyroMotion.Rest.y,220);
            var centre=results.localPosition;
            var rest=results.localRotation;
            var rule=results.Find("Stats rule");
            var frame=results.Find("Background");
            var score=results.Find("Final score");
            var ruleHome=rule.position;
            var frameHome=frame.position;
            var scoreHome=score.position;
            var cameraPosition=head.position;
            var cameraRotation=head.rotation;
            float prevY=entryY, prevStep=0;
            for (int i=1;i<=98;i++)
            {
                stage.AnimateResults(end+GyroMotion.Contact*(i/98f));
                float height=gyro.localPosition.y, step=height-prevY;
                if (i<=61)
                {
                    Assert.Less(step,0);
                    if (i>1) Assert.AreEqual(prevStep,step,.001f);
                }
                // Frame 62 spans both slopes. The higher entry makes the net
                // motion in that frame downward even though lift has begun.
                else if (i==62)
                {
                    Assert.Less(step,0);
                    Assert.Greater(height-GyroMotion.Rest.y,76.44f);
                }
                else
                {
                    if (i<=83) Assert.Greater(step,0);
                    else Assert.Less(step,0);
                    // On both sides of the apex velocity decreases.
                    if (i>=64) Assert.Less(step,prevStep);
                }
                Assert.GreaterOrEqual(height,GyroMotion.Rest.y-.001f);
                prevY=height;
                prevStep=step;
                Assert.AreEqual(centre,results.localPosition);
                if (i<98)
                {
                    Assert.IsFalse(impact.gameObject.activeSelf);
                    Assert.IsFalse(echo.gameObject.activeSelf);
                }
            }
            // The frame recoils immediately. Individual pieces wait for the ring.
            double contact=end+GyroMotion.Contact;
            stage.AnimateResults(contact);
            Assert.True(echo.gameObject.activeSelf);
            Assert.Less(Vector3.Distance(gyro.localPosition+Vector3.left*6,echo.localPosition),.001f);
            Assert.AreEqual(gyro.localRotation,echo.localRotation);
            var echoWheel=echo.Find("Upright frame/X cradle/Z carriage/Spindle/Flywheel");
            var frozen=echoWheel.localRotation;
            Assert.AreEqual(wheel.localRotation,frozen);
            var echoPart=echoWheel.Find("Swept spoke");
            Assert.AreSame(wheel.Find("Swept spoke").GetComponent<MeshFilter>().sharedMesh,
                echoPart.GetComponent<MeshFilter>().sharedMesh);
            var ghostGlass=echoPart.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(0,ghostGlass.GetFloat("_DepthWrite"));
            float opacity=ghostGlass.GetVector("_Light").x;
            Assert.AreEqual(.12f,opacity,.0001f);
            stage.AnimateResults(contact+.055);
            Assert.IsTrue(impact.gameObject.activeSelf);
            Assert.AreEqual(GyroMotion.Rest.y,gyro.localPosition.y,.001f);
            Assert.Less(results.localPosition.y,centre.y);
            Assert.Greater(Quaternion.Angle(rest,results.localRotation),.5f);
            float unit=results.localScale.x;
            Assert.Greater(Vector3.Distance(frame.position,frameHome)/unit,12f);
            Assert.Greater(Vector3.Distance(rule.position,ruleHome)/unit,12f);
            Assert.Greater(Vector3.Distance(score.position,scoreHome)/unit,10f);
            Assert.AreEqual(Vector3.Distance(ruleHome,scoreHome),Vector3.Distance(rule.position,score.position),.0001f);
            Assert.AreEqual(cameraPosition,head.position);
            Assert.AreEqual(cameraRotation,head.rotation);
            CollectionAssert.AreEqual(restingScore,Vertices(results));
            var firstHit=results.localPosition;
            stage.AnimateResults(contact+.14);
            Assert.AreEqual(opacity*.5f,ghostGlass.GetVector("_Light").x,.0001f);
            stage.AnimateResults(contact+.17);
            Assert.Greater(results.localPosition.y,centre.y);
            Assert.True(echo.gameObject.activeSelf);
            Assert.AreEqual(frozen,echoWheel.localRotation);
            Assert.AreNotEqual(frozen,wheel.localRotation);
            Assert.Less(ghostGlass.GetVector("_Light").x,opacity);
            var arrival=Vertices(results);
            Assert.Greater(Vector3.Distance(arrival[0],restingScore[0]),5);
            Assert.AreEqual(restingScore.Last(),arrival.Last(),"Wave has not reached the percent sign");
            // The left echo lasts through frame 114 and clears before frame 115.
            stage.AnimateResults(contact+16/60.0);
            Assert.True(echo.gameObject.activeSelf);
            Assert.That(ghostGlass.GetVector("_Light").x,Is.GreaterThan(0f).And.LessThan(.002f));
            stage.AnimateResults(contact+17/60.0);
            Assert.IsFalse(echo.gameObject.activeSelf);
            stage.AnimateResults(contact+.43);
            var separated=Vertices(results);
            Assert.Greater(Vector3.Distance(separated.Last(),restingScore.Last()),5);
            Assert.Greater(Vector3.Distance(separated[0]-restingScore[0],separated[4]-restingScore[4]),5);
            Assert.Greater(Vertices(results,"TAP row").Length,restingRow.Length);
            Assert.Greater(Vertices(results,"Stats rule").Length,restingRule.Length);
            CollectionAssert.AreNotEqual(restingCover,Vertices(results,"Song jacket"));

            // The digit spacing must already be closing as the board comes to rest.
            // A delayed reset can satisfy a final-position check while snapping on the way home.
            stage.AnimateResults(contact+1);
            Assert.AreEqual(centre,results.localPosition);
            Assert.AreEqual(rest,results.localRotation);
            var settling=Vertices(results);
            CollectionAssert.AreNotEqual(restingScore,settling,"Digits continue to swing after the frame settles");
            float remaining=settling.Zip(restingScore,Vector3.Distance).Max();
            Assert.Less(remaining,18f,"Most of the displacement should be gone by one second");
            for (int i=61;i<=120;i++)
            {
                stage.AnimateResults(contact+i/60.0);
                var next=Vertices(results);
                float step=next.Zip(settling,Vector3.Distance).Max();
                Assert.Less(step,1f,"Sudden score movement after one second at frame "+i);
                settling=next;
            }
            stage.AnimateResults(contact+.43);
            CollectionAssert.AreEqual(separated,Vertices(results),"Seeking must reproduce the same poses");
            stage.AnimateResults(contact+.055);
            Assert.AreEqual(firstHit,results.localPosition);
            Assert.True(echo.gameObject.activeSelf);
            CollectionAssert.AreEqual(restingScore,Vertices(results));
            stage.AnimateResults(contact+2);
            CollectionAssert.AreEqual(restingScore,Vertices(results));
            CollectionAssert.AreEqual(restingRow,Vertices(results,"TAP row"));
            CollectionAssert.AreEqual(restingRule,Vertices(results,"Stats rule"));
            CollectionAssert.AreEqual(restingCover,Vertices(results,"Song jacket"));
            Assert.AreEqual(GyroMotion.Rest.y,gyro.localPosition.y,.001f);
            Assert.IsFalse(impact.gameObject.activeSelf);
            Assert.AreEqual("100.00%", results.Find("Final score").GetComponent<Text>().text);
            stage.AnimateResults(contact+.135);
            game.RecordingFrameSeconds = null;
            Tick(a:true);
            Assert.AreEqual(centre,results.localPosition);
            Assert.AreEqual(rest,results.localRotation);
            Assert.That(game.Judge.Perfect, Is.Zero);
            Assert.IsFalse(head.Find("Freeman Results").gameObject.activeSelf);
            Assert.IsFalse(gyro.gameObject.activeSelf);
            Assert.IsFalse(echo.gameObject.activeSelf);
            Assert.IsFalse(impact.gameObject.activeSelf);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            game.SendMessage("LateUpdate");
            VerifyBoards();
            game.SendMessage("OnApplicationFocus", false);
            game.SendMessage("OnApplicationFocus", true);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            Tick(b:true);
            Assert.That(game.AutoPlaying, Is.False);
            Assert.That(game.Map, Is.Null);
            Tick();
            Assert.IsTrue(room.InLobby);
            Assert.IsTrue(poster.gameObject.activeInHierarchy);
            Assert.IsFalse(guide.gameObject.activeSelf);
            Assert.IsFalse(room.ModeShortcut());
            ChapterTests.WalkOut(game, room);
            Assert.IsTrue(room.InLobby);
            Assert.IsFalse(room.ModeShortcut());
            ChapterTests.WalkOut(game, room);
            Assert.IsTrue(home.gameObject.activeInHierarchy);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            yield return new ExitPlayMode();
        }
    }
}
