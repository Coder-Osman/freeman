using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed partial class RhythmRoom : IDisposable
    {
        // Step and reach are stored as independent 5 cm increments.
        const int DefaultStep = 8, DefaultReach = 14, MinStep = 0, MinReach = 8, MaxStep = 24;
        const int DefaultNoteRadiusMillimetres = 65, MinNoteRadiusMillimetres = 30, MaxNoteRadiusMillimetres = 130;
        const int NoteRadiusIncrementMillimetres = 5;
        const string StepPreference = "Freeman.Room.StepCentimetres";
        const string ReachPreference = "Freeman.Room.ReachCentimetres";
        const string NoteRadiusPreference = "Freeman.Room.NoteRadiusMillimetres";
        const string NoteHeightPreference = "Freeman.Room.NoteHeightOffsetCentimetres";
        const int DefaultNoteHeightOffset = -15, MaxNoteHeightOffset = 50, NoteHeightIncrement = 5;
        const string VibrationPreference = "Freeman.Room.VibrationPercent";
        const float SongStartSpacing = 2 * RhythmRoomArea.StartRadius + .2f;
        const float PosterExitSeconds = 2.2f;
        const double PreviewGapSeconds = 2;
        const string RealityBackgroundPreference = "Freeman.Room.RealityBackground";
        internal const string SunsetPreference = "Freeman.Room.Sunset";
        const string RealityWeightPreference = "Freeman.Room.RealityWeightPercent";
        const int WeightStep = 5;
        internal const string ApproachPreferencePrefix = "Freeman.Room.ApproachMilliseconds.";
        internal const int MinApproachMs = 100, MaxApproachMs = 2000;
        const int ApproachIncrementMs = 10;
        const string PredictionPreference = "Freeman.Room.TapPredictionCentiseconds";
        const string FlickThicknessPreference = "Freeman.Room.FlickThicknessCentimetres";
        const string HoldJudgementPreference = "Freeman.Room.HoldThicknessCentimetres";
        const string FlickAnglePreference = "Freeman.Room.FlickDirectionToleranceDegrees";
        const int MaxPredictionCentiseconds = 50;
        const int DefaultFlickThicknessCentimetres = (int)(RhythmJudge.DefaultFlickHitRadius * 100f);
        const int MinFlickThicknessCentimetres = 5, MaxFlickThicknessCentimetres = 50;
        const int DefaultHoldJudgementCentimetres = (int)(RhythmJudge.DefaultHoldJudgementRadius * 100f);
        const int MinHoldJudgementCentimetres = 5, MaxHoldJudgementCentimetres = 50;
        const int DefaultFlickAngleDegrees = 60, MinFlickAngleDegrees = 15, MaxFlickAngleDegrees = 90;
        static readonly Color Accent = new Color(.46f, .95f, .81f);
        static readonly Color Amber = new Color(1, .78f, .38f);
        static readonly Vector3 PanelPosition = new Vector3(0, RhythmStage.DialogHeightOffset, 1.45f);

        sealed class Chart
        {
            public readonly string Key, Level;
            public readonly Beatmap Map;
            public Chart(string key, string level, Beatmap map) { Key = key; Level = level; Map = map; }
        }

        sealed class PosterDifficulty
        {
            public readonly string Name;
            public readonly string Rating;
            public readonly int Rank;
            public readonly int ChartIndex;
            public Image Background;
            public Text Label;
            public Outline Selection;
            public Image SelectedMark;
            public bool Supported => ChartIndex >= 0;

            public PosterDifficulty(string name, string rating, int rank, int chartIndex)
            {
                Name = name;
                Rating = rating;
                Rank = rank;
                ChartIndex = chartIndex;
            }
        }

        sealed class Song
        {
            public readonly string Key, Id, Artist;
            public readonly Chapter Chapter;
            public readonly bool IsTutorial;
            public string Title => IsTutorial ? "新手教程" : Current.Map.Title;
            public readonly AudioClip Music;
            public readonly Texture2D Cover;
            public readonly Chart[] Charts;
            public readonly PosterDifficulty[] PosterDifficulties;
            public Vector2 Anchor;
            public Vector2 PreferredAnchor;
            public Vector3 Landing;
            public (Vector2 Min, Vector2 Max) AnchorBounds;
            public Text Label, Actions;
            public Image[] Border;
            public GameObject ActionBand;
            public RectTransform Poster;
            public AutoPlayMenu AutoMenu;
            public GameObject FocusFrame;
            public Image Flash;
            public CanvasGroup PosterGroup;
            bool showingBack;
            public Graphic[] PosterSurface;

            public void ShowBack(bool behind)
            {
                if (showingBack == behind) return;
                showingBack = behind;
                PosterGroup.alpha = behind ? .5f : 1;
                // The base and the white wash each cover the poster once. With
                // the group at 50%, (1 - 1/3) * (1 - 1/4) transmits exactly half.
                foreach (var part in PosterSurface)
                {
                    var color = part.color;
                    color.a = behind ? 2f / 3 : 1;
                    part.color = color;
                }
                Flash.color = behind ? new Color(1, 1, 1, .5f) : Color.clear;
            }
            public Rect Footprint;
            public Action<bool> ShowDifficulties;
            public RhythmPositionBeacon Beacon;
            public int Selected;
            public bool Fits;
            public Chart Current => Charts[Selected];
            // The song ID is stable across translated titles and difficulty changes.
            public readonly string ApproachKey;
            public int ApproachMs(Chart chart) => PlayerPrefs.HasKey(ApproachKey)
                ? Mathf.Clamp(PlayerPrefs.GetInt(ApproachKey), MinApproachMs, MaxApproachMs)
                : (int)Math.Round(chart.Map.ApproachSeconds * 1000);
            public double ApproachSeconds(Chart chart) => ApproachMs(chart) / 1000d;
            public readonly Quaternion Facing;
            public readonly bool TurnStage;

            public Song(RhythmTutorial lesson)
            {
                Chapter = Chapter.Official;
                IsTutorial = true;
                Id = "Tutorial";
                ApproachKey = ApproachPreferencePrefix + Id;
                Key = "TUTORIAL";
                Artist = RhythmTutorial.Song;
                Cover = Load<Texture2D>("FreemanSongs/Tutorial/Cover");
                Music = lesson.Music;
                Charts = new[] { new Chart("tutorial", "4", lesson.Map) };
                PosterDifficulties = new[] { new PosterDifficulty("入门", "4", 0, 0) };
                Facing = Quaternion.Euler(0, -90, 0) * lesson.Facing;
            }

            public Song(Chapter chapter, string id, string key, params (string file, string level)[] charts)
            {
                Chapter = chapter;
                Id = id;
                ApproachKey = ApproachPreferencePrefix + id;
                Key = key;
                string path = $"FreemanSongs/{id}/";
                var metadata = Load<TextAsset>(path + "index");
                Music = Load<AudioClip>(path + id);
                if (Music.loadState == AudioDataLoadState.Unloaded) Music.LoadAudioData();
                Cover = Load<Texture2D>(path + "Cover");
                Charts = new Chart[charts.Length];
                for (int index = 0; index < charts.Length; index++)
                {
                    var map = Beatmap.Parse(metadata.text, Load<TextAsset>(path + charts[index].file).text);
                    if (map.BeatToSeconds(map.EndBeat) >= Music.length)
                        throw new InvalidOperationException($"{id}/{charts[index].file} extends past audio.");
                    Charts[index] = new Chart(charts[index].file, charts[index].level, map);
                }
                // Keep the front of the poster visible from the chapter cylinders. A chart
                // facing the other wall turns as a whole with its poster and starting pose.
                var first = Charts[0].Map;
                float heading = (float)first.TrailAt(first.StartBeat).Heading;
                TurnStage = Mathf.Cos(heading * Mathf.Deg2Rad) < 0;
                Facing = Quaternion.Euler(0, heading + (TurnStage ? 180 : 0), 0);
                var songInfo = JObject.Parse(metadata.text);
                Artist = (string)songInfo["artist"] ?? "";
                var sourceDifficulties = songInfo["diffs"] as JArray;
                var posterDifficulties = new List<PosterDifficulty>();
                if (sourceDifficulties != null)
                {
                    foreach (var token in sourceDifficulties)
                    {
                        if (token is not JObject difficulty) continue;
                        string difficultyId = (string)difficulty["id"] ?? "";
                        int chartIndex = Array.FindIndex(charts, chart => chart.file == difficultyId);
                        string name = (string)difficulty["name"];
                        if (string.IsNullOrWhiteSpace(name)) name = difficultyId.ToUpperInvariant();
                        if (chartIndex >= 0) Charts[chartIndex].Map.DifficultyName = name;
                        posterDifficulties.Add(new PosterDifficulty(name, DifficultyRating(difficulty["diff"]),
                            (int?)difficulty["rank"] ?? -1, chartIndex));
                    }
                }
                for (int index = 0; index < charts.Length; index++)
                {
                    bool listed = false;
                    foreach (var difficulty in posterDifficulties)
                        if (difficulty.ChartIndex == index) { listed = true; break; }
                    if (!listed) posterDifficulties.Add(new PosterDifficulty(
                        charts[index].file.ToUpperInvariant(), charts[index].level, -1, index));
                }
                PosterDifficulties = posterDifficulties.ToArray();
            }

            static T Load<T>(string path) where T : Object => Resources.Load<T>(path) is T asset
                ? asset : throw new InvalidOperationException("Missing song asset: " + path);
        }

        readonly RhythmGame game;
        readonly XROrigin origin;
        readonly Song[] songs;
        readonly GameObject presentation;
        readonly AudioSource previewAudio;
        double nextPreviewDspTime;
        bool applicationPaused;
        readonly RectTransform panel;
        readonly RoomBoundaryGuide boundaryGuide;
        readonly Transform entry;
        readonly SpaceGrid grid;
        readonly StartMenu home;
        readonly RectTransform startPanel;
        bool atHome = true, anchored, headTracked;
        internal bool MenuVisible => atHome;
        bool boundaryConfirmed;
        readonly Image backdrop;
        readonly Func<bool, bool> setPassthrough;
        readonly Text title, body, controls;
        readonly LineRenderer outline;
        readonly CalibrationShell shell;
        readonly CalibrationDiagram diagram;
        readonly Vector3[] measuredCorners = new Vector3[2];
        bool rejected;
        (int Step, int Cm, RhythmRoomArea.Check Check) lastReading;
        string measurement, dimensions;
        readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        XRInputSubsystem tracking;
        GameObject posters;
        RhythmRoomArea area;
        // Session-only. Tracking-space coordinates must never survive a recenter.
        RhythmRoomArea? confirmedArea;
        int corners, stepValue = Mathf.Clamp(PlayerPrefs.GetInt(StepPreference, DefaultStep), MinStep, MaxStep);
        int reachStep = Mathf.Clamp(PlayerPrefs.GetInt(ReachPreference, DefaultReach), MinReach, MaxStep), row;
        int noteRadiusMillimetres = Mathf.Clamp(PlayerPrefs.GetInt(NoteRadiusPreference, DefaultNoteRadiusMillimetres),
            MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres);
        int flickThicknessCentimetres = Mathf.Clamp(PlayerPrefs.GetInt(FlickThicknessPreference, DefaultFlickThicknessCentimetres),
            MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres);
        int holdJudgementCentimetres = Mathf.Clamp(PlayerPrefs.GetInt(HoldJudgementPreference, DefaultHoldJudgementCentimetres),
            MinHoldJudgementCentimetres, MaxHoldJudgementCentimetres);
        int flickAngleDegrees = Mathf.Clamp(PlayerPrefs.GetInt(FlickAnglePreference, DefaultFlickAngleDegrees),
            MinFlickAngleDegrees, MaxFlickAngleDegrees);
        readonly Camera eyeCamera;
        readonly SunsetSky sky;
        bool sunset = PlayerPrefs.GetInt(SunsetPreference, 1) != 0;
        readonly Color originalClear;
        int realityWeight = Mathf.Clamp(Mathf.RoundToInt(PlayerPrefs.GetInt(RealityWeightPreference,
            PlayerPrefs.GetInt(RealityBackgroundPreference, 0) == 0 ? 0 : 100) / (float)WeightStep) * WeightStep, 0, 100);
        bool realityBackgroundAvailable = true;
        // A temporary override, independent of the saved passthrough slider.
        internal const float CalibrationFadeSeconds = .45f;
        float calibrationFade;
        NoteEdgeGuide viewGuide;
        internal int? ViewCalibrationDegrees { get; private set; }
        bool Calibrating => !atHome && !locked && !WorkshopActive && !ViewCalibrationDegrees.HasValue;
        enum Setting { Step, Reach, Radius, Speed, Height, Vibration, Ray, Background, Brightness, Prediction, Thickness, HoldJudgement, Angle }
        static readonly Setting[] Rows = (Setting[])Enum.GetValues(typeof(Setting));
        bool editing;
        RhythmSettingsPreview preview;
        bool locked, originChanged, stickReleased = true;
        float eyeHeight;
        Song focused;
        Song centeredSong;
        Song playingSong;
        float posterExitTime;
        bool pendingLayout;
        Song settingsSong;
        RhythmWorkshop workshop;
        bool workshopTesting;
        internal bool WorkshopActive => workshop != null;
        string notice;
        bool settingsDirty = true;

        public RhythmRoom(RhythmGame game, Func<bool, bool> setPassthrough = null)
        {
            this.game = game;
            this.setPassthrough = setPassthrough ?? Passthrough;
            game.hitFeedbackSettings.masterStrength = Mathf.Clamp(PlayerPrefs.GetInt(VibrationPreference,
                Mathf.RoundToInt(game.hitFeedbackSettings.masterStrength * 100)), 0, 200) / 100f;
            eyeCamera = game.head.GetComponent<Camera>();
            if (eyeCamera)
            {
                originalClear = eyeCamera.backgroundColor;
                sky = new SunsetSky(eyeCamera);
            }
            origin = game.head.GetComponentInParent<XROrigin>();
            songs = new[] {
                new Song(Chapter.Official, "Gekkou", "GEKKOU", ("freedom", "13+")),
                new Song(Chapter.Official, "UmiyuriKaiteitan", "UMIYURI KAITEITAN", ("constraint", "6"), ("freedom", "13")),
                new Song(Chapter.Official, "Meinichi", "MEINICHI", ("liberity", "14")),
                new Song(tutorial),
                new Song(Chapter.Test, "WarningWarningWarning", "WARNING WARNING WARNING", ("ver4", "VER4")),
                new Song(Chapter.Test, "Mousou", "MOUSOU", ("freedom", "FREEDOM"))
            };
            presentation = new GameObject("Freeman Room (Runtime)");
            presentation.transform.SetParent(game.transform, false);
            previewAudio = presentation.AddComponent<AudioSource>();
            previewAudio.playOnAwake = false;
            previewAudio.loop = false;
            previewAudio.spatialBlend = 0;
            previewAudio.volume = .45f;
            outline = MakeLine("Measured perimeter", presentation.transform, .026f, CalibrationShell.Blue);
            RhythmNoteVisuals.SetOpacity(outline, CalibrationShell.Blue, 1, new MaterialPropertyBlock());
            outline.numCornerVertices = 3;
            shell = new CalibrationShell(presentation.transform);
            panel = Canvas("Room instructions", game.head, 860, 420);
            panel.localPosition = PanelPosition;
            panel.localScale = Vector3.one * .0014f;
            var background = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(panel, false);
            backdrop = background.GetComponent<Image>();
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            backdrop.rectTransform.sizeDelta = Vector2.zero;
            title = RhythmStage.MakeText("Heading", panel, new Vector2(0, 176), 34, Accent);
            body = RhythmStage.MakeText("Status", panel, new Vector2(0, 6), 28, Color.white);
            controls = RhythmStage.MakeText("Actions", panel, new Vector2(0, -175), 24, Amber);
            var roomFont = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            title.font = body.font = controls.font = roomFont;
            var demo = new GameObject("Calibration diagram", typeof(RectTransform)).GetComponent<RectTransform>();
            demo.SetParent(panel, false);
            demo.anchoredPosition = new Vector2(-315, 0);
            demo.sizeDelta = new Vector2(290, 244);
            diagram = new CalibrationDiagram(demo, roomFont);
            var guide = Canvas("Boundary guide", game.head, 916, 436);
            guide.localPosition = PanelPosition;
            guide.localScale = Vector3.one * .00126f;
            boundaryGuide = new RoomBoundaryGuide(guide, roomFont, game.RoomPreview);
            entry = new GameObject("Entry space").transform;
            entry.SetParent(presentation.transform, false);
            entry.gameObject.SetActive(false);
            grid = new SpaceGrid(entry, false);
            grid.Place(new Rect(-3, -3, 6, 6));
            startPanel = MenuCanvas("Start menu", 860, 620);
            home = new StartMenu(startPanel, roomFont, game.neutralMaterial);
            ResetCalibration();
        }

        RectTransform MenuCanvas(string name, int width, int height)
        {
            var canvas = Canvas(name, entry, width, height);
            canvas.localScale = Vector3.one * .00155f;
            return canvas;
        }

        void AnchorEntry(float floor)
        {
            var head = game.head;
            var yaw = Quaternion.Euler(0, head.eulerAngles.y, 0);
            entry.SetPositionAndRotation(new Vector3(head.position.x, floor, head.position.z), yaw);
            sky?.SetHeading(head.eulerAngles.y);
            startPanel.localPosition = new Vector3(0, head.position.y - floor - .14f, 1.65f);
            anchored = true;
        }

        static float Metres(int step) => step * .05f;

        bool ReadTracking(out float floor)
        {
            floor = origin == null ? game.transform.position.y : origin.transform.position.y;
            if (game.RoomPreview) { headTracked = true; return true; }
            if (tracking == null || !tracking.running)
            {
                if (tracking != null)
                { tracking.trackingOriginUpdated -= OnOriginChanged; originChanged = true; }
                SubsystemManager.GetSubsystems(subsystems);
                tracking = subsystems.Find(subsystem => subsystem.running);
                if (tracking != null) tracking.trackingOriginUpdated += OnOriginChanged;
            }
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            headTracked = device.TryGetFeatureValue(CommonUsages.isTracked, out bool valid) && valid &&
                device.TryGetFeatureValue(CommonUsages.trackingState, out var state) &&
                (state & (InputTrackingState.Position | InputTrackingState.Rotation)) == (InputTrackingState.Position | InputTrackingState.Rotation);
            return headTracked && origin != null && tracking != null && tracking.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor;
        }

        void OnOriginChanged(XRInputSubsystem subsystem) => originChanged = true;

        bool Passthrough(bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!ByteDance.PICO.OpenXR.PassthroughFeature.isExtensionEnable) return false;
            // The native capability query logs every call. Only query it on the way in.
            if (ByteDance.PICO.OpenXR.PassthroughFeature.EnableVideoSeeThrough == enabled) return true;
            if (enabled && !ByteDance.PICO.OpenXR.PassthroughFeature.IsPassthroughSupported()) return false;
            ByteDance.PICO.OpenXR.PassthroughFeature.EnableVideoSeeThrough = enabled;
            Debug.Log($"[Freeman] OpenXR passthrough requested: {enabled}");
            if (enabled && game.head && game.head.TryGetComponent<Camera>(out var camera))
                Debug.Log($"[Freeman] XR background: pipeline={UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.name} " +
                    $"cameraHDR={camera.allowHDR} clear={camera.clearFlags} alpha={camera.backgroundColor.a} preserveAlpha={Graphics.preserveFramebufferAlpha}");
            return ByteDance.PICO.OpenXR.PassthroughFeature.EnableVideoSeeThrough == enabled;
#else
            return true;
#endif
        }

        // Driven once per frame, even when a shortcut returns to a menu, a song starts,
        // or the editor opens before the previous transition has finished.
        internal void AdvanceBackground(float elapsed)
        {
            float target = Calibrating ? 1 : 0;
            // The OpenXR session may still be starting on the first menu frame.
            if (applicationPaused || (calibrationFade == target && realityBackgroundAvailable)) return;
            calibrationFade = Mathf.MoveTowards(calibrationFade, target, elapsed / CalibrationFadeSeconds);
            ApplyBackground();
        }

        void ApplyBackground()
        {
            if (applicationPaused) return;
            // Start the underlay before fading out. Keep it alive until the last
            // translucent frame, even when the user's normal weight is zero.
            bool request = Calibrating || calibrationFade > 0 || realityWeight > 0;
            bool accepted = setPassthrough(request);
            bool available = !request || accepted;
            float opacity = (1 - realityWeight / 100f) * Mathf.SmoothStep(1, 0, calibrationFade);
            if (!available) opacity = 1;
            var clear = new Color(0, 0, 0, opacity);
            if (eyeCamera && eyeCamera.backgroundColor != clear) eyeCamera.backgroundColor = clear;
            sky?.SetOpacity(sunset && available ? opacity : 0);
            if (atHome) grid.SetBackground(sunset && available, 1 - opacity);
            if (realityBackgroundAvailable != available) settingsDirty = true;
            realityBackgroundAvailable = available;
            if (!available && !Calibrating) notice = "透视不可用，已切换到黑色网格";
        }

        public bool Update(bool confirm, bool back, bool pause, Vector2 stick) =>
            UpdateWithRays(confirm, back, pause, stick, default, default);

        internal bool UpdateWithRays(bool confirm, bool back, bool pause, Vector2 stick, MenuRay left, MenuRay right)
        {
            bool tracked = ReadTracking(out float floor);
            if (originChanged)
            {
                confirmedArea = null;
                anchored = false;
                if (!atHome)
                {
                    if (game.Map != null) game.LeaveRoomChart();
                    ResetCalibration();
                    return false;
                }
                originChanged = false;
            }
            if (atHome)
            {
                if (applicationPaused) return false;
                if (!anchored)
                {
                    if (!headTracked)
                    {
                        entry.gameObject.SetActive(false);
                        Show(true, "FREEMAN", "正在等待头显追踪", "");
                        return false;
                    }
                    AnchorEntry(floor);
                }
                panel.gameObject.SetActive(false);
                entry.gameObject.SetActive(true);
                home.Show();
                if (tracked && confirmedArea.HasValue && Mathf.Abs(confirmedArea.Value.Origin.y - floor) >= .01f)
                    confirmedArea = null;
                home.SetTracking(tracked, confirmedArea.HasValue);
                int choice = home.Read(ReadStick(stick), confirm, left, right);
                switch (choice)
                {
                    case StartMenu.Start:
                        if (confirmedArea.HasValue && !tracked) return false;
                        break;
                    case StartMenu.Workshop: OpenWorkshop(); return false;
                    default: return false;
                }
                HideHome();
                if (confirmedArea.HasValue)
                {
                    area = confirmedArea.Value;
                    corners = 3;
                    boundaryConfirmed = true;
                    EnterLobby();
                    return false;
                }
                ResetCalibration();
                confirm = back = false;
            }
            if (TutorialActive && (game.State == SessionState.Ready || game.State == SessionState.Finished))
                return UpdateTutorialMenu(confirm, back, tracked);
            if (game.AutoPlaying)
            {
                if (applicationPaused) return true;
                if (back)
                {
                    game.LeaveRoomChart();
                    RestorePosters();
                    outline.enabled = false;
                    ApplyBackground();
                    return false;
                }
                bool inside = tracked && area.ContainsLocal(area.ToRoom(game.head.position));
                if (game.State == SessionState.Finished)
                {
                    if (confirm && inside) game.ScheduleSong();
                }
                else if (game.State == SessionState.Playing ? !inside || pause : inside && pause)
                    game.TogglePause();
                outline.enabled = game.State == SessionState.Paused && tracked;
                return true;
            }
            if (game.State == SessionState.Finished)
            {
                if (back)
                {
                    game.LeaveRoomChart();
                    RestorePosters();
                    return false;
                }
                if (confirm && tracked && playingSong != null && area.CanPreview(game.head.position, playingSong.Anchor))
                {
                    HideBeacons();
                    game.ScheduleSong();
                    return true;
                }
                if (playingSong != null)
                {
                    playingSong.Beacon.SetFloorPosition(area.ToWorld(playingSong.Anchor, .012f));
                    playingSong.Beacon.SetVisible(tracked);
                }
                return false;
            }
            ApplyBackground();
            if (game.State == SessionState.Playing || game.State == SessionState.Paused)
            {
                StopPreview();
                bool inside = tracked && area.ContainsLocal(area.ToRoom(game.head.position));
                if (game.State == SessionState.Playing && (!inside || pause)) game.TogglePause();
                else if (game.State == SessionState.Paused)
                {
                    if (back)
                    {
                        if (game.TutorialPlaying) LeaveTutorial();
                        else { game.LeaveRoomChart(); RestorePosters(); }
                        return false;
                    }
                    if (inside && pause) game.TogglePause();
                }
                bool stopped = game.State == SessionState.Paused;
                if (!game.TutorialPlaying && !stopped) UpdatePosterExit(Time.unscaledDeltaTime);
                else posters.SetActive(false);
                Show(stopped, "已暂停", !tracked ? "正在等待位置追踪" : inside ? game.DisplayTitle : "请返回已校准的区域",
                    "X 恢复    B 返回大厅");
                outline.enabled = stopped && tracked;
                return true;
            }

            if (ViewCalibrationDegrees.HasValue)
            {
                if (back && !applicationPaused)
                {
                    ViewCalibrationDegrees = null;
                    SetCalibrationLayout(true);
                    ApplyBackground();
                    Measure(false, floor, tracked);
                }
                else AdjustView(confirm, tracked, stick);
                return false;
            }
            if (!locked && !applicationPaused && back)
            {
                if (!boundaryConfirmed) { ReturnHome(); return false; }
                if (corners == 0) ResetCalibration();
                else
                {
                    corners--;
                    rejected = false;
                    notice = null;
                    area = default;
                }
            }
            if (!locked && !boundaryConfirmed)
            {
                // Acknowledgement is local to this calibration. Returning from HOME is not proof
                // of a usable system boundary. Show the prompt before accepting a fresh press.
                string waiting = applicationPaused ? "校准已暂停" :
                    !realityBackgroundAvailable ? "透视暂不可用，请停在原地等待重试" :
                    !tracked ? "请停在原地，等待地面和头显追踪" :
                    calibrationFade < 1 && realityWeight < 100 ? "正在开启现实透视" : null;
                if (waiting != null || !boundaryGuide.CanConfirm || !confirm || back)
                {
                    boundaryGuide.Show(waiting);
                    return false;
                }
                boundaryGuide.Hide();
                boundaryConfirmed = true;
                confirm = false; // Only a separate press can mark the first corner.
            }
            if (!locked)
            {
                Measure(confirm && !back, floor, tracked, stick);
                return false;
            }
            if (!tracked || applicationPaused)
            {
                lobby.SetActive(false);
                centeredSong = focused = null;
                StopPreview();
                CloseSettings();
                if (posters) posters.SetActive(false);
                outline.enabled = false;
                HideBeacons();
                Show(true, "场地校准", "请停在原地，正在等待地面和头显追踪", "");
                return false;
            }
            return Browse(confirm, back, pause, stick, left, right);
        }

        void HideHome()
        {
            atHome = false;
            home.Hide();
            stickReleased = false;
            entry.gameObject.SetActive(false);
        }

        void ReturnHome()
        {
            if (locked)
            {
                // Present the menu on the very frame that hides the lobby.
                anchored = false;
                if (headTracked && lobby.activeSelf && !originChanged)
                {
                    AnchorEntry(area.Origin.y);
                    home.SetTracking(true, confirmedArea.HasValue);
                }
            }
            atHome = true;
            stickReleased = false;
            if (originChanged) anchored = false;
            ResetCalibration();
            entry.gameObject.SetActive(anchored);
            home.Show();
        }

        internal bool ModeShortcut()
        {
            if (TutorialActive)
            {
                if (!applicationPaused) LeaveTutorial();
                return true;
            }
            if (applicationPaused || (!Calibrating && !ViewCalibrationDegrees.HasValue)) return false;
            ReturnHome();
            return true;
        }

        internal bool OpenWorkshop()
        {
            if (!atHome || !anchored || applicationPaused || game.State != SessionState.Ready || !ReadTracking(out float floor) || originChanged)
                return false;
            HideHome();
            var field = RhythmRoomArea.FreeWorkshop(game.head.position, game.head.eulerAngles.y, floor);
            workshop = new RhythmWorkshop(game, field, StartWorkshopTest, initialRadius: Metres(reachStep),
                musicTitle: ImportedMusicTitle, timing: title =>
                    Array.Find(songs, song => song.Title == title)?.Current.Map);
            ApplyBackground();
            return true;
        }

        internal string ImportedMusicTitle(string stem)
        {
            foreach (var song in songs)
                if (string.Equals(stem, song.Id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stem, song.Key, StringComparison.OrdinalIgnoreCase)) return song.Title;
            return stem;
        }

        bool StartWorkshopTest(Beatmap map, AudioClip clip)
        {
            if (!game.StartRoomChart(map, clip, map.Title, 0, map.Sphere.Radius, workshop.Area, Vector2.zero, .05f)) return false;
            workshopTesting = true;
            panel.gameObject.SetActive(false);
            return true;
        }

        internal bool UpdateWorkshop(WorkshopHandInput left, WorkshopHandInput right, bool playPause, bool togglePanel,
            Vector2 stick, bool replay, bool back, bool recallPanel = false, bool followHeld = false, Vector2 direction = default)
        {
            bool tracked = ReadTracking(out float floor);
            if (originChanged)
            {
                CloseWorkshop();
                ReturnHome();
                return false;
            }

            if (workshopTesting)
            {
                if (back)
                {
                    game.LeaveRoomChart();
                    workshopTesting = false;
                    workshop.SetVisible(true);
                    panel.gameObject.SetActive(false);
                    return false;
                }
                if (game.State == SessionState.Playing && (!tracked || playPause)) game.TogglePause();
                else if (tracked && playPause && game.State == SessionState.Paused) game.TogglePause();
                else if (tracked && replay && game.State == SessionState.Finished) game.ScheduleSong();
                Show(game.State == SessionState.Paused, "试玩已暂停",
                    tracked ? "X 继续试玩" : "正在等待位置追踪", "B 返回工坊");
                return true;
            }
            workshop.Update(left, right, tracked, playPause, togglePanel, stick, recallPanel, back, followHeld, direction, replay);
            if (workshop.ExitRequested)
            {
                CloseWorkshop();
                // The editor allows walking arbitrarily far from the original menu.
                if (tracked) AnchorEntry(floor);
                else anchored = false;
                ReturnHome();
            }
            return false;
        }

        void CloseWorkshop()
        {
            if (workshopTesting) game.LeaveRoomChart();
            workshopTesting = false;
            workshop?.Dispose();
            workshop = null;
        }

        void DisplaySettings(Song song)
        {
            CloseSettings();
            if (song == null) return;
            settingsSong = song;
            song.AutoMenu.Rect.gameObject.SetActive(true);
            RefreshPreview(song);
        }

        void RefreshPreview(Song song)
        {
            preview?.Dispose();
            rankBoard.Reset(this);
            settingsDirty = true;
            var pose = new Pose(area.NoteOrigin(song.Anchor, eyeHeight), song.Poster.rotation);
            preview = new RhythmSettingsPreview(game, presentation.transform, pose,
                song.Current.Map, NoteRadius, area.Origin.y);
            ConfigurePreview();
        }

        void ConfigurePreview()
        {
            preview.Configure(Metres(reachStep), NoteRadius, NoteHeightOffset, settingsSong.ApproachSeconds(settingsSong.Current));
            settingsSong.Beacon.CenterShaftAt(preview.Root.position.y + NoteHeightOffset);
        }

        void CloseSettings()
        {
            CloseChapterPreview();
            preview?.Dispose();
            preview = null;
            focus = BoardFocus.None;
            editing = globalSettings = false;
            if (lobby)
            {
                settingsBoard.Hide();
                rankBoard.Hide();
            }
            settingsSong?.AutoMenu?.Hide();
            settingsSong = null;
            settingsDirty = true;
        }

        internal static float NoteRadius => Mathf.Clamp(PlayerPrefs.GetInt(NoteRadiusPreference, DefaultNoteRadiusMillimetres),
            MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres) / 1000f;

        static int NoteHeightOffsetCentimetres => Mathf.Clamp(PlayerPrefs.GetInt(NoteHeightPreference, DefaultNoteHeightOffset), -MaxNoteHeightOffset, MaxNoteHeightOffset);

        internal static float NoteHeightOffset => NoteHeightOffsetCentimetres / 100f;

        internal static float FlickHitRadius => Mathf.Clamp(PlayerPrefs.GetInt(FlickThicknessPreference, DefaultFlickThicknessCentimetres),
            MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres) / 100f;

        internal static float HoldJudgementRadius => Mathf.Clamp(PlayerPrefs.GetInt(HoldJudgementPreference, DefaultHoldJudgementCentimetres),
            MinHoldJudgementCentimetres, MaxHoldJudgementCentimetres) / 100f;

        internal static float FlickDirectionToleranceDegrees => Mathf.Clamp(PlayerPrefs.GetInt(FlickAnglePreference, DefaultFlickAngleDegrees),
            MinFlickAngleDegrees, MaxFlickAngleDegrees);

        internal static float TapPredictionSeconds(float sceneDefault) => PlayerPrefs.HasKey(PredictionPreference)
            ? Mathf.Clamp(PlayerPrefs.GetInt(PredictionPreference), 0, MaxPredictionCentiseconds) / 100f : sceneDefault;

        string SpeedSettingText()
        {
            var chart = settingsSong.Current;
            double lead = settingsSong.ApproachSeconds(chart);
            return $"原谱 {chart.Map.ApproachSeconds * 1000:0} 毫秒    指引 {GuideMarkers.LeadSeconds(lead):0.00#} 秒";
        }

        (string Label, string Value) SettingText(Setting setting) => setting switch
        {
            Setting.Step => ("步长", $"{Metres(stepValue):0.00} 米/格"),
            Setting.Reach => ("伸手距离", $"{Metres(reachStep):0.00} 米"),
            Setting.Radius => ("音符半径", $"{noteRadiusMillimetres / 10f:0.0} 厘米"),
            Setting.Speed => ("流速", $"提前 {settingsSong.ApproachMs(settingsSong.Current)} 毫秒"),
            Setting.Vibration => ("振动强度", $"{Mathf.RoundToInt(game.hitFeedbackSettings.masterStrength * 100)}%"),
            Setting.Height => ("音符高度", $"{NoteHeightOffsetCentimetres:+0;-0;0} 厘米"),
            Setting.Ray => ("点击预测射线", game.showTapPredictionRay ? "开启" : "关闭"),
            Setting.Background => ("背景", !realityBackgroundAvailable ? "透视不可用" :
                realityWeight == 0 ? (sunset ? "霓虹落日" : "黑色网格") : realityWeight == 100 ? "现实透视" :
                sunset ? "落日＋透视" : "网格＋透视"),
            Setting.Brightness => ("透视权重", $"{realityWeight}%"),
            Setting.Prediction => ("点击预测时长", $"{TapPredictionSeconds(game.tapPredictionSeconds):0.00} 秒"),
            Setting.Thickness => ("长条滑击半径", $"{flickThicknessCentimetres} 厘米"),
            Setting.HoldJudgement => ("原地长按厚度", $"{holdJudgementCentimetres} 厘米"),
            Setting.Angle => ("滑击方向容差", $"{flickAngleDegrees}°"),
            _ => throw new ArgumentOutOfRangeException(nameof(setting))
        };

        Vector2Int ReadStick(Vector2 stick)
        {
            if (stick.sqrMagnitude < .16f) stickReleased = true;
            if (!stickReleased || stick.sqrMagnitude < .49f) return Vector2Int.zero;
            stickReleased = false;
            return Mathf.Abs(stick.y) > Mathf.Abs(stick.x) ? new Vector2Int(0, Math.Sign(stick.y))
                : new Vector2Int(Math.Sign(stick.x), 0);
        }

        static int ChangePreference(string key, int current, int delta, int min, int max)
        {
            int next = Mathf.Clamp(current + delta, min, max);
            if (next != current)
            {
                PlayerPrefs.SetInt(key, next);
                PlayerPrefs.Save();
            }
            return next;
        }

        void Adjust(Vector2Int direction)
        {
            if (direction == Vector2Int.zero) return;
            settingsDirty = true;
            notice = null;
            if (direction.y != 0)
            {
                row = Mathf.Clamp(row - direction.y, 0, Rows.Length - 1);
                if (globalSettings && Rows[row] == Setting.Speed) row -= direction.y;
                return;
            }
            int delta = direction.x;
            switch (Rows[row])
            {
                case Setting.Step:
                    stepValue = ChangePreference(StepPreference, stepValue, delta, MinStep, MaxStep);
                    UpdateSongPositions();
                    break;
                case Setting.Reach:
                    reachStep = ChangePreference(ReachPreference, reachStep, delta, MinReach, MaxStep);
                    UpdateSongPositions();
                    break;
                case Setting.Radius:
                    noteRadiusMillimetres = ChangePreference(NoteRadiusPreference, noteRadiusMillimetres,
                        delta * NoteRadiusIncrementMillimetres, MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres);
                    break;
                case Setting.Speed when settingsSong != null:
                    ChangePreference(settingsSong.ApproachKey, settingsSong.ApproachMs(settingsSong.Current),
                        delta * ApproachIncrementMs, MinApproachMs, MaxApproachMs);
                    break;
                case Setting.Height:
                    ChangePreference(NoteHeightPreference, NoteHeightOffsetCentimetres, delta * NoteHeightIncrement,
                        -MaxNoteHeightOffset, MaxNoteHeightOffset);
                    break;
                case Setting.Ray:
                    game.showTapPredictionRay = !game.showTapPredictionRay;
                    break;
                case Setting.Vibration:
                    game.hitFeedbackSettings.masterStrength = ChangePreference(VibrationPreference,
                        Mathf.RoundToInt(game.hitFeedbackSettings.masterStrength * 100), delta * 10, 0, 200) / 100f;
                    break;
                case Setting.Background:
                case Setting.Brightness:
                    int weight;
                    if (Rows[row] == Setting.Background)
                    {
                        // Keep the last virtual scene underneath the passthrough slider.
                        int current = realityWeight == 100 ? 1 : sunset ? 0 : 2;
                        int next = (current + delta + 3) % 3;
                        weight = next == 1 ? 100 : 0;
                        if (next != 1) sunset = next == 0;
                        PlayerPrefs.SetInt(SunsetPreference, sunset ? 1 : 0);
                    }
                    else
                    {
                        weight = Mathf.Clamp(realityWeight + delta * WeightStep, 0, 100);
                        if (weight == realityWeight) break;
                    }
                    realityWeight = weight;
                    PlayerPrefs.SetInt(RealityWeightPreference, weight);
                    PlayerPrefs.SetInt(RealityBackgroundPreference, weight > 0 ? 1 : 0);
                    PlayerPrefs.Save();
                    ApplyBackground();
                    break;
                case Setting.Prediction:
                    ChangePreference(PredictionPreference, Mathf.RoundToInt(100 * TapPredictionSeconds(game.tapPredictionSeconds)),
                        delta, 0, MaxPredictionCentiseconds);
                    break;
                case Setting.Thickness:
                    flickThicknessCentimetres = ChangePreference(FlickThicknessPreference, flickThicknessCentimetres,
                        delta, MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres);
                    break;
                case Setting.HoldJudgement:
                    holdJudgementCentimetres = ChangePreference(HoldJudgementPreference, holdJudgementCentimetres,
                        delta, MinHoldJudgementCentimetres, MaxHoldJudgementCentimetres);
                    break;
                case Setting.Angle:
                    flickAngleDegrees = ChangePreference(FlickAnglePreference, flickAngleDegrees, delta * 5,
                        MinFlickAngleDegrees, MaxFlickAngleDegrees);
                    break;
            }
            if (preview != null) ConfigurePreview();
        }

        void SelectDifficulty(Song song, int delta)
        {
            int selected = Mathf.Clamp(song.Selected + delta, 0, song.Charts.Length - 1);
            if (selected == song.Selected) return;
            song.Selected = selected;
            UpdatePosterDifficulties(song);
        }

        static string DifficultyRating(JToken value)
        {
            if (value?.Type == JTokenType.Integer || value?.Type == JTokenType.Float)
            {
                int halfSteps = (int)Math.Floor((double)value * 2 + .5);
                return $"{halfSteps / 2}{(halfSteps % 2 == 0 ? "" : "+")}";
            }
            return value?.Type == JTokenType.String ? (string)value : "?";
        }

        static Color32 DifficultyRankColor(int rank) => rank switch
        {
            0 => new Color32(34, 119, 0, 255),
            1 => new Color32(136, 102, 0, 255),
            2 => new Color32(153, 34, 0, 255),
            3 => new Color32(119, 0, 170, 255),
            4 => new Color32(221, 187, 255, 255),
            _ => new Color32(34, 34, 34, 255)
        };

        static void UpdatePosterDifficulties(Song song)
        {
            foreach (var difficulty in song.PosterDifficulties)
            {
                if (difficulty.Background == null) continue;
                difficulty.Background.color = difficulty.Supported
                    ? DifficultyRankColor(difficulty.Rank) : new Color32(74, 74, 74, 255);
                difficulty.Label.color = !difficulty.Supported
                    ? new Color32(155, 155, 155, 255) : difficulty.Rank == 4
                        ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
                bool selected = difficulty.Supported && difficulty.ChartIndex == song.Selected;
                difficulty.Selection.enabled = selected;
                difficulty.SelectedMark.enabled = selected;
                if (selected)
                {
                    Color highlight = difficulty.Rank is >= 0 and <= 4 ? difficulty.Background.color : Color.white;
                    difficulty.Selection.effectColor = highlight;
                    foreach (var edge in song.Border) edge.color = highlight;
                }
            }
        }

        void Measure(bool confirm, float floor, bool tracked, Vector2 stick = default)
        {
            if (!panel.gameObject.activeSelf) SetCalibrationLayout(true);
            bool ready = tracked && realityBackgroundAvailable && !applicationPaused;
            diagram.Show(ready);
            if (!ready)
            {
                shell.Hide();
                string waiting = applicationPaused ? "校准已暂停" : !tracked ? "正在等待地面和头显追踪" : "环境透视暂不可用，正在重试";
                Show(true, corners == 3 ? "确认场地" : $"场地标定    {corners + 1} / 3",
                    "请停在原地，看清周围环境后再移动", waiting);
                controls.color = Amber;
                return;
            }

            Vector3 position = game.head.position;
            position.y = floor;
            Vector3 first = measuredCorners[0], second = measuredCorners[1];
            float distance = RhythmRoomArea.EdgeLength(first, position);
            var check = RhythmRoomArea.Check.Valid;
            var candidate = area;
            if (corners == 1 && distance < RhythmRoomArea.MinimumSide) check = RhythmRoomArea.Check.TooShort;
            if (corners == 2) check = RhythmRoomArea.Extend(first, second, position, out candidate);

            if (confirm && check != RhythmRoomArea.Check.Valid) rejected = true;
            else if (confirm && corners == 3)
            {
                shell.Hide();
                diagram.Show(false);
                SetCalibrationLayout(false);
                ViewCalibrationDegrees = 0;
                stickReleased = stick.sqrMagnitude < .16f;
                AdjustView(false, tracked, default, entering: true);
                return;
            }
            else if (confirm)
            {
                if (corners == 0)
                {
                    first = measuredCorners[0] = position;
                    eyeHeight = game.head.position.y - floor;
                    distance = 0;
                }
                else if (corners == 1) second = measuredCorners[1] = position;
                else
                {
                    area = candidate;
                    dimensions = $"外壁   {area.Area.height:0.00} × {area.Area.width:0.00} 米，请检查四周";
                }
                corners++;
                notice = null;
                rejected = false;
            }
            else if (check == RhythmRoomArea.Check.Valid) rejected = false;

            bool valid = check == RhythmRoomArea.Check.Valid;
            shell.Render(corners, first, second, position, candidate, valid, rejected,
                corners == 0 ? game.head.position.y - floor : eyeHeight);
            diagram.Draw(Time.unscaledTime);
            bool justMarked = !rejected && (corners == 1 && distance <= CalibrationShell.MarkTolerance ||
                corners == 2 && Vector3.Distance(second, position) <= CalibrationShell.MarkTolerance);
            string heading, status, actions;
            if (corners == 3)
            {
                heading = "确认场地";
                status = dimensions;
                actions = "A  确认并选章节       B  撤销第三点";
            }
            else if (corners == 0)
            {
                heading = "1 / 3     选择起点";
                status = notice ?? "向内预留 1 米，确认圆柱外壁在空地内";
                actions = "A  标记第一点       B  返回引导";
            }
            else
            {
                bool edge = corners == 1;
                heading = edge ? "2 / 3     沿直线走到相邻角" : "3 / 3     转直角，走到下一个角";
                float metres = edge ? distance : candidate.Area.width - 2 * CalibrationShell.Radius;
                if (justMarked) status = edge ? "点距 ≥ 2 米" : "垂直距离 ≥ 2 米";
                else
                {
                    int cm = Mathf.FloorToInt(metres * 100);
                    if (lastReading != (corners, cm, check))
                    {
                        lastReading = (corners, cm, check);
                        measurement = check switch
                        {
                            RhythmRoomArea.Check.TooShort => $"{(edge ? "距离太近" : "垂直距离不足")}   {cm * .01f:0.00} 米，至少需要 2 米",
                            RhythmRoomArea.Check.NotSquare => "角度偏差过大，需与墙端对齐",
                            _ => $"{(edge ? "点距" : "垂直距离")}   {cm * .01f:0.00} 米"
                        };
                    }
                    status = measurement;
                }
                actions = edge ? "A  标记第二点       B  撤销第一点" : "A  标记第三点       B  撤销第二点";
            }
            Show(true, heading, status, actions);
            title.color = corners == 3 ? new Color(.48f, .81f, 1) : Accent;
            body.color = justMarked || corners == 0 || corners == 3 ? Color.white :
                valid ? CalibrationShell.Green : new Color(1, .48f, .43f);
            controls.color = new Color(.78f, .86f, .95f);
        }

        // This state precedes both the first tutorial invitation and chapter selection.
        // Stay outside InLobby so only the right stick and A are routed here.
        void AdjustView(bool confirm, bool tracked, Vector2 stick, bool entering = false)
        {
            int angle = ViewCalibrationDegrees.Value;
            bool ready = tracked && !applicationPaused;
            if (!ready) stickReleased = false;
            else if (!entering)
            {
                int step = ReadStick(stick).x;
                angle = Mathf.Clamp(angle + step * NoteEdgeGuide.StepDegrees, 0, NoteEdgeGuide.MaxDegrees);
                ViewCalibrationDegrees = angle;
                // Confirm only an angle the player has already seen, with positive usable width.
                if (confirm && step == 0 && angle > NoteEdgeGuide.SafetyMargin)
                {
                    int halfAngle = angle - NoteEdgeGuide.SafetyMargin;
                    PlayerPrefs.SetInt(NoteEdgeGuide.AnglePreference, halfAngle);
                    PlayerPrefs.Save();
                    new NoteEdgeLog().View(eyeCamera, halfAngle, true);
                    ViewCalibrationDegrees = null;
                    confirmedArea = area;
                    EnterLobby();
                    if (PlayerPrefs.GetInt(RhythmTutorial.InvitationPreference) == 0)
                    {
                        tutorialState = TutorialState.Invitation;
                        HideTutorialLobby();
                        ShowTutorialInvitation();
                    }
                    return;
                }
            }

            Show(true, $"视角调试    左右各 {angle}°",
                ready ? "目视正前方，向右拨动右手摇杆，每次向外移 5°" : "请停在原地，等待追踪恢复",
                !ready ? "" : angle > NoteEdgeGuide.SafetyMargin
                    ? "两条红线刚好都看不见时按 A 确认    ·    向左拨可退回"
                    : "两条红线刚好都看不见时按 A 确认");
            panel.localPosition = new Vector3(0, -.74f, 1.45f);
            panel.sizeDelta = new Vector2(820, 228);
            panel.localScale = Vector3.one * .00128f;
            title.rectTransform.anchoredPosition = Vector2.up * 66;
            controls.rectTransform.anchoredPosition = Vector2.down * 65;
            if (ready && eyeCamera)
            {
                viewGuide ??= new NoteEdgeGuide(eyeCamera);
                viewGuide.DrawCalibration(angle);
            }
        }

        void EnterLobby()
        {
            shell.Hide();
            diagram.Show(false);
            DrawOutline();
            PlacePosters();
            locked = true;
            SetCalibrationLayout(false);
            panel.gameObject.SetActive(false);
            outline.enabled = true;
            ApplyBackground();
        }

        void PlacePosters()
        {
            posters = new GameObject("Song posters");
            posters.transform.SetParent(presentation.transform, false);
            posters.SetActive(false);
            foreach (var song in songs)
            {
                song.Poster = MakePoster(song);
                song.Beacon = new RhythmPositionBeacon(presentation.transform, game.neutralMaterial, song.Key + " position beacon");
            }
            BuildLobby();
            BuildChapters();
            UpdateSongPositions();
            ShowChapters();
        }

        void UpdateSongPositions()
        {
            // Resizing the playfield must not move the ring under a standing player.
            pendingLayout = centeredSong != null;
            foreach (var song in songs)
            {
                var offset = RhythmRoomArea.Horizontal(song.Facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
                if (song.IsTutorial)
                {
                    tutorialStride = tutorial.FitPoster(area, offset, PreferredTutorialStride, Metres(reachStep),
                        game.countdownSeconds, out song.Footprint);
                }
                else
                {
                    for (int index = 0; index < song.Charts.Length; index++)
                    {
                        var footprint = RhythmRoomArea.Footprint(song.Charts[index].Map, Metres(stepValue), Metres(reachStep), game.countdownSeconds);
                        song.Footprint = index == 0 ? footprint : RhythmRoomArea.Union(song.Footprint, footprint);
                    }
                    if (song.TurnStage) song.Footprint = RhythmRoomArea.HalfTurn(song.Footprint);
                }
                song.Fits = area.TryGetAnchorBounds(song.Footprint, offset, out song.AnchorBounds);
                if (!song.Fits && !area.TryGetAnchorBounds(default, offset, out song.AnchorBounds))
                    song.AnchorBounds = (area.Interior.min, area.Interior.max);
                if (pendingLayout)
                {
                    song.Fits &= area.Fits(RhythmRoomArea.Translate(song.Footprint, song.Anchor));
                    continue;
                }
                song.Anchor = RhythmRoomArea.ConstrainAnchor(song.AnchorBounds, song.PreferredAnchor);
            }

            if (pendingLayout) return;
            foreach (var chapter in chapters) SeparateSongStarts(chapter.Songs);
            foreach (var song in songs)
            {
                var offset = RhythmRoomArea.Horizontal(song.Facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
                song.Landing = area.ToWorld(song.Anchor + offset, Mathf.Max(.85f, eyeHeight - .13f));
                song.Poster.SetPositionAndRotation(song.Landing, area.Rotation * song.Facing);
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
            }
            PlaceExit();
        }

        static void SeparateSongStarts(Song[] songs)
        {
            // Moving one pair or fitting a rounded corner can crowd an earlier pair.
            // Revisit those neighbours only during layout, with a limit for tight rooms.
            for (int pass = 0; pass < 16; pass++)
            {
                bool crowded = false;
                for (int index = 1; index < songs.Length; index++)
                {
                    var current = songs[index];
                    for (int previous = 0; previous < index; previous++)
                    {
                        var other = songs[previous];
                        var delta = current.Anchor - other.Anchor;
                        float distance = delta.magnitude;
                        if (distance >= SongStartSpacing - .0001f) continue;
                        crowded = true;
                        if (pass == 0 || distance < .0001f)
                        {
                            RhythmRoomArea.SeparateAnchors(other.AnchorBounds, current.AnchorBounds, SongStartSpacing,
                                ref other.Anchor, ref current.Anchor);
                        }
                        else
                        {
                            var shift = delta * (.5f * (SongStartSpacing - distance) / distance);
                            other.Anchor -= shift;
                            current.Anchor += shift;
                        }
                        other.Anchor = RhythmRoomArea.ConstrainAnchor(other.AnchorBounds, other.Anchor);
                        current.Anchor = RhythmRoomArea.ConstrainAnchor(current.AnchorBounds, current.Anchor);
                    }
                }
                if (!crowded) break;
            }

            // Very tight rooms may leave two legal starts less than a metre apart.
            // Keep the chart anchors valid and leave a visible gap between the rings.
            foreach (var song in songs)
            {
                float radius = RhythmRoomArea.StartRadius;
                foreach (var neighbour in songs)
                    if (neighbour != song)
                        radius = Mathf.Min(radius, Vector2.Distance(song.Anchor, neighbour.Anchor) * .5f - .025f);
                song.Beacon.SetRingRadius(Mathf.Max(RhythmRoomArea.CenterEntryRadius, radius));
            }
        }

        bool Start(Song song)
        {
            StopPreview();
            var chart = song.Current;
            var mode = song.AutoMenu.Mode;
            float stride = Metres(mode.Enabled && stepValue == 0 ? DefaultStep : stepValue);
            var field = song.TurnStage ? area.Opposite() : area;
            var anchor = song.TurnStage ? -song.Anchor : song.Anchor;
            if (mode.Enabled && mode.ThirdPerson)
            {
                // Give the observer a view of the performer from the start.
                var preferred = anchor + RhythmRoomArea.Horizontal(song.Facing * Vector3.forward) * (song.TurnStage ? -1.7f : 1.7f);
                var bounds = RhythmRoomArea.Footprint(chart.Map, stride, Metres(reachStep), game.countdownSeconds);
                if (field.TryFitAnchor(bounds, preferred, Vector2.zero, out var fitted)) anchor = fitted;
            }
            if (!game.StartRoomChart(chart.Map, song.Music, $"{song.Title}  /  {chart.Level}", stride, Metres(reachStep),
                field, anchor, eyeHeight, song.ApproachSeconds(chart), options: mode))
            {
                notice = "正在加载音频    A 重试";
                song.Actions.text = notice;
                return false;
            }
            lobby.SetActive(false);
            song.Actions.gameObject.SetActive(false);
            song.ActionBand.SetActive(false);
            playingSong = song;
            centeredSong = focused = null;
            CloseSettings();
            // Hide the lobby shafts while following the chart.
            HideBeacons();
            foreach (var candidate in songs)
                candidate.Poster.gameObject.SetActive(candidate == song);
            posterExitTime = 0;
            if (mode.Enabled) posters.SetActive(false);
            else UpdatePosterExit(0);
            outline.enabled = false;
            panel.gameObject.SetActive(false);
            ApplyBackground();
            return true;
        }

        void UpdatePosterExit(float deltaTime)
        {
            posterExitTime = Mathf.Min(PosterExitSeconds, posterExitTime + deltaTime);
            posters.SetActive(posterExitTime < PosterExitSeconds);
            if (!posters.activeSelf) return;
            float progress = posterExitTime / PosterExitSeconds;
            playingSong.Flash.color = new Color(1, 1, 1, .55f * (1 - Mathf.Clamp01(posterExitTime / .24f)));
            playingSong.PosterGroup.alpha = 1 - Mathf.SmoothStep(0, 1, progress);
            playingSong.Poster.localScale = Vector3.one * (PosterScale * Mathf.Lerp(1, .82f, progress));
        }

        void RestorePosters()
        {
            foreach (var song in songs)
            {
                song.ShowBack(false);
                song.Flash.color = Color.clear;
                song.PosterGroup.alpha = 1;
                song.Poster.localScale = Vector3.one * PosterScale;
                song.FocusFrame.SetActive(false);
                song.Poster.gameObject.SetActive(selectedChapter != null && song.Chapter == selectedChapter.Id);
            }
            playingSong = null;
        }

        void UpdatePreview(Song song, double dspTime)
        {
            if (song == null || applicationPaused || song.Music.loadState != AudioDataLoadState.Loaded)
            {
                StopPreview();
                return;
            }
            var clip = song.Music;
            if (previewAudio.clip != clip)
            {
                StopPreview();
                previewAudio.clip = clip;
            }
            else if (dspTime < nextPreviewDspTime) return;

            var map = song.Current.Map;
            double start = map.PreviewBeat.HasValue ? map.BeatToSeconds(map.PreviewBeat.Value) : 0;
            double sample = Math.Round(start * clip.frequency);
            int startSample = sample >= 0 && sample < clip.samples ? (int)sample : 0;
            previewAudio.timeSamples = startSample;
            previewAudio.Play();
            nextPreviewDspTime = dspTime + (clip.samples - startSample) / (double)clip.frequency + PreviewGapSeconds;
        }

        public void StopPreview()
        {
            if (!previewAudio || !previewAudio.clip) return;
            previewAudio.Stop();
            previewAudio.clip = null;
        }

        public void SetApplicationPaused(bool paused)
        {
            // The SDK caches the requested state. Release it so returning from the
            // system boundary editor makes a fresh request for the current scene.
            if (paused && !applicationPaused) setPassthrough(false);
            applicationPaused = paused;
            if (paused)
            {
                StopPreview();
                boundaryGuide.Hide();
                shell.Hide();
                workshop?.Suspend();
            }
            else ApplyBackground();
        }

        bool CanSelectPoster(Vector2 player, Vector2 anchor, RectTransform poster) =>
            (player - anchor).sqrMagnitude <= RhythmRoomArea.CenterEntryRadius * RhythmRoomArea.CenterEntryRadius &&
            area.CanStart(game.head.position, game.head.forward, anchor, poster);

        void UpdateLobbyBeacons(float deltaTime)
        {
            Vector2 player = area.ToRoom(game.head.position);
            // Entry needs both position and gaze. Once selected, looking at a side
            // panel or stepping back inside the outer ring must not restart audio.
            if (centeredSong != null && !area.CanPreview(game.head.position, centeredSong.Anchor, centeredSong.Beacon.RingRadius))
                centeredSong = null;
            if (centeredSong == null && !globalSettings)
            {
                if (pendingLayout) UpdateSongPositions();
                float nearest = float.PositiveInfinity;
                foreach (var song in selectedChapter.Songs)
                {
                    float distance = (player - song.Anchor).sqrMagnitude;
                    if (distance > nearest || !CanSelectPoster(player, song.Anchor, song.Poster)) continue;
                    nearest = distance;
                    centeredSong = song;
                }
            }
            foreach (var song in selectedChapter.Songs)
            {
                // Make the new poster visible before testing gaze this frame.
                song.Poster.gameObject.SetActive(centeredSong == null || song == centeredSong);
                // Keep the panel fixed. Viewing the same canvas from behind
                // naturally reverses the artwork and text.
                song.ShowBack(Vector3.Dot(game.head.position - song.Poster.position, song.Poster.forward) > 0);
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
                song.Beacon.UpdateLobby(Vector2.Distance(player, song.Anchor), deltaTime, song == centeredSong);
            }
        }

        void HideBeacons()
        {
            foreach (var song in songs)
                song.Beacon?.SetVisible(false);
        }

        void ResetCalibration()
        {
            ViewCalibrationDegrees = null;
            ClearTutorial();
            StopPreview();
            CloseSettings();
            RemoveLobby();
            if (!atHome || originChanged) confirmedArea = null;
            // Setting up a system boundary can recenter the headset before the first corner.
            notice = originChanged && corners > 0 ? "追踪原点已变更，请在边界内重新选第一个角" : null;
            originChanged = false;
            area = default;
            pendingLayout = false;
            corners = 0; locked = false; focused = centeredSong = null;
            boundaryConfirmed = rejected = false;
            boundaryGuide.Hide();
            panel.gameObject.SetActive(false);
            SetCalibrationLayout(!atHome);
            ApplyBackground();
            playingSong = null;
            outline.enabled = false;
            shell.Hide();
            diagram.Show(false);
            foreach (var song in songs)
            {
                song.AutoMenu?.Dispose();
                song.AutoMenu = null;
                song.Beacon?.Dispose();
                song.Beacon = null;
            }
            if (posters) { posters.SetActive(false); Object.Destroy(posters); posters = null; }
        }

        void SetCalibrationLayout(bool measuring)
        {
            // Keep the centre of the view clear while walking.
            panel.sizeDelta = measuring ? new Vector2(956, 248) : new Vector2(860, 420);
            panel.localScale = Vector3.one * (measuring ? .00130f : .0014f);
            backdrop.color = new Color(.025f, .035f, .055f, measuring ? .78f : .94f);
            float x = measuring ? 155 : 0;
            title.rectTransform.anchoredPosition = new Vector2(x, measuring ? 70 : 176);
            title.fontSize = measuring ? 32 : 34;
            title.color = Accent;
            body.color = Color.white;
            controls.color = Amber;
            body.rectTransform.anchoredPosition = new Vector2(x, measuring ? 0 : 6);
            controls.rectTransform.anchoredPosition = new Vector2(x, measuring ? -72 : -175);
        }

        void Show(bool visible, string heading, string status, string actions)
        {
            panel.gameObject.SetActive(visible);
            panel.localPosition = PanelPosition;
            title.text = heading;
            body.text = status;
            body.fontSize = 28;
            body.lineSpacing = 1;
            controls.text = actions;
        }

        const float PosterScale = 2 * RhythmRoomArea.PosterHalfWidth / 512;

        static Image PosterOverlay(string name, RectTransform parent, Vector2 min, Vector2 max, Vector2 thickness, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.sizeDelta = thickness;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        RectTransform MakePoster(Song song)
        {
            var canvas = Canvas(song.Key + " poster", posters.transform, 512, 730);
            canvas.localScale = Vector3.one * PosterScale;
            song.PosterGroup = canvas.gameObject.AddComponent<CanvasGroup>();
            var font = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            var ink = new Color(.045f, .067f, .097f);
            // A single layer per pixel avoids stacking two translucent rectangles
            // behind the cover when the player is on the wrong side.
            Image Fill() => PosterOverlay("Card", canvas, Vector2.zero, Vector2.zero, Vector2.zero, ink);
            var bottom = Fill();
            var top = Fill();
            var left = Fill();
            var right = Fill();
            var number = RhythmStage.MakeText("Track", canvas, new Vector2(-124, 334), 20, Accent);
            number.font = font;
            number.text = $"FREEMAN   /   {Array.IndexOf(songs, song) + 1:00}";
            var tempo = RhythmStage.MakeText("Tempo", canvas, new Vector2(157, 334), 20, Color.white);
            tempo.font = font;
            tempo.text = $"{song.Current.Map.Bpm:0.##} BPM";
            var cover = new GameObject("Cover", typeof(RectTransform), typeof(RawImage));
            cover.transform.SetParent(canvas, false);
            var artwork = cover.GetComponent<RawImage>();
            artwork.texture = song.Cover;
            song.PosterSurface = new Graphic[] { artwork, bottom, top, left, right };
            song.Label = RhythmStage.MakeText("Song", canvas, Vector2.zero, 32, Color.white);
            song.Label.font = font;
            song.Label.rectTransform.sizeDelta = new Vector2(500, 44);
            var credit = RhythmStage.MakeText("Artist", canvas, Vector2.zero, 21, new Color(.76f,.83f,.94f));
            credit.rectTransform.sizeDelta = new Vector2(500, 32);
            credit.font = font;
            credit.text = song.Artist;
            var band = PosterOverlay("Action strip", canvas, new Vector2(.5f,0), new Vector2(.5f,0), new Vector2(512, 55), ink);
            band.rectTransform.anchoredPosition = new Vector2(0, -33);
            song.ActionBand = band.gameObject;
            song.ActionBand.SetActive(false);
            song.Actions = RhythmStage.MakeText("Poster actions", canvas, new Vector2(0, -398), 23, Color.white);
            song.Actions.font = font;
            song.Actions.resizeTextForBestFit = true;
            song.Actions.resizeTextMinSize = 16;
            song.Actions.resizeTextMaxSize = 23;
            song.Actions.rectTransform.sizeDelta = new Vector2(532, 52);
            song.Actions.gameObject.SetActive(false);
            song.Label.text = song.Title;

            const float badgeWidth = 240, badgeHeight = 48, pitch = badgeHeight + 10;
            var options = new GameObject("Difficulty options", typeof(RectTransform));
            var optionsRect = options.GetComponent<RectTransform>();
            optionsRect.SetParent(canvas, false);
            float extraHeight = pitch * (song.PosterDifficulties.Length - 1);
            optionsRect.sizeDelta = new Vector2(badgeWidth, badgeHeight + extraHeight);
            optionsRect.anchoredPosition = new Vector2(-105, -327 + extraHeight / 2);

            // Only make room for the column while the song is selected. Keep the
            // poster, focus frame and start action fixed, and fit the cover without cropping.
            void ShowDifficulties(bool visible)
            {
                if (options.activeSelf == visible) return;
                options.SetActive(visible);
                float lift = visible ? extraHeight : 0;
                float ratio = (float)song.Cover.width / song.Cover.height;
                float height = Mathf.Min(512 - lift, 512 / ratio);
                var size = new Vector2(height * ratio, height);
                var center = new Vector2(0, 45 + lift / 2);
                artwork.rectTransform.sizeDelta = size;
                artwork.rectTransform.anchoredPosition = center;
                song.Label.rectTransform.anchoredPosition = new Vector2(0, -245 + lift);
                credit.rectTransform.anchoredPosition = new Vector2(0, -278 + lift);

                var min = Vector2.one * .5f + (center - size / 2) / canvas.sizeDelta;
                var max = Vector2.one * .5f + (center + size / 2) / canvas.sizeDelta;
                bottom.rectTransform.anchorMax = new Vector2(1, min.y);
                top.rectTransform.anchorMin = new Vector2(0, max.y);
                top.rectTransform.anchorMax = Vector2.one;
                left.rectTransform.anchorMin = new Vector2(0, min.y);
                left.rectTransform.anchorMax = new Vector2(min.x, max.y);
                right.rectTransform.anchorMin = new Vector2(max.x, min.y);
                right.rectTransform.anchorMax = new Vector2(1, max.y);
            }
            song.ShowDifficulties = ShowDifficulties;
            ShowDifficulties(false);
            for (int index = 0; index < song.PosterDifficulties.Length; index++)
            {
                var difficulty = song.PosterDifficulties[index];
                var badge = new GameObject($"Difficulty {difficulty.Rating}", typeof(RectTransform), typeof(Image));
                badge.transform.SetParent(optionsRect, false);
                var badgeRect = badge.GetComponent<RectTransform>();
                badgeRect.sizeDelta = new Vector2(badgeWidth, badgeHeight);
                badgeRect.anchoredPosition = new Vector2(0, extraHeight / 2 - index * pitch);
                difficulty.Background = badge.GetComponent<Image>();
                difficulty.Background.raycastTarget = false;
                difficulty.SelectedMark = PosterOverlay("Selected", badgeRect, new Vector2(.12f,0), new Vector2(.88f,0),
                    new Vector2(0, 4), Color.white);
                difficulty.Selection = badge.AddComponent<Outline>();
                difficulty.Selection.effectColor = Accent;
                difficulty.Selection.effectDistance = new Vector2(3, 3);
                difficulty.Selection.enabled = false;
                difficulty.Label = RhythmStage.MakeText("Rating", badgeRect, Vector2.zero, 24, Color.white);
                string rating = difficulty.Rating;
                difficulty.Label.supportRichText = false;
                difficulty.Label.text = string.IsNullOrEmpty(difficulty.Name) || difficulty.Name == rating
                    ? rating : $"{difficulty.Name} {rating}";
                var labelRect = difficulty.Label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(6, 8);
                labelRect.offsetMax = new Vector2(-6, -8);
                difficulty.Label.fontStyle = FontStyle.Bold;
                difficulty.Label.verticalOverflow = VerticalWrapMode.Truncate;
                difficulty.Label.resizeTextForBestFit = true;
                difficulty.Label.resizeTextMinSize = 12;
                difficulty.Label.resizeTextMaxSize = difficulty.Label.fontSize;
            }
            var frame = new GameObject("Focus frame", typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(canvas, false);
            frame.sizeDelta = canvas.sizeDelta;
            song.Border = new[] {
                PosterOverlay("Left", frame, Vector2.zero, Vector2.up, new Vector2(7, 0), Accent),
                PosterOverlay("Right", frame, Vector2.right, Vector2.one, new Vector2(7, 0), Accent),
                PosterOverlay("Top", frame, Vector2.up, Vector2.one, new Vector2(0, 7), Accent),
                PosterOverlay("Bottom", frame, Vector2.zero, Vector2.right, new Vector2(0, 7), Accent)
            };
            UpdatePosterDifficulties(song);
            song.FocusFrame = frame.gameObject;
            song.FocusFrame.SetActive(false);
            if (!song.IsTutorial) song.AutoMenu = new AutoPlayMenu(canvas, font);
            song.Flash = PosterOverlay("Start flash", canvas, Vector2.zero, Vector2.one, Vector2.zero, Color.clear);
            return canvas;
        }

        static RectTransform Canvas(string name, Transform parent, float width, float height)
        {
            var canvas = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.Canvas));
            canvas.transform.SetParent(parent, false);
            canvas.GetComponent<UnityEngine.Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = canvas.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        LineRenderer MakeLine(string name, Transform parent, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = game.neutralMaterial;
            line.startColor = line.endColor = color;
            line.widthMultiplier = width; line.loop = true; line.positionCount = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        void DrawOutline()
        {
            int n = RhythmRoomArea.SideSamples - 1;
            outline.positionCount = 4 * n;
            for (int side = 0; side < 4; side++)
                for (int j = 0; j < n; j++)
                    outline.SetPosition(side * n + j, area.PerimeterPoint(side, j) + Vector3.up * .012f);
        }

        public void Dispose()
        {
            ClearTutorial();
            home.Dispose();
            grid.Dispose();
            CloseWorkshop();
            StopPreview();
            CloseSettings();
            RemoveLobby();
            if (tracking != null) tracking.trackingOriginUpdated -= OnOriginChanged;
            setPassthrough(false);
            viewGuide?.Dispose();
            sky?.Dispose();
            if (eyeCamera) eyeCamera.backgroundColor = originalClear;
            shell.Dispose();
            diagram.Dispose();
            boundaryGuide.Dispose();
            foreach (var song in songs)
            {
                song.AutoMenu?.Dispose();
                song.Beacon?.Dispose();
            }
            Object.Destroy(panel.gameObject);
            Object.Destroy(presentation);
        }
    }
}
