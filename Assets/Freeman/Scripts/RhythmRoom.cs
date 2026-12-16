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
    internal sealed class RhythmRoom : IDisposable
    {
        const int DefaultStep = 14, MinStep = 0, MinReach = 8, MaxStep = 24;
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
        const string ScrollSpeedPreference = "Freeman.Room.ScrollSpeedTenths";
        const string PredictionPreference = "Freeman.Room.TapPredictionCentiseconds";
        const string FlickThicknessPreference = "Freeman.Room.FlickThicknessCentimetres";
        const string HoldJudgementPreference = "Freeman.Room.HoldThicknessCentimetres";
        const string FlickAnglePreference = "Freeman.Room.FlickDirectionToleranceDegrees";
        const int MinScrollSpeed = 5, MaxScrollSpeed = 30, MaxPredictionCentiseconds = 50;
        internal const double MinimumScrollSpeed = MinScrollSpeed / 10d;
        const int DefaultFlickThicknessCentimetres = 25, MinFlickThicknessCentimetres = 5, MaxFlickThicknessCentimetres = 50;
        const int DefaultHoldJudgementCentimetres = (int)(RhythmJudge.DefaultHoldJudgementRadius * 100f);
        const int MinHoldJudgementCentimetres = 5, MaxHoldJudgementCentimetres = 50;
        const int DefaultFlickAngleDegrees = 60, MinFlickAngleDegrees = 15, MaxFlickAngleDegrees = 90;
        static readonly Color Accent = new Color(.46f, .95f, .81f);
        static readonly Color Amber = new Color(1, .78f, .38f);
        static readonly Vector3 PanelPosition = new Vector3(0, RhythmStage.DialogHeightOffset, 1.45f);

        sealed class Chart
        {
            public readonly string Level;
            public readonly Beatmap Map;
            public Chart(string level, Beatmap map) { Level = level; Map = map; }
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
            public readonly string Title;
            public readonly AudioClip Music;
            public readonly Texture2D Cover;
            public readonly Chart[] Charts;
            public readonly PosterDifficulty[] PosterDifficulties;
            public Vector2 Anchor;
            public Vector2 PreferredAnchor;
            public (Vector2 Min, Vector2 Max) AnchorBounds;
            public Text Label;
            public RectTransform Poster;
            public GameObject FocusFrame;
            public Image Flash;
            public CanvasGroup PosterGroup;
            public Rect Footprint;
            public GameObject DifficultyOptions;
            public RhythmPositionBeacon Beacon;
            public int Selected;
            public bool Fits;
            public Chart Current => Charts[Selected];
            public Quaternion Facing => Quaternion.Euler(0, (float)Charts[0].Map.TrailAt(Charts[0].Map.StartBeat).Heading, 0);

            public Song(string id, string title, params (string file, string level)[] charts)
            {
                Title = title;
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
                    Charts[index] = new Chart(charts[index].level, map);
                }
                var sourceDifficulties = JObject.Parse(metadata.text)["diffs"] as JArray;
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
        bool atHome = true, anchored, headTracked, freeView;
        internal bool MenuVisible => atHome || (AutoPlayActive && !game.AutoPlaying);
        bool boundaryConfirmed;
        readonly Image backdrop;
        readonly Func<bool, bool> setPassthrough;
        readonly Text title, body, controls;
        readonly LineRenderer outline;
        readonly LineRenderer[] cornerMarkers = new LineRenderer[3];
        readonly Vector3[] measuredCorners = new Vector3[3];
        readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        XRInputSubsystem tracking;
        GameObject posters;
        RhythmRoomArea area;
        int corners, stepValue = Mathf.Clamp(PlayerPrefs.GetInt(StepPreference, DefaultStep), MinStep, MaxStep);
        int reachStep = Mathf.Clamp(PlayerPrefs.GetInt(ReachPreference, DefaultStep), MinReach, MaxStep), row;
        int noteRadiusMillimetres = Mathf.Clamp(PlayerPrefs.GetInt(NoteRadiusPreference, DefaultNoteRadiusMillimetres),
            MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres);
        int flickThicknessCentimetres = Mathf.Clamp(PlayerPrefs.GetInt(FlickThicknessPreference, DefaultFlickThicknessCentimetres),
            MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres);
        int holdJudgementCentimetres = Mathf.Clamp(PlayerPrefs.GetInt(HoldJudgementPreference, DefaultHoldJudgementCentimetres),
            MinHoldJudgementCentimetres, MaxHoldJudgementCentimetres);
        int flickAngleDegrees = Mathf.Clamp(PlayerPrefs.GetInt(FlickAnglePreference, DefaultFlickAngleDegrees),
            MinFlickAngleDegrees, MaxFlickAngleDegrees);
        bool realityBackground = PlayerPrefs.GetInt(RealityBackgroundPreference, 0) != 0;
        bool realityBackgroundAvailable = true;
        enum Setting { Step, Reach, Radius, Speed, Height, Vibration, Ray, Background, Prediction, Thickness, HoldJudgement, Angle }
        static readonly Setting[] Rows = (Setting[])Enum.GetValues(typeof(Setting));
        bool editing;
        RhythmSettingsPreview preview;
        bool locked, originChanged, stickReleased = true;
        float eyeHeight;
        Song focused;
        Song centeredSong;
        Song playingSong;
        float posterExitTime;
        Song settingsSong;
        RhythmWorkshop workshop;
        AutoPlayMenu autoMenu;
        int autoSong, autoChart;
        internal bool AutoPlayActive => autoMenu != null;
        bool workshopTesting;
        internal bool WorkshopActive => workshop != null;
        string notice;
        string settingsText;

        public RhythmRoom(RhythmGame game, Func<bool, bool> setPassthrough = null)
        {
            this.game = game;
            this.setPassthrough = setPassthrough ?? Passthrough;
            game.hitFeedbackSettings.masterStrength = Mathf.Clamp(PlayerPrefs.GetInt(VibrationPreference,
                Mathf.RoundToInt(game.hitFeedbackSettings.masterStrength * 100)), 0, 200) / 100f;
            origin = game.head.GetComponentInParent<XROrigin>();
            songs = new[] {
                new Song("Gekkou", "GEKKOU", ("freedom", "13+")),
                new Song("UmiyuriKaiteitan", "UMIYURI KAITEITAN", ("constraint", "6"), ("freedom", "13")),
                new Song("Meinichi", "MEINICHI", ("debug", "DEBUG"))
            };
            presentation = new GameObject("Freeman Room (Runtime)");
            presentation.transform.SetParent(game.transform, false);
            previewAudio = presentation.AddComponent<AudioSource>();
            previewAudio.playOnAwake = false;
            previewAudio.loop = false;
            previewAudio.spatialBlend = 0;
            previewAudio.volume = .45f;
            outline = MakeLine("Measured perimeter", presentation.transform, .026f, Accent);
            for (int index = 0; index < cornerMarkers.Length; index++)
                cornerMarkers[index] = MakeLine($"Corner {index + 1}", presentation.transform, .023f, Accent);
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
            home = new StartMenu(startPanel, roomFont, game.neutralMaterial, game.RoomPreview);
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

        void ApplyBackground()
        {
            if (applicationPaused) return;
            bool calibrating = !atHome && !locked && !WorkshopActive && !AutoPlayActive;
            bool request = !atHome && !AutoPlayActive && (calibrating || realityBackground);
            bool accepted = setPassthrough(request);
            bool available = !request || accepted;
            if (realityBackgroundAvailable != available) settingsText = null;
            realityBackgroundAvailable = available;
            if (!available && !calibrating) notice = "透视不可用，已切换到黑色网格";
        }

        public bool Update(bool confirm, bool back, bool pause, Vector2 stick) =>
            UpdateWithRays(confirm, back, pause, stick, default, default);

        internal bool UpdateWithRays(bool confirm, bool back, bool pause, Vector2 stick, MenuRay left, MenuRay right)
        {
            if (AutoPlayActive) return UpdateAutoPlay(confirm, back, pause, stick, left, right);
            bool tracked = ReadTracking(out float floor);
            if (originChanged)
            {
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
                home.SetTracking(tracked);
                int choice = home.Read(ReadStick(stick), confirm, left, right);
                switch (choice)
                {
                    case StartMenu.Start: break;
                    case StartMenu.Auto: OpenAutoPlay(); return false;
                    case StartMenu.Workshop: OpenWorkshop(); return false;
                    default: return false;
                }
                HideHome();
                ResetCalibration();
                confirm = back = false;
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
                    if (back) { game.LeaveRoomChart(); RestorePosters(); return false; }
                    if (inside && pause) game.TogglePause();
                }
                bool stopped = game.State == SessionState.Paused;
                if (!stopped) UpdatePosterExit(Time.unscaledDeltaTime);
                else posters.SetActive(false);
                Show(stopped, "已暂停", !tracked ? "正在等待位置追踪" : inside ? game.DisplayTitle : "请返回已校准的区域",
                    "X 恢复    B 返回大厅");
                outline.enabled = stopped && tracked;
                return true;
            }

            if (!locked && !applicationPaused && back)
            {
                if (!boundaryConfirmed) { ReturnHome(); return false; }
                ResetCalibration(keepConfirmation: corners > 0);
            }
            if (!locked && !boundaryConfirmed)
            {
                // Acknowledgement is local to this calibration. Returning from HOME is not proof
                // of a usable system boundary. Show the prompt before accepting a fresh press.
                string waiting = applicationPaused ? "校准已暂停" :
                    !realityBackgroundAvailable ? "透视暂不可用，请停在原地等待重试" :
                    !tracked ? "请停在原地，等待地面和头显追踪" : null;
                if (waiting != null || !boundaryGuide.CanConfirm || !confirm || back)
                {
                    boundaryGuide.Show(waiting);
                    return false;
                }
                boundaryGuide.Hide();
                boundaryConfirmed = true;
                confirm = false; // Only a separate press can mark the first corner.
            }
            if (!tracked)
            {
                centeredSong = focused = null;
                StopPreview();
                CloseSettings();
                if (posters) posters.SetActive(false);
                outline.enabled = false;
                foreach (var marker in cornerMarkers) marker.enabled = false;
                HideBeacons();
                Show(true, "场地校准", "请停在原地，正在等待地面和头显追踪", "");
                return false;
            }
            if (!locked)
            {
                Measure(confirm && !back, floor);
                return false;
            }

            outline.enabled = true;
            posters.SetActive(true);
            Song previewSong = null;
            float nearestPreview = float.PositiveInfinity;
            UpdateLobbyBeacons(Time.unscaledDeltaTime);
            foreach (var song in songs)
            {
                float distance = Vector2.Distance(area.ToRoom(game.head.position), song.Anchor);
                if (area.CanPreview(game.head.position, song.Anchor) && distance < nearestPreview)
                { nearestPreview = distance; previewSong = song; }
            }
            focused = centeredSong != null && area.CanStart(game.head.position, game.head.forward, centeredSong.Anchor, centeredSong.Poster)
                ? centeredSong : null;
            foreach (var song in songs)
            {
                song.DifficultyOptions.SetActive(song == centeredSong);
            }
            var direction = ReadStick(stick);
            double now = Time.unscaledTimeAsDouble;
            if (editing && settingsSong != null && settingsSong != previewSong &&
                !area.CanPreview(game.head.position, area.ToRoom(preview.Root.position))) CloseSettings();
            if ((!editing || settingsSong == null) && settingsSong != centeredSong) DisplaySettings(centeredSong, now);
            if (editing && (back || confirm))
            {
                editing = false;
                settingsText = null;
                if (settingsSong != centeredSong) DisplaySettings(centeredSong, now);
                confirm = false;
                direction = Vector2Int.zero;
            }
            else if (!editing && back)
            {
                editing = true;
                row = 0;
                settingsText = null;
                stickReleased = false;
                notice = null;
                direction = Vector2Int.zero;
            }
            else if (!editing && focused != null && direction.x != 0)
            {
                int before = focused.Selected;
                SelectDifficulty(focused, direction.x);
                if (before != focused.Selected) DisplaySettings(focused, now);
            }
            if (editing) Adjust(direction, now);
            foreach (var song in songs) song.FocusFrame.SetActive(!editing && song == focused);
            preview?.Render(now, game.head);
            if (pause)
            {
                ResetCalibration();
                return false;
            }
            UpdatePreview(editing && settingsSong != null ? settingsSong : previewSong, AudioSettings.dspTime);
            if (!editing && focused != null && confirm)
            {
                if (focused.Fits) return Start(focused);
                notice = $"此曲需要 {focused.Footprint.width:0.0} × {focused.Footprint.height:0.0} 米，请缩短步长或伸手距离";
            }
            if (settingsSong != null || editing)
                Show(true, settingsSong == null ? "全局设置" : $"{settingsSong.Current.Map.Title}  /  {(settingsSong.Current.Level == "DEBUG" ? "调试" : settingsSong.Current.Level)}",
                    settingsText ??= SettingsText(), notice ?? (editing ? "摇杆上下选项    左右调整    A/B 完成"
                    : focused != null ? "A 开始    左右切换难度    B 编辑" : "看向海报    B 编辑"));
            else Show(true, "选曲大厅", notice ?? "请站到歌曲标记的中心", "B 设置    X 重新校准    Y 主菜单");
            return false;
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
            atHome = true;
            stickReleased = false;
            if (originChanged) anchored = false;
            ResetCalibration();
            entry.gameObject.SetActive(anchored);
            home.Show();
        }

        internal bool ModeShortcut()
        {
            if (atHome) return OpenAutoPlay();
            if (applicationPaused || AutoPlayActive || WorkshopActive || game.State != SessionState.Ready) return false;
            ReturnHome();
            return true;
        }

        internal bool OpenAutoPlay()
        {
            if (!atHome || !anchored || applicationPaused || game.State != SessionState.Ready) return false;
            HideHome();
            var menu = MenuCanvas("Auto play selection", 976, 640);
            menu.localPosition = startPanel.localPosition;
            autoMenu = new AutoPlayMenu(menu, title.font, game.neutralMaterial, game.RoomPreview, freeView);
            ShowAutoSong();
            return true;
        }

        void ShowAutoSong()
        {
            var song = songs[autoSong];
            var chart = song.Charts[autoChart];
            entry.gameObject.SetActive(true);
            autoMenu.Select(autoSong, songs.Length, song.Cover, chart.Map, chart.Level, song.Charts.Length > 1);
            autoMenu.ShowSelection(song.Music.loadState);
        }

        bool UpdateAutoPlay(bool confirm, bool back, bool pause, Vector2 stick, MenuRay left, MenuRay right)
        {
            if (applicationPaused) return game.AutoPlaying;
            if (game.AutoPlaying)
            {
                if (back)
                {
                    game.LeaveRoomChart();
                    stickReleased = false;
                    ShowAutoSong();
                    return false;
                }
                if (game.State == SessionState.Finished)
                {
                    if (confirm) game.ScheduleSong();
                }
                else if (pause) game.TogglePause();
                return true;
            }
            var song = songs[autoSong];
            autoMenu.ShowSelection(song.Music.loadState);
            var action = back ? AutoPlayMenu.Action.Back :
                (AutoPlayMenu.Action)autoMenu.Read(ReadStick(stick), confirm, left, right);
            switch (action)
            {
                case AutoPlayMenu.Action.Back:
                    autoMenu.Hide();
                    autoMenu.Dispose();
                    autoMenu = null;
                    ReturnHome();
                    break;
                case AutoPlayMenu.Action.Next:
                case AutoPlayMenu.Action.Previous:
                    autoSong = (autoSong + (action == AutoPlayMenu.Action.Next ? 1 : -1) + songs.Length) % songs.Length;
                    autoChart = 0;
                    ShowAutoSong();
                    break;
                case AutoPlayMenu.Action.Easier:
                case AutoPlayMenu.Action.Harder:
                    int count = song.Charts.Length;
                    autoChart = (autoChart + (action == AutoPlayMenu.Action.Harder ? 1 : -1) + count) % count;
                    ShowAutoSong();
                    break;
                case AutoPlayMenu.Action.Follow:
                case AutoPlayMenu.Action.Free:
                    freeView = action == AutoPlayMenu.Action.Free;
                    autoMenu.SetView(freeView);
                    break;
                case AutoPlayMenu.Action.Play when song.Music.loadState == AudioDataLoadState.Loaded:
                    var chart = song.Charts[autoChart];
                    autoMenu.Hide();
                    entry.gameObject.SetActive(false);
                    game.StartAutoPlay(chart.Map, song.Music, chart.Map.Title,
                        Metres(stepValue == 0 ? DefaultStep : stepValue), Metres(reachStep), freeView);
                    return true;
            }
            return false;
        }

        internal bool OpenWorkshop()
        {
            if (!atHome || !anchored || applicationPaused || game.State != SessionState.Ready || !ReadTracking(out float floor) || originChanged)
                return false;
            HideHome();
            var field = RhythmRoomArea.FreeWorkshop(game.head.position, game.head.eulerAngles.y, floor);
            workshop = new RhythmWorkshop(game, field, StartWorkshopTest);
            ApplyBackground();
            return true;
        }

        bool StartWorkshopTest(Beatmap map, AudioClip clip)
        {
            if (!game.StartRoomChart(map, clip, map.Title, 0, Metres(reachStep), workshop.Area, Vector2.zero, .05f)) return false;
            workshopTesting = true;
            panel.gameObject.SetActive(false);
            return true;
        }

        internal bool UpdateWorkshop(WorkshopHandInput left, WorkshopHandInput right, bool playPause, bool togglePanel,
            Vector2 stick, bool replay, bool back, bool recallPanel = false)
        {
            bool tracked = ReadTracking(out _);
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
            workshop.Update(left, right, tracked, playPause, togglePanel, stick, recallPanel, back);
            if (workshop.ExitRequested)
            {
                CloseWorkshop();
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

        void DisplaySettings(Song song, double now)
        {
            CloseSettings();
            if (song == null) return;
            settingsSong = song;
            var pose = new Pose(area.NoteOrigin(song.Anchor, eyeHeight), song.Poster.rotation);
            preview = new RhythmSettingsPreview(presentation.transform, pose, game.leftMaterial,
                song.Current.Map.ApproachSeconds, NoteRadius, area.Origin.y);
            ConfigurePreview(now);
            panel.SetParent(presentation.transform, false);
        }

        void ConfigurePreview(double now) => preview.Configure(Metres(stepValue), Metres(reachStep), NoteRadius,
            NoteHeightOffset, ScrollSpeed, now);

        void CloseSettings()
        {
            if (preview != null)
            {
                panel.SetParent(game.head, false);
                panel.localRotation = Quaternion.identity;
                panel.localScale = Vector3.one * .0014f;
                preview.Dispose();
                preview = null;
            }
            editing = false;
            settingsSong = null;
            settingsText = null;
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

        static int ScrollSpeedTenths => Mathf.Clamp(PlayerPrefs.GetInt(ScrollSpeedPreference, 10), MinScrollSpeed, MaxScrollSpeed);

        internal static double ScrollSpeed => ScrollSpeedTenths / 10d;

        internal static float TapPredictionSeconds(float sceneDefault) => PlayerPrefs.HasKey(PredictionPreference)
            ? Mathf.Clamp(PlayerPrefs.GetInt(PredictionPreference), 0, MaxPredictionCentiseconds) / 100f : sceneDefault;

        string SettingsText()
        {
            var lines = new string[Rows.Length];
            for (int index = 0; index < lines.Length; index++)
                lines[index] = (editing && index == row ? "> " : "  ") + SettingText(Rows[index]);
            return string.Join("\n", lines);
        }

        string SpeedSettingText()
        {
            double speed = ScrollSpeed;
            string label = $"流速（全曲）   {speed:0.0} 倍";
            if (settingsSong == null) return label;
            double lead = settingsSong.Current.Map.ApproachSeconds / speed;
            return label + $"（音符与原地转向渐显 {lead:0.00} 秒    通道 {MovementCorridor.LeadSeconds(lead):0.00} 秒）";
        }

        string SettingText(Setting setting) => setting switch
        {
            Setting.Step => $"步长（全曲）   {Metres(stepValue):0.00} 米/格",
            Setting.Reach => $"伸手距离（全曲）   {Metres(reachStep):0.00} 米",
            Setting.Radius => $"音符半径（全曲）   {noteRadiusMillimetres / 10f:0.0} 厘米",
            Setting.Speed => SpeedSettingText(),
            Setting.Vibration => $"振动强度   {Mathf.RoundToInt(game.hitFeedbackSettings.masterStrength * 100)}%",
            Setting.Height => $"音符高度（全曲）   {NoteHeightOffsetCentimetres:+0;-0;0} 厘米",
            Setting.Ray => $"点击预测射线   {(game.showTapPredictionRay ? "开启" : "关闭")}",
            Setting.Background => "背景（全局）   " + (realityBackground ? realityBackgroundAvailable ? "现实透视" : "透视不可用" : "黑色网格"),
            Setting.Prediction => $"点击预测时长（全曲）   {TapPredictionSeconds(game.tapPredictionSeconds):0.00} 秒",
            Setting.Thickness => $"滑击判定厚度（全曲）   {flickThicknessCentimetres} 厘米",
            Setting.HoldJudgement => $"长按判定厚度（全曲）   {holdJudgementCentimetres} 厘米",
            Setting.Angle => $"滑击方向容差（全曲）   {flickAngleDegrees}°",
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

        void Adjust(Vector2Int direction, double now)
        {
            if (direction == Vector2Int.zero) return;
            settingsText = null;
            notice = null;
            if (direction.y != 0)
            {
                row = Mathf.Clamp(row - direction.y, 0, Rows.Length - 1);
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
                case Setting.Speed:
                    ChangePreference(ScrollSpeedPreference, ScrollSpeedTenths, delta, MinScrollSpeed, MaxScrollSpeed);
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
                    realityBackground = !realityBackground;
                    PlayerPrefs.SetInt(RealityBackgroundPreference, realityBackground ? 1 : 0);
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
            if (preview != null) ConfigurePreview(now);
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
                difficulty.Selection.enabled = difficulty.Supported && difficulty.ChartIndex == song.Selected;
            }
        }

        void Measure(bool confirm, float floor)
        {
            if (!realityBackgroundAvailable || applicationPaused)
            {
                Show(true, $"场地校准  /  {corners + 1} / 3", "请停在原地，看清周围环境后再移动",
                    applicationPaused ? "校准已暂停" : "环境透视暂不可用，正在重试");
                return;
            }
            var position = game.head.position;
            position.y = floor;
            if (confirm && corners < 3)
            {
                if (corners < 2)
                {
                    measuredCorners[corners] = position;
                    eyeHeight = game.head.position.y - floor;
                    DrawMarker(cornerMarkers[corners], position + Vector3.up * .012f, .15f, Quaternion.identity);
                    corners++;
                    notice = null;
                }
                else if (RhythmRoomArea.TryMeasure(measuredCorners[0], measuredCorners[1], position, out area))
                {
                    measuredCorners[2] = position;
                    DrawMarker(cornerMarkers[2], position + Vector3.up * .012f, .15f, area.Rotation);
                    corners = 3;
                    DrawOutline();
                    PlacePosters();
                    locked = true;
                    SetCalibrationLayout(false);
                    panel.gameObject.SetActive(false);
                    ApplyBackground();
                    notice = null;
                    foreach (var marker in cornerMarkers) marker.enabled = false;
                    outline.enabled = true;
                    return;
                }
                else notice = "请重新选点，两边应接近直角且各长至少 2 米";
            }
            for (int index = 0; index < cornerMarkers.Length; index++)
                cornerMarkers[index].enabled = !locked && index < corners;
            outline.enabled = corners == 3;
            string instruction = corners == 0 ? "看清周围后，在安全边界内侧选第一个角" :
                corners == 1 ? "在边界内选第二个角，与第一点相距至少 2 米" :
                "在边界内选第三个角，使两条边形成直角";
            string mark = corners == 0 ? "A 标记角点    B 边界引导" : "A 标记下一个角    B 重置";
            Show(true, $"场地校准  /  {corners + 1} / 3", notice ?? instruction,
                $"{mark}      Y 主菜单");
        }

        void PlacePosters()
        {
            var interior = area.Interior;
            var axis = interior.width >= interior.height ? Vector2.right : Vector2.up;
            posters = new GameObject("Song posters");
            posters.transform.SetParent(presentation.transform, false);
            for (int index = 0; index < songs.Length; index++)
            {
                var song = songs[index];
                float centeredIndex = index - (songs.Length - 1) * .5f;
                song.PreferredAnchor = interior.center + axis * (centeredIndex * SongStartSpacing);
                song.Poster = MakePoster(song);
                song.Beacon = new RhythmPositionBeacon(presentation.transform, game.neutralMaterial, song.Title + " position beacon");
            }
            UpdateSongPositions();
        }

        void UpdateSongPositions()
        {
            foreach (var song in songs)
            {
                var offset = RhythmRoomArea.Horizontal(song.Facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
                for (int index = 0; index < song.Charts.Length; index++)
                {
                    var footprint = RhythmRoomArea.Footprint(song.Charts[index].Map, Metres(stepValue), Metres(reachStep), game.countdownSeconds);
                    song.Footprint = index == 0 ? footprint : RhythmRoomArea.Union(song.Footprint, footprint);
                }
                song.Fits = area.TryGetAnchorBounds(song.Footprint, offset, out song.AnchorBounds);
                if (!song.Fits && !area.TryGetAnchorBounds(default, offset, out song.AnchorBounds))
                    song.AnchorBounds = (area.Interior.min, area.Interior.max);
                song.Anchor = RhythmRoomArea.ClampToBounds(song.AnchorBounds, song.PreferredAnchor);
            }

            RhythmRoomArea.SeparateAnchors(songs[0].AnchorBounds, songs[1].AnchorBounds, SongStartSpacing,
                ref songs[0].Anchor, ref songs[1].Anchor);

            foreach (var song in songs)
            {
                var offset = RhythmRoomArea.Horizontal(song.Facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
                song.Anchor = RhythmRoomArea.ConstrainAnchor(song.AnchorBounds, song.Anchor);
                var posterPosition = area.ToWorld(song.Anchor + offset, Mathf.Max(.85f, eyeHeight - .13f));
                song.Poster.SetPositionAndRotation(posterPosition, area.Rotation * song.Facing);
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
            }
        }

        bool Start(Song song)
        {
            StopPreview();
            var chart = song.Current;
            if (!game.StartRoomChart(chart.Map, song.Music, $"{song.Title}  /  {chart.Level}", Metres(stepValue), Metres(reachStep), area, song.Anchor, eyeHeight))
            { Show(true, song.Current.Map.Title, "正在加载音频", "A 重试"); return false; }
            playingSong = song;
            centeredSong = focused = null;
            CloseSettings();
            // The lobby shafts must not follow the trail over the walking corridor.
            HideBeacons();
            foreach (var candidate in songs)
                candidate.Poster.gameObject.SetActive(candidate == song);
            posterExitTime = 0;
            UpdatePosterExit(0);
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
                song.Flash.color = Color.clear;
                song.PosterGroup.alpha = 1;
                song.Poster.localScale = Vector3.one * PosterScale;
                song.FocusFrame.SetActive(false);
                song.Poster.gameObject.SetActive(true);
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
                workshop?.Suspend();
            }
            else ApplyBackground();
        }

        void UpdateLobbyBeacons(float deltaTime)
        {
            Vector2 player = area.ToRoom(game.head.position);
            Song next = null;
            float nearest = float.PositiveInfinity;
            if (area.ContainsLocal(player))
                foreach (var song in songs)
                {
                    float distance = Vector2.Distance(player, song.Anchor);
                    float radius = song == centeredSong ? RhythmRoomArea.CenterExitRadius : RhythmRoomArea.CenterEntryRadius;
                    if (distance <= radius && distance < nearest) { nearest = distance; next = song; }
                }
            centeredSong = next;
            foreach (var song in songs)
            {
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
                song.Beacon.UpdateLobby(Vector2.Distance(player, song.Anchor), deltaTime, song == centeredSong);
            }
        }

        void HideBeacons()
        {
            foreach (var song in songs)
                song.Beacon?.SetVisible(false);
        }

        void ResetCalibration(bool keepConfirmation = false)
        {
            StopPreview();
            CloseSettings();
            // Setting up a system boundary can recenter the headset before the first corner.
            notice = originChanged && corners > 0 ? "追踪原点已变更，请在边界内重新选第一个角" : null;
            originChanged = false;
            corners = 0; locked = false; focused = centeredSong = null;
            boundaryConfirmed = keepConfirmation;
            boundaryGuide.Hide();
            panel.gameObject.SetActive(false);
            SetCalibrationLayout(true);
            ApplyBackground();
            playingSong = null;
            outline.enabled = false;
            foreach (var marker in cornerMarkers) marker.enabled = false;
            foreach (var song in songs)
            {
                song.Beacon?.Dispose();
                song.Beacon = null;
            }
            if (posters) { posters.SetActive(false); Object.Destroy(posters); posters = null; }
        }

        void SetCalibrationLayout(bool measuring)
        {
            // Keep the centre of the view clear while walking. The settings panel needs its full height.
            panel.sizeDelta = measuring ? new Vector2(740, 144) : new Vector2(860, 420);
            backdrop.color = new Color(.025f, .035f, .045f, measuring ? .72f : .94f);
            title.rectTransform.anchoredPosition = new Vector2(0, measuring ? 44 : 176);
            title.fontSize = measuring ? 26 : 34;
            body.rectTransform.anchoredPosition = new Vector2(0, measuring ? 0 : 6);
            controls.rectTransform.anchoredPosition = new Vector2(0, measuring ? -44 : -175);
        }

        void Show(bool visible, string heading, string status, string actions)
        {
            panel.gameObject.SetActive(visible);
            if (settingsSong != null)
            {
                var poster = settingsSong.Poster;
                panel.localScale = Vector3.one * .00070f;
                var position = poster.position + poster.right * .61f + poster.forward * .04f;
                position.y = game.head.TransformPoint(PanelPosition).y;
                panel.SetPositionAndRotation(position, poster.rotation);
            }
            else panel.localPosition = PanelPosition;
            bool showingSettings = editing || settingsSong != null;
            title.text = heading; body.text = status; body.fontSize = showingSettings ? 21 : 28;
            body.lineSpacing = showingSettings ? .9f : 1;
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
            var canvas = Canvas(song.Title + " poster", posters.transform, 512, 730);
            canvas.localScale = Vector3.one * PosterScale;
            song.PosterGroup = canvas.gameObject.AddComponent<CanvasGroup>();
            var cover = new GameObject("Cover", typeof(RectTransform), typeof(RawImage));
            cover.transform.SetParent(canvas, false);
            var rect = cover.GetComponent<RectTransform>();
            float ratio = (float)song.Cover.width / song.Cover.height;
            rect.sizeDelta = ratio >= 1 ? new Vector2(512, 512 / ratio) : new Vector2(512 * ratio, 512);
            rect.anchoredPosition = new Vector2(0, 45);
            cover.GetComponent<RawImage>().texture = song.Cover;
            song.Label = RhythmStage.MakeText("Song", canvas, new Vector2(0, -254), 32, Color.white);
            song.Label.rectTransform.sizeDelta = new Vector2(510, 62);
            song.Label.text = song.Title;

            song.DifficultyOptions = new GameObject("Difficulty options", typeof(RectTransform));
            song.DifficultyOptions.transform.SetParent(canvas, false);
            var optionsRect = song.DifficultyOptions.GetComponent<RectTransform>();
            optionsRect.sizeDelta = new Vector2(500, 54);
            optionsRect.anchoredPosition = new Vector2(0, -327);
            float spacing = 10;
            float badgeWidth = Mathf.Min(240, (500 - spacing * (song.PosterDifficulties.Length - 1)) /
                song.PosterDifficulties.Length);
            float rowWidth = badgeWidth * song.PosterDifficulties.Length + spacing * (song.PosterDifficulties.Length - 1);
            float firstX = -rowWidth * .5f + badgeWidth * .5f;
            for (int index = 0; index < song.PosterDifficulties.Length; index++)
            {
                var difficulty = song.PosterDifficulties[index];
                var badge = new GameObject($"Difficulty {difficulty.Rating}", typeof(RectTransform), typeof(Image));
                badge.transform.SetParent(song.DifficultyOptions.transform, false);
                var badgeRect = badge.GetComponent<RectTransform>();
                badgeRect.sizeDelta = new Vector2(badgeWidth, 48);
                badgeRect.anchoredPosition = new Vector2(firstX + index * (badgeWidth + spacing), 0);
                difficulty.Background = badge.GetComponent<Image>();
                difficulty.Background.raycastTarget = false;
                difficulty.Selection = badge.AddComponent<Outline>();
                difficulty.Selection.effectColor = Accent;
                difficulty.Selection.effectDistance = new Vector2(3, 3);
                difficulty.Selection.enabled = false;
                difficulty.Label = RhythmStage.MakeText("Rating", badgeRect, Vector2.zero, 24, Color.white);
                string rating = difficulty.Rating;
                if (rating == "✝️" || rating == "✝")
                    rating = difficulty.Label.font.HasCharacter('✝') ? "✝" : "†";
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
            UpdatePosterDifficulties(song);
            song.DifficultyOptions.SetActive(false);
            var frame = new GameObject("Focus frame", typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(canvas, false);
            frame.sizeDelta = canvas.sizeDelta;
            PosterOverlay("Left", frame, Vector2.zero, Vector2.up, new Vector2(6, 0), Accent);
            PosterOverlay("Right", frame, Vector2.right, Vector2.one, new Vector2(6, 0), Accent);
            PosterOverlay("Top", frame, Vector2.up, Vector2.one, new Vector2(0, 6), Accent);
            PosterOverlay("Bottom", frame, Vector2.zero, Vector2.right, new Vector2(0, 6), Accent);
            song.FocusFrame = frame.gameObject;
            song.FocusFrame.SetActive(false);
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

        static void DrawMarker(LineRenderer line, Vector3 position, float size, Quaternion rotation)
        {
            var right = rotation * Vector3.right * size;
            var forward = rotation * Vector3.forward * size;
            line.SetPositions(new[] { position + forward, position + right, position - forward, position - right });
        }

        public void Dispose()
        {
            home.Dispose();
            grid.Dispose();
            autoMenu?.Dispose();
            CloseWorkshop();
            StopPreview();
            CloseSettings();
            if (tracking != null) tracking.trackingOriginUpdated -= OnOriginChanged;
            setPassthrough(false);
            boundaryGuide.Dispose();
            foreach (var song in songs)
                song.Beacon?.Dispose();
            Object.Destroy(panel.gameObject);
            Object.Destroy(presentation);
        }
    }
}
