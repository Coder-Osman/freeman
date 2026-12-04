using System;
using System.Collections.Generic;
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
        const string RealityBackgroundPreference = "Freeman.Room.RealityBackground";
        const string ScrollSpeedPreference = "Freeman.Room.ScrollSpeedTenths";
        const string PredictionPreference = "Freeman.Room.TapPredictionCentiseconds";
        const string FlickThicknessPreference = "Freeman.Room.FlickThicknessCentimetres";
        const string FlickAnglePreference = "Freeman.Room.FlickDirectionToleranceDegrees";
        const int MinScrollSpeed = 5, MaxScrollSpeed = 30, MaxPredictionCentiseconds = 50;
        const int DefaultFlickThicknessCentimetres = 25, MinFlickThicknessCentimetres = 5, MaxFlickThicknessCentimetres = 50;
        const int DefaultFlickAngleDegrees = 60, MinFlickAngleDegrees = 15, MaxFlickAngleDegrees = 90;
        static readonly Color Accent = new Color(.46f, .95f, .81f);
        static readonly Color Amber = new Color(1, .78f, .38f);

        sealed class Chart
        {
            public readonly string Level;
            public readonly Beatmap Map;
            public Chart(string level, Beatmap map) { Level = level; Map = map; }
        }

        sealed class Song
        {
            public readonly string Title;
            public readonly AudioClip Music;
            public readonly Texture2D Cover;
            public readonly Chart[] Charts;
            public Vector2 Anchor;
            public Vector2 PreferredAnchor;
            public Text Label;
            public RectTransform Poster;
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
            }

            static T Load<T>(string path) where T : Object => Resources.Load<T>(path) is T asset
                ? asset : throw new InvalidOperationException("Missing song asset: " + path);
        }

        readonly RhythmGame game;
        readonly XROrigin origin;
        readonly Song[] songs;
        readonly GameObject presentation;
        readonly RectTransform panel;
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
        int flickAngleDegrees = Mathf.Clamp(PlayerPrefs.GetInt(FlickAnglePreference, DefaultFlickAngleDegrees),
            MinFlickAngleDegrees, MaxFlickAngleDegrees);
        bool realityBackground = PlayerPrefs.GetInt(RealityBackgroundPreference, 0) != 0;
        bool realityBackgroundAvailable = true;
        bool locked, originChanged, settings, stickReleased = true;
        float eyeHeight;
        Song focused;
        Song playingSong;
        Song settingsSong;
        string notice;

        public RhythmRoom(RhythmGame game)
        {
            this.game = game;
            origin = game.head.GetComponentInParent<XROrigin>();
            songs = new[] {
                new Song("Gekkou", "GEKKOU", ("freedom", "13+")),
                new Song("UmiyuriKaiteitan", "UMIYURI KAITEITAN", ("constraint", "6"), ("freedom", "13"))
            };
            presentation = new GameObject("Freeman Room (Runtime)");
            presentation.transform.SetParent(game.transform, false);
            outline = MakeLine("Measured perimeter", presentation.transform, .026f, Accent);
            for (int index = 0; index < cornerMarkers.Length; index++)
                cornerMarkers[index] = MakeLine($"Corner {index + 1}", presentation.transform, .023f, Accent);
            panel = Canvas("Room instructions", game.head, 860, 380);
            panel.localPosition = new Vector3(0, .32f, 1.45f);
            panel.localScale = Vector3.one * .0014f;
            var background = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(panel, false);
            background.GetComponent<RectTransform>().sizeDelta = panel.sizeDelta;
            background.GetComponent<Image>().color = new Color(.025f, .035f, .045f, .94f);
            title = RhythmStage.MakeText("Heading", panel, new Vector2(0, 146), 34, Accent);
            body = RhythmStage.MakeText("Status", panel, new Vector2(0, 6), 28, Color.white);
            controls = RhythmStage.MakeText("Actions", panel, new Vector2(0, -145), 24, Amber);
            ResetCalibration();
        }

        static float Metres(int step) => step * .05f;

        bool ReadTracking(out float floor)
        {
            floor = origin == null ? game.transform.position.y : origin.transform.position.y;
            if (game.RoomPreview) return true;
            if (tracking == null || !tracking.running)
            {
                if (tracking != null)
                { tracking.trackingOriginUpdated -= OnOriginChanged; originChanged = true; }
                SubsystemManager.GetSubsystems(subsystems);
                tracking = subsystems.Find(subsystem => subsystem.running);
                if (tracking != null) tracking.trackingOriginUpdated += OnOriginChanged;
            }
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return origin != null && tracking != null && tracking.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor &&
                device.TryGetFeatureValue(CommonUsages.isTracked, out bool valid) && valid &&
                device.TryGetFeatureValue(CommonUsages.trackingState, out var state) &&
                (state & (InputTrackingState.Position | InputTrackingState.Rotation)) == (InputTrackingState.Position | InputTrackingState.Rotation);
        }

        void OnOriginChanged(XRInputSubsystem subsystem) => originChanged = true;

        public static bool Passthrough(bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!ByteDance.PICO.OpenXR.PassthroughFeature.isExtensionEnable ||
                !ByteDance.PICO.OpenXR.PassthroughFeature.IsPassthroughSupported()) return false;
            ByteDance.PICO.OpenXR.PassthroughFeature.EnableVideoSeeThrough = enabled;
            return ByteDance.PICO.OpenXR.PassthroughFeature.EnableVideoSeeThrough == enabled;
