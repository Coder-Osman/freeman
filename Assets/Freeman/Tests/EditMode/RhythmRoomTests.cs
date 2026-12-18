using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.TestTools;

namespace Freeman.Tests
{
    public class RhythmRoomTests
    {
        const string StepPreference = "Freeman.Room.StepCentimetres";
        const string ReachPreference = "Freeman.Room.ReachCentimetres";
        const string NoteRadiusPreference = "Freeman.Room.NoteRadiusMillimetres";
        const string NoteHeightPreference = "Freeman.Room.NoteHeightOffsetCentimetres";
        const string VibrationPreference = "Freeman.Room.VibrationPercent";
        const string RealityWeightPreference = "Freeman.Room.RealityWeightPercent";
        int? previousVibration, previousWeight, previousInvitation;
        const string RealityBackgroundPreference = "Freeman.Room.RealityBackground";
        const string LegacySpeed = "Freeman.Room.ScrollSpeedTenths";
        const string GekkouTiming = RhythmRoom.ApproachPreferencePrefix + "Gekkou";
        const string UmiyuriTiming = RhythmRoom.ApproachPreferencePrefix + "UmiyuriKaiteitan";
        const string PredictionPreference = "Freeman.Room.TapPredictionCentiseconds";
        const string FlickThicknessPreference = "Freeman.Room.FlickThicknessCentimetres";
        const string HoldThicknessPreference = "Freeman.Room.HoldThicknessCentimetres";
        const string FlickAnglePreference = "Freeman.Room.FlickDirectionToleranceDegrees";
        int? previousSunset;
        int? previousLegacySpeed, previousGekkouTiming, previousUmiyuriTiming, previousPrediction, previousFlickThickness, previousHoldThickness, previousFlickAngle, previousNoteHeight;
        bool hadStepPreference, hadReachPreference, hadNoteRadiusPreference, hadRealityBackgroundPreference;
        int previousStep, previousReach, previousNoteRadius, previousRealityBackground;

        [SetUp]
        public void SetRoomSettingDefaults()
        {
            previousInvitation = PlayerPrefs.HasKey(RhythmTutorial.InvitationPreference)
                ? PlayerPrefs.GetInt(RhythmTutorial.InvitationPreference) : (int?)null;
            PlayerPrefs.SetInt(RhythmTutorial.InvitationPreference, 1);
            previousSunset = PlayerPrefs.HasKey(RhythmRoom.SunsetPreference)
                ? PlayerPrefs.GetInt(RhythmRoom.SunsetPreference) : (int?)null;
            PlayerPrefs.DeleteKey(RhythmRoom.SunsetPreference);
            previousWeight = PlayerPrefs.HasKey(RealityWeightPreference) ? PlayerPrefs.GetInt(RealityWeightPreference) : (int?)null;
            PlayerPrefs.DeleteKey(RealityWeightPreference);
            previousVibration = PlayerPrefs.HasKey(VibrationPreference) ? PlayerPrefs.GetInt(VibrationPreference) : (int?)null;
            PlayerPrefs.DeleteKey(VibrationPreference);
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
            previousLegacySpeed = PlayerPrefs.HasKey(LegacySpeed) ? PlayerPrefs.GetInt(LegacySpeed) : (int?)null;
            previousGekkouTiming = PlayerPrefs.HasKey(GekkouTiming) ? PlayerPrefs.GetInt(GekkouTiming) : (int?)null;
            previousUmiyuriTiming = PlayerPrefs.HasKey(UmiyuriTiming) ? PlayerPrefs.GetInt(UmiyuriTiming) : (int?)null;
            previousPrediction = PlayerPrefs.HasKey(PredictionPreference) ? PlayerPrefs.GetInt(PredictionPreference) : (int?)null;
            previousFlickThickness = PlayerPrefs.HasKey(FlickThicknessPreference) ? PlayerPrefs.GetInt(FlickThicknessPreference) : (int?)null;
            previousHoldThickness = PlayerPrefs.HasKey(HoldThicknessPreference) ? PlayerPrefs.GetInt(HoldThicknessPreference) : (int?)null;
            previousFlickAngle = PlayerPrefs.HasKey(FlickAnglePreference) ? PlayerPrefs.GetInt(FlickAnglePreference) : (int?)null;
            previousNoteHeight = PlayerPrefs.HasKey(NoteHeightPreference) ? PlayerPrefs.GetInt(NoteHeightPreference) : (int?)null;
            PlayerPrefs.DeleteKey(NoteHeightPreference);
            PlayerPrefs.SetInt(LegacySpeed, 6); // A saved 0.6x must not affect any song.
            PlayerPrefs.DeleteKey(GekkouTiming);
            PlayerPrefs.DeleteKey(UmiyuriTiming);
            PlayerPrefs.DeleteKey(PredictionPreference);
            PlayerPrefs.DeleteKey(HoldThicknessPreference);
            PlayerPrefs.DeleteKey(FlickThicknessPreference);
            PlayerPrefs.SetInt(FlickAnglePreference, 60);
        }

        [TearDown]
        public void RestoreRoomSettings()
        {
            if (previousInvitation.HasValue) PlayerPrefs.SetInt(RhythmTutorial.InvitationPreference, previousInvitation.Value);
            else PlayerPrefs.DeleteKey(RhythmTutorial.InvitationPreference);
            if (previousSunset.HasValue) PlayerPrefs.SetInt(RhythmRoom.SunsetPreference, previousSunset.Value);
            else PlayerPrefs.DeleteKey(RhythmRoom.SunsetPreference);
            if (previousWeight.HasValue) PlayerPrefs.SetInt(RealityWeightPreference, previousWeight.Value);
            else PlayerPrefs.DeleteKey(RealityWeightPreference);
            if (previousVibration.HasValue) PlayerPrefs.SetInt(VibrationPreference, previousVibration.Value);
            else PlayerPrefs.DeleteKey(VibrationPreference);
            if (hadStepPreference) PlayerPrefs.SetInt(StepPreference, previousStep);
            else PlayerPrefs.DeleteKey(StepPreference);
            if (hadReachPreference) PlayerPrefs.SetInt(ReachPreference, previousReach);
            else PlayerPrefs.DeleteKey(ReachPreference);
            if (hadNoteRadiusPreference) PlayerPrefs.SetInt(NoteRadiusPreference, previousNoteRadius);
            else PlayerPrefs.DeleteKey(NoteRadiusPreference);
            if (hadRealityBackgroundPreference) PlayerPrefs.SetInt(RealityBackgroundPreference, previousRealityBackground);
            else PlayerPrefs.DeleteKey(RealityBackgroundPreference);
            if (previousLegacySpeed.HasValue) PlayerPrefs.SetInt(LegacySpeed, previousLegacySpeed.Value);
            else PlayerPrefs.DeleteKey(LegacySpeed);
            if (previousGekkouTiming.HasValue) PlayerPrefs.SetInt(GekkouTiming, previousGekkouTiming.Value);
            else PlayerPrefs.DeleteKey(GekkouTiming);
            if (previousUmiyuriTiming.HasValue) PlayerPrefs.SetInt(UmiyuriTiming, previousUmiyuriTiming.Value);
            else PlayerPrefs.DeleteKey(UmiyuriTiming);
            if (previousPrediction.HasValue) PlayerPrefs.SetInt(PredictionPreference, previousPrediction.Value);
            else PlayerPrefs.DeleteKey(PredictionPreference);
            if (previousFlickThickness.HasValue) PlayerPrefs.SetInt(FlickThicknessPreference, previousFlickThickness.Value);
            else PlayerPrefs.DeleteKey(FlickThicknessPreference);
            if (previousHoldThickness.HasValue) PlayerPrefs.SetInt(HoldThicknessPreference, previousHoldThickness.Value);
            else PlayerPrefs.DeleteKey(HoldThicknessPreference);
            if (previousFlickAngle.HasValue) PlayerPrefs.SetInt(FlickAnglePreference, previousFlickAngle.Value);
            else PlayerPrefs.DeleteKey(FlickAnglePreference);
            if (previousNoteHeight.HasValue) PlayerPrefs.SetInt(NoteHeightPreference, previousNoteHeight.Value);
            else PlayerPrefs.DeleteKey(NoteHeightPreference);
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

        [UnityTest]
        public IEnumerator AutoPlayUsesIndependentStepReachAndSavedSongLead()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            PlayerPrefs.DeleteKey(StepPreference);
            PlayerPrefs.DeleteKey(ReachPreference);
            PlayerPrefs.SetInt(GekkouTiming, 600);
            PlayerPrefs.SetInt(UmiyuriTiming, 850);
            var game = CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            game.head.position = Vector3.up * 1.65f;
            var poster = AutoPlayTests.OpenPoster(game, room);
            AutoPlayTests.Toggle(room);
            game.head.LookAt(poster);
            room.Update(true, false, false, default);
            Assert.True(game.AutoPlaying);
            Assert.AreEqual("月光", game.Map.Title);
            Assert.AreEqual(.4f, game.Judge.Stride, .00001f);
            Assert.AreEqual(.7f, game.Judge.Reach, .00001f);
            Assert.AreEqual(.30f, game.Judge.FlickHitRadius);
            Assert.AreEqual(.556, game.Map.ApproachSeconds, .00001);
            Assert.AreEqual(.6, game.NoteApproachSeconds, .00001);
            Assert.AreEqual(1.2, GuideMarkers.LeadSeconds(game.NoteApproachSeconds), .00001);
            yield return new ExitPlayMode();
        }

        [Test]
        public void FlickUsesThirtyCentimetresByDefaultAndKeepsAnExplicitPreference()
        {
            Assert.That(RhythmRoom.FlickHitRadius, Is.EqualTo(.30f));
            PlayerPrefs.SetInt(FlickThicknessPreference, 25);
            Assert.That(RhythmRoom.FlickHitRadius, Is.EqualTo(.25f));
        }

        [Test]
        public void HoldThicknessPreferenceControlsJudgementRadiusNotRibbonWidth()
        {
            PlayerPrefs.SetInt(HoldThicknessPreference, 31);
            var room = typeof(RhythmRoomArea).Assembly.GetType("Freeman.RhythmRoom");
            var holdJudgementRadius = room.GetProperty("HoldJudgementRadius", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.That((float)holdJudgementRadius.GetValue(null), Is.EqualTo(.31f).Within(.00001f));
            Assert.That(RhythmNoteVisuals.HoldRibbonWidthAt(RhythmNoteVisuals.TargetRadius), Is.EqualTo(.04875f).Within(.00001f));
        }

        [TestCase("Gekkou", "freedom", 179, 57.5769230769)]
        [TestCase("UmiyuriKaiteitan", "constraint", 238, 61.5)]
        [TestCase("UmiyuriKaiteitan", "freedom", 238, 61.5)]
        [TestCase("Meinichi", "liberity", 222, 54.6636774194)]
        [TestCase("WarningWarningWarning", "ver4", 163, 56.8404651163)]
        [TestCase("Mousou", "freedom", 108, 58.9090909091)]
        public void BundledPreviewUsesTheSourceBeatAndSongOffset(string song, string chart, double beat, double seconds)
        {
            var map = Load(song, chart);
            Assert.That(map.PreviewBeat, Is.EqualTo(beat));
            Assert.That(map.BeatToSeconds(map.PreviewBeat.Value), Is.EqualTo(seconds).Within(.000001));
        }

        [UnityTest]
        public IEnumerator PracticeRingsCloseOnThePlayingBeatForEverySongAndScrollSpeed()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = CreateRoomGame();
            game.head.position = Vector3.up * 1.65f;
            foreach (var map in new[] { Load("Gekkou", "freedom"), Load("UmiyuriKaiteitan", "constraint"),
                Load("UmiyuriKaiteitan", "freedom"), Load("Meinichi", "liberity"),
                Load("WarningWarningWarning", "ver4"), Load("Mousou", "freedom") })
            {
                using var trial = new RhythmSettingsPreview(game, game.transform, new Pose(game.head.position,
                    Quaternion.identity), map, .065f, 0);
                game.head.rotation = trial.Root.rotation;
                int beatsPerTap = map.Bpm <= 150 ? 1 : 2;
                int tapIndex = (int)(map.PreviewBeat.Value / beatsPerTap) + 1;
                int beat = tapIndex * beatsPerTap;
                double hit = map.BeatToSeconds(beat);
                var block = new MaterialPropertyBlock();
                foreach (double lead in new[] { .1, .6, 2.0 })
                {
                    trial.Configure(.7f, .065f, -.15f, lead);
                    trial.Render(0, game.head, null);
                    trial.Render(.05, game.head, map.BeatToSeconds(map.PreviewBeat.Value));
                    trial.Render(.18, game.head, hit - .05);
                    var ring = trial.Root.GetComponentsInChildren<Renderer>().Where(r =>
                        r.name == "Shrinking approach" && r.transform.parent.name.StartsWith($"Corner {tapIndex % 4} "))
                        .OrderBy(r => RhythmNoteVisuals.SourceScale(r, block)).First();
                    Assert.That(RhythmNoteVisuals.SourceScale(ring, block), Is.GreaterThan(RhythmNoteVisuals.ApproachEndScale));
                    trial.Configure(.7f, .065f, -.15f, lead == .1 ? 2 : .1);
                    trial.Render(.23, game.head, hit);
                    Assert.True(ring.gameObject.activeInHierarchy, $"{map.Title} at {lead}s");
                    Assert.That(RhythmNoteVisuals.SourceScale(ring, block),
                        Is.EqualTo(RhythmNoteVisuals.ApproachEndScale).Within(.0001f), map.Title);
                }
            }
            yield return new ExitPlayMode();
        }

