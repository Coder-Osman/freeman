using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Freeman
{
    public enum SessionState { Ready, Playing, Paused, Finished, Error }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(AudioSource))]
    public sealed class RhythmGame : MonoBehaviour
    {
        public TextAsset songMetadata;
        public TextAsset beatmapJson;
        public AudioClip music;
        public Transform head, leftController, rightController;
        public Material leftMaterial, rightMaterial, neutralMaterial, floorMaterial;
        public Shader handDotShader;
        [Tooltip("Pure ice notes. Disable before entering play mode to use the original outlines.")]
        public bool useIceNotes = true;
        [Tooltip("Show simultaneous Pure ice note heads in gold. Set before loading a chart.")]
        public bool goldChords = true;
        [Tooltip("Show the x -> x + k·v Tap prediction segment in the playfield.")]
        public bool showTapPredictionRay;
        [Header("Hit feedback")]
        public AudioClip tapHitSound, flickHitSound;
        [Range(0, 1)] public float hitSoundVolume = .22f;
        public Material hitParticleMaterial;
        public RhythmHitFeedback.Settings hitFeedbackSettings = new RhythmHitFeedback.Settings();
        [Range(.4f, 1.2f)] public float reach = .7f;
        [Tooltip("Forward prediction horizon used for Tap hit detection, in seconds.")]
        [Min(0)] public float tapPredictionSeconds = RhythmJudge.DefaultTapPredictionSeconds;
        [Min(1)] public float countdownSeconds = 2;
        public bool previewRoom;

        internal bool RoomPreview => Application.isEditor && previewRoom;
        internal bool UsesRoom => room != null;
        internal float Stride => UsesRoom ? stride : reach;
        internal string DisplayTitle { get; private set; }

        public SessionState State { get; private set; } = SessionState.Ready;
        public Beatmap Map { get; private set; }
        public double NoteApproachSeconds { get; private set; }
        public RhythmJudge Judge { get; private set; }
        public RhythmHitFeedback HitFeedback { get; private set; }
        public bool PlayThroughAudio { get; set; }
        public bool RecordingAutoplay => recordingTrack != null;
        AutoPlayOptions autoPlay;
        internal bool AutoPlaying => autoPlay.Enabled;
        internal bool ThirdPerson => AutoPlaying && autoPlay.ThirdPerson;
        internal bool AutomaticTurn => AutoPlaying && autoPlay.Turn;
        internal bool TutorialPlaying { get; private set; }
        internal bool AutomaticHits => RecordingAutoplay || ThirdPerson || (AutoPlaying && autoPlay.Hit);
        public double? RecordingFrameSeconds { get; set; }
        public double SongSeconds => State == SessionState.Playing ? (RecordingFrameSeconds ?? (AudioSettings.dspTime - dspStart)) : frozenSeconds;
        public double VisualSongSeconds => stage != null ? stage.RenderSeconds : SongSeconds;
        public double Beat => Map == null ? 0 : Map.SecondsToBeat(SongSeconds);
        public bool LeftTracked { get; private set; }
        public bool RightTracked { get; private set; }
        public string Feedback { get; private set; } = "READY";
        public double AudioClockError => audioSource != null && audioSource.isPlaying
            ? audioSource.timeSamples / (double)music.frequency - Map.AudioStart - SongSeconds : 0;

        AudioSource audioSource;
        AudioSource hitAudioSource;
        AudioClip recordingTrack;
        double recordingTrackStart;
        RhythmStage stage;
        RhythmRoom room;
        SunsetSky previewSky;
        float stride;
        InputActionMap actions;
        InputAction start, pause, restart, menuStick, menuClick;
        InputAction returnHome, openWorkshop, workshopStick, workshopPanel, workshopRecall, workshopFollow;
        readonly InputAction[] tracked = new InputAction[2], trackingState = new InputAction[2], trigger = new InputAction[2];
        readonly InputAction[] aim = new InputAction[2];
        readonly Vector3[] previous = new Vector3[2];
        readonly bool[] hadTracking = new bool[2];
        readonly HandVelocityAverage[] velocityAverages = { new HandVelocityAverage(), new HandVelocityAverage() };
        readonly List<Behaviour> hiddenRayVisuals = new List<Behaviour>();
        readonly List<LineRenderer> hiddenRays = new List<LineRenderer>();
        double dspStart, frozenSeconds;
        double judgingSeconds;
        bool judging;
        float feedbackUntil;

        internal IRhythmHapticOutput Haptics { get; set; }

        void Awake()
        {
            try
            {
                if (!head || !leftController || !rightController)
                    throw new InvalidOperationException("Assign the HMD and both controller transforms.");
                if (!leftMaterial || !rightMaterial || !neutralMaterial || !floorMaterial)
                    throw new InvalidOperationException("Assign the four Freeman stage materials.");
                Haptics = new XriRhythmHapticOutput(leftController.GetComponent<HapticImpulsePlayer>(),
                    rightController.GetComponent<HapticImpulsePlayer>());
                audioSource = GetComponent<AudioSource>();
                audioSource.playOnAwake = false; audioSource.loop = false;
                audioSource.spatialBlend = 0; audioSource.volume = .65f;
                hitAudioSource = gameObject.AddComponent<AudioSource>();
                hitAudioSource.playOnAwake = false;
                hitAudioSource.spatialBlend = 0;
#if UNITY_EDITOR
                // Desktop preview needs room for the source chart's +/-30 degree elevation.
                // Headset projection remains owned by OpenXR in Android builds.
                head.GetComponent<Camera>().fieldOfView = 90;
#endif
                actions = new InputActionMap("Freeman Gameplay");
                start = actions.AddAction("Start", InputActionType.Button, "<Keyboard>/enter");
                start.AddBinding("<XRController>{RightHand}/primaryButton");
                restart = actions.AddAction("Restart", InputActionType.Button, "<Keyboard>/f5");
                restart.AddBinding("<XRController>{RightHand}/secondaryButton");
                pause = actions.AddAction("Pause", InputActionType.Button, "<Keyboard>/p");
                pause.AddBinding("<XRController>{LeftHand}/primaryButton");
                returnHome = actions.AddAction("Return to menu", InputActionType.Button, "<Keyboard>/escape");
                returnHome.AddBinding("<XRController>{LeftHand}/secondaryButton");
                menuStick = actions.AddAction("Menu stick", InputActionType.Value, "<XRController>{RightHand}/primary2DAxis");
                menuStick.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow")
                    .With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
                openWorkshop = actions.AddAction("Workshop", InputActionType.Button, "<Keyboard>/f2");
                menuClick = actions.AddAction("Select menu item", InputActionType.Button, "<XRController>/{Primary2DAxisClick}");
                workshopStick = actions.AddAction("Workshop timeline", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
                workshopStick.AddCompositeBinding("2DVector").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
                workshopPanel = actions.AddAction("Workshop panel", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
                workshopPanel.AddBinding("<Keyboard>/h");
                workshopRecall = actions.AddAction("Recall workshop", InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}");
                workshopRecall.AddBinding("<Keyboard>/home");
                workshopFollow = actions.AddAction("Record sphere motion", InputActionType.Button, "<XRController>{RightHand}/{Primary2DAxisClick}");
                workshopFollow.AddBinding("<XRController>{RightHand}/thumbstickClicked");
                workshopFollow.AddBinding("<Keyboard>/space");
                for (int i = 0; i < 2; i++)
                {
                    string path = "<XRController>{" + (i == 0 ? "LeftHand" : "RightHand") + "}/";
                    tracked[i] = actions.AddAction("Tracked" + i, InputActionType.Value, path + "isTracked");
                    trackingState[i] = actions.AddAction("TrackingState" + i, InputActionType.Value, path + "trackingState");
                    aim[i] = actions.AddAction("Menu aim " + i, InputActionType.Value, path + "pointer");
                    trigger[i] = actions.AddAction("Trigger" + i, InputActionType.Button, path + "triggerPressed");
                }
#if UNITY_ANDROID && !UNITY_EDITOR
                room = new RhythmRoom(this);
#else
                if (RoomPreview) room = new RhythmRoom(this);
                else
                {
                    if (!songMetadata || !beatmapJson || !music)
                        throw new InvalidOperationException("Assign a song, chart and audio for desktop preview.");
                    if (PlayerPrefs.GetInt(RhythmRoom.SunsetPreference, 1) != 0 && head.TryGetComponent<Camera>(out var camera))
                        previewSky = new SunsetSky(camera);
                    LoadChart(Beatmap.Parse(songMetadata.text, beatmapJson.text), music);
                }
#endif
            }
            catch (Exception e)
            {
                State = SessionState.Error; Feedback = e.Message; Debug.LogException(e, this);
            }
        }

        void OnEnable()
        {
            room?.SetApplicationPaused(false);
            actions?.Enable();
            // Direct-contact rhythm targets do not use the XRI distant-selection beams.
            foreach (var controller in new[] { leftController, rightController })
            {
                if (controller == null) continue;
                foreach (var visual in controller.GetComponentsInChildren<Behaviour>(true))
                    if (visual.enabled && (visual is CurveVisualController || visual is XRInteractorLineVisual))
                    { hiddenRayVisuals.Add(visual); visual.enabled = false; }
                foreach (var line in controller.GetComponentsInChildren<LineRenderer>(true))
                    if (line.enabled) { hiddenRays.Add(line); line.enabled = false; }
            }
        }
        void OnDisable()
        {
            room?.SetApplicationPaused(true);
            if (State == SessionState.Playing) TogglePause();
            HitFeedback?.ClearEffects();
            actions?.Disable();
            foreach (var visual in hiddenRayVisuals) if (visual != null) visual.enabled = true;
            foreach (var line in hiddenRays) if (line != null) line.enabled = true;
            hiddenRayVisuals.Clear(); hiddenRays.Clear();
        }
        void OnDestroy() { actions?.Dispose(); room?.Dispose(); previewSky?.Dispose(); ReleaseChart(); }
        void OnApplicationPause(bool paused)
        {
            room?.SetApplicationPaused(paused);
            if (paused && !RecordingAutoplay && State == SessionState.Playing) TogglePause();
        }
        void OnApplicationFocus(bool focused)
        {
            room?.SetApplicationPaused(!focused);
            if (!focused && !RecordingAutoplay && State == SessionState.Playing) TogglePause();
        }

        public void SetRecordingTrack(AudioClip track, double startSeconds = 0)
        {
            if (!track && RecordingAutoplay && (State == SessionState.Playing || State == SessionState.Paused))
            {
                audioSource.Stop(); ResetJudge(); frozenSeconds = -countdownSeconds; State = SessionState.Ready;
            }
            hitAudioSource.Stop(); hitAudioSource.clip = recordingTrack = track;
            RecordingFrameSeconds = null;
            recordingTrackStart = startSeconds;
        }

        void ScheduleRecordingTrack(double songSeconds)
        {
            if (!RecordingAutoplay) return;
            double from = Math.Max(songSeconds,recordingTrackStart);
            int sample = (int)Math.Round((from-recordingTrackStart)*recordingTrack.frequency);
            if (sample >= recordingTrack.samples) return;
            hitAudioSource.timeSamples = sample;
            hitAudioSource.PlayScheduled(dspStart+from);
        }

        void ResetJudge()
        {
            if (Judge != null) Judge.Judged -= OnJudged;
            Judge = new RhythmJudge(Map, reach, Stride, RhythmRoom.TapPredictionSeconds(tapPredictionSeconds),
                RhythmRoom.FlickHitRadius, RhythmRoom.FlickDirectionToleranceDegrees, RhythmRoom.HoldJudgementRadius, NoteApproachSeconds);
            Judge.Judged += OnJudged;
            stage?.ResetAnimations();
            HitFeedback?.ResetSession();
            ResetHandVelocityHistory();
        }

        public void StartSong()
        {
            if (UsesRoom || State == SessionState.Error || Map == null) return;
            if (music.loadState != AudioDataLoadState.Loaded)
            { Feedback = "AUDIO LOADING - PRESS ENTER AGAIN"; music.LoadAudioData(); return; }
            stage.Recenter();
            ScheduleSong();
        }

        void LoadChart(Beatmap map, AudioClip clip, double? approachSeconds = null)
        {
            if (map.AudioEnd is double cutEnd ? cutEnd > clip.length : map.BeatToSeconds(map.EndBeat) >= clip.length)
                throw new InvalidOperationException("The chart extends beyond the audio clip.");
            if (!UsesRoom) DisplayTitle = map.Title;
            Map = map; music = clip; audioSource.clip = clip;
            NoteApproachSeconds = approachSeconds ?? map.ApproachSeconds;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            stage = new RhythmStage(this);
            var shards = stage.IceParticles;
            HitFeedback = new RhythmHitFeedback(Map, reach, stage.Root, transform, shards ? shards : hitParticleMaterial,
                stage.UsesIce ? IceNoteSkin.Blue : leftMaterial.GetColor("_BaseColor"),
                stage.UsesIce ? IceNoteSkin.Pink : rightMaterial.GetColor("_BaseColor"), hitFeedbackSettings,
                AutomaticHits ? null : Haptics, Stride, stageLocal: AutoPlaying, iceShards: shards != null);
            ResetJudge();
            frozenSeconds = -countdownSeconds;
        }

        internal bool StartRoomChart(Beatmap map, AudioClip clip, string title, float stepMetres, float armLength,
            RhythmRoomArea area, Vector2 anchor, float eyeHeight, double? approachSeconds = null, bool tutorial = false,
            AutoPlayOptions options = default)
        {
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                return false;
            }
            stride = stepMetres; reach = armLength; DisplayTitle = title;
            autoPlay = options;
            TutorialPlaying = tutorial;
            LoadChart(map, clip, tutorial ? null : approachSeconds);
            if (!AutoPlaying || ThirdPerson) stage.Place(area.PlayfieldPose(map, anchor, stride, eyeHeight), area);
            ScheduleSong();
            return true;
        }

        internal void LeaveRoomChart()
        {
            audioSource.Stop(); audioSource.clip = null;
            hitAudioSource.Stop();
            ReleaseChart();
            State = SessionState.Ready;
        }

        void ReleaseChart()
        {
            if (Judge != null) Judge.Judged -= OnJudged;
            Judge = null;
            HitFeedback?.Dispose(); HitFeedback = null;
            stage?.Dispose(); stage = null;
            autoPlay = default;
            TutorialPlaying = false;
            Map = null;
        }

        internal void ScheduleSong()
        {
            hitAudioSource.Stop();
            audioSource.Stop();
            if (AutoPlaying && !ThirdPerson) stage.Recenter();
            ResetJudge();
            dspStart = AudioSettings.dspTime + countdownSeconds;
            ScheduleAudio(0, dspStart);
            ScheduleRecordingTrack(-countdownSeconds);
            Feedback = "GET READY";
            State = SessionState.Playing;
        }

        void ScheduleAudio(double songSeconds, double when)
        {
            if (Map.AudioEnd.HasValue && songSeconds >= Map.BeatToSeconds(Map.EndBeat)) return;
            audioSource.timeSamples = Mathf.Clamp((int)Math.Round((Map.AudioStart + songSeconds) * music.frequency), 0, music.samples - 1);
            audioSource.PlayScheduled(when);
            if (Map.AudioEnd.HasValue) audioSource.SetScheduledEndTime(dspStart + Map.BeatToSeconds(Map.EndBeat));
        }

        public void TogglePause()
        {
            if (State == SessionState.Playing)
            {
                ResetHandVelocityHistory();
                frozenSeconds = SongSeconds;
                hitAudioSource.Stop();
                if (frozenSeconds < 0) audioSource.Stop(); else audioSource.Pause();
                State = SessionState.Paused;
                HitFeedback?.ClearPendingHaptics();
            }
            else if (State == SessionState.Paused)
            {
                ResetHandVelocityHistory();
                dspStart = AudioSettings.dspTime - frozenSeconds;
                if (frozenSeconds < 0) ScheduleAudio(0, dspStart);
                else if (Map.AudioEnd.HasValue)
                {
                    audioSource.Stop();
                    double when = AudioSettings.dspTime + .02;
                    dspStart = when - frozenSeconds;
                    ScheduleAudio(frozenSeconds, when);
                }
                else audioSource.UnPause();
                ScheduleRecordingTrack(frozenSeconds);
                State = SessionState.Playing;
            }
        }

        void LateUpdate()
        {
            if (State == SessionState.Error) return;
            // The room, workshop and tutorial menus can consume a finished frame
            // before AdvanceStage. The reveal must not depend on the frozen DSP clock.
            if (State == SessionState.Finished) stage?.AnimateResults(Time.unscaledTimeAsDouble);
            if (UsesRoom)
            {
                room.AdvanceBackground(Time.unscaledDeltaTime);
                if (returnHome.WasPressedThisFrame() && room.ModeShortcut()) return;
                if (openWorkshop.WasPressedThisFrame() && room.OpenWorkshop()) return;
                bool rightInputReady = RoomPreview || AutoPlaying || ControllerTracked(1, rightController);
                bool leftInputReady = RoomPreview || AutoPlaying || ControllerTracked(0, leftController);
                if (room.WorkshopActive)
                {
                    if (!room.UpdateWorkshop(WorkshopHand(0, leftInputReady), WorkshopHand(1, rightInputReady),
                        leftInputReady && pause.WasPressedThisFrame(), leftInputReady && workshopPanel.WasPressedThisFrame(),
                        leftInputReady ? workshopStick.ReadValue<Vector2>() : Vector2.zero,
                        rightInputReady && start.WasPressedThisFrame(), rightInputReady && restart.WasPressedThisFrame(),
                        leftInputReady && workshopRecall.WasPressedThisFrame(),
                        rightInputReady && workshopFollow.IsPressed(),
                        rightInputReady ? menuStick.ReadValue<Vector2>() : Vector2.zero)) return;
                }
                else if (room.MenuVisible || room.InLobby)
                {
                    var stick = rightInputReady ? menuStick.ReadValue<Vector2>() : Vector2.zero;
                    var other = leftInputReady ? workshopStick.ReadValue<Vector2>() : Vector2.zero;
                    var leftRay = Pointer(0, leftController);
                    var rightRay = Pointer(1, rightController);
#if UNITY_EDITOR
                    if (RoomPreview && Mouse.current is Mouse mouse &&
                        (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue() != Vector2.zero))
                        rightRay = new MenuRay(head.GetComponent<Camera>().ScreenPointToRay(mouse.position.ReadValue()),
                            mouse.leftButton.wasPressedThisFrame);
#endif
                    if (!room.UpdateWithRays(rightInputReady && start.WasPressedThisFrame() ||
                        room.MenuVisible && menuClick.WasPressedThisFrame(), rightInputReady && restart.WasPressedThisFrame(),
                        room.InLobby && leftInputReady && pause.WasPressedThisFrame(), other.sqrMagnitude > stick.sqrMagnitude ? other : stick, leftRay, rightRay)) return;
                }
                else if (!room.Update(rightInputReady && start.WasPressedThisFrame(), rightInputReady && restart.WasPressedThisFrame(),
                    leftInputReady && pause.WasPressedThisFrame(), rightInputReady ? menuStick.ReadValue<Vector2>() : Vector2.zero)) return;
            }
            else if (!RecordingAutoplay && restart.WasPressedThisFrame()) StartSong();
            else if (!RecordingAutoplay && start.WasPressedThisFrame())
            {
                if (State == SessionState.Paused) TogglePause();
                else if (State != SessionState.Playing) StartSong();
            }
            else if (!RecordingAutoplay && pause.WasPressedThisFrame()) TogglePause();

            if (stage == null) return;
            double time = SongSeconds;
            if (AutoPlaying && !ThirdPerson) stage.FollowPlayer(Map.SecondsToBeat(time));
            if (AutoPlaying && AutomaticHits)
            {
                LeftTracked = RightTracked = false;
                AdvanceStage(default, default, time);
                return;
            }
            // DSP time can advance in audio-buffer steps. Pose velocity uses frame time,
            // while all song timing and judgement windows stay on the DSP clock.
            float dt = Time.unscaledDeltaTime;
            var left = ReadHand(0, leftController, dt);
            var right = ReadHand(1, rightController, dt);
            LeftTracked = left.Tracked; RightTracked = right.Tracked;
            if (State == SessionState.Ready)
                stage.Recenter();
            AdvanceStage(left, right, time);
        }

        void AdvanceStage(HandSample left, HandSample right, double time)
        {
            if (State == SessionState.Playing && AutomaticHits) Judge.StepAutoplay(time);
            HitFeedback.Advance(time);
            if (State == SessionState.Playing)
            {
                if (!AutomaticHits)
                {
                    judgingSeconds = time; judging = true;
                    try
                    {
                        if (AutoPlaying) Judge.StepMovingStage(time, left, right);
                        else Judge.Step(time, left, right);
                    }
                    finally { judging = false; }
                    HitFeedback.FlushHaptics(Time.unscaledTimeAsDouble, Judge.LeftOnHold, Judge.RightOnHold);
                }
                else HitFeedback.ClearPendingHaptics();
                if (time > Map.BeatToSeconds(Map.EndBeat) + .65 && (TutorialPlaying || !PlayThroughAudio || time >= music.length))
                {
                    frozenSeconds = time;
                    if (!TutorialPlaying) audioSource.Stop();
                    State = SessionState.Finished;
                    Feedback = "演奏完成";
                    if (!TutorialPlaying) room?.RecordPerformance();
                }
                else if (Time.unscaledTime > feedbackUntil) Feedback = time < Map.OffsetSeconds ? "GET READY" : "";
            }
            stage.Render(left, right, time);
        }

        HandSample ReadHand(int i, Transform controller, float dt)
        {
            // The visible sphere is the scoring point, 8 cm in front of the tracked grip.
            return SampleHand(i, controller.TransformPoint(new Vector3(0, 0, .08f)), ControllerTracked(i, controller),
                dt, Time.unscaledTimeAsDouble, trigger[i].WasPressedThisFrame());
        }

        internal HandSample SampleHand(int i, Vector3 point, bool valid, float dt, double now, bool pressed)
        {
            if (!AutoPlaying) point = stage.Root.InverseTransformPoint(point);
            bool continuous = valid && hadTracking[i] && dt > 0 && dt < .1f;
            Vector3 old = continuous ? previous[i] : point;
            Vector3 velocity = velocityAverages[i].Add(now, point, continuous);
            previous[i] = point; hadTracking[i] = valid;
            if (AutoPlaying)
            {
                // Filter in tracking space, then express this entire stroke in
                // the current chart frame. Moving the stage is not a swing.
                point = stage.Root.InverseTransformPoint(point);
                old = stage.Root.InverseTransformPoint(old);
                velocity = stage.Root.InverseTransformVector(velocity);
            }
            return new HandSample(valid, point, old, continuous ? dt : 0, velocity, valid && pressed);
        }

        void ResetHandVelocityHistory()
        {
            for (int index = 0; index < velocityAverages.Length; index++)
            {
                velocityAverages[index].Reset();
                hadTracking[index] = false;
            }
        }

        bool ControllerTracked(int index, Transform controller) => controller.gameObject.activeInHierarchy &&
            tracked[index].ReadValue<float>() > .5f && (trackingState[index].ReadValue<int>() & 1) != 0;

        internal bool PreviewTracked(int index, Transform controller) =>
            controller && controller.gameObject.activeInHierarchy && (RoomPreview || ControllerTracked(index, controller));

        internal void PlayPracticeHit(bool right, bool perfect)
        {
            if (State != SessionState.Ready || RecordingAutoplay) return;
            if (tapHitSound && hitSoundVolume > 0) hitAudioSource.PlayOneShot(tapHitSound, hitSoundVolume);
            var settings = hitFeedbackSettings;
            float amplitude = settings.Amplitude(settings.tapAmplitude, !perfect);
            float duration = Mathf.Clamp(settings.tapDuration, 0, .05f);
            if (amplitude > 0 && duration > 0) Haptics?.Send(right, amplitude, duration);
        }

        MenuRay Pointer(int index, Transform controller)
        {
            if (!RoomPreview && (!ControllerTracked(index, controller) || (trackingState[index].ReadValue<int>() & 2) == 0))
                return default;
            bool pressed = trigger[index].WasPressedThisFrame();
            // The tracked controller transform is the grip. OpenXR supplies a separate
            // pointing pose in the same tracking space as the controller's local pose.
            if (aim[index].activeControl is UnityEngine.InputSystem.XR.PoseControl pointer && controller.parent)
            {
                var pose = pointer.ReadValue();
                if (pose.isTracked && ((int)pose.trackingState & 3) == 3)
                {
                    var space = controller.parent;
                    return new MenuRay(new Ray(space.TransformPoint(pose.position),
                        space.TransformDirection(pose.rotation * Vector3.forward)), pressed);
                }
            }
            return new MenuRay(new Ray(controller.position, controller.forward), pressed);
        }

        WorkshopHandInput WorkshopHand(int index, bool positionTracked)
        {
            bool poseTracked = RoomPreview || (positionTracked && (trackingState[index].ReadValue<int>() & 2) != 0);
            return new WorkshopHandInput(poseTracked, trigger[index].IsPressed(), trigger[index].WasPressedThisFrame());
        }

        public AudioClip HitSoundFor(Beatmap.Note note, Judgement judgement)
        {
            if (judgement != Judgement.Perfect && judgement != Judgement.Good && judgement != Judgement.HoldStart) return null;
            return note.Swing.HasValue ? flickHitSound : tapHitSound;
        }

        void OnJudged(int index, Judgement judgement)
        {
            var clip = HitSoundFor(Map.Notes[index], judgement);
            if (!RecordingAutoplay && State == SessionState.Playing && clip && hitSoundVolume > 0)
                hitAudioSource.PlayOneShot(clip, hitSoundVolume);
            Feedback = judgement switch
            {
                Judgement.HoldStart => "HOLD",
                Judgement.HoldComplete => "PERFECT",
                Judgement.HoldBreak => "HOLD BREAK",
                _ => judgement.ToString().ToUpperInvariant()
            };
            feedbackUntil = Time.unscaledTime + .4f;
            double time = AutomaticHits ? Judge.JudgementSeconds : judging ? judgingSeconds : SongSeconds;
            stage.OnJudged(index, judgement, time);
            HitFeedback.OnJudged(index, judgement, time, Judge.LastContactWasRight(index), gold: stage.IsGold(index, judgement));
        }
    }
}
