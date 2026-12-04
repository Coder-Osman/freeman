using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Freeman.Tests
{
    public class RhythmRoomTests
    {
        const string StepPreference = "Freeman.Room.StepCentimetres";
        const string ReachPreference = "Freeman.Room.ReachCentimetres";
        const string NoteRadiusPreference = "Freeman.Room.NoteRadiusMillimetres";
        const string RealityBackgroundPreference = "Freeman.Room.RealityBackground";
        const string ScrollSpeedPreference = "Freeman.Room.ScrollSpeedTenths";
        const string PredictionPreference = "Freeman.Room.TapPredictionCentiseconds";
        const string FlickThicknessPreference = "Freeman.Room.FlickThicknessCentimetres";
        const string FlickAnglePreference = "Freeman.Room.FlickDirectionToleranceDegrees";
        int? previousScrollSpeed, previousPrediction, previousFlickThickness, previousFlickAngle;
        bool hadStepPreference, hadReachPreference, hadNoteRadiusPreference, hadRealityBackgroundPreference;
        int previousStep, previousReach, previousNoteRadius, previousRealityBackground;

        [SetUp]
        public void SetRoomSettingDefaults()
        {
            hadStepPreference = PlayerPrefs.HasKey(StepPreference);
            hadReachPreference = PlayerPrefs.HasKey(ReachPreference);
            hadNoteRadiusPreference = PlayerPrefs.HasKey(NoteRadiusPreference);
            hadRealityBackgroundPreference = PlayerPrefs.HasKey(RealityBackgroundPreference);
            previousStep = PlayerPrefs.GetInt(StepPreference);
            previousReach = PlayerPrefs.GetInt(ReachPreference);
            previousNoteRadius = PlayerPrefs.GetInt(NoteRadiusPreference);
            previousRealityBackground = PlayerPrefs.GetInt(RealityBackgroundPreference);
            PlayerPrefs.SetInt(StepPreference, 14);
            PlayerPrefs.SetInt(ReachPreference, 14);
            PlayerPrefs.SetInt(NoteRadiusPreference, 65);
            PlayerPrefs.SetInt(RealityBackgroundPreference, 0);
            previousScrollSpeed = PlayerPrefs.HasKey(ScrollSpeedPreference) ? PlayerPrefs.GetInt(ScrollSpeedPreference) : (int?)null;
            previousPrediction = PlayerPrefs.HasKey(PredictionPreference) ? PlayerPrefs.GetInt(PredictionPreference) : (int?)null;
            previousFlickThickness = PlayerPrefs.HasKey(FlickThicknessPreference) ? PlayerPrefs.GetInt(FlickThicknessPreference) : (int?)null;
            previousFlickAngle = PlayerPrefs.HasKey(FlickAnglePreference) ? PlayerPrefs.GetInt(FlickAnglePreference) : (int?)null;
            PlayerPrefs.DeleteKey(ScrollSpeedPreference);
            PlayerPrefs.DeleteKey(PredictionPreference);
            PlayerPrefs.SetInt(FlickThicknessPreference, 25);
            PlayerPrefs.SetInt(FlickAnglePreference, 60);
        }

        [TearDown]
        public void RestoreRoomSettings()
        {
            if (hadStepPreference) PlayerPrefs.SetInt(StepPreference, previousStep);
            else PlayerPrefs.DeleteKey(StepPreference);
            if (hadReachPreference) PlayerPrefs.SetInt(ReachPreference, previousReach);
            else PlayerPrefs.DeleteKey(ReachPreference);
            if (hadNoteRadiusPreference) PlayerPrefs.SetInt(NoteRadiusPreference, previousNoteRadius);
            else PlayerPrefs.DeleteKey(NoteRadiusPreference);
            if (hadRealityBackgroundPreference) PlayerPrefs.SetInt(RealityBackgroundPreference, previousRealityBackground);
            else PlayerPrefs.DeleteKey(RealityBackgroundPreference);
            if (previousScrollSpeed.HasValue) PlayerPrefs.SetInt(ScrollSpeedPreference, previousScrollSpeed.Value);
            else PlayerPrefs.DeleteKey(ScrollSpeedPreference);
            if (previousPrediction.HasValue) PlayerPrefs.SetInt(PredictionPreference, previousPrediction.Value);
            else PlayerPrefs.DeleteKey(PredictionPreference);
            if (previousFlickThickness.HasValue) PlayerPrefs.SetInt(FlickThicknessPreference, previousFlickThickness.Value);
            else PlayerPrefs.DeleteKey(FlickThicknessPreference);
            if (previousFlickAngle.HasValue) PlayerPrefs.SetInt(FlickAnglePreference, previousFlickAngle.Value);
            else PlayerPrefs.DeleteKey(FlickAnglePreference);
            PlayerPrefs.Save();
        }

        [TestCase(0, .04f)]
        [TestCase(.5f, .04f)]
        [TestCase(.7f, .09f)]
        [TestCase(.9f, .14f)]
        [TestCase(2, .14f)]
        public void PositionBeaconFadesWhenPlayerReachesIt(float distance, float expected)
        {
            var beacon = typeof(RhythmRoomArea).Assembly.GetType("Freeman.RhythmPositionBeacon");
            var opacity = beacon.GetMethod("OpacityAtDistance", BindingFlags.Static | BindingFlags.Public);
            Assert.That((float)opacity.Invoke(null, new object[] { distance }), Is.EqualTo(expected).Within(.0001f));
        }

        static Beatmap Load(string song, string chart)
        {
            string path = "FreemanSongs/" + song + "/";
            var metadata = Resources.Load<TextAsset>(path + "index");
            var notes = Resources.Load<TextAsset>(path + chart);
            Assert.That(metadata, Is.Not.Null);
            Assert.That(notes, Is.Not.Null);
            return Beatmap.Parse(metadata.text, notes.text);
        }

        [Test]
        public void ThreeCornersDefineARotatedRectangleWithoutFacingInput()
        {
            var first = new Vector3(2, .2f, -3);
            var rotation = Quaternion.Euler(0, 51, 0);
            var second = first + rotation * new Vector3(6, 0, 0);
            var third = first + rotation * new Vector3(0, 0, 4);
            Assert.That(RhythmRoomArea.TryMeasure(first, second, third, out var measured), Is.True);
            Assert.That(RhythmRoomArea.TryMeasure(first, third, second, out var swapped), Is.True);
            Assert.That(Mathf.Min(measured.Area.width, measured.Area.height), Is.EqualTo(4).Within(.0001));
            Assert.That(Mathf.Max(measured.Area.width, measured.Area.height), Is.EqualTo(6).Within(.0001));
            Assert.That(Vector3.Distance(measured.ToWorld(measured.Area.center), swapped.ToWorld(swapped.Area.center)), Is.LessThan(.0001));
            Assert.That(RhythmRoomArea.TryMeasure(first, second, first + rotation * new Vector3(1, 0, 2), out _), Is.False);
            Assert.That(RhythmRoomArea.TryMeasure(first, second, first + rotation * new Vector3(0, 0, 1), out _), Is.False);
        }

        [Test]
        public void StartRequiresStandingAtThePosterAndFacingIt()
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(7, 0, 0), new Vector3(0, 0, 6), out var room), Is.True);
            var anchor = new Vector2(-2, 2);
            var facing = Quaternion.Euler(0, 90, 0);
            var eye = room.ToWorld(anchor, 1.6f);
            var posterDirection = room.Rotation * (facing * Vector3.forward);
            Assert.That(room.CanStart(eye, posterDirection, anchor, facing), Is.True);
            Assert.That(room.CanStart(eye, -posterDirection, anchor, facing), Is.False);
            Assert.That(room.CanStart(eye - posterDirection, posterDirection, anchor, facing), Is.False);
            var outsideAnchor = new Vector2(room.Interior.xMin - .2f, 2);
            Assert.That(room.CanStart(room.ToWorld(outsideAnchor, 1.6f), posterDirection, outsideAnchor, facing), Is.False);
        }

        [Test]
        public void StartAnchorUsesMeasuredEdgesWithoutExtraBuffer()
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(5, 0, 0), new Vector3(0, 0, 5), out var room), Is.True);
            Assert.That(room.Interior, Is.EqualTo(room.Area));
            var footprint = Rect.MinMaxRect(0, 0, .1f, .1f);
            var preferred = new Vector2(room.Area.xMax, room.Area.yMax);
            Assert.That(room.TryFitAnchor(footprint, preferred, Vector2.zero, out var anchor), Is.True);
            Assert.That(anchor, Is.EqualTo(new Vector2(room.Area.xMax - .1f, room.Area.yMax - .1f)));
            Assert.That(room.Fits(RhythmRoomArea.Translate(footprint, anchor)), Is.True);
        }

        [TestCase("Gekkou", "freedom")]
        [TestCase("UmiyuriKaiteitan", "constraint")]
        [TestCase("UmiyuriKaiteitan", "freedom")]
        public void ZeroStepChartFitsInsideFiveByFiveRoom(string song, string chart)
        {
            var map = Load(song, chart);
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(5, 0, 0), new Vector3(0, 0, 5), out var room), Is.True);
            var footprint = RhythmRoomArea.Footprint(map, 0, .7f, 2);
            var facing = Quaternion.Euler(0, (float)map.TrailAt(map.StartBeat).Heading, 0);
            var posterOffset = RhythmRoomArea.Horizontal(facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
            Assert.That(room.TryFitAnchor(footprint, room.Area.center, posterOffset, out var anchor), Is.True);
            Assert.That(room.Fits(RhythmRoomArea.Translate(footprint, anchor)), Is.True);
        }

        [TestCase("Gekkou", "freedom", 579)]
        [TestCase("UmiyuriKaiteitan", "constraint", 305)]
        [TestCase("UmiyuriKaiteitan", "freedom", 570)]
        public void BundledTrackFitsMeasuredSpaceAndContainsAllTargets(string song, string chart, int expectedNotes)
        {
            var map = Load(song, chart);
            Assert.That(map.Notes.Length, Is.EqualTo(expectedNotes));
            Assert.That(map.StartBeat, Is.EqualTo(-8));
            var clip = Resources.Load<AudioClip>($"FreemanSongs/{song}/{song}");
            var cover = Resources.Load<Texture2D>($"FreemanSongs/{song}/Cover");
            Assert.That(clip, Is.Not.Null);
            Assert.That(cover, Is.Not.Null);
            Assert.That(map.BeatToSeconds(map.EndBeat), Is.LessThan(clip.length));

            const float stride = .55f, reach = 1.05f;
            var footprint = RhythmRoomArea.Footprint(map, stride, reach, 2);
            var origin = map.TrailPosition(map.StartBeat, stride);
            foreach (var note in map.Notes)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt((float)(note.EndBeat - note.Beat) * 64));
                for (int index = 0; index <= steps; index++)
                {
                    double beat = note.Beat + (note.EndBeat - note.Beat) * index / steps;
                    var target = RhythmRoomArea.Horizontal(map.WorldPosition(note, beat, reach, stride) - origin);
                    Assert.That(RhythmRoomArea.Contains(footprint, target), Is.True, $"Note {note.Beat} at {beat}");
                }
            }
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(2, 0, 0), new Vector3(0, 0, 2), out var small), Is.True);
            Assert.That(small.Fits(RhythmRoomArea.Translate(footprint, small.Interior.center - footprint.center)), Is.False);
        }

        [Test]
        public void StepAndReachAreIndependentAndBothPreserveStartAnchor()
        {
            var map = Load("Gekkou", "freedom");
            var note = System.Array.Find(map.Notes, candidate => candidate.Beat >= 48 && !candidate.Swing.HasValue);
            var original = map.WorldPosition(note, note.Beat, .7f, .7f);
            var shorterStep = map.WorldPosition(note, note.Beat, .7f, .4f);
            var shorterReach = map.WorldPosition(note, note.Beat, .4f, .7f);
            Assert.That(Vector3.Distance(shorterStep - original, map.TrailPosition(note.Beat, -.3f)), Is.LessThan(.0001));
            Assert.That((shorterReach - original).magnitude, Is.EqualTo(.3f).Within(.0001f));

            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(8, 0, 0), new Vector3(0, 0, 8), out var room), Is.True);
            var anchor = new Vector2(3, 3);
            foreach (float stride in new[] { 0f, .4f, .7f, 1.2f })
            {
                var pose = room.PlayfieldPose(map, anchor, stride, 1.65f);
                var start = pose.position + pose.rotation * map.TrailPosition(map.StartBeat, stride);
                Assert.That(Vector3.Distance(start, room.ToWorld(anchor, 1.6f)), Is.LessThan(.0001));
            }
            var other = Load("UmiyuriKaiteitan", "constraint");
            Assert.That((map.TrailPosition(map.StartBeat, .7f) - other.TrailPosition(other.StartBeat, .7f)).magnitude, Is.GreaterThan(1));
        }

        [UnityTest]
        public IEnumerator SmallMeasuredAreaStillAllowsSettingsAndChecksFitOnStart()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var owner = new GameObject("Small room test");
            owner.SetActive(false);
            var game = owner.AddComponent<RhythmGame>();
            game.previewRoom = true;
            game.head = new GameObject("Head", typeof(Camera), typeof(AudioListener)).transform;
            game.head.SetParent(owner.transform);
            game.leftController = new GameObject("Left controller").transform;
            game.leftController.SetParent(owner.transform);
            game.rightController = new GameObject("Right controller").transform;
            game.rightController.SetParent(owner.transform);
            const string materials = "Assets/Freeman/Materials/";
            game.leftMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Left Cyan.mat");
            game.rightMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Right Coral.mat");
            game.neutralMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Guide.mat");
            game.floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Stage.mat");
            game.hitParticleMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Hit Geometry.mat");
            game.handDotShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Freeman/Shaders/HandDot.shader");
            owner.SetActive(true);

            const BindingFlags privateField = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = typeof(RhythmGame).GetField("room", privateField).GetValue(game);
            var update = room.GetType().GetMethod("Update");
            bool Tick(bool confirm = false, bool back = false, Vector2 stick = default) =>
                (bool)update.Invoke(room, new object[] { confirm, back, false, stick });

            game.head.position = Vector3.up * 1.65f;
            Tick(confirm: true);
            game.head.position = new Vector3(3, 1.65f, 0);
            Tick(confirm: true);
            game.head.position = new Vector3(0, 1.65f, 3);
            Tick(confirm: true);
            var hall = owner.transform.Find("Freeman Room (Runtime)/Song posters");
            Assert.That(hall, Is.Not.Null);
            Tick();
            var status = (UnityEngine.UI.Text)room.GetType().GetField("body", privateField).GetValue(room);
            Assert.That(status.text, Does.Not.Contain("Not enough room"));

            game.head.SetPositionAndRotation(new Vector3(.05f, 1.65f, .05f), Quaternion.identity);
            Tick(back: true);
            Assert.That(status.text, Does.Contain("Step (all songs)"));
            Assert.That(status.text, Does.Contain("Reach (all songs)"));
            Assert.That(status.text, Does.Contain("Note radius (all songs)"));
            Assert.That(status.text, Does.Contain("Background (global)"));
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Contain("7.0 cm"));
            Assert.That(PlayerPrefs.GetInt(NoteRadiusPreference), Is.EqualTo(70));
            Tick(stick: Vector2.up); Tick();
            Tick(stick: Vector2.up); Tick();
            for (int index = 0; index < 4; index++)
            {
                Tick(stick: Vector2.down); Tick();
            }
            Assert.That(status.text, Does.Contain("BLACK GRID"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Contain("REALITY"));
            Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(1));
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Contain("BLACK GRID"));
            Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(0));
            Tick(stick: Vector2.down); Tick();
            Assert.That(status.text, Does.Contain("> Scroll speed (all songs)   1.0x"));
            for (int index = 0; index < 7; index++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(PlayerPrefs.GetInt(ScrollSpeedPreference), Is.EqualTo(5));
            Tick(stick: Vector2.down); Tick();
            Assert.That(status.text, Does.Contain("> Tap prediction k (all songs)   0.25 s"));
            for (int index = 0; index < 26; index++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(PlayerPrefs.GetInt(PredictionPreference), Is.Zero);
            Tick(stick: Vector2.down); Tick();
            Assert.That(status.text, Does.Contain("> Flick thickness (all songs)   25 cm"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Contain("> Flick thickness (all songs)   26 cm"));
            Assert.That(PlayerPrefs.GetInt(FlickThicknessPreference), Is.EqualTo(26));
            Tick(stick: Vector2.down); Tick();
            Assert.That(status.text, Does.Contain("> Flick direction tolerance (all songs)   60°"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Contain("> Flick direction tolerance (all songs)   65°"));
            Assert.That(PlayerPrefs.GetInt(FlickAnglePreference), Is.EqualTo(65));
            Tick(stick: Vector2.up); Tick();
            Tick(stick: Vector2.up); Tick();
            Tick(stick: Vector2.up); Tick();
            Tick(stick: Vector2.up); Tick();
            for (int index = 0; index < 4; index++)
            {
                Tick(stick: Vector2.up); Tick();
            }
            for (int index = 0; index < 14; index++)
            {
                Tick(stick: Vector2.left);
                Tick();
            }
            Assert.That(status.text, Does.Contain("0.00 m/cell"));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RoomFlowKeepsSettingsAndOpenStartPosition()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var owner = new GameObject("Room test");
            owner.SetActive(false);
            var game = owner.AddComponent<RhythmGame>();
            game.previewRoom = true;
            game.head = new GameObject("Head", typeof(Camera), typeof(AudioListener)).transform;
            game.head.SetParent(owner.transform);
            game.leftController = new GameObject("Left controller").transform;
            game.leftController.SetParent(owner.transform);
            game.rightController = new GameObject("Right controller").transform;
            game.rightController.SetParent(owner.transform);
            const string materials = "Assets/Freeman/Materials/";
            game.leftMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Left Cyan.mat");
            game.rightMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Right Coral.mat");
            game.neutralMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Guide.mat");
            game.floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Stage.mat");
            game.hitParticleMaterial = AssetDatabase.LoadAssetAtPath<Material>(materials + "Hit Geometry.mat");
            game.handDotShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Freeman/Shaders/HandDot.shader");
            owner.SetActive(true);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready), game.Feedback);

            const BindingFlags privateField = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = typeof(RhythmGame).GetField("room", privateField).GetValue(game);
            var update = room.GetType().GetMethod("Update");
            bool Tick(bool confirm = false, bool back = false, bool pause = false, Vector2 stick = default) =>
                (bool)update.Invoke(room, new object[] { confirm, back, pause, stick });

            game.head.position = Vector3.up * 1.65f;
            Tick(confirm: true);
            game.head.position += new Vector3(20, 0, 0);
            Tick(confirm: true);
            game.head.position = new Vector3(0, 1.65f, 20);
            Tick(confirm: true);
            var hall = owner.transform.Find("Freeman Room (Runtime)/Song posters");
            Assert.That(hall, Is.Not.Null);
            Assert.That(hall.Find("UMIYURI KAITEITAN poster"), Is.Not.Null);
            Tick();
            var gekkouBeacon = owner.transform.Find("Freeman Room (Runtime)/GEKKOU position beacon");
            var umiyuriBeacon = owner.transform.Find("Freeman Room (Runtime)/UMIYURI KAITEITAN position beacon");
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(umiyuriBeacon.gameObject.activeSelf, Is.True);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            var status = (UnityEngine.UI.Text)room.GetType().GetField("body", privateField).GetValue(room);
            Assert.That(status.text, Does.Not.Contain("Not enough room"));

            var poster = hall.Find("GEKKOU poster");
            var start = poster.position - poster.forward * RhythmRoomArea.PosterDistance;
            game.head.SetPositionAndRotation(new Vector3(start.x, 1.65f, start.z), poster.rotation);
            Tick(back: true);
            Tick(stick: Vector2.left);
            Tick();
            Tick(stick: Vector2.down);
            Tick();
            Tick(stick: Vector2.right);
            Tick();
            Tick(stick: Vector2.down);
            Tick();
            Tick(stick: Vector2.down);
            Tick();
            Tick(stick: Vector2.right);
            Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.right); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.left); Tick();
            Tick(confirm: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Assert.That(game.showTapPredictionRay, Is.True);
            var clip = Resources.Load<AudioClip>("FreemanSongs/Gekkou/Gekkou");
            float deadline = Time.realtimeSinceStartup + 5;
            while (clip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
            var updatedStart = poster.position - poster.forward * RhythmRoomArea.PosterDistance;
            start = updatedStart;
            game.head.SetPositionAndRotation(new Vector3(updatedStart.x, 1.65f, updatedStart.z), poster.rotation);
            Assert.That(Tick(confirm: true), Is.True, $"State {game.State}, display: {game.Feedback}");
            Assert.That(game.Judge.Stride, Is.EqualTo(.65f).Within(.00001f));
            Assert.That(game.Judge.Reach, Is.EqualTo(.75f).Within(.00001f));
            Assert.That(game.NoteApproachSeconds, Is.EqualTo(game.Map.ApproachSeconds / 1.1).Within(.00001));
            Assert.That(game.Judge.TapPredictionSeconds, Is.EqualTo(.24f).Within(.00001f));
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(umiyuriBeacon.gameObject.activeSelf, Is.False);
            var playfield = owner.transform.Find("Freeman Playfield (Runtime)");
            var stage = typeof(RhythmGame).GetField("stage", privateField).GetValue(game);
            var render = stage.GetType().GetMethod("Render");
            var sample = new HandSample(true, new Vector3(.1f, .2f, .3f), new Vector3(.08f, .2f, .3f), .02f);
            render.Invoke(stage, new object[] { sample, sample, 0d });
            var ray = playfield.Find("Left Tap prediction ray").GetComponent<LineRenderer>();
            Assert.That(ray.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(ray.GetPosition(0), sample.Position), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(ray.GetPosition(1), sample.Position + sample.Velocity * game.Judge.TapPredictionSeconds), Is.LessThan(.00001f));
            game.showTapPredictionRay = false;
            render.Invoke(stage, new object[] { sample, sample, 0d });
            Assert.That(ray.gameObject.activeSelf, Is.False);
            var chartStart = playfield.TransformPoint(game.Map.TrailPosition(game.Map.StartBeat, game.Judge.Stride));
            Assert.That(Vector2.Distance(RhythmRoomArea.Horizontal(chartStart), RhythmRoomArea.Horizontal(start)), Is.LessThan(.0001f));

            var roomArea = (RhythmRoomArea)room.GetType().GetField("area", privateField).GetValue(room);
            double targetBeat = game.Map.StartBeat + 1;
            double targetSeconds = game.Map.BeatToSeconds(targetBeat);
            typeof(RhythmGame).GetField("dspStart", privateField).SetValue(game, AudioSettings.dspTime - targetSeconds);
            Tick();
            Vector3 trailMovement = game.Map.TrailPosition(targetBeat, game.Judge.Stride) -
                game.Map.TrailPosition(game.Map.StartBeat, game.Judge.Stride);
            Vector2 expectedRoomPosition = roomArea.ToRoom(start) + RhythmRoomArea.Horizontal(trailMovement);
            Vector3 expectedWorldPosition = roomArea.ToWorld(expectedRoomPosition, .012f);
            Assert.That(Vector3.Distance(gekkouBeacon.position, expectedWorldPosition), Is.LessThan(.002f));
            var shaftRenderer = gekkouBeacon.GetComponent<MeshRenderer>();
            var beaconProperties = new MaterialPropertyBlock();
            shaftRenderer.GetPropertyBlock(beaconProperties);
            float opacityBeforePause = beaconProperties.GetColor("_BaseColor").a;

            game.head.position = new Vector3(30, 1.65f, 30);
            Tick();
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(gekkouBeacon.position, expectedWorldPosition), Is.LessThan(.002f));
            shaftRenderer.GetPropertyBlock(beaconProperties);
            Assert.That(beaconProperties.GetColor("_BaseColor").a, Is.EqualTo(opacityBeforePause).Within(.0001f));
            Tick(pause: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            Tick(back: true);
            Tick();
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Assert.That(hall.gameObject.activeSelf, Is.True);
            yield return new ExitPlayMode();
        }
    }
}