        [TestCase("")]
        [TestCase(",\"preview\":null")]
        [TestCase(",\"preview\":\"not a beat\"")]
        public void InvalidOrMissingPreviewDoesNotPreventChartLoading(string optionalPreview)
        {
            var map = Beatmap.Parse("{\"bpm\":120,\"offset\":0" + optionalPreview + "}",
                "{\"ar\":1000,\"notes\":[{\"t\":1,\"x\":0,\"y\":0}]}");
            Assert.That(map.PreviewBeat, Is.Null);
            Assert.That(map.Notes.Length, Is.EqualTo(1));
        }

        [TestCase(0, 1, 2)] [TestCase(0, 2, 1)]
        [TestCase(1, 0, 2)] [TestCase(1, 2, 0)]
        [TestCase(2, 0, 1)] [TestCase(2, 1, 0)]
        public void ThreeCornersDefineTheSameRotatedRectangleInAnyOrder(int first, int second, int third)
        {
            var lowerLeft = new Vector3(2, .2f, -3);
            var rotation = Quaternion.Euler(0, 51, 0);
            var lowerRight = lowerLeft + rotation * new Vector3(6, 0, 0);
            var upperRight = lowerLeft + rotation * new Vector3(6, 0, 4);
            var corners = new[] { lowerLeft, lowerRight, upperRight };
            Assert.That(RhythmRoomArea.TryMeasure(corners[first], corners[second], corners[third], out var measured), Is.True);
            Assert.That(Mathf.Min(measured.Area.width, measured.Area.height), Is.EqualTo(6).Within(.0001));
            Assert.That(Mathf.Max(measured.Area.width, measured.Area.height), Is.EqualTo(8).Within(.0001));
            var upperLeft = lowerLeft + upperRight - lowerRight;
            var missingCorner = measured.ToRoom(upperLeft);
            Assert.That(Mathf.Min(Mathf.Abs(missingCorner.x - measured.Area.xMin), Mathf.Abs(missingCorner.x - measured.Area.xMax)),
                Is.EqualTo(1).Within(.0001f));
            Assert.That(Mathf.Min(Mathf.Abs(missingCorner.y - measured.Area.yMin), Mathf.Abs(missingCorner.y - measured.Area.yMax)),
                Is.EqualTo(1).Within(.0001f));
            Assert.That(Vector3.Distance(measured.ToWorld(measured.Area.center), (lowerLeft + upperRight) / 2), Is.LessThan(.0001f));
        }