#else
            return true;
#endif
        }

        void ApplyBackground()
        {
            if (!realityBackground)
            {
                Passthrough(false);
                realityBackgroundAvailable = true;
                return;
            }
            realityBackgroundAvailable = Passthrough(true);
            if (!realityBackgroundAvailable)
            {
                Passthrough(false);
                notice = "Passthrough unavailable; using black grid";
            }
        }

        public bool Update(bool confirm, bool back, bool pause, Vector2 stick)
        {
            bool tracked = ReadTracking(out float floor);
            if (originChanged)
            {
                originChanged = false;
                game.LeaveRoomChart();
                ResetCalibration();
                notice = "Tracking origin changed. Measure the room again.";
                return false;
            }
            if (game.State == SessionState.Finished)
            {
                notice = $"CHART COMPLETE  /  {game.Judge.Score:000000}";
                game.LeaveRoomChart();
                playingSong = null;
            }
            ApplyBackground();
            if (game.State == SessionState.Playing || game.State == SessionState.Paused)
            {
                bool inside = tracked && RhythmRoomArea.Contains(area.Area, area.ToRoom(game.head.position));
                if (game.State == SessionState.Playing && (!inside || pause)) game.TogglePause();
                else if (game.State == SessionState.Paused)
                {
                    if (back) { game.LeaveRoomChart(); playingSong = null; return false; }
                    if (inside && pause) game.TogglePause();
                }
                bool stopped = game.State == SessionState.Paused;
                UpdateGameplayBeacons(tracked, Time.unscaledDeltaTime, stopped);
                Show(stopped && !inside, "PAUSED", tracked ? "Return to the measured area" : "Waiting for position tracking", "X  Resume     B  Lobby");
                outline.enabled = stopped && tracked;
                return true;
            }

            if (!tracked)
            {
                if (posters) posters.SetActive(false);
                outline.enabled = false;
                foreach (var marker in cornerMarkers) marker.enabled = false;
                HideBeacons();
                Show(true, "ROOM CHECK", "Waiting for floor and headset tracking", "");
                return false;
            }
            if (!locked)
            {
                Measure(confirm, back, floor);
                return false;
            }

            outline.enabled = true;
            posters.SetActive(true);
            Song near = null;
            float nearest = float.PositiveInfinity;
            foreach (var song in songs)
            {
                float distance = Vector2.Distance(area.ToRoom(game.head.position), song.Anchor);
                bool eligible = area.CanStart(game.head.position, game.head.forward, song.Anchor, song.Facing);
                if (eligible && distance < nearest) { nearest = distance; near = song; }
                song.Label.color = eligible ? Accent : Color.white;
                song.Label.text = $"{song.Title}   /   {song.Current.Level}";
            }
            focused = near;
            if (back)
            {
                settings = !settings;
                settingsSong = settings ? near : null;
                row = 0;
                stickReleased = false;
                notice = null;
            }
            if (settings)
            {
                Adjust(stick);
                UpdateSongPositions();
                if (confirm)
                {
                    settings = false;
                    settingsSong = null;
                }
                UpdateLobbyBeacons(Time.unscaledDeltaTime);
                Show(true, "SETTINGS", SettingsText(), "Stick  Adjust     A  Done     B  Close");
                return false;
            }
            if (pause)
            {
                ResetCalibration();
                return false;
            }
            if (focused == null)
            {
                UpdateLobbyBeacons(Time.unscaledDeltaTime);
                Show(true, "FREEMAN", notice ?? "Choose a song at its floor marker", "A  Select     B  Settings     X  Measure again");
                return false;
            }
            var chart = focused.Current;
            if (confirm)
            {
                var footprint = RhythmRoomArea.Footprint(chart.Map, Metres(stepValue), Metres(reachStep), game.countdownSeconds);
                var posterOffset = RhythmRoomArea.Horizontal(focused.Facing * Vector3.forward) * RhythmRoomArea.PosterDistance;
                if (area.TryFitAnchor(footprint, focused.Anchor, posterOffset, out var fittedAnchor) &&
                    Vector2.Distance(fittedAnchor, focused.Anchor) < .001f) return Start(focused);
                notice = focused.Fits
                    ? "Walk to the updated floor marker to start."
                    : $"Chart needs {footprint.width:0.0} x {footprint.height:0.0} m. Reduce Step or Reach in Settings.";
            }
            UpdateLobbyBeacons(Time.unscaledDeltaTime);
            if (!confirm) Show(true, $"{focused.Title}  /  {chart.Level}", notice ??
                $"Step {Metres(stepValue):0.00} m/cell    Reach {Metres(reachStep):0.00} m", "A  Start     B  Settings");
            return false;
        }

        string Cursor(int value) => value == row ? ">" : " ";

        internal static float NoteRadius => Mathf.Clamp(PlayerPrefs.GetInt(NoteRadiusPreference, DefaultNoteRadiusMillimetres),
            MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres) / 1000f;

        internal static float FlickHitRadius => Mathf.Clamp(PlayerPrefs.GetInt(FlickThicknessPreference, DefaultFlickThicknessCentimetres),
            MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres) / 100f;

        internal static float FlickDirectionToleranceDegrees => Mathf.Clamp(PlayerPrefs.GetInt(FlickAnglePreference, DefaultFlickAngleDegrees),
            MinFlickAngleDegrees, MaxFlickAngleDegrees);

        static int ScrollSpeedTenths
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(ScrollSpeedPreference, 10), MinScrollSpeed, MaxScrollSpeed);
            set => PlayerPrefs.SetInt(ScrollSpeedPreference, Mathf.Clamp(value, MinScrollSpeed, MaxScrollSpeed));
        }

        internal static double ScrollSpeed => ScrollSpeedTenths / 10d;

        internal static float TapPredictionSeconds(float sceneDefault) => PlayerPrefs.HasKey(PredictionPreference)
            ? Mathf.Clamp(PlayerPrefs.GetInt(PredictionPreference), 0, MaxPredictionCentiseconds) / 100f : sceneDefault;

        string SettingsText()
        {
            string background = realityBackground
                ? realityBackgroundAvailable ? "REALITY" : "REALITY UNAVAILABLE"
                : "BLACK GRID";
            string values = $"{Cursor(0)} Step (all songs)   {Metres(stepValue):0.00} m/cell\n{Cursor(1)} Reach (all songs)   {Metres(reachStep):0.00} m\n{Cursor(2)} Note radius (all songs)   {noteRadiusMillimetres / 10f:0.0} cm\n{Cursor(3)} Tap prediction ray   {(game.showTapPredictionRay ? "ON" : "OFF")}\n{Cursor(4)} Background (global)   {background}";
            double speed = ScrollSpeed;
            values += $"\n{Cursor(5)} Scroll speed (all songs)   {speed:0.0}x";
            if (settingsSong != null) values += $"   ({settingsSong.Current.Map.ApproachSeconds / speed:0.00} s fade-in)";
            values += $"\n{Cursor(6)} Tap prediction k (all songs)   {TapPredictionSeconds(game.tapPredictionSeconds):0.00} s";
            values += $"\n{Cursor(7)} Flick thickness (all songs)   {flickThicknessCentimetres} cm";
            values += $"\n{Cursor(8)} Flick direction tolerance (all songs)   {flickAngleDegrees}°";
            if (settingsSong != null && settingsSong.Charts.Length > 1)
                values += $"\n{Cursor(9)} {settingsSong.Title} difficulty   {settingsSong.Current.Level}";
            return values;
        }

        void Adjust(Vector2 stick)
        {
            if (stick.sqrMagnitude < .16f) { stickReleased = true; return; }
            if (!stickReleased || stick.sqrMagnitude < .49f) return;
            stickReleased = false;
            notice = null;
            if (Mathf.Abs(stick.y) > Mathf.Abs(stick.x))
                row = Mathf.Clamp(row - Math.Sign(stick.y), 0, settingsSong != null && settingsSong.Charts.Length > 1 ? 9 : 8);
            else if (row == 0) stepValue = Mathf.Clamp(stepValue + Math.Sign(stick.x), MinStep, MaxStep);
            else if (row == 1) reachStep = Mathf.Clamp(reachStep + Math.Sign(stick.x), MinReach, MaxStep);
            else if (row == 2) noteRadiusMillimetres = Mathf.Clamp(noteRadiusMillimetres + Math.Sign(stick.x) * NoteRadiusIncrementMillimetres,
                MinNoteRadiusMillimetres, MaxNoteRadiusMillimetres);
            else if (row == 3) game.showTapPredictionRay = !game.showTapPredictionRay;
            else if (row == 4)
            {
                realityBackground = !realityBackground;
                ApplyBackground();
            }
            else if (row == 5) ScrollSpeedTenths += Math.Sign(stick.x);
            else if (row == 6)
            {
                int current = Mathf.RoundToInt(100 * TapPredictionSeconds(game.tapPredictionSeconds));
                PlayerPrefs.SetInt(PredictionPreference, Mathf.Clamp(current + Math.Sign(stick.x), 0, MaxPredictionCentiseconds));
            }
            else if (row == 7)
                flickThicknessCentimetres = Mathf.Clamp(flickThicknessCentimetres + Math.Sign(stick.x),
                    MinFlickThicknessCentimetres, MaxFlickThicknessCentimetres);
            else if (row == 8)
                flickAngleDegrees = Mathf.Clamp(flickAngleDegrees + Math.Sign(stick.x) * 5,
                    MinFlickAngleDegrees, MaxFlickAngleDegrees);
            else if (row == 9 && settingsSong != null)
                settingsSong.Selected = Mathf.Clamp(settingsSong.Selected + Math.Sign(stick.x), 0, settingsSong.Charts.Length - 1);
            PlayerPrefs.SetInt(StepPreference, stepValue);
            PlayerPrefs.SetInt(ReachPreference, reachStep);
            PlayerPrefs.SetInt(NoteRadiusPreference, noteRadiusMillimetres);
            PlayerPrefs.SetInt(FlickThicknessPreference, flickThicknessCentimetres);
            PlayerPrefs.SetInt(FlickAnglePreference, flickAngleDegrees);
            PlayerPrefs.SetInt(RealityBackgroundPreference, realityBackground ? 1 : 0);
            PlayerPrefs.Save();
        }

        void Measure(bool confirm, bool back, float floor)
        {
            if (back) ResetCalibration();
            var position = game.head.position;
            position.y = floor;
            if (confirm && !back && corners < 3)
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
                    notice = null;
                    foreach (var marker in cornerMarkers) marker.enabled = false;
                }
                else notice = "Use three corners with a near-right angle; both sides must be at least 2 m.";
            }
            for (int index = 0; index < cornerMarkers.Length; index++)
                cornerMarkers[index].enabled = !locked && index < corners;
            outline.enabled = corners == 3;
            string instruction = corners == 0 ? "First corner\nMark one corner of the clear area" :
                corners == 1 ? "Second corner\nMark a corner along one side" :
                "Third corner\nFrom the first corner, mark the other side";
            Show(true, $"ROOM CHECK   /   {Mathf.Min(corners + 1, 3)} OF 3", notice ?? instruction,
                corners == 0 ? "A  Mark corner" : "A  Mark next corner     B  Reset");
        }

        void PlacePosters()
        {
            var interior = area.Interior;
            var axis = interior.width >= interior.height ? Vector2.right : Vector2.up;
            float span = axis.x != 0 ? interior.width : interior.height;
            float separation = Mathf.Min(1.2f, Mathf.Max(0, span - .32f));
            posters = new GameObject("Song posters");
            posters.transform.SetParent(presentation.transform, false);
            for (int index = 0; index < songs.Length; index++)
            {
                var song = songs[index];
                float centeredIndex = index - (songs.Length - 1) * .5f;
                song.PreferredAnchor = interior.center + axis * (centeredIndex * separation);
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
                var footprint = RhythmRoomArea.Footprint(song.Current.Map, Metres(stepValue), Metres(reachStep), game.countdownSeconds);
                song.Fits = area.TryFitAnchor(footprint, song.PreferredAnchor, offset, out var anchor);
                song.Anchor = song.Fits ? anchor : new Vector2(
                    Mathf.Clamp(song.PreferredAnchor.x, area.Area.xMin, area.Area.xMax),
                    Mathf.Clamp(song.PreferredAnchor.y, area.Area.yMin, area.Area.yMax));
                var posterPosition = area.ToWorld(song.Anchor + offset, Mathf.Max(.85f, eyeHeight - .13f));
                song.Poster.SetPositionAndRotation(posterPosition, area.Rotation * song.Facing);
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
            }
        }

        bool Start(Song song)
        {
            var chart = song.Current;
            if (!game.StartRoomChart(chart.Map, song.Music, song.Title, Metres(stepValue), Metres(reachStep), area, song.Anchor, eyeHeight))
            { Show(true, song.Title, "Loading audio", "A  Retry"); return false; }
            playingSong = song;
            foreach (var candidate in songs)
                candidate.Beacon.SetVisible(candidate == song);
            posters.SetActive(false);
            outline.enabled = false;
            panel.gameObject.SetActive(false);
            ApplyBackground();
            return true;
        }

        void UpdateLobbyBeacons(float deltaTime)
        {
            Vector2 player = area.ToRoom(game.head.position);
            foreach (var song in songs)
            {
                song.Beacon.SetFloorPosition(area.ToWorld(song.Anchor, .012f));
                song.Beacon.Update(true, Vector2.Distance(player, song.Anchor), deltaTime, false);
            }
        }

        void UpdateGameplayBeacons(bool tracked, float deltaTime, bool paused)
        {
            foreach (var song in songs)
            {
                if (song != playingSong || !tracked || game.Map == null)
                {
                    song.Beacon.SetVisible(false);
                    continue;
                }

                double beat = System.Math.Max(game.Map.StartBeat, game.Map.SecondsToBeat(game.SongSeconds));
                Vector3 movement = game.Map.TrailPosition(beat, game.Stride) -
                    game.Map.TrailPosition(game.Map.StartBeat, game.Stride);
                Vector2 roomPosition = song.Anchor + RhythmRoomArea.Horizontal(movement);
                song.Beacon.SetFloorPosition(area.ToWorld(roomPosition, .012f));
                float distance = Vector2.Distance(area.ToRoom(game.head.position), roomPosition);
                song.Beacon.Update(true, distance, deltaTime, paused);
            }
        }

        void HideBeacons()
        {
            foreach (var song in songs)
                song.Beacon?.SetVisible(false);
        }

        void ResetCalibration()
        {
            corners = 0; locked = settings = false; focused = settingsSong = null; notice = null;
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

        void Show(bool visible, string heading, string status, string actions)
        {
            panel.gameObject.SetActive(visible);
            panel.localPosition = focused != null && game.State == SessionState.Ready
                ? new Vector3(0, .68f, 1.45f) : new Vector3(0, .32f, 1.45f);
            title.text = heading; body.text = status; body.fontSize = heading == "SETTINGS" ? 22 : 28; controls.text = actions;
        }

        RectTransform MakePoster(Song song)
        {
            var canvas = Canvas(song.Title + " poster", posters.transform, 512, 630);
            float scale = 2 * RhythmRoomArea.PosterHalfWidth / 512;
            canvas.localScale = Vector3.one * scale;
            var cover = new GameObject("Cover", typeof(RectTransform), typeof(RawImage));
            cover.transform.SetParent(canvas, false);
            var rect = cover.GetComponent<RectTransform>();
            float ratio = (float)song.Cover.width / song.Cover.height;
            rect.sizeDelta = ratio >= 1 ? new Vector2(512, 512 / ratio) : new Vector2(512 * ratio, 512);
            rect.anchoredPosition = new Vector2(0, 45);
            cover.GetComponent<RawImage>().texture = song.Cover;
            song.Label = RhythmStage.MakeText("Song", canvas, new Vector2(0, -254), 32, Color.white);
            song.Label.rectTransform.sizeDelta = new Vector2(510, 62);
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
            Rect rect = area.Area;
            outline.SetPositions(new[] { area.ToWorld(rect.min, .012f), area.ToWorld(new Vector2(rect.xMax, rect.yMin), .012f),
                area.ToWorld(rect.max, .012f), area.ToWorld(new Vector2(rect.xMin, rect.yMax), .012f) });
        }

        static void DrawMarker(LineRenderer line, Vector3 position, float size, Quaternion rotation)
        {
            var right = rotation * Vector3.right * size;
            var forward = rotation * Vector3.forward * size;
            line.SetPositions(new[] { position + forward, position + right, position - forward, position - right });
        }

        public void Dispose()
        {
            if (tracking != null) tracking.trackingOriginUpdated -= OnOriginChanged;
            Passthrough(false);
            foreach (var song in songs)
                song.Beacon?.Dispose();
            Object.Destroy(panel.gameObject);
            Object.Destroy(presentation);
        }
    }
}
