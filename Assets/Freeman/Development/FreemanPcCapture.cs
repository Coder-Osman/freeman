#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Freeman.Editor
{
    // The simulated HMD follows the chart; the DSP clock drives all recording hits.
    [DefaultExecutionOrder(200)]
    public sealed class FreemanPcCapture : MonoBehaviour
    {
        const int Width = 1920, Height = 1080, Fps = 60;
        const string SelectedChartKey = "Freeman.Recording.SelectedChart";
        public static string Status { get; private set; } = "Idle";
        RhythmGame game;
        XRInteractionSimulator simulator;
        AudioClip recordingTrack;
        XRSimulatedHMD hmd;
        Vector3 initialHeadPosition;
        Quaternion initialHeadRotation;
        readonly List<Behaviour> hidden = new List<Behaviour>();
        readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        readonly ConcurrentQueue<float[]> audio = new ConcurrentQueue<float[]>();
        Camera captureCamera;
        RenderTexture target;
        Texture2D pixels;
        MediaEncoder encoder;
        UniversalRenderPipelineAsset capturePipeline;
        RenderPipelineAsset previousQualityPipeline;
        Color32[] openingFrame, gameplayFrame;
        RhythmJudge recordedJudge;
        readonly System.Text.StringBuilder judgements = new System.Text.StringBuilder("seconds,index,beat,judgement,frameSeconds\n");
        readonly System.Text.StringBuilder visualChecks = new System.Text.StringBuilder("seconds,index,state,headVisible,holdCursorVisible,alpha,holdErrorMetres,offsetMetres,directionError,rotationError,headAnchorError,white,approachAlpha,approachScale\n");
        readonly System.Text.StringBuilder hitFeedbackChecks = new System.Text.StringBuilder("seconds,index,complete,count,anchorError,planeError,minDirectionDot,opacityError,activeBursts,activeParticles,spawnError,circleError,age,firstWaveCount,totalCount,secondWaveDelay,firstLive,secondLive,timingError\n",262144);
        readonly ParticleSystem.Particle[] feedbackParticles = new ParticleSystem.Particle[RhythmHitFeedback.ParticlesPerSlot];
        Transform[] noteRoots, glyphs, cursors;
        Renderer[] targets, approaches;
        readonly List<double> frameIntervals = new List<double>();
        MaterialPropertyBlock captureOpacity;
        Text score, combo, feedback, detail;
        RankIcon gradeIcon;
        volatile bool recording;
        double captureDsp, startWall, firstAudioDsp = -1, lastFrame, finishAt = -1;
        int frames, oldFrameRate;
        bool simulatorEnabled, oldRunInBackground;
        string directory;
        readonly List<double> songStarts = new List<double>();
        readonly System.Text.StringBuilder movement = new System.Text.StringBuilder("seconds,x,y,z,yaw\n");
        int sampledMovement;
        float walkedDistance, minX, maxX, minZ, maxZ;
        Vector3 previousHead;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BindRecordingChart()
        {
            var path = UnityEditor.SessionState.GetString(SelectedChartKey, "");
            if (path.Length == 0) return;
            UnityEditor.SessionState.EraseString(SelectedChartKey);
            var game = FindFirstObjectByType<RhythmGame>(FindObjectsInactive.Include);
            var folder = Path.GetDirectoryName(path);
            var song = AssetDatabase.LoadAssetAtPath<TextAsset>(Path.Combine(folder, "index.json"));
            var metadata = Newtonsoft.Json.Linq.JObject.Parse(song.text);
            game.songMetadata = song;
            game.beatmapJson = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            game.music = AssetDatabase.LoadAssetAtPath<AudioClip>(Path.Combine(folder, (string)metadata["music"]));
            game.PlayThroughAudio = true;
        }

        [MenuItem("Freeman/Record PC Gameplay")]
        public static void Begin()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            if (FindFirstObjectByType<FreemanPcCapture>() != null) throw new InvalidOperationException("Capture already running.");
            var go = new GameObject("Freeman PC Capture (Editor Only)");
            go.AddComponent<FreemanPcCapture>();
        }

        IEnumerator Start()
        {
            captureOpacity = new MaterialPropertyBlock();
            directory = Path.GetFullPath("Logs/Freeman/Spatial-Capture/" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
            game = FindFirstObjectByType<RhythmGame>();
            simulator = FindFirstObjectByType<XRInteractionSimulator>();
            if (game == null || simulator == null) throw new InvalidOperationException("Game and XRI simulator are required.");
            CacheVisuals();
            hmd = InputSystem.devices.OfType<XRSimulatedHMD>().Single();
            recordingTrack = RecordingHitTrack.Build(game.Map,game.tapHitSound,game.flickHitSound,game.hitSoundVolume,out double trackStart);
            game.SetRecordingTrack(recordingTrack,trackStart);
            initialHeadPosition = game.head.position; initialHeadRotation = game.head.rotation;
            previousHead = initialHeadPosition; minX = maxX = previousHead.x; minZ = maxZ = previousHead.z;
            simulatorEnabled = simulator.enabled; simulator.enabled = false;
            oldFrameRate = Application.targetFrameRate; oldRunInBackground = Application.runInBackground;
            Application.targetFrameRate = Fps; Application.runInBackground = true;
            // The Android pipeline renders at 0.8 scale. Use a temporary desktop copy,
            // then restore the original quality asset when the recording ends.
            previousQualityPipeline = QualitySettings.renderPipeline;
            capturePipeline = Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
            capturePipeline.name = "PC Capture Quality (Temporary)";
            capturePipeline.renderScale = 1; capturePipeline.msaaSampleCount = 4;
            QualitySettings.renderPipeline = capturePipeline;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.enabled) { c.enabled = false; hidden.Add(c); }
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (listener.enabled) { listener.enabled = false; hidden.Add(listener); }
            foreach (var controller in new[] { game.leftController, game.rightController })
                foreach (var renderer in controller.GetComponentsInChildren<Renderer>())
                    if (renderer.enabled) { renderer.enabled = false; hiddenRenderers.Add(renderer); }
            captureCamera = gameObject.AddComponent<Camera>();
            captureCamera.CopyFrom(game.head.GetComponent<Camera>());
            captureCamera.stereoTargetEye = StereoTargetEyeMask.None;
            captureCamera.fieldOfView = 85; captureCamera.nearClipPlane = .03f;
            captureCamera.clearFlags = CameraClearFlags.SolidColor;
            captureCamera.backgroundColor = new Color(.006f, .009f, .016f, 1);
            captureCamera.depth = 100; captureCamera.allowHDR = true; captureCamera.allowMSAA = true;
            transform.SetPositionAndRotation(game.head.position,game.head.rotation);
            var data = captureCamera.GetUniversalAdditionalCameraData();
            data.allowXRRendering = false; data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            gameObject.AddComponent<AudioListener>();
            BuildHud();
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; target.Create();
            captureCamera.targetTexture = target;
            pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            InputSystem.onBeforeUpdate += Inject;
            yield return null;
            encoder = new MediaEncoder(Path.Combine(directory, "gameplay-silent.mp4"),
                new VideoTrackEncoderAttributes(new H264EncoderAttributes
                { profile = VideoEncodingProfile.H264High, gopSize = 120, numConsecutiveBFrames = 0 })
                { frameRate = new MediaRational(Fps), width = Width, height = Height,
                    includeAlpha = false, bitRateMode = VideoBitrateMode.High, targetBitRate = 16000000 });
            captureDsp = AudioSettings.dspTime; startWall = Time.realtimeSinceStartupAsDouble;
            lastFrame = -1; recording = true; Status = "Recording";
            while (recording)
            {
                yield return new WaitForEndOfFrame();
                double elapsed = frames / (double)Fps;
                if (AudioSettings.dspTime - captureDsp < elapsed) continue;
                if (songStarts.Count == 0 && elapsed >= 1.2 && game.music.loadState == AudioDataLoadState.Loaded)
                {
                    game.StartSong(); songStarts.Add(AudioSettings.dspTime - captureDsp - game.SongSeconds);
                    recordedJudge = game.Judge; recordedJudge.Judged += RecordJudgement;
                }
                // Focus changes during an automated editor recording must not freeze the take.
                if (game.State == SessionState.Paused) game.TogglePause();
                if (game.State == SessionState.Finished && finishAt < 0) finishAt = elapsed;
                var previous = RenderTexture.active; RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false); pixels.Apply(false);
                RenderTexture.active = previous;
                if (!encoder.AddFrame(pixels, new MediaTime(frames, Fps, 1)))
                    throw new InvalidOperationException("MediaEncoder rejected a frame.");
                if(lastFrame>=0)frameIntervals.Add(elapsed-lastFrame);
                lastFrame = elapsed; frames++;
                if (frames == 20) openingFrame = pixels.GetPixels32();
                if (game.State == SessionState.Playing && game.Beat > 6 && gameplayFrame == null)
                    gameplayFrame = pixels.GetPixels32();
                if (songStarts.Count > 0) game.RecordingFrameSeconds = frames / (double)Fps - songStarts[0];
                if (finishAt >= 0 && elapsed - finishAt > 2.4) { Finish(); break; }
                if (Time.realtimeSinceStartupAsDouble - startWall > 5 * (Math.Max(game.Map.BeatToSeconds(game.Map.EndBeat), game.PlayThroughAudio ? game.music.length : 0) + game.countdownSeconds + 15))
                { Finish(true); break; }
            }
        }

        void BuildHud()
        {
            var canvasObject = new GameObject("PC Broadcast HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = captureCamera; canvas.planeDistance = .2f;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            var root = canvasObject.GetComponent<RectTransform>();
            Label(root, "Brand", "F R E E M A N", new Vector2(48, -28), new Vector2(460, 30), 20, new Color(.65f,.7f,.78f));
            var metadata = Newtonsoft.Json.Linq.JObject.Parse(game.songMetadata.text);
            var difficulty = metadata["diffs"]?.OfType<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(item => (string)item["id"] == game.beatmapJson.name);
            var chartName = difficulty == null ? game.beatmapJson.name.ToUpperInvariant() : $"{difficulty["name"]} {difficulty["diff"]}";
            var title = Label(root, "Song", $"{game.Map.Title}  /  {chartName}", new Vector2(48, -60), new Vector2(600, 25), 16, new Color(.48f,.67f,.8f));
            var titleFont = Font.CreateDynamicFontFromOSFont(new[] { "Hiragino Sans", "Arial Unicode MS", "Meiryo", "Microsoft YaHei" }, 24);
            if (titleFont) title.font = titleFont;
            score = Label(root, "Score", "100.00%", new Vector2(970, -25), new Vector2(260, 52), 28, Color.white, TextAnchor.MiddleRight);
            score.font = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            gradeIcon = new RankIcon(score.rectTransform, 102, -46);
            combo = Label(root, "Combo", "00 COMBO", new Vector2(980, -65), new Vector2(250, 30), 18, new Color(.3f,.9f,1), TextAnchor.MiddleRight);
            feedback = Label(root, "Feedback", "READY", new Vector2(390, -600), new Vector2(500, 50), 26, new Color(1,.85f,.55f), TextAnchor.MiddleCenter);
            detail = Label(root, "Detail", string.Empty, new Vector2(390, -651), new Vector2(500, 25), 13, new Color(.52f,.65f,.8f), TextAnchor.MiddleCenter);
        }

        static Text Label(RectTransform parent, string name, string content, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent,false);
            var rect = obj.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(0,1); rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            var text = obj.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = fontSize;
            text.text = content; text.color = color; text.alignment = alignment; text.raycastTarget = false;
            return text;
        }

        void Update()
        {
            if (game == null || score == null) return;
            var j = game.Judge;
            var result = game.State == SessionState.Finished ? j.Result : j.LiveResult;
            string grade = game.State == SessionState.Finished ? result.Grade : result.LiveGrade;
            score.text = gradeIcon.Show(grade) ? result.PercentText : grade + "  " + result.PercentText;
            combo.text = j.Combo.ToString("00") + " COMBO";
            feedback.text = game.State == SessionState.Finished ? "CHART COMPLETE" : game.State == SessionState.Ready ? "GET READY"
                : game.SongSeconds < game.Map.OffsetSeconds ? "READY  " + Math.Max(1, Math.Ceiling(game.Map.OffsetSeconds - game.SongSeconds)) : game.Feedback;
            detail.text = game.State == SessionState.Finished ? $"{j.Perfect} PERFECT   /   {j.Good} GOOD   /   {j.Misses} MISS   /   {j.HoldsCompleted} HOLDS"
                : string.Empty;
        }

        void LateUpdate()
        {
            if(game == null || captureCamera == null)return;
            // Copy the actual tracked head after TrackedPoseDriver; the environment stays fixed.
            transform.SetPositionAndRotation(game.head.position,game.head.rotation);
            if(!recording)return;
            RecordVisualState();
            RecordHitFeedback();
            var p=game.head.position;
            walkedDistance+=Vector3.Distance(p,previousHead); previousHead=p;
            minX=Mathf.Min(minX,p.x); maxX=Mathf.Max(maxX,p.x); minZ=Mathf.Min(minZ,p.z); maxZ=Mathf.Max(maxZ,p.z);
            if(frames/6 > sampledMovement)
            {
                sampledMovement=frames/6;
                movement.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:F4},{1:F4},{2:F4},{3:F4},{4:F3}\n",
                    game.SongSeconds,p.x,p.y,p.z,game.head.eulerAngles.y);
            }
        }

        void RecordHitFeedback()
        {
            var hit=game.HitFeedback;
            var field=game.transform.Find("Freeman Playfield (Runtime)");
            for(int slot=0;slot<RhythmHitFeedback.PoolCapacity;slot++)
            {
                var info=hit.GetBurstInfo(slot); if(!info.Active)continue;
                var request=info.Request;
                var anchor=field.TransformPoint(game.Map.WorldPosition(request.Note,request.Complete?request.Note.EndBeat:request.Note.Beat,game.reach));
                float age=(float)(game.VisualSongSeconds-request.SongSeconds);
                int count=hit.CopyParticles(slot,feedbackParticles);
                float anchorError=Vector3.Distance(anchor,request.Position),planeError=0,minDot=1,alphaError=0,spawnError=0,circleError=0,timingError=0;
                int firstLive=0,secondLive=0;
                float normalSpeed=!request.Complete && !request.Note.Swing.HasValue?.9f:0;
                for(int i=0;i<count;i++)
                {
                    var p=feedbackParticles[i];
                    var offset=hit.GetSpawnOffset(slot,p.randomSeed);
                    float delay=hit.GetSpawnDelay(slot,p.randomSeed),particleAge=age-delay;
                    if(p.randomSeed<=info.FirstWaveCount)firstLive++; else secondLive++;
                    timingError=Mathf.Max(timingError,Mathf.Max(-particleAge,Mathf.Abs((p.startLifetime-p.remainingLifetime)-particleAge)));
                    anchorError=Mathf.Max(anchorError,Vector3.Distance(p.position,anchor+offset+p.velocity*particleAge));
                    planeError=Mathf.Max(planeError,Mathf.Abs(Vector3.Dot(p.velocity,request.Normal)-normalSpeed));
                    float minRadius=request.Complete?.01f:.025f, maxRadius=request.Complete?.025f:.05f;
                    float radius=RhythmHitFeedback.SourceSpawnRadius(request,offset);
                    spawnError=Mathf.Max(spawnError,Mathf.Max(Mathf.Abs(Vector3.Dot(offset,request.Normal)),Mathf.Max(minRadius-radius,radius-maxRadius)));
                    circleError=Mathf.Max(circleError,Mathf.Abs(p.startSize3D.x-p.startSize3D.y));
                    minDot=Mathf.Min(minDot,Vector3.Dot(p.velocity.normalized,request.Direction));
                    float u=Mathf.Clamp01(particleAge/p.startLifetime);
                    float expected=(1-u*u*(3-2*u))*(request.Judgement==Judgement.Good?.75f:1);
                    alphaError=Mathf.Max(alphaError,Mathf.Abs(expected-p.startColor.a/255f));
                }
                hitFeedbackChecks.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:F6},{1},{2},{3},{4:F8},{5:F8},{6:F8},{7:F8},{8},{9},{10:F8},{11:F8},{12:F8},{13},{14},{15:F8},{16},{17},{18:F8}\n",
                    game.VisualSongSeconds,request.NoteIndex,request.Complete,count,anchorError,planeError,minDot,alphaError,hit.ActiveBursts,hit.ActiveParticles,spawnError,circleError,age,info.FirstWaveCount,info.TotalCount,info.SecondWaveDelay,firstLive,secondLive,timingError);
            }
        }

        void Inject()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic || game == null) return;
            var field = game.transform.Find("Freeman Playfield (Runtime)"); if (field == null) return;
            double beat = game.Beat;
            bool started = game.State != SessionState.Ready;
            var body = game.Map.TrailPosition(beat,game.reach);
            var heading = Quaternion.Euler(0,(float)game.Map.TrailAt(beat).Heading,0);
            Vector3 headWorld = started ? field.TransformPoint(body + Vector3.up * .05f) : initialHeadPosition;
            Quaternion headWorldRotation = started ? field.rotation * heading : initialHeadRotation;
            Vector3 headLocal = game.head.parent.InverseTransformPoint(headWorld);
            Quaternion headLocalRotation = Quaternion.Inverse(game.head.parent.rotation) * headWorldRotation;
            InputSystem.QueueStateEvent(hmd,new XRSimulatedHMDState { isTracked=true,trackingState=3,
                devicePosition=headLocal,deviceRotation=headLocalRotation,centerEyePosition=headLocal,centerEyeRotation=headLocalRotation,
                leftEyePosition=headLocal,rightEyePosition=headLocal,leftEyeRotation=headLocalRotation,rightEyeRotation=headLocalRotation });
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (!recording) return;
            if (firstAudioDsp < 0) firstAudioDsp = AudioSettings.dspTime;
            // AudioListener output is interleaved stereo on this editor.
            var stereo = new float[data.Length / channels * 2];
            for (int f = 0; f < data.Length / channels; f++)
            { stereo[f * 2] = data[f * channels]; stereo[f * 2 + 1] = data[f * channels + Math.Min(1, channels - 1)]; }
            audio.Enqueue(stereo);
        }

        void RecordJudgement(int index, Judgement judgement)
        {
            var note = game.Map.Notes[index];
            judgements.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:F8},{1},{2},{3},{4:F8}\n",
                recordedJudge.AutoplayEventSeconds,index,judgement==Judgement.HoldComplete?note.EndBeat:note.Beat,judgement,game.SongSeconds);
        }

        void CacheVisuals()
        {
            int count=game.Map.Notes.Length;
            noteRoots=new Transform[count]; glyphs=new Transform[count]; cursors=new Transform[count];
            targets=new Renderer[count]; approaches=new Renderer[count];
            var field=game.transform.Find("Freeman Playfield (Runtime)");
            for(int i=0;i<count;i++)
            {
                var note=game.Map.Notes[i];
                noteRoots[i]=field.Find("Note "+i+(note.RightHand?" R":" L"));
                glyphs[i]=noteRoots[i].Find(note.Swing.HasValue?"Flick silhouette":"Tap circle");
                cursors[i]=noteRoots[i].Find("Hold cursor");
                targets[i]=glyphs[i].Find("Hit target").GetComponent<Renderer>();
                approaches[i]=glyphs[i].Find("Shrinking approach").GetComponent<Renderer>();
            }
        }

        void RecordVisualState()
        {
            // Observe real scene renderers, not just the pure visual helper functions.
            var field=game.transform.Find("Freeman Playfield (Runtime)");
            if(field==null || game.State!=SessionState.Playing)return;
            double seconds=game.VisualSongSeconds, beat=game.Map.SecondsToBeat(seconds);
            for(int i=0;i<game.Map.Notes.Length;i++)
            {
                var note=game.Map.Notes[i];
                double until=game.Map.BeatToSeconds(note.Beat)-seconds;
                bool fadeSample=until>=-.35 && until<=game.NoteApproachSeconds+.025;
                bool holdSample=note.Hold.Length>1 && beat>=note.Beat && beat<=note.EndBeat+.8;
                if(!fadeSample && !holdSample)continue;
                var root=noteRoots[i]; var glyph=glyphs[i]; var cursor=cursors[i];
                targets[i].GetPropertyBlock(captureOpacity);
                var color=captureOpacity.GetColor("_BaseColor");
                float error=0;
                if(cursor!=null && game.Judge.States[i]!=NoteState.Pending)
                    error=Vector3.Distance(field.InverseTransformPoint(cursor.position),game.Map.WorldPosition(note,
                        RhythmNoteVisuals.VisualSampleBeat(note,game.Judge.States[i],beat),game.reach));
                float directionError=0;
                if(glyph.localPosition.sqrMagnitude>1e-8f)
                {
                    var direction=note.Swing.HasValue?game.Map.WorldSwingDirection(note):RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach)*Vector3.forward;
                    directionError=Vector3.Distance(glyph.localPosition.normalized,direction);
                }
                approaches[i].GetPropertyBlock(captureOpacity);
                float approachAlpha=captureOpacity.GetColor("_BaseColor").a;
                visualChecks.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:F4},{1},{2},{3},{4},{5:F6},{6:F6},{7:F6},{8:F6},{9:F6},{10:F6},{11},{12:F6},{13:F6}\n",
                    seconds,i,game.Judge.States[i],glyph.gameObject.activeInHierarchy,
                    cursor!=null&&cursor.gameObject.activeInHierarchy&&cursor.GetComponent<Renderer>().enabled,
                    color.a,error,glyph.localPosition.magnitude,directionError,
                    Quaternion.Angle(glyph.localRotation,RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach)),
                    Vector3.Distance(root.localPosition,game.Map.WorldPosition(note,note.Beat,game.reach)),
                    color.r==1 && color.g==1 && color.b==1,approachAlpha,RhythmNoteVisuals.SourceScale(approaches[i],captureOpacity));
            }
        }

        void SaveSnapshot(string name, Color32[] image)
        {
            if(image==null)return;
            var texture=new Texture2D(Width,Height,TextureFormat.RGBA32,false);
            texture.SetPixels32(image); texture.Apply(false);
            File.WriteAllBytes(Path.Combine(directory,name),texture.EncodeToPNG());
            Destroy(texture);
        }

        void Finish(bool timedOut = false)
        {
            recording = false;
            encoder?.Dispose(); encoder = null;
            SaveSnapshot("opening.png",openingFrame); SaveSnapshot("gameplay.png",gameplayFrame);
            File.WriteAllBytes(Path.Combine(directory,"results.png"),pixels.EncodeToPNG());
            int sampleRate = AudioSettings.outputSampleRate;
            using (var writer = new BinaryWriter(File.Create(Path.Combine(directory,"gameplay-audio.wav"))))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(0); writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); writer.Write((ushort)3); writer.Write((ushort)2); writer.Write(sampleRate); writer.Write(sampleRate * 8);
                writer.Write((ushort)8); writer.Write((ushort)32); writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(0);
                int pad = (int)(Math.Max(0, firstAudioDsp - captureDsp) * sampleRate) * 2;
                for (int i = 0; i < pad; i++) writer.Write(0f);
                while (audio.TryDequeue(out var block)) foreach (float sample in block) writer.Write(sample);
                long audioEnd = 44 + (long)Math.Round(frames / (double)Fps * sampleRate) * 8;
                if (writer.BaseStream.Length > audioEnd) writer.BaseStream.SetLength(audioEnd);
                long length = writer.BaseStream.Length; writer.BaseStream.Position = 4; writer.Write((int)length - 8);
                writer.BaseStream.Position = 40; writer.Write((int)length - 44);
            }
            var j = game.Judge;
            Status = $"{(timedOut ? "Timeout" : "Complete")}: notes={game.Map.Notes.Length} endBeat={game.Map.EndBeat} frames={frames} duration={lastFrame:F3}s score={j.Score} perfect={j.Perfect} good={j.Good} miss={j.Misses} holds={j.HoldsCompleted} broken={j.HoldsBroken} walked={walkedDistance:F3}m xSpan={maxX-minX:F3}m zSpan={maxZ-minZ:F3}m";
            File.WriteAllText(Path.Combine(directory,"head-movement.csv"),movement.ToString());
            File.WriteAllText(Path.Combine(directory,"judgements.csv"),judgements.ToString());
            File.WriteAllText(Path.Combine(directory,"visual-checks.csv"),visualChecks.ToString());
            File.WriteAllText(Path.Combine(directory,"hit-feedback-checks.csv"),hitFeedbackChecks.ToString());
            var hit=game.HitFeedback;
            File.WriteAllText(Path.Combine(directory,"hit-feedback-report.txt"),
                $"HeadBursts={hit.HeadBursts} CompletionBursts={hit.CompletionBursts} PeakBursts={hit.PeakBursts} PeakParticles={hit.PeakParticles} Recycled={hit.RecycledBursts} ResidualParticles={hit.ActiveParticles}\n"+
                $"HapticEvents={hit.HapticEvents} Requests={hit.HapticRequests} Left={hit.LeftRequests} Right={hit.RightRequests} RuntimeAccepted={hit.HapticAccepted} RuntimeRejected={hit.HapticRejected}\n"+
                "PC simulated input; runtime acceptance is NOT physical vibration verification. PICO device testing remains pending.\n");
            frameIntervals.Sort();
            File.WriteAllText(Path.Combine(directory,"frame-timing.txt"),$"Native {Width}x{Height}; MSAA 4; frames={frames}; averageFps={frames/lastFrame:F2}; maxGap={frameIntervals.LastOrDefault():F4}s; p99Gap={frameIntervals[(int)((frameIntervals.Count-1)*.99)]:F4}s");
            File.WriteAllText(Path.Combine(directory,"capture-report.txt"), Status + $"\nSong={game.Map.Title} Chart={AssetDatabase.GetAssetPath(game.beatmapJson)} Music={game.music.name} ClipSeconds={game.music.length:F3}" + "\nFixed-frame Unity Play Mode camera capture; AUTOPLAY, simulated HMD only.\nAudio: live AudioListener output.\nAudio first block offset=" + (firstAudioDsp - captureDsp) + "\nSong audio starts=" + string.Join(",", songStarts));
            if(!timedOut && game.State == SessionState.Finished)
                File.WriteAllText(Path.GetFullPath("Logs/Freeman/spatial-capture-latest.txt"),directory);
            Debug.Log(Status);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            recording = false; InputSystem.onBeforeUpdate -= Inject;
            if (recordingTrack != null)
            {
                if (game != null) game.SetRecordingTrack(null);
                Destroy(recordingTrack);
            }
            if(recordedJudge!=null)recordedJudge.Judged-=RecordJudgement;
            encoder?.Dispose(); encoder = null;
            if (simulator != null) simulator.enabled = simulatorEnabled;
            foreach (var item in hidden) if (item != null) item.enabled = true;
            foreach (var item in hiddenRenderers) if (item != null) item.enabled = true;
            Application.targetFrameRate = oldFrameRate; Application.runInBackground = oldRunInBackground;
            if (captureCamera != null) captureCamera.targetTexture = null;
            if (target != null) { target.Release(); Destroy(target); }
            if (pixels != null) Destroy(pixels);
            if (capturePipeline != null) { QualitySettings.renderPipeline = previousQualityPipeline; Destroy(capturePipeline); }
        }
    }
}
#endif