        [TestCase(3f, 5.2f)] [TestCase(0f, 1f)] [TestCase(3f, 0f)] [TestCase(6f, 0f)]
        public void CalibrationRejectsTrianglesWithoutTwoUsablePerpendicularSides(float horizontal, float depth)
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(6, 0, 0),
                new Vector3(horizontal, 0, depth), out _), Is.False);
        }

        [Test]
        public void StartRequiresStandingAtThePosterAndFacingIt()
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(7, 0, 0), new Vector3(0, 0, 6), out var room), Is.True);
            var anchor = new Vector2(-2, 2);
            var facing = Quaternion.Euler(0, 90, 0);
            var eye = room.ToWorld(anchor, 1.6f);
            var posterDirection = room.Rotation * (facing * Vector3.forward);
            var poster = new GameObject("Test poster", typeof(RectTransform)).GetComponent<RectTransform>();
            try
            {
                poster.SetPositionAndRotation(eye + posterDirection * RhythmRoomArea.PosterDistance, room.Rotation * facing);
                poster.sizeDelta = new Vector2(.56f, .8f);
                Assert.That(room.CanStart(eye, posterDirection, anchor, poster), Is.True);
                foreach (var offset in new[] { poster.up * .41f, -poster.up * .41f, poster.right * .29f })
                    Assert.That(room.CanStart(eye, (poster.position + offset - eye).normalized, anchor, poster), Is.False);
                Assert.That(room.CanPreview(eye, anchor), Is.True);
                Assert.That(room.CanStart(eye, -posterDirection, anchor, poster), Is.False);
                Assert.That(room.CanStart(eye - posterDirection, posterDirection, anchor, poster), Is.False);
                Assert.That(room.CanPreview(eye - posterDirection, anchor), Is.False);
                var outsideAnchor = new Vector2(room.Interior.xMin - .2f, 2);
                Assert.That(room.CanStart(room.ToWorld(outsideAnchor, 1.6f), posterDirection, outsideAnchor, poster), Is.False);
            }
            finally { Object.DestroyImmediate(poster.gameObject); }
        }

        [Test]
        public void RoundedEdgesConstrainCornerAnchorsButKeepFullStraightSides()
        {
            Assert.That(RhythmRoomArea.TryMeasure(Vector3.zero, new Vector3(5, 0, 0), new Vector3(0, 0, 5), out var room), Is.True);
            Assert.That(room.Interior, Is.EqualTo(room.Area));
            var footprint = Rect.MinMaxRect(0, 0, .1f, .1f);
            var preferred = new Vector2(room.Area.xMax, room.Area.yMax);
            Assert.That(room.TryFitAnchor(footprint, preferred, Vector2.zero, out var anchor), Is.True);
            Assert.IsFalse(room.Fits(RhythmRoomArea.Translate(footprint, preferred - Vector2.one * .1f)));
            Assert.IsFalse(room.ContainsLocal(preferred));
            Assert.That(anchor.x, Is.LessThan(room.Area.xMax - .1f));
            Assert.That(anchor.y, Is.LessThan(room.Area.yMax - .1f));
            Assert.That(room.Fits(RhythmRoomArea.Translate(footprint, anchor)), Is.True);
            Assert.That(room.TryFitAnchor(footprint, new Vector2(room.Area.xMax, room.Area.center.y), Vector2.zero, out anchor), Is.True);
            Assert.That(anchor.x, Is.EqualTo(room.Area.xMax - .1f).Within(.0001f));
            Assert.That(room.Fits(RhythmRoomArea.Translate(footprint, anchor)), Is.True);
        }

        [UnityTest]
        public IEnumerator ChaptersSeparateStartRingsAndFocusEachPosterOnEntry()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            void Tick(bool confirm = false) => room.Update(confirm, false, false, default);
            game.head.SetPositionAndRotation(Vector3.up * 1.65f, Quaternion.identity);
            Tick();
            Tick(true); // Start, boundary guide, then three corners of a 9 m room.
            SettleBackground(room);
            Tick(true);
            Tick(true);
            game.head.position += Vector3.forward * 7;
            Tick(true);
            game.head.position += Vector3.right * 7;
            Tick(true);
            Tick(true);
            ConfirmView(room);
            Tick();

            var root = game.transform.Find("Freeman Room (Runtime)");
            var hall = root.Find("Song posters");
            Assert.That(hall.childCount, Is.EqualTo(6));
            foreach (var chapter in new[] { "正式谱", "测试谱" })
            {
                ChapterTests.Enter(game, room, chapter);
                var centers = new System.Collections.Generic.List<Vector3>();
                var posters = hall.Cast<Transform>().Where(p => p.gameObject.activeInHierarchy).ToArray();
                Assert.AreEqual(chapter == "正式谱" ? 4 : 2, posters.Length);
                foreach (Transform poster in posters)
                {
                    var key = poster.name.Substring(0, poster.name.Length - " poster".Length);
                    var marker = root.Find(key + " position beacon");
                    foreach (var previous in centers)
                        Assert.That(Vector3.Distance(previous, marker.position), Is.GreaterThanOrEqualTo(2 * RhythmRoomArea.StartRadius), key);
                    centers.Add(marker.position);

                    var cover = (RectTransform)poster.Find("Cover");
                    var originalSize = cover.sizeDelta;
                    var originalCenter = cover.anchoredPosition;
                    game.head.SetPositionAndRotation(marker.position + Vector3.up * 1.638f, poster.rotation);
                    Tick();
                    Assert.IsTrue(poster.Find("Focus frame").gameObject.activeInHierarchy, key);

                    var options = (RectTransform)poster.Find("Difficulty options");
                    var artist = (RectTransform)poster.Find("Artist");
                    var title = (RectTransform)poster.Find("Song");
                    Assert.IsTrue(options.gameObject.activeInHierarchy, key);
                    Assert.Greater(cover.anchoredPosition.y + cover.rect.yMin, title.anchoredPosition.y + title.rect.yMax, key);
                    Assert.Less(options.anchoredPosition.y + options.rect.yMax, artist.anchoredPosition.y + artist.rect.yMin, key);
                    Assert.Greater(options.anchoredPosition.y + options.rect.yMin, ((RectTransform)poster).rect.yMin, key);
                    float previousBottom = float.PositiveInfinity;
                    foreach (RectTransform badge in options)
                    {
                        Assert.AreEqual(0, badge.anchoredPosition.x, key);
                        Assert.Less(badge.anchoredPosition.y + badge.rect.yMax, previousBottom, key);
                        previousBottom = badge.anchoredPosition.y + badge.rect.yMin;
                    }

                    game.head.position = new Vector3(20, 1.65f, 20);
                    Tick();
                    Assert.IsFalse(options.gameObject.activeSelf, key);
                    Assert.AreEqual(originalSize, cover.sizeDelta, key);
                    Assert.AreEqual(originalCenter, cover.anchoredPosition, key);
                }
                Assert.False(room.ModeShortcut());
                ChapterTests.WalkOut(game, room);
            }
            yield return new ExitPlayMode();
        }

        [TestCase(1f, 1.2f)]
        [TestCase(.4f, .5656854f)]
        public void OverlappingSongStartsSeparateWithinTheirOwnAnchorBounds(float span, float expectedDistance)
        {
            var firstBounds = Rect.MinMaxRect(-span, -span, 0, 0);
            var secondBounds = Rect.MinMaxRect(0, 0, 0, 0);
            var separate = typeof(RhythmRoomArea).GetMethod("SeparateAnchors", BindingFlags.Static | BindingFlags.NonPublic);
            var args = new object[] { (firstBounds.min, firstBounds.max), (secondBounds.min, secondBounds.max), 1.2f, Vector2.zero, Vector2.zero };
            separate.Invoke(null, args);
            var first = (Vector2)args[3];
            var second = (Vector2)args[4];
            Assert.That(RhythmRoomArea.Contains(firstBounds, first), Is.True);
            Assert.That(second, Is.EqualTo(Vector2.zero));
            Assert.That(Vector2.Distance(first, second), Is.EqualTo(expectedDistance).Within(.0001f));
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

        [TestCase("Gekkou", "freedom", 579, -8)]
        [TestCase("Meinichi", "liberity", 1117, -8)]
        [TestCase("UmiyuriKaiteitan", "constraint", 312, -8)]
        [TestCase("UmiyuriKaiteitan", "freedom", 570, -8)]
        [TestCase("WarningWarningWarning", "ver4", 613, 0)]
        [TestCase("Mousou", "freedom", 620, 0)]
        public void BundledTrackFitsMeasuredSpaceAndContainsAllTargets(string song, string chart, int expectedNotes, int startBeat)
        {
            var map = Load(song, chart);
            Assert.That(map.Notes.Length, Is.EqualTo(expectedNotes));
            Assert.That(map.StartBeat, Is.EqualTo(startBeat));
            var clip = Resources.Load<AudioClip>($"FreemanSongs/{song}/{song}");
            var cover = Resources.Load<Texture2D>($"FreemanSongs/{song}/Cover");
            Assert.That(clip, Is.Not.Null);
            Assert.That(cover, Is.Not.Null);
            Assert.That(map.BeatToSeconds(map.EndBeat), Is.LessThan(clip.length));

            const float stride = .55f, reach = 1.05f;
            var footprint = RhythmRoomArea.Footprint(map, stride, reach, 2);
            var origin = map.TrailPosition(map.StartBeat, stride);
            Assert.That(RhythmRoomArea.Contains(footprint, -RhythmRoomArea.Horizontal(origin)), Is.True);
            Assert.That(RhythmRoomArea.Contains(footprint, Vector2.one * (7 * stride) - RhythmRoomArea.Horizontal(origin)), Is.True);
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
        public IEnumerator MovementArrowsMatchWebProjectionAtTheDefaultStride()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var map = Load("Gekkou", "freedom");
            var field = new GameObject("Rotated playfield").transform;
            field.SetPositionAndRotation(new Vector3(3, 1.47f, 4), Quaternion.Euler(0, 73, 0));
            const float stride = .4f;
            var arrows = new MovementGuide(field, map, stride, .7f, map.ApproachSeconds);
            try
            {
                arrows.Place(1.65f, null);
                var guide = field.Find("Movement guide");
                var mesh = guide.GetComponent<MeshFilter>().sharedMesh;
                var mat = guide.GetComponent<Renderer>().sharedMaterial;
                Assert.IsTrue(mat.shader.isSupported);
                Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader));
                Assert.Less(mat.renderQueue, (int)RenderQueue.Transparent);
                Assert.That(guide.position.y, Is.EqualTo(1.65f).Within(.0001f));
                // Reference tips from fnHoj/freeman main, 1280 x 720 at focal length 320.
                void Check(double beat, int count, int inView, float x, float z, float alpha)
                {
                    arrows.Render(map.BeatToSeconds(beat), SessionState.Playing, false);
                    Assert.IsTrue(guide.gameObject.activeSelf);
                    var tips = mesh.vertices;
                    Assert.AreEqual(4 * count, tips.Length);
                    Assert.AreEqual(6 * count, mesh.triangles.Length);
                    var corners = new System.Collections.Generic.List<Vector4>();
                    var backs = new System.Collections.Generic.List<Vector3>();
                    mesh.GetUVs(0, corners);
                    mesh.GetUVs(1, backs);
                    Assert.That(tips[0].x / stride, Is.EqualTo(x).Within(1e-5f));
                    Assert.That(tips[0].z / stride, Is.EqualTo(z).Within(1e-5f));
                    Assert.That(corners[0].w, Is.EqualTo(alpha).Within(1e-5f));
                    var pose = map.TrailAt(beat);
                    var inverse = Quaternion.Euler(0, -(float)pose.Heading, 0);
                    int visible = 0;
                    for (int i = 0; i < tips.Length; i += 4)
                    {
                        Assert.That(corners[i].z, Is.EqualTo(.2f * stride).Within(.00001f));
                        Assert.That(Vector3.Distance(tips[i], backs[i]), Is.EqualTo(.1f * stride).Within(.00001f));
                        var p = inverse * (tips[i] - pose.Position(stride));
                        if (p.z > 0 && Mathf.Abs(p.x) <= 2 * p.z) visible++;
                    }
                    Assert.AreEqual(inView, visible);
                }
                Check(23.25, 2, 1, 3.272419f, 5.475636f, .184033f);
                Check(42, 8, 8, .978406f, 7.676270f, .237815f);
                Check(51, 10, 8, 3.232421f, 5.993048f, .090811f);
                Check(62, 2, 2, 5.090294f, 3.965535f, .176167f);
                Check(42, 8, 8, .978406f, 7.676270f, .237815f);

                foreach (var state in new[] { SessionState.Ready, SessionState.Paused, SessionState.Finished })
                {
                    arrows.Render(map.BeatToSeconds(42), state, false);
                    Assert.False(guide.gameObject.activeSelf);
                }
                arrows.Render(map.BeatToSeconds(42), SessionState.Playing, true);
                Assert.False(guide.gameObject.activeSelf);
                arrows.Place(1.65f, new Rect(10, 10, 8, 8));
                arrows.Render(map.BeatToSeconds(42), SessionState.Playing, false);
                Assert.False(guide.gameObject.activeSelf);
                arrows.Place(1.65f, new Rect(-10, -10, 20, 20));
                arrows.Render(map.BeatToSeconds(42), SessionState.Playing, false);
                Assert.True(guide.gameObject.activeSelf);
                arrows.Render(map.BeatToSeconds(map.EndBeat), SessionState.Playing, false);
                Assert.False(guide.gameObject.activeSelf);
            }
            finally
            {
                arrows.Dispose();
                Object.Destroy(field.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SunsetIsAnchoredToTheEntryAndLeavesSceneLightingAlone()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var original = RenderSettings.skybox;
            var game = CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            var camera = game.head.GetComponent<Camera>();
            game.head.SetPositionAndRotation(Vector3.up * 1.65f, Quaternion.Euler(0, 31, 0));
            room.Update(false, false, false, default);
            var sky = camera.GetComponent<Skybox>().material;
            Assert.AreSame(original, RenderSettings.skybox);
            Assert.AreEqual(CameraClearFlags.Skybox, camera.clearFlags);
            Assert.AreEqual("Freeman/Sunset Sky", sky.shader.name);
            Assert.False(ShaderUtil.ShaderHasError(sky.shader));
            Assert.AreSame(Resources.Load<Cubemap>("Freeman/NeonSunset"), sky.GetTexture("_Tex"));
            var cube = (Cubemap)sky.GetTexture("_Tex");
            Assert.That(cube.width, Is.GreaterThanOrEqualTo(1024));
            Assert.Greater(cube.mipmapCount, 1);
            Assert.False(cube.isReadable);
            float heading = sky.GetFloat("_Yaw");
            game.head.position += new Vector3(1, 0, -1);
            game.head.Rotate(0, 120, 0);
            room.Update(false, false, false, default);
            Assert.AreEqual(heading, sky.GetFloat("_Yaw"));
            room.Update(true, false, false, default);
            room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds / 2);
            Assert.That(sky.GetFloat("_Opacity"), Is.EqualTo(.5f).Within(.0001f));
            Assert.AreEqual(CameraClearFlags.Skybox, camera.clearFlags);
            room.Update(true, false, false, default);
            Assert.True(game.head.Find("Boundary guide").gameObject.activeSelf, "A cannot skip the fade");
            SettleBackground(room);
            Assert.AreEqual(CameraClearFlags.SolidColor, camera.clearFlags);
            Assert.AreEqual(Color.clear, camera.backgroundColor);
            Assert.Zero(sky.GetFloat("_Opacity"));
            Assert.True(room.ModeShortcut());
            Assert.Zero(sky.GetFloat("_Opacity"));
            room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds / 2);
            Assert.That(sky.GetFloat("_Opacity"), Is.EqualTo(.5f).Within(.0001f));
            SettleBackground(room);
            Assert.AreEqual(CameraClearFlags.Skybox, camera.clearFlags);
            Assert.AreEqual(1, sky.GetFloat("_Opacity"));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SavedMixSurvivesCalibrationReversalLobbyAndFirstPersonAutoPlay()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            PlayerPrefs.SetInt(RealityWeightPreference, 35);
            var game = CreateRoomGame();
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var camera = game.head.GetComponent<Camera>();
            var sky = game.head.GetComponent<Skybox>().material;
            void Check(float opacity)
            {
                Assert.That(camera.backgroundColor.a, Is.EqualTo(opacity).Within(.0001f));
                Assert.That(sky.GetFloat("_Opacity"), Is.EqualTo(opacity).Within(.0001f));
                Assert.AreEqual(35, PlayerPrefs.GetInt(RealityWeightPreference));
            }

            game.head.position = Vector3.up * 1.65f;
            room.Update(false, false, false, default);
            Check(.65f);
            room.Update(true, false, false, default);
            room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds / 2);
            Check(.325f);
            Assert.True(room.ModeShortcut());
            Check(.325f); // Reversing mid-fade starts from the rendered opacity.
            room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
            Check(.65f);

            var poster = AutoPlayTests.OpenPoster(game, room);
            Check(.65f);
            AutoPlayTests.Toggle(room);
            game.head.LookAt(poster);
            Assert.True(room.Update(true, false, false, default));
            Assert.True(game.AutoPlaying && !game.ThirdPerson);
            Check(.65f);
            yield return new ExitPlayMode();
        }

        [Test]
        public void CalibrationEyeBufferPreservesPassthroughAlpha()
        {
            // Check the camera wired to the XR rig, not the disabled scene camera.
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Freeman/Scenes/RhythmPrototype.unity");
            try
            {
                var game = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<RhythmGame>(true)).Single();
                var camera = game.head.GetComponent<Camera>();
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
                Assert.That(camera.backgroundColor, Is.EqualTo(Color.clear));
                Assert.That(camera.allowHDR, Is.False);
                if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                    Assert.That(data.renderPostProcessing, Is.False);
                var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                Assert.That(pipeline, Is.Not.Null);
                Assert.That(pipeline.supportsHDR, Is.False, "HDR can choose an RGB-only format and obscure the PICO underlay.");
                Assert.That(PlayerSettings.preserveFramebufferAlpha, Is.True);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(-1, 0)] [TestCase(1, 0)]
        [TestCase(-1, 1)] [TestCase(1, 1)]
        public void BothEndsAndBothSidesOfARotatedWallAcceptTwoMetres(int direction, int end)
        {
            var yaw = Quaternion.Euler(0, 73, 0);
            var a = new Vector3(-4, 0, 3);
            var b = a + yaw * (Vector3.forward * 2);
            var along = end == 0 ? a : b;
            var normal = yaw * Vector3.right * direction;
            Assert.AreEqual(RhythmRoomArea.Check.TooShort, RhythmRoomArea.Extend(a, b, along + normal * 1.999f, out _));
            Assert.AreEqual(RhythmRoomArea.Check.Valid, RhythmRoomArea.Extend(a, b, along + normal * 2, out var area));
            Assert.That(area.Area.size, Is.EqualTo(new Vector2(4, 4)));
            Assert.That(Vector3.Distance(area.ToWorld(area.Area.center), (a + b) / 2 + normal), Is.LessThan(.0001f));
            for (int side = 0; side < 4; side++)
            {
                var last = area.PerimeterPoint(side, RhythmRoomArea.SideSamples - 1);
                var next = area.PerimeterPoint((side + 1) % 4, 0);
                Assert.That(Vector3.Distance(last, next), Is.LessThan(.0001f), "Gap at corner " + side);
            }
        }

        [UnityTest]
        public IEnumerator MarkingShowsOnlyThePendingPartInRedOrGreenAndBackRemovesOneStep()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VerifyMarking();
            yield return new ExitPlayMode();
        }

        static void VerifyMarking()
        {
            var game = CreateRoomGame();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", flags).GetValue(game);
            var field = game.transform.Find("Freeman Room (Runtime)");
            var marked = field.Find("Marked boundary").GetComponent<MeshRenderer>();
            var pending = field.Find("Pending boundary").GetComponent<MeshRenderer>();
            var mesh = marked.GetComponent<MeshFilter>().sharedMesh;
            var panel = game.head.Find("Room instructions");
            var heading = panel.Find("Heading").GetComponent<Text>();
            var message = panel.Find("Status").GetComponent<Text>();
            var walker = (RectTransform)panel.Find("Calibration diagram/Walker");
            var properties = new MaterialPropertyBlock();
            void Expect(MeshRenderer renderer, Color expected)
            {
                Assert.True(renderer.enabled, renderer.name);
                renderer.GetPropertyBlock(properties);
                // The material property block round-trips through linear colour space.
                var actual = properties.GetColor("_Tint");
                for (int channel = 0; channel < 4; channel++)
                    Assert.That(actual[channel], Is.EqualTo(expected[channel]).Within(.0001f), renderer.name);
            }
            void Tick(bool a = false, bool b = false) => room.Update(a, b, false, Vector2.zero);
            void Move(float x, float z) => game.head.position = new Vector3(x, 1.65f, z);

            Move(0, 0);
            Tick();
            Tick(a: true); // Start
            SettleBackground(room);
            Tick(a: true); // Boundary guide
            Expect(pending, CalibrationShell.Green);
            var diagram = (CalibrationDiagram)typeof(RhythmRoom).GetField("diagram", flags).GetValue(room);
            float now = Time.unscaledTime;
            Transform plan = walker.parent;
            var dots = Enumerable.Range(1, 3).Select(i => plan.Find("Point " + i).GetComponent<Image>()).ToArray();
            var marker = plan.Find("Pulse").GetComponent<Image>();
            var caption = plan.Find("Caption").GetComponent<Text>();
            var boundary = plan.Find("Boundary plan").GetComponent<CanvasRenderer>();
            void CheckPlan(bool blue, bool red, bool green)
            {
                Canvas.ForceUpdateCanvases();
                var colors = boundary.GetMesh().colors32;
                Assert.AreEqual(blue, colors.Contains((Color32)CalibrationShell.Blue), "Confirmed boundary");
                Assert.AreEqual(red, colors.Contains((Color32)CalibrationShell.Red), "Rejected boundary");
                Assert.AreEqual(green, colors.Contains((Color32)CalibrationShell.Green), "Valid preview");
            }
            void Tint(Color expected)
            {
                var color = marker.color;
                color.a = 1;
                Assert.AreEqual(expected, color);
            }
            void Frame(float elapsed) => diagram.Draw(now + elapsed);
            Frame(0);
            CheckPlan(blue: false, red: false, green: true);
            Assert.AreEqual(CalibrationShell.Green, dots[0].color);
            var origin = walker.anchoredPosition;
            Frame(1.2f);
            CheckPlan(blue: true, red: false, green: false);
            Assert.AreEqual(CalibrationShell.Blue, dots[0].color);
            Frame(2.2f);
            CheckPlan(blue: true, red: true, green: false);
            Assert.Greater(walker.anchoredPosition.y, origin.y);
            Assert.IsTrue(walker.gameObject.activeSelf);
            Tint(CalibrationShell.Red);
            Frame(3.6f);
            CheckPlan(blue: true, red: false, green: true);
            Assert.AreEqual(CalibrationShell.Green, dots[1].color);
            Frame(4.2f);
            CheckPlan(blue: true, red: false, green: false);
            Assert.AreEqual(CalibrationShell.Blue, dots[1].color);
            Frame(5.95f); // Enough width, but the player cut the corner.
            CheckPlan(blue: true, red: true, green: false);
            Assert.Greater(walker.anchoredPosition.x, origin.x);
            Tint(CalibrationShell.Red);
            Frame(7.6f);
            CheckPlan(blue: true, red: false, green: true);
            Assert.AreEqual(CalibrationShell.Green, dots[2].color);
            Frame(8.4f);
            CheckPlan(blue: true, red: false, green: false);
            Assert.IsTrue(dots.All(d => d.color == CalibrationShell.Blue));
            Assert.IsFalse(marker.enabled);
            Frame(CalibrationDiagram.Loop + .1f);
            Assert.AreEqual(origin, walker.anchoredPosition);
            Assert.AreEqual(CalibrationShell.Green, dots[0].color);

            // Run every real input during the same Unity frame, partway through
            // the animated turn. Neither the measured pose nor a button press
            // should jump to a different step, restart, or pause the example.
            typeof(CalibrationDiagram).GetField("started", flags).SetValue(diagram, now - 5.95f);
            Tick();
            var duringTurn = walker.anchoredPosition;
            Assert.Greater(duringTurn.x, origin.x);
            void CheckDemo()
            {
                Assert.IsTrue(plan.gameObject.activeSelf);
                Assert.AreEqual("行走示范", caption.text);
                Assert.IsTrue(walker.gameObject.activeSelf);
                Assert.AreEqual(duringTurn, walker.anchoredPosition);
                CheckPlan(blue: true, red: true, green: false);
            }
            Tick(a: true);
            CheckDemo();
            Assert.IsFalse(pending.enabled);
            Expect(marked, CalibrationShell.Blue);
            Assert.That(mesh.bounds.size.x, Is.EqualTo(2f).Within(.001f));
            Assert.That(mesh.bounds.size.y, Is.GreaterThanOrEqualTo(2.4f));
            Move(0, 1.3f);
            Tick(a: true);
            Expect(pending, CalibrationShell.Red);
            CheckDemo();
            Assert.That(message.text, Does.Contain("太近"));
            Assert.That(heading.text, Does.Contain("2 / 3"));
            Move(0, 4);
            Tick();
            Expect(pending, CalibrationShell.Green);
            CheckDemo();
            Tick(a: true);
            Assert.IsFalse(pending.enabled);
            Expect(marked, CalibrationShell.Blue);
            Assert.That(mesh.bounds.size.z, Is.GreaterThan(4));
            CheckDemo();
            Move(1, 4);
            Tick(a: true);
            Expect(pending, CalibrationShell.Red);
            Assert.That(message.text, Does.Contain("距离不足"));
            Move(2.2f, 2);
            Tick(a: true);
            CheckDemo();
            Assert.That(message.text, Does.Contain("角度"));
            Expect(pending, CalibrationShell.Red);
            Expect(marked, CalibrationShell.Blue);
            Move(3, 4);
            Tick();
            Expect(pending, CalibrationShell.Green);
            CheckDemo();
            Tick(a: true);
            Assert.That(heading.text, Does.Contain("确认场地"));
            CheckDemo();
            Assert.IsFalse(pending.enabled);
            Expect(marked, CalibrationShell.Blue);
            Assert.That(mesh.bounds.size.x, Is.EqualTo(5).Within(.001f));
            Assert.That(mesh.bounds.size.z, Is.EqualTo(6).Within(.001f));
            Assert.That(mesh.bounds.min.x, Is.EqualTo(-1).Within(.001f));
            Assert.That(mesh.bounds.min.z, Is.EqualTo(-1).Within(.001f));
            var complete = mesh.vertices;
            game.head.position = new Vector3(2, 1.26f, 1);
            Tick();
            CollectionAssert.AreEqual(complete, mesh.vertices);
            Assert.IsNull(field.Find("Song posters"));
            CheckDemo();
            Tick(b: true);
            Assert.That(heading.text, Does.Contain("3 / 3"));
            Assert.IsNull(field.Find("Song posters"));
            CheckDemo();
            Move(0, 0);
            Tick(a: true);
            Expect(pending, CalibrationShell.Red);
            CheckDemo();
            Move(-3.5f, .4f);
            Tick(a: true);
            Assert.That(heading.text, Does.Contain("确认场地"));
            CheckDemo();
            Frame(2.45f); // The example still advances to the blue end frame during room review.
            CheckPlan(blue: true, red: false, green: false);
            Tick(b: true);
            Tick(b: true);
            Assert.That(heading.text, Does.Contain("2 / 3"));
            Assert.That(mesh.bounds.size.z, Is.EqualTo(2f).Within(.001f));
            Tick(b: true);
            Assert.That(heading.text, Does.Contain("1 / 3"));
            Assert.IsFalse(marked.enabled);
            Tick(b: true);
            Assert.True(game.head.Find("Boundary guide").gameObject.activeSelf);
            Assert.IsFalse(pending.enabled);
        }

        [UnityTest]
        public IEnumerator CalibrationUsesTemporaryPassthroughAndWaitsForTheRuntime()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            int previous = PlayerPrefs.GetInt(RealityBackgroundPreference);
            try
            {
                foreach (int preference in new[] { 0, 1 })
                {
                    PlayerPrefs.SetInt(RealityBackgroundPreference, preference);
                    VerifyCalibrationBackground(preference);
                    yield return null;
                }
            }
            finally { PlayerPrefs.SetInt(RealityBackgroundPreference, previous); }
            yield return new ExitPlayMode();
        }

        static void VerifyCalibrationBackground(int preference)
        {
            var owner = new GameObject("Calibration passthrough test");
            owner.SetActive(false); // Drive a single room directly, with a simulated OpenXR response.
            var game = owner.AddComponent<RhythmGame>();
            game.previewRoom = true;
            game.head = new GameObject("Head", typeof(Camera)).transform;
            game.head.SetParent(owner.transform);
            game.leftController = new GameObject("Left").transform;
            game.leftController.SetParent(owner.transform);
            game.rightController = new GameObject("Right").transform;
            game.rightController.SetParent(owner.transform);
            game.neutralMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Freeman/Materials/Guide.mat");
            bool available = false, requested = false;
            bool SetPassthrough(bool enabled)
            {
                requested = enabled;
                return !enabled || available;
            }
            var room = new RhythmRoom(game, SetPassthrough);
            try
            {
                void Tick(bool confirm = false, bool back = false, bool reset = false) =>
                    room.Update(confirm, back, reset, Vector2.zero);
                var panel = (RectTransform)game.head.Find("Room instructions");
                var title = panel.Find("Heading").GetComponent<Text>();
                var body = panel.Find("Status").GetComponent<Text>();
                var actions = panel.Find("Actions").GetComponent<Text>();
                var backdrop = panel.Find("Backdrop").GetComponent<Image>();
                var guide = game.head.Find("Boundary guide");
                var guideAction = guide.Find("Action").GetComponent<Text>();
                var marker = owner.transform.Find("Freeman Room (Runtime)/Marked boundary").GetComponent<MeshRenderer>();
                game.head.position = new Vector3(0, 1.65f, 0);
                Tick();
                Assert.That(requested, Is.EqualTo(preference == 1));
                Assert.That(guide.gameObject.activeSelf, Is.False);
                Tick(confirm: true);
                Assert.That(requested, Is.True);
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Assert.That(panel.gameObject.activeSelf, Is.False);
                Assert.That(guideAction.text, Does.Contain("透视暂不可用").And.Contain("停在原地"));
                Assert.That(guide.Find("Confirm").GetComponent<Text>().enabled, Is.False);
                Assert.That(guide.Find("Title").GetComponent<Text>().text, Does.Contain("自定义边界"));
                Assert.That(guide.Find("Step 1").GetComponent<Text>().text, Does.Contain("HOME").And.Contain("控制中心"));
                Assert.That(guide.Find("Step 2").GetComponent<Text>().text, Does.Contain("VR 安全"));
                Assert.That(marker.enabled, Is.False);
                Assert.That(panel.localPosition.y + panel.rect.yMax * panel.localScale.y, Is.LessThan(0));
                Assert.That(backdrop.color.a, Is.LessThan(.8f));
                room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
                available = true;
                Tick(confirm: true); // The first ready frame must show the prompt, even with A held.
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Assert.That(guideAction.text, Does.Contain("开始三点标定"));
                foreach (var text in guide.GetComponentsInChildren<Text>(true))
                    Assert.That(text.preferredWidth, Is.LessThanOrEqualTo(text.rectTransform.rect.width), text.name);
                room.SetApplicationPaused(true);
                Tick(confirm: true);
                Assert.That(requested, Is.False, "The paused update must not re-enable the layer.");
                Assert.That(guideAction.text, Does.Contain("暂停"));
                room.SetApplicationPaused(false);
                Assert.That(requested, Is.True, "Re-request passthrough when returning from boundary settings.");
                Tick(confirm: true); // Returning from system settings is not confirmation.
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Tick(confirm: true);
                Assert.That(guide.gameObject.activeSelf, Is.False);
                Assert.That(panel.gameObject.activeSelf, Is.True);
                Assert.That(title.text, Does.Contain("1 / 3"));
                Assert.That(marker.enabled, Is.False);
                Tick(back: true);
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Tick(confirm: true);
                Assert.That(marker.enabled, Is.False);
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("2 / 3"));
                Assert.That(marker.enabled, Is.True);
                Assert.That(actions.preferredWidth, Is.LessThan(panel.rect.width));
                Assert.That(body.preferredWidth, Is.LessThan(panel.rect.width));
                Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(preference));
                Assert.IsFalse(room.OpenWorkshop(), "Workshop cannot inherit a partial calibration.");
                Assert.That(requested, Is.True);
                game.head.position = new Vector3(3, 1.65f, 0);
                available = false;
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("2 / 3"));
                Assert.That(body.text, Does.Contain("停在原地"));
                Assert.IsFalse(panel.Find("Calibration diagram").gameObject.activeSelf);
                room.SetApplicationPaused(true);
                available = true;
                Tick(confirm: true);
                Assert.That(requested, Is.False);
                Assert.That(title.text, Does.Contain("2 / 3"));
                room.SetApplicationPaused(false);
                Assert.That(requested, Is.True);
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("3 / 3"));
                Assert.IsTrue(panel.Find("Calibration diagram").gameObject.activeSelf);
                Tick(confirm: true); // Same point cannot complete a valid area.
                Assert.That(requested, Is.True);
                Assert.That(body.text, Does.Contain("距离不足"));
                game.head.position = new Vector3(0, 1.65f, 3);
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("确认场地"));
                Assert.IsTrue(requested);
                Assert.IsNull(owner.transform.Find("Freeman Room (Runtime)/Song posters"));
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("视角调试"));
                Assert.That(actions.text, Does.Contain("按 A"));
                Assert.IsNull(owner.transform.Find("Freeman Room (Runtime)/Song posters"));
                Tick(back: true);
                Assert.That(title.text, Does.Contain("确认场地"));
                Assert.IsNull(room.ViewCalibrationDegrees);
                Tick(confirm: true);
                room.SetApplicationPaused(true);
                room.Update(true, false, false, Vector2.right);
                Assert.AreEqual(0, room.ViewCalibrationDegrees);
                room.SetApplicationPaused(false);
                ConfirmView(room);
                Assert.True(requested, "Leave the real world visible while transitioning back to the lobby.");
                room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds / 2);
                Assert.True(requested);
                Assert.That(game.head.GetComponent<Camera>().backgroundColor.a, Is.EqualTo(.5f * (1 - preference)).Within(.0001f));
                room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
                Assert.That(requested, Is.EqualTo(preference == 1));
                Assert.That(game.head.GetComponent<Camera>().backgroundColor.a, Is.EqualTo(1 - preference));
                Assert.AreEqual(preference == 1 ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox,
                    game.head.GetComponent<Camera>().clearFlags);
                Assert.That(panel.rect.height, Is.EqualTo(420));
                Assert.That(backdrop.color.a, Is.EqualTo(.94f).Within(.001f));
                Tick(reset: true);
                Assert.That(requested, Is.True);
                room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
                Assert.That(game.head.GetComponent<Camera>().backgroundColor.a, Is.Zero);
                Assert.AreEqual(CameraClearFlags.SolidColor, game.head.GetComponent<Camera>().clearFlags);
                Assert.Zero(game.head.GetComponent<Skybox>().material.GetFloat("_Opacity"));
                Tick();
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Tick(confirm: true);
                Assert.That(title.text, Does.Contain("1 / 3"));
                Assert.That(marker.enabled, Is.False);
                Tick(confirm: true);
                Assert.That(marker.enabled, Is.True);
                typeof(RhythmRoom).GetField("originChanged", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(room, true);
                Tick();
                Tick();
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Assert.That(marker.enabled, Is.False);
                Tick(confirm: true);
                Assert.That(body.text, Does.Contain("重新选第一个角"));
                Assert.That(marker.enabled, Is.False);
                Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(preference));
            }
            finally
            {
                room.Dispose();
                Object.Destroy(owner);
            }
            Assert.That(requested, Is.False);
        }

        [UnityTest]
        public IEnumerator SmallMeasuredAreaStillAllowsSettingsAndChecksFitOnStart()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            CheckSmallRoom();
            yield return new ExitPlayMode();
        }

        static void CheckSmallRoom()
        {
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
            Tick();
            Tick(confirm: true); // Choose Start on the world-space menu.
            SettleBackground((RhythmRoom)room);
            Tick(confirm: true); // Confirm the boundary guide.
            Tick(confirm: true);
            var panel = game.head.Find("Room instructions");
            Assert.That(panel.localPosition.y, Is.EqualTo(-.18f).Within(.0001f));
            game.head.position = new Vector3(3, 1.65f, 0);
            Tick(confirm: true);
            game.head.position = new Vector3(0, 1.65f, 3);
            Tick(confirm: true);
            Assert.IsNull(owner.transform.Find("Freeman Room (Runtime)/Song posters"));
            Tick(confirm: true); // Accept the completed outline.
            ConfirmView((RhythmRoom)room);
            ((RhythmRoom)room).AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
            var hall = owner.transform.Find("Freeman Room (Runtime)/Song posters");
            Assert.That(hall, Is.Not.Null);
            Tick();
            var status = (UnityEngine.UI.Text)room.GetType().GetField("body", privateField).GetValue(room);
            Assert.That(status.text, Does.Not.Contain("此曲需要"));

            game.head.SetPositionAndRotation(new Vector3(.05f, 1.65f, .05f), Quaternion.identity);
            Tick(stick: Vector2.right); Tick();
            Assert.That(status.text, Does.Not.Contain("音符半径"));
            var board = hall.parent.Find("Selection hall/Performance settings");
            string Shown() => string.Join("\n", Enumerable.Range(0,13).Where(i => board.Find("Setting " + i).gameObject.activeSelf).Select(i =>
            {
                var label = board.Find("Setting " + i).GetComponent<Text>();
                return (label.color.g > .94f && label.color.r < .6f ? "> " : "") + label.text + "   " +
                    board.Find("Value " + i).GetComponent<Text>().text;
            }));
            Tick(back: true);
            Assert.That(Shown().Split('\n'), Has.Length.EqualTo(12));
            Assert.That(Shown(), Does.Not.Contain("流速"));
            Assert.That(Shown(), Does.Contain("> 步长"));
            Tick();
            for (int index = 0; index < 4; index++) { Tick(stick: Vector2.down); Tick(); }
            Assert.That(Shown(), Does.Contain("> 振动强度   100%"));
            for (int index = 0; index < 11; index++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(game.hitFeedbackSettings.masterStrength, Is.Zero);
            Assert.That(PlayerPrefs.GetInt(VibrationPreference, -1), Is.Zero);
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 点击预测射线"));
            Assert.That(Shown(), Does.Contain("背景"));
            Tick(); Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("霓虹落日"));
            var skyCamera = game.head.GetComponent<Camera>();
            var sky = game.head.GetComponent<Skybox>().material;
            Assert.AreEqual(CameraClearFlags.Skybox, skyCamera.clearFlags);
            Assert.IsInstanceOf<Cubemap>(sky.GetTexture("_Tex"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("透视"));
            Assert.AreEqual(CameraClearFlags.SolidColor, skyCamera.clearFlags);
            Assert.Zero(sky.GetFloat("_Opacity"));
            Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(1));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("黑色网格"));
            Assert.That(PlayerPrefs.GetInt(RealityBackgroundPreference), Is.EqualTo(0));
            Assert.AreEqual(CameraClearFlags.SolidColor, skyCamera.clearFlags);
            Assert.AreEqual(Color.black, skyCamera.backgroundColor);
            Assert.Zero(PlayerPrefs.GetInt(RhythmRoom.SunsetPreference));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("霓虹落日"));
            Assert.AreEqual(1, PlayerPrefs.GetInt(RhythmRoom.SunsetPreference));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 透视权重   0%"));
            var camera = game.head.GetComponent<Camera>();
            for (int i = 1; i <= 21; i++)
            {
                Tick(stick: Vector2.right); Tick();
                int percent = Mathf.Min(i * 5, 100);
                Assert.That(PlayerPrefs.GetInt(RealityWeightPreference), Is.EqualTo(percent));
                Assert.That(camera.backgroundColor.a, Is.EqualTo(1 - percent / 100f).Within(.0001f));
                Assert.That(sky.GetFloat("_Opacity"), Is.EqualTo(1 - percent / 100f).Within(.0001f));
                Assert.AreEqual(percent == 100 ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox, camera.clearFlags);
                Assert.That(board.Find("Passthrough weight").localScale.x, Is.EqualTo(percent / 100f).Within(.0001f));
            }
            for (int i = 0; i < 21; i++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(camera.backgroundColor.a, Is.EqualTo(1));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 点击预测时长   0.25 秒"));
            for (int index = 0; index < 26; index++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(PlayerPrefs.GetInt(PredictionPreference), Is.Zero);
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 长条滑击半径   30 厘米"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("> 长条滑击半径   31 厘米"));
            Assert.That(PlayerPrefs.GetInt(FlickThicknessPreference), Is.EqualTo(31));
            Assert.That(RhythmRoom.FlickHitRadius, Is.EqualTo(.31f).Within(.00001f));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 原地长按厚度   18 厘米"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("> 原地长按厚度   19 厘米"));
            Assert.That(PlayerPrefs.GetInt(HoldThicknessPreference), Is.EqualTo(19));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 滑击方向容差   60°"));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("> 滑击方向容差   65°"));
            Assert.That(PlayerPrefs.GetInt(FlickAnglePreference), Is.EqualTo(65));
            Tick(back: true);

            ChapterTests.Enter(game, (RhythmRoom)room);
            var poster = hall.Find("UMIYURI KAITEITAN poster");
            void FacePoster()
            {
                var start = poster.position - poster.forward * RhythmRoomArea.PosterDistance;
                game.head.SetPositionAndRotation(new Vector3(start.x, 1.65f, start.z), poster.rotation);
                Tick();
            }
            FacePoster();
            Assert.That(Shown(), Does.Contain("流速   提前 1000 毫秒"));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("流速   提前 667 毫秒"));
            Tick(stick: Vector2.up); Tick();
            Assert.False(PlayerPrefs.HasKey(UmiyuriTiming));
            Assert.That(Shown(), Does.Contain("音符半径").And.Contain("振动强度"));
            Assert.That(panel.gameObject.activeSelf, Is.False);
            Assert.That(board.position.y, Is.EqualTo(poster.position.y).Within(.0001f));
            Assert.That(status.font.HasCharacter('振'), Is.True);
            void LookRight()
            {
                room.GetType().GetField("openedAt", privateField).SetValue(room, Time.unscaledTimeAsDouble - 1);
                Tick();
                game.head.LookAt(board);
                Tick();
            }
            LookRight();
            Tick(stick: Vector2.right);
            Assert.That(PlayerPrefs.GetInt(StepPreference), Is.EqualTo(15));
            Tick(); Tick(stick: Vector2.left); Tick();
            Assert.That(PlayerPrefs.GetInt(StepPreference), Is.EqualTo(14));
            Assert.That(Shown().Split('\n'), Has.Length.EqualTo(13));
            Assert.That(Shown(), Does.StartWith("> 步长"));
            Assert.That(Shown(), Does.Contain("伸手距离").And.Contain("音符半径"));
            Assert.That(board.Find("Timing").GetComponent<Text>().text, Does.Contain("原谱 1000 毫秒").And.Contain("指引 2.00 秒"));
            foreach (var label in board.GetComponentsInChildren<Text>())
                Assert.That(label.preferredWidth, Is.LessThanOrEqualTo(label.rectTransform.rect.width + 1), label.text);
            Assert.That(hall.gameObject.activeSelf, Is.True);
            var previewField = room.GetType().GetField("preview", privateField);
            Transform PreviewRoot() => (Transform)previewField.FieldType.GetProperty("Root").GetValue(previewField.GetValue(room));
            var previewRoot = PreviewRoot();
            Assert.That(previewRoot.gameObject.activeInHierarchy, Is.False);
            Assert.That(Vector3.Dot(previewRoot.forward, -poster.forward), Is.EqualTo(1).Within(.0001f));
            var leftTap = previewRoot.Find("Corner 0 Tap 0");
            var rightTap = previewRoot.Find("Corner 1 Tap 0");
            var initial = rightTap.localPosition;
            var fixedOrigin = previewRoot.position;
            Tick(); Tick(stick: Vector2.left); Tick();
            Assert.That(rightTap.localPosition, Is.EqualTo(initial), "Stride no longer displaces the preview from the song centre");
            Assert.That(leftTap.localPosition.x, Is.EqualTo(-rightTap.localPosition.x).Within(.0001f));
            Tick(stick: Vector2.down); Tick();
            var beforeReach = rightTap.localPosition;
            Tick(stick: Vector2.right); Tick();
            Assert.That(Vector3.Distance(rightTap.localPosition, beforeReach + rightTap.localRotation * Vector3.forward * .05f), Is.LessThan(.0001f));
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("7.0 厘米"));
            Assert.That(PlayerPrefs.GetInt(NoteRadiusPreference), Is.EqualTo(70));
            Assert.That(PlayerPrefs.GetInt(HoldThicknessPreference), Is.EqualTo(19));
            var previewTarget = rightTap.Find("Hit target");
            if (Resources.Load<Shader>("Freeman/IceNote").isSupported)
            {
                Assert.IsNotNull(previewTarget.GetComponent<MeshFilter>().sharedMesh);
                Assert.That(previewTarget.localScale.x, Is.EqualTo(.084f).Within(.0001f));
            }
            else
                Assert.That(previewTarget.GetComponent<LineRenderer>().GetPosition(0).magnitude, Is.EqualTo(.07f).Within(.0001f));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 流速   提前 1000 毫秒"));
            Tick(stick: Vector2.left); Tick();
            Assert.That(PlayerPrefs.GetInt(UmiyuriTiming), Is.EqualTo(990));
            Assert.AreEqual(6, PlayerPrefs.GetInt(LegacySpeed));
            Assert.That(Shown(), Does.Contain("流速   提前 990 毫秒"));
            Assert.IsFalse(PlayerPrefs.HasKey(GekkouTiming));
            Assert.That(board.Find("Timing").GetComponent<Text>().text, Does.Contain("指引 1.98 秒"));
            PlayerPrefs.SetInt(UmiyuriTiming, 1990);
            Tick(stick: Vector2.right); Tick(); Tick(stick: Vector2.right); Tick();
            Assert.That(PlayerPrefs.GetInt(UmiyuriTiming), Is.EqualTo(2000));
            Assert.That(board.Find("Timing").GetComponent<Text>().text, Does.Contain("原谱 1000 毫秒").And.Contain("指引 4.00 秒"));
            Tick(stick: Vector2.down); Tick();
            Assert.That(Shown(), Does.Contain("> 音符高度   -15 厘米"));
            var sphere = previewRoot.Find("Reach sphere");
            Assert.That(sphere.position.y, Is.EqualTo(1.45f).Within(.0001f));
            var beacon = hall.parent.Find("UMIYURI KAITEITAN position beacon");
            var shaft = beacon.Find("Beacon shaft").GetComponent<MeshRenderer>();
            room.GetType().GetMethod("UpdateLobbyBeacons", privateField).Invoke(room, new object[] { 1f });
            Assert.That(Vector3.Distance(shaft.bounds.center, sphere.position), Is.LessThan(.0001f));
            Tick(stick: Vector2.right); Tick();
            Assert.That(Shown(), Does.Contain("> 音符高度   -10 厘米"));
            Assert.That(sphere.position.y, Is.EqualTo(1.50f).Within(.0001f));
            Assert.That(Vector3.Distance(shaft.bounds.center, sphere.position), Is.LessThan(.0001f));
            for (int index = 0; index < 13; index++) { Tick(stick: Vector2.right); Tick(); }
            Assert.That(PlayerPrefs.GetInt(NoteHeightPreference), Is.EqualTo(50));
            for (int index = 0; index < 21; index++) { Tick(stick: Vector2.left); Tick(); }
            Assert.That(Shown(), Does.Contain("> 音符高度   -50 厘米"));
            Assert.That(PlayerPrefs.GetInt(NoteHeightPreference), Is.EqualTo(-50));
            for (int index = 0; index < 4; index++)
            {
                Tick(stick: Vector2.up); Tick();
            }
            for (int index = 0; index < 14; index++)
            {
                Tick(stick: Vector2.left);
                Tick();
            }
            Assert.That(Shown(), Does.Contain("0.00 米/格"));
            game.head.rotation = Quaternion.LookRotation(-poster.forward);
            game.head.position += game.head.right * .2f;
            Tick();
            Assert.That(previewRoot.gameObject.activeInHierarchy, Is.True);
            Assert.That(previewRoot.position, Is.EqualTo(fixedOrigin));
            var marker = previewRoot.Find("Player floor position");
            Assert.That(Vector2.Distance(RhythmRoomArea.Horizontal(marker.position), RhythmRoomArea.Horizontal(game.head.position)), Is.LessThan(.0001f));
            Assert.That(marker.position.y, Is.InRange(.01f, .02f));
            Tick(confirm: true);
            Assert.That(hall.gameObject.activeSelf, Is.True);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            game.head.position = new Vector3(9, 1.65f, 9);
            Tick();
            Assert.That(previewRoot.gameObject.activeSelf, Is.False);
            FacePoster();
            Tick(back: true);
            var preview = previewField.GetValue(room);
            previewRoot = PreviewRoot();
            VerifyTapPreviewCycle(preview, previewRoot, game);
            Tick(back: true);
            FacePoster();
            LookRight();
            Tick(back: true); Tick();
            for (int index = 0; index < 12; index++) { Tick(stick: Vector2.down); Tick(); }
            Assert.That(Shown(), Does.Contain("> 滑击方向容差"));
            Assert.That(Shown(), Does.Not.Contain("难度"));
            Tick(back: true);
            FacePoster();
            var difficultyOptions = hall.Find("UMIYURI KAITEITAN poster/Difficulty options");
            Assert.That(difficultyOptions.gameObject.activeSelf, Is.True);
            var constraint = difficultyOptions.Find("Difficulty 6");
            var freedom = difficultyOptions.Find("Difficulty 13");
            Assert.Greater(constraint.position.y, freedom.position.y);
            Tick(stick: Vector2.right); Tick();
            Assert.IsTrue(constraint.Find("Selected").GetComponent<Image>().enabled);
            Assert.That(constraint.GetComponent<Outline>().enabled, Is.True);
            Assert.That(freedom.GetComponent<Outline>().enabled, Is.False);
            Assert.False(poster.Find("Focus frame").gameObject.activeSelf);
            Tick(stick: Vector2.left); Tick();
            Assert.True(poster.Find("Focus frame").gameObject.activeSelf);
            var fixedPoster = poster.position;
            var songBeacon = hall.parent.Find("UMIYURI KAITEITAN position beacon");
            var fixedBeacon = songBeacon.position;
            var focusFrame = poster.Find("Focus frame").gameObject;
            Tick(stick: Vector2.up);
            Tick();
            Assert.That(constraint.GetComponent<Outline>().enabled, Is.True);
            Tick(stick: Vector2.down);
            Assert.That(board.Find("Timing").GetComponent<Text>().text, Does.Contain("原谱 667 毫秒").And.Contain("指引 4.00 秒"));
            Assert.That(constraint.GetComponent<Outline>().enabled, Is.False);
            Assert.That(freedom.GetComponent<Outline>().enabled, Is.True);
            Assert.IsTrue(freedom.Find("Selected").GetComponent<Image>().enabled);
            Tick(); Tick(stick: Vector2.down); Tick();
            Assert.IsTrue(freedom.GetComponent<Outline>().enabled);
            Assert.That(Shown(), Does.Contain("流速   提前 2000 毫秒"));
            Assert.That(focusFrame.transform.Find("Top").GetComponent<Image>().color, Is.EqualTo(freedom.GetComponent<Image>().color));
            Assert.That(poster.Find("Poster actions").GetComponent<Text>().text, Is.EqualTo("A  开始        →  Auto Play"));
            Assert.That(poster.position, Is.EqualTo(fixedPoster));
            Assert.That(songBeacon.position, Is.EqualTo(fixedBeacon));
            Assert.That(focusFrame.activeInHierarchy, Is.True);
            Tick(); Tick(stick: Vector2.up); Tick();
            Assert.That(constraint.GetComponent<Outline>().enabled, Is.True);
            Tick(stick: Vector2.down); Tick(); LookRight();
            Assert.That(Shown(), Does.StartWith("> 步长"));
            Assert.That(board.Find("Timing").GetComponent<Text>().text, Does.Contain("原谱 667 毫秒").And.Contain("指引 4.00 秒"));
        }

        static void VerifyTapPreviewCycle(object preview, Transform root, RhythmGame game)
        {
            var trial = (RhythmSettingsPreview)preview;
            void At(double seconds) => trial.Render(23 + seconds, game.head, seconds);
            var block = new MaterialPropertyBlock();
            float Alpha(Transform tap)
            {
                tap.Find("Hit target").GetComponent<Renderer>().GetPropertyBlock(block);
                return block.GetColor("_BaseColor").a;
            }
            var left = root.Find("Corner 0 Tap 0");
            var right = root.Find("Corner 1 Tap 0");
            var lowerRight = root.Find("Corner 2 Tap 0");
            var lowerLeft = root.Find("Corner 3 Tap 0");
            var sphere = root.Find("Reach sphere");
            var grid = sphere.GetComponentsInChildren<LineRenderer>(true);
            Assert.That(grid.Length, Is.EqualTo(11));
            Assert.That((right.localPosition - left.localPosition).magnitude,
                Is.EqualTo((left.localPosition - lowerLeft.localPosition).magnitude).Within(.0001f));
            Assert.That(Vector3.Distance(right.localPosition - left.localPosition, lowerRight.localPosition - lowerLeft.localPosition), Is.LessThan(.0001f));
            foreach (var corner in new[] { left, right, lowerLeft, lowerRight })
                Assert.That(Vector3.Distance(corner.position, sphere.position), Is.EqualTo(sphere.localScale.x).Within(.0001f));
            int objects = root.childCount;
            var originalRotation = game.head.rotation;
            game.head.rotation = Quaternion.LookRotation(root.right);
            At(0);
            Assert.That(root.gameObject.activeInHierarchy, Is.False);
            game.head.rotation = Quaternion.LookRotation(root.forward);
            At(0);
            Assert.That(root.gameObject.activeInHierarchy, Is.True);
            grid[0].GetPropertyBlock(block);
            Assert.That(block.GetColor("_BaseColor").a, Is.Zero);
            Assert.That(Alpha(left), Is.Zero);
            foreach (var corner in new[] { right, lowerRight, lowerLeft }) Assert.That(corner.gameObject.activeSelf, Is.False);
            // At 240 BPM the even beats are 0.5 s apart. This map starts at 2 s.
            At(.5);
            Assert.That(right.gameObject.activeSelf, Is.True);
            Assert.That(Alpha(right), Is.Zero);
            At(1);
            Assert.That(Alpha(left), Is.EqualTo(.5f).Within(.0001f));
            grid[0].GetPropertyBlock(block);
            Assert.That(block.GetColor("_BaseColor").a, Is.EqualTo(.14f).Within(.0001f));
            Assert.That(lowerRight.gameObject.activeSelf, Is.True);
            At(1.5);
            Assert.That(lowerLeft.gameObject.activeSelf, Is.True);
            Assert.That(Alpha(left), Is.GreaterThan(.5f));
            At(2.1);
            Assert.That(Alpha(left), Is.EqualTo(.5f).Within(.0001f));
            At(2.21);
            Assert.That(left.gameObject.activeSelf, Is.False);
            Assert.That(Alpha(right), Is.GreaterThan(0));
            game.head.rotation = Quaternion.LookRotation(-root.forward);
            At(7);
            Assert.That(sphere.gameObject.activeInHierarchy || left.gameObject.activeInHierarchy, Is.False);
            game.head.rotation = Quaternion.LookRotation(root.forward);
            // Looking back at an arbitrary time preserves the song phase.
            At(33.12);
            At(34);
            Assert.That(Alpha(left), Is.EqualTo(1).Within(.0001f));
            trial.Render(60, game.head, null);
            Assert.That(root.GetComponentsInChildren<Transform>().Any(t => t.name.StartsWith("Corner ")), Is.False);
            trial.Render(61, game.head, 61.5);
            trial.Render(61.5, game.head, 62);
            Assert.That(Alpha(left), Is.EqualTo(1).Within(.0001f));
            trial.Render(62, game.head, 0);
            Assert.That(Alpha(left), Is.Zero, "Rewind does not retain the prior cycle");
            game.head.rotation = originalRotation;
            Assert.That(root.childCount, Is.EqualTo(objects));
            Assert.That(game.Judge, Is.Null);
            Assert.That(game.HitFeedback, Is.Null);
            Assert.That(root.GetComponentsInChildren<AudioSource>(true), Is.Empty);
            foreach (var collider in root.GetComponentsInChildren<Collider>(true)) Assert.That(collider.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator RoomFlowKeepsSettingsAndOpenStartPosition()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VerifyRoomFlow();
            yield return new ExitPlayMode();
        }

        internal static void ConfirmView(RhythmRoom room, bool skipInvitation = false)
        {
            const string key = NoteEdgeGuide.AnglePreference;
            int before = PlayerPrefs.GetInt(key, -1);
            int invitation = PlayerPrefs.GetInt(RhythmTutorial.InvitationPreference, -1);
            try
            {
                if (skipInvitation) PlayerPrefs.SetInt(RhythmTutorial.InvitationPreference, 1);
                Assert.AreEqual(0, room.ViewCalibrationDegrees);
                Assert.False(room.InLobby);
                room.Update(true, false, false, default);
                Assert.AreEqual(0, room.ViewCalibrationDegrees, "No confirmation with an empty field of view.");
                room.Update(false, false, false, Vector2.up);
                room.Update(false, false, false, default);
                for (int step = 1; step <= 12; step++)
                {
                    room.Update(false, false, false, Vector2.right);
                    room.Update(false, false, false, Vector2.right);
                    room.Update(false, false, false, default);
                    Assert.AreEqual(5 * step, room.ViewCalibrationDegrees);
                }
                room.Update(false, false, false, Vector2.left);
                Assert.AreEqual(55, room.ViewCalibrationDegrees);
                Assert.AreEqual(before, PlayerPrefs.GetInt(key, -1));
                room.Update(true, false, false, default);
                Assert.IsNull(room.ViewCalibrationDegrees);
                Assert.AreEqual(45, NoteEdgeGuide.SavedHalfAngle);
            }
            finally
            {
                if (before < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, before);
                if (skipInvitation)
                {
                    if (invitation < 0) PlayerPrefs.DeleteKey(RhythmTutorial.InvitationPreference);
                    else PlayerPrefs.SetInt(RhythmTutorial.InvitationPreference, invitation);
                }
                PlayerPrefs.Save();
            }
        }

        internal static void SettleBackground(RhythmRoom room)
        {
            room.AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
            room.Update(false, false, false, default);
        }

        internal static RhythmGame CreateRoomGame()
        {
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

            return game;
        }

        static void VerifyRoomFlow()
        {
            var game = CreateRoomGame();
            var owner = game.gameObject;
            const BindingFlags privateField = BindingFlags.Instance | BindingFlags.NonPublic;
            var room = typeof(RhythmGame).GetField("room", privateField).GetValue(game);
            var update = room.GetType().GetMethod("Update");
            bool Tick(bool confirm = false, bool back = false, bool pause = false, Vector2 stick = default) =>
                (bool)update.Invoke(room, new object[] { confirm, back, pause, stick });

            game.head.position = Vector3.up * 1.65f;
            Tick();
            Tick(confirm: true); // Choose Start on the world-space menu.
            SettleBackground((RhythmRoom)room);
            Tick(confirm: true); // Confirm the boundary guide.
            Tick(confirm: true);
            game.head.position += new Vector3(20, 0, 0);
            Tick(confirm: true);
            game.head.position = new Vector3(20, 1.65f, 20);
            Tick(confirm: true);
            Assert.IsNull(owner.transform.Find("Freeman Room (Runtime)/Song posters"));
            Tick(confirm: true); // Accept the completed outline.
            ConfirmView((RhythmRoom)room);
            ((RhythmRoom)room).AdvanceBackground(RhythmRoom.CalibrationFadeSeconds);
            var hall = owner.transform.Find("Freeman Room (Runtime)/Song posters");
            Assert.That(hall, Is.Not.Null);
            Text BadgeLabel(string song, string rating) => hall.Find($"{song} poster/Difficulty options/Difficulty {rating}/Rating").GetComponent<Text>();
            Assert.That(BadgeLabel("UMIYURI KAITEITAN", "6").text, Is.EqualTo("CONSTRAINT 6"));
            Assert.That(BadgeLabel("UMIYURI KAITEITAN", "13").text, Is.EqualTo("FREEDOM 13"));
            Assert.That(BadgeLabel("GEKKOU", "13+").text, Is.EqualTo("FREEDOM 13+"));
            Assert.That(BadgeLabel("MOUSOU", "😶").text, Does.StartWith("FREEDOM"));
            var versions = hall.Find("WARNING WARNING WARNING poster/Difficulty options");
            Assert.That(versions.childCount, Is.EqualTo(1));
            Assert.That(BadgeLabel("WARNING WARNING WARNING", "🚫").text, Does.StartWith("VER4"));
            Assert.That(BadgeLabel("MEINICHI", "14").text, Is.EqualTo("LIBERITY 14"));
            Tick();
            ChapterTests.Enter(game, (RhythmRoom)room);
            var gekkouBeacon = owner.transform.Find("Freeman Room (Runtime)/GEKKOU position beacon");
            var umiyuriBeacon = owner.transform.Find("Freeman Room (Runtime)/UMIYURI KAITEITAN position beacon");
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(umiyuriBeacon.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(gekkouBeacon.position, umiyuriBeacon.position), Is.GreaterThanOrEqualTo(1.1999f));
            var shaftRenderer = gekkouBeacon.GetComponentInChildren<MeshRenderer>();
            var otherShaft = umiyuriBeacon.GetComponentInChildren<MeshRenderer>();
            Assert.That(gekkouBeacon.GetComponent<LineRenderer>().enabled, Is.True);
            Assert.That(shaftRenderer.enabled, Is.False);
            Assert.That(otherShaft.enabled, Is.False);
            var updateLobbyBeacons = room.GetType().GetMethod("UpdateLobbyBeacons", privateField);
            game.head.position = new Vector3(gekkouBeacon.position.x + .45f, 1.65f, gekkouBeacon.position.z);
            Tick();
            updateLobbyBeacons.Invoke(room, new object[] { .3f });
            Assert.That(shaftRenderer.enabled, Is.False);
            Assert.That(hall.Find("GEKKOU poster/Difficulty options").gameObject.activeSelf, Is.False);
            Assert.That(owner.transform.Find("Freeman Room (Runtime)").GetComponent<AudioSource>().clip, Is.Null);
            game.head.position = new Vector3(gekkouBeacon.position.x, 1.65f, gekkouBeacon.position.z);
            game.head.rotation = hall.Find("GEKKOU poster").rotation;
            updateLobbyBeacons.Invoke(room, new object[] { .3f });
            Assert.That(shaftRenderer.enabled, Is.True);
            Assert.That(shaftRenderer.transform.localScale.y, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(otherShaft.enabled, Is.False);
            game.head.position = new Vector3(20, 1.65f, 20);
            updateLobbyBeacons.Invoke(room, new object[] { .3f });
            Assert.That(shaftRenderer.enabled, Is.False);
            Assert.That(gekkouBeacon.GetComponent<LineRenderer>().enabled, Is.True);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            var status = (UnityEngine.UI.Text)room.GetType().GetField("body", privateField).GetValue(room);
            Assert.That(status.text, Does.Not.Contain("此曲需要"));

            var poster = hall.Find("GEKKOU poster");
            var start = poster.position - poster.forward * RhythmRoomArea.PosterDistance;
            var previewAudio = (AudioSource)room.GetType().GetField("previewAudio", privateField).GetValue(room);
            game.head.SetPositionAndRotation(new Vector3(start.x, 1.65f, start.z), Quaternion.LookRotation(-poster.forward));
            Tick(confirm: true);
            var focusFrame = poster.Find("Focus frame").gameObject;
            Assert.That(focusFrame.activeInHierarchy, Is.False);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Assert.That(room.GetType().GetField("focused", privateField).GetValue(room), Is.Null);
            Assert.That(previewAudio.clip, Is.Null, "Facing away must not select or play");
            Assert.That(poster.Find("Song").GetComponent<Text>().text, Is.EqualTo("月光"));
            Assert.That(poster.Find("Artist").GetComponent<Text>().text, Is.EqualTo("V.I.P"));
            var second = hall.Find("UMIYURI KAITEITAN poster");
            var original = second.Find("Song").GetComponent<Text>();
            Assert.That(original.text, Is.EqualTo("ウミユリ海底譚"));
            Assert.That(second.Find("Artist").GetComponent<Text>().text, Is.EqualTo("n-buna"));
            Assert.That(original.text.All(c => original.font.HasCharacter(c)), Is.True);
            game.head.rotation = poster.rotation;
            Tick();
            Assert.That(poster.Find("Poster actions").GetComponent<Text>().text, Does.Not.Contain("切换").And.Not.Contain("选择"));
            Assert.That(previewAudio.clip, Is.Not.Null);
            var center = game.head.position;
            game.head.SetPositionAndRotation(center + poster.right * .45f, Quaternion.LookRotation(-poster.forward));
            Tick();
            Assert.That(previewAudio.clip, Is.Not.Null);
            Assert.That(poster.Find("Difficulty options").gameObject.activeSelf, Is.True);
            game.head.position = center + poster.right * .51f;
            Tick();
            Assert.That(previewAudio.clip, Is.Null);
            Assert.That(poster.Find("Difficulty options").gameObject.activeSelf, Is.False);
            game.head.SetPositionAndRotation(center, poster.rotation);
            Tick();
            Assert.That(previewAudio.loop, Is.False);
            Assert.That(previewAudio.time, Is.EqualTo(57.576923).Within(.5));
            var previewClip = previewAudio.clip;
            var gekkou = ((System.Array)room.GetType().GetField("songs", privateField).GetValue(room)).GetValue(0);
            var updatePreview = room.GetType().GetMethod("UpdatePreview", privateField);
            void PreviewAt(object song, double dspTime) => updatePreview.Invoke(room, new object[] { song, dspTime });
            double previewStart = AudioSettings.dspTime;
            PreviewAt(null, previewStart);
            PreviewAt(gekkou, previewStart);
            int startSample = (int)System.Math.Round(57.5769230769 * previewClip.frequency);
            double end = previewStart + (previewClip.samples - startSample) / (double)previewClip.frequency;
            previewAudio.Stop();
            PreviewAt(gekkou, end + 1.99);
            Assert.That(previewAudio.isPlaying, Is.False);
            PreviewAt(gekkou, end + 2);
            Assert.That(previewAudio.time, Is.EqualTo(57.576923).Within(.5));
            previewAudio.time = 22;
            game.head.SetPositionAndRotation(new Vector3(start.x, 1.65f, start.z), poster.rotation);
            Tick();
            Assert.That(focusFrame.activeInHierarchy, Is.True);
            game.head.rotation = Quaternion.LookRotation(poster.forward + poster.up * 1.8f);
            Tick(confirm: true);
            Assert.That(focusFrame.activeInHierarchy, Is.False);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            var rightCard = (RectTransform)hall.parent.Find("Selection hall/Performance settings");
            room.GetType().GetField("openedAt", privateField).SetValue(room, Time.unscaledTimeAsDouble - 1);
            Tick();
            game.head.LookAt(rightCard);
            Tick();
            Assert.That(rightCard.Find("Timing").GetComponent<Text>().text, Does.Contain("原谱 556 毫秒").And.Contain("指引 1.112 秒"));
            Assert.That(previewAudio.clip, Is.SameAs(previewClip));
            Assert.That(previewAudio.time, Is.EqualTo(22).Within(.5));
            VerifySettingsView(game.head.GetComponent<Camera>(), rightCard, (RectTransform)poster);
            Tick(stick: Vector2.left); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.right); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.right); Tick();
            Tick(stick: Vector2.down); Tick();
            Tick(stick: Vector2.left); Tick();
            Tick(confirm: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Tick(back: true); Tick();
            for (int index = 0; index < 6; index++) { Tick(stick: Vector2.down); Tick(); }
            Tick(stick: Vector2.right); Tick();
            for (int index = 0; index < 3; index++) { Tick(stick: Vector2.down); Tick(); }
            Tick(stick: Vector2.left); Tick();
            Tick(confirm: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Assert.That(game.showTapPredictionRay, Is.True);
            var updatedStart = poster.position - poster.forward * RhythmRoomArea.PosterDistance;
            start = updatedStart;
            game.head.SetPositionAndRotation(new Vector3(updatedStart.x, 1.65f, updatedStart.z), poster.rotation);
            Assert.That(Tick(confirm: true), Is.True, $"State {game.State}, display: {game.Feedback}");
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            Assert.That(poster.gameObject.activeInHierarchy, Is.True);
            Assert.That(hall.Find("UMIYURI KAITEITAN poster").gameObject.activeInHierarchy, Is.False);
            var flash = poster.Find("Start flash").GetComponent<Image>();
            var group = poster.GetComponent<CanvasGroup>();
            Assert.That(flash.color.a, Is.GreaterThan(0));
            var exit = room.GetType().GetMethod("UpdatePosterExit", privateField);
            exit.Invoke(room, new object[] { 1f });
            Assert.That(group.alpha, Is.InRange(.01f, .99f));
            Assert.That(flash.color.a, Is.Zero);
            exit.Invoke(room, new object[] { 2f });
            Assert.That(poster.gameObject.activeInHierarchy, Is.False);
            Assert.That(previewAudio.clip, Is.Null);
            Assert.That(game.Judge.Stride, Is.EqualTo(.65f).Within(.00001f));
            Assert.That(game.Judge.Reach, Is.EqualTo(.75f).Within(.00001f));
            Assert.That(game.NoteApproachSeconds, Is.EqualTo(.566).Within(.00001));
            Assert.AreEqual(566, PlayerPrefs.GetInt(GekkouTiming));
            Assert.AreEqual(.556, game.Map.ApproachSeconds, .00001);
            Assert.That(game.Judge.TapPredictionSeconds, Is.EqualTo(.24f).Within(.00001f));
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.False);
            Assert.That(shaftRenderer.enabled, Is.False);
            Assert.That(umiyuriBeacon.gameObject.activeSelf, Is.False);
            var playfield = owner.transform.Find("Freeman Playfield (Runtime)");
            var stage = typeof(RhythmGame).GetField("stage", privateField).GetValue(game);
            var render = stage.GetType().GetMethod("Render");
            var sample = new HandSample(true, new Vector3(.1f, .2f, .3f), new Vector3(.08f, .2f, .3f), .02f);
            render.Invoke(stage, new object[] { sample, default(HandSample), 0d });
            Assert.That(playfield.Find("Left hit point"), Is.Null);
            Assert.That(playfield.Find("Right hit point"), Is.Null);
            var ray = playfield.Find("Left Tap prediction ray").GetComponent<LineRenderer>();
            Assert.That(ray.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(ray.GetPosition(0), sample.Position), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(ray.GetPosition(1), sample.Position + sample.Velocity * game.Judge.TapPredictionSeconds), Is.LessThan(.00001f));
            game.showTapPredictionRay = false;
            render.Invoke(stage, new object[] { sample, sample, 0d });
            Assert.That(ray.gameObject.activeSelf, Is.False);
            var chartStart = playfield.TransformPoint(game.Map.TrailPosition(game.Map.StartBeat, game.Judge.Stride));
            Assert.That(Vector2.Distance(RhythmRoomArea.Horizontal(chartStart), RhythmRoomArea.Horizontal(start)), Is.LessThan(.0001f));
            Assert.That(chartStart.y, Is.EqualTo(1.40f).Within(.0001f));
            Assert.That(playfield.Find("Ground reference grid").position.y, Is.EqualTo(.012f).Within(.0001f));
            Assert.That(playfield.Find("Standing position light guide"), Is.Null);
            var guide = playfield.Find("Movement guide");
            Assert.That(guide.position.y, Is.EqualTo(1.65f).Within(.0001f));
            render.Invoke(stage, new object[] { sample, sample, game.Map.BeatToSeconds(5) });
            Assert.IsTrue(guide.gameObject.activeSelf);
            var arrowMesh = guide.GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(arrowMesh.vertexCount, 0);
            var corners = new System.Collections.Generic.List<Vector4>();
            arrowMesh.GetUVs(0, corners);
            Assert.IsTrue(corners.All(c => c.w > 0 && c.w <= .3f));
            Assert.IsTrue(corners.All(c => Mathf.Abs(c.z - .2f * game.Judge.Stride) < .00001f));

            var firstNote = game.Map.Notes[0];
            render.Invoke(stage, new object[] { sample, sample, game.Map.BeatToSeconds(firstNote.Beat) - .02 });
            var target = playfield.Find(firstNote.RightHand ? "Note 0 R" : "Note 0 L");
            Assert.That(target.gameObject.activeSelf, Is.True);
            game.leftController.position = target.position - game.leftController.forward * .08f;
            var handAtTarget = (HandSample)typeof(RhythmGame).GetMethod("ReadHand", privateField)
                .Invoke(game, new object[] { 0, game.leftController, .02f });
            var chartTarget = game.Map.WorldPosition(firstNote, firstNote.Beat, game.Judge.Reach, game.Judge.Stride);
            Assert.That(Vector3.Distance(handAtTarget.Position, chartTarget), Is.LessThan(.0001f));
            VerifySliderRibbon(game, (RhythmStage)stage, playfield);

            var roomArea = (RhythmRoomArea)room.GetType().GetField("area", privateField).GetValue(room);
            var walls = playfield.Find("Playfield walls");
            Assert.That(walls.childCount, Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
            {
                var combo = walls.GetChild(i).Find("Scoreboard/Combo").GetComponent<Text>();
                Assert.That(combo.fontSize, Is.GreaterThan(100));
                var grid = walls.GetChild(i).Find("Grid");
                Assert.That(grid.GetComponent<Renderer>().sharedMaterial.shader.name, Is.EqualTo("Freeman/Wall Grid"));
                var mesh = grid.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.vertexCount, Is.EqualTo(2 * RhythmRoomArea.SideSamples));
                var pointsOnWall = mesh.vertices;
                for (int j = 0; j < RhythmRoomArea.SideSamples; j++)
                {
                    Vector2 actual = roomArea.ToRoom(grid.TransformPoint(pointsOnWall[2 * j]));
                    Assert.That(Vector2.Distance(actual, roomArea.ToRoom(roomArea.PerimeterPoint(i,j))), Is.LessThan(.0001f));
                }
                var half = i % 2 == 0 ? roomArea.Area.height * .5f : roomArea.Area.width * .5f;
                var side = Quaternion.Euler(0, i * 90, 0) * Vector3.forward * half;
                var expected = roomArea.Area.center + RhythmRoomArea.Horizontal(side);
                Assert.That(Vector2.Distance(roomArea.ToRoom(grid.position), expected), Is.LessThan(.0001f));
                Assert.That(grid.localScale.x, Is.EqualTo(i % 2 == 0 ? roomArea.Area.width : roomArea.Area.height).Within(.0001f));
            }
            double targetBeat = -2; // During the first step of Gekkou.
            double targetSeconds = game.Map.BeatToSeconds(targetBeat);
            typeof(RhythmGame).GetField("dspStart", privateField).SetValue(game, AudioSettings.dspTime - targetSeconds);
            Tick();
            render.Invoke(stage, new object[] { sample, sample, targetSeconds });
            Assert.IsTrue(guide.gameObject.activeSelf);
            var tips = arrowMesh.vertices;
            Assert.GreaterOrEqual(tips.Length, 8);
            var pairCenter = (tips[0] + tips[4]) * .5f;
            var delta = pairCenter - game.Map.TrailPosition(game.Map.StartBeat, game.Judge.Stride);
            var expectedPair = roomArea.ToWorld(roomArea.ToRoom(start) + RhythmRoomArea.Horizontal(delta), 1.65f);
            Assert.Less(Vector3.Distance(guide.TransformPoint(pairCenter), expectedPair), .002f);
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.False);

            Assert.That(game.DisplayTitle, Is.EqualTo("月光  /  13+"));
            // The finish screen can show a replay ring. Replaying must hide it again.
            typeof(RhythmJudge).GetProperty(nameof(RhythmJudge.HoldsCompleted)).SetValue(game.Judge, 7);
            typeof(RhythmJudge).GetProperty(nameof(RhythmJudge.HoldsBroken)).SetValue(game.Judge, 2);
            typeof(RhythmGame).GetProperty("State").SetValue(game, SessionState.Finished);
            render.Invoke(stage, new object[] { sample, sample, targetSeconds });
            var results = owner.GetComponentsInChildren<Text>(true).First(t => t.name == "Song and difficulty");
            Assert.That(results.text, Is.EqualTo(game.Map.Title));
            var summary = results.transform.parent;
            string Label(string name) => summary.Find(name).GetComponent<Text>().text;
            Assert.AreEqual("演奏结算", Label("Result heading"));
            Assert.AreEqual("S C O R E", Label("Score label"));
            Assert.AreEqual(game.Judge.Result.PercentText, Label("Final score"));
            Assert.AreEqual("MAX  COMBO", Label("Combo label"));
            Assert.AreEqual(game.Judge.MaxCombo.ToString("00"), Label("Max combo"));
            Assert.AreEqual("NOTES", Label("Notes label"));
            Assert.AreEqual(game.Map.Notes.Length.ToString(), Label("Total notes"));
            Assert.AreEqual("判定", Label("Type heading"));
            Assert.AreEqual("PERFECT", Label("Perfect heading"));
            Assert.AreEqual("GOOD", Label("Good heading"));
            Assert.AreEqual("MISS", Label("Miss heading"));
            Assert.AreEqual("TAP", Label("TAP label"));
            Assert.AreEqual("FLICK", Label("FLICK label"));
            Assert.AreEqual("HOLD", Label("HOLD label"));
            Assert.AreEqual("7", Label("HOLD perfect"));
            Assert.AreEqual("—", Label("HOLD good"));
            Assert.AreEqual("2", Label("HOLD miss"));
            Assert.IsNull(summary.Find("Hold path summary"));
            Assert.That(Label("Return to start"), Does.Contain("回到起点"));
            Assert.That(Label("Result back"), Does.Contain("返回选曲"));
            Assert.That(Label("Result actions"), Does.Contain("再来一次"));
            Assert.That(Label("Chart info"), Does.Contain("FREEDOM"));
            Assert.NotNull(summary.Find("Song jacket").GetComponent<RawImage>().texture);
            foreach (var label in summary.GetComponentsInChildren<Text>(true))
                Assert.AreSame(results.font, label.font, label.name);
            Assert.That(results.font.HasCharacter('月'), Is.True);
            Tick();
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(shaftRenderer.enabled, Is.False);
            game.head.position = new Vector3(start.x, 1.65f, start.z);
            Tick(confirm: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Playing));
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.False);

            game.head.position = roomArea.ToWorld(roomArea.Area.max - Vector2.one * .01f, 1.65f);
            Tick(); // Still inside the old rectangle but outside its rounded corner.
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.False);
            render.Invoke(stage, new object[] { sample, sample, targetSeconds });
            Assert.That(guide.gameObject.activeSelf, Is.False);
            Tick(pause: true);
            Assert.That(game.State, Is.EqualTo(SessionState.Paused));
            game.SetRecordingTrack(Resources.Load<AudioClip>("FreemanSongs/Gekkou/Gekkou"));
            render.Invoke(stage, new object[] { sample, sample, targetSeconds });
            Assert.That(playfield.Find("Left hit point"), Is.Null);
            Assert.That(playfield.Find("Right hit point"), Is.Null);
            Tick(back: true);
            game.SetRecordingTrack(null);
            Tick();
            Assert.That(game.State, Is.EqualTo(SessionState.Ready));
            Assert.That(hall.gameObject.activeSelf, Is.True);
            Assert.That(gekkouBeacon.gameObject.activeSelf, Is.True);
            Assert.That(umiyuriBeacon.gameObject.activeSelf, Is.True);
            Assert.That(poster.gameObject.activeInHierarchy, Is.True);
            // Returning from the far corner places the player behind the poster.
            Assert.That(Vector3.Dot(game.head.position - poster.position, poster.forward), Is.Positive);
            Assert.That(group.alpha, Is.EqualTo(.5f));
            Assert.That(flash.color.a, Is.EqualTo(.5f));
            game.head.position = poster.position - poster.forward;
            Tick();
            Assert.That(group.alpha, Is.EqualTo(1));
            Assert.That(flash.color.a, Is.Zero);
        }

        static void VerifySliderRibbon(RhythmGame game, RhythmStage stage, Transform playfield)
        {
            var map = game.Map;
            var judge = game.Judge;
            int index = System.Array.FindIndex(map.Notes, note => !note.Swing.HasValue && note.Hold.Length == 2 &&
                Vector3.Distance(map.WorldPosition(note, note.Beat, judge.Reach, judge.Stride),
                    map.WorldPosition(note, note.EndBeat, judge.Reach, judge.Stride)) > judge.FlickHitRadius);
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            var hold = map.Notes[index];
            Vector3 Point(double beat) => map.WorldPosition(hold, beat, judge.Reach, judge.Stride);
            var origin = Point(hold.Beat);
            var chain = judge.Path(index).Flicks;
            var firstStep = chain.Center(1);
            Vector3 CutAfter(int hit) => (chain.Center(hit) + chain.Center(hit + 1)) * .5f - origin;
            double start = map.BeatToSeconds(hold.Beat), end = map.BeatToSeconds(hold.EndBeat);
            judge.Step(start, RhythmTests.TapAt(origin), default);
            Assert.That(chain.Consumed, Is.EqualTo(3));
            var root = playfield.Find($"Note {index} {(hold.RightHand ? "R" : "L")}");
            var bright = root.Find("Hold ribbon").GetComponent<Renderer>();
            Vector3 StartPoint() => bright is LineRenderer line ? line.GetPosition(0)
                : bright.GetComponent<MeshFilter>().sharedMesh.vertices[0];
            stage.Render(default, default, start);
            Assert.IsTrue(bright.enabled);
            Assert.That(Vector3.Distance(StartPoint(), CutAfter(0)), Is.LessThan(.005f));
            judge.Step(start + .04, new HandSample(true, firstStep, origin, .04f), default);
            judge.Step(end + .1, default, default);
            stage.Render(default, default, end + .1);
            Assert.AreEqual(NoteState.Holding, judge.States[index]);
            Assert.That(root.gameObject.activeSelf, Is.True);
            Assert.That(root.Find("Covered ribbon"), Is.Null);
            Assert.That(bright.enabled, Is.True);
            Assert.That(chain.Consumed, Is.EqualTo(4));
            Assert.That(Vector3.Distance(StartPoint(), CutAfter(1)), Is.LessThan(.005f));
            Assert.That(Vector3.Distance(root.Find("Hold cursor").localPosition, Point(hold.EndBeat) - origin), Is.LessThan(.005f));

            // Leave the last two points credited but untouched. They must remain
            // drawable even after the score event and the cursor's normal fade.
            for (int k = 2; k <= chain.Count - 3; k++)
                judge.Step(end + .1 + .1 * k / chain.Count, new HandSample(true, chain.Center(k), chain.Center(k), 0), default);
            stage.Render(default, default, end + .2);
            Assert.AreEqual(NoteState.Hit, judge.States[index]);
            Assert.IsFalse(chain.Cleared);
            Assert.IsTrue(root.gameObject.activeInHierarchy && bright.enabled);
            Assert.That(Vector3.Distance(StartPoint(), CutAfter(chain.Count - 3)), Is.LessThan(.005f));
            var tail = chain.Center(chain.Count - 1);
            judge.Step(end + .21, default, new HandSample(true, tail, tail, .01f));
            stage.Render(default, default, end + .21);
            Assert.IsTrue(chain.Cleared);
            Assert.IsFalse(root.gameObject.activeInHierarchy && bright.enabled);
        }

        static void VerifySettingsView(Camera camera, RectTransform panel, RectTransform poster)
        {
            var head = camera.transform;
            var center = head.position;
            float previousFov = camera.fieldOfView, previousAspect = camera.aspect;
            camera.fieldOfView = 104;
            camera.aspect = 1;
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            foreach (float offset in new[] { -.032f, .032f })
            {
                head.position = center + head.right * offset;
                Assert.That(Mathf.Abs(Vector3.Dot(panel.forward, poster.forward)), Is.LessThan(.001f));
                foreach (var corner in corners)
                {
                    var screen = camera.WorldToViewportPoint(corner);
                    Assert.That(screen.x, Is.InRange(0f, 1f));
                    Assert.That(screen.y, Is.InRange(0f, 1f));
                }
            }
            head.position = center;
            camera.fieldOfView = previousFov;
            camera.aspect = previousAspect;
        }
    }
}
