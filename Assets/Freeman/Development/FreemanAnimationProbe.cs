#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Freeman.Editor
{
    // Controlled song-clock inspection of the real stage, distinct from the realtime
    // gameplay recording. Judgements still go through RhythmJudge.Step, never score setters.
    public sealed class FreemanAnimationProbe : MonoBehaviour
    {
        public static string Status { get; private set; } = "Idle";
        RhythmGame game;
        RhythmStage stage;
        Camera cameraView;
        RenderTexture target;
        Texture2D pixels;
        MaterialPropertyBlock block;
        readonly List<Behaviour> hidden = new List<Behaviour>();
        readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        readonly StringBuilder report = new StringBuilder("case,sample,seconds,alpha,offsetMetres,rotationError,holdError,headVisible,cursorVisible,targetWidth,approachWidth\n");
        readonly StringBuilder entryReport = new StringBuilder("case,d,alpha,approachAlpha,approachScale,targetWidth,approachWidth\n");
        readonly StringBuilder holdEnding = new StringBuilder("sample,remainingSeconds,alpha,visible,state\n");
        readonly StringBuilder particleReport = new StringBuilder("case,seconds,slot,note,complete,count,maxAnchorError,maxPlaneError,minDirectionDot,maxAlpha,maxSpawnError,maxCircleError,age,firstWaveCount,totalCount,secondWaveDelay,firstLive,secondLive\n");
        readonly ParticleSystem.Particle[] particleBuffer = new ParticleSystem.Particle[RhythmHitFeedback.ParticlesPerSlot];
        readonly FieldInfo frozen = typeof(RhythmGame).GetField("frozenSeconds",BindingFlags.Instance|BindingFlags.NonPublic);
        string directory;
        bool oldEnabled, oldBackground;
        RenderPipelineAsset oldPipeline;
        UniversalRenderPipelineAsset probePipeline;
        int checks;
        Beatmap.Note overriddenNote;
        float? originalSwing;

        [MenuItem("Freeman/Inspect Source Note Animations")]
        public static void Begin()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            if (FindFirstObjectByType<FreemanAnimationProbe>() || FindFirstObjectByType<FreemanPcCapture>())
                throw new InvalidOperationException("Finish the existing capture first.");
            new GameObject("Freeman Animation Probe (Editor Only)").AddComponent<FreemanAnimationProbe>();
        }

        IEnumerator Start()
        {
            Status="Inspecting";
            directory=Path.GetFullPath("Logs/Freeman/Animation-Probe/"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(directory);
            game=FindFirstObjectByType<RhythmGame>();
            oldEnabled=game.enabled; game.enabled=false;
            oldBackground=Application.runInBackground; Application.runInBackground=true;
            stage=(RhythmStage)typeof(RhythmGame).GetField("stage",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);
            block=new MaterialPropertyBlock();
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if(canvas.enabled) { hidden.Add(canvas); canvas.enabled=false; }
            foreach(var controller in new[]{game.leftController,game.rightController})
            {
                // Disabling the game restores XRI's normal rays. Hide their controllers
                // as well as the renderers for the isolated animation inspection.
                foreach(var visual in controller.GetComponentsInChildren<Behaviour>(true))
                    if(visual.enabled && (visual is CurveVisualController || visual is XRInteractorLineVisual))
                    { hidden.Add(visual); visual.enabled=false; }
                foreach(var renderer in controller.GetComponentsInChildren<Renderer>())
                    if(renderer.enabled) { hiddenRenderers.Add(renderer); renderer.enabled=false; }
            }
            oldPipeline=QualitySettings.renderPipeline;
            probePipeline=Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
            probePipeline.renderScale=1; probePipeline.msaaSampleCount=4;
            QualitySettings.renderPipeline=probePipeline;
            cameraView=gameObject.AddComponent<Camera>();
            cameraView.CopyFrom(game.head.GetComponent<Camera>());
            cameraView.stereoTargetEye=StereoTargetEyeMask.None;
            cameraView.fieldOfView=65; cameraView.nearClipPlane=.03f;
            cameraView.clearFlags=CameraClearFlags.SolidColor;
            cameraView.backgroundColor=new Color(.006f,.009f,.016f,1);
            cameraView.GetUniversalAdditionalCameraData().allowXRRendering=false;
            cameraView.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            target=new RenderTexture(960,540,24){antiAliasing=4}; target.Create();
            cameraView.targetTexture=target;
            pixels=new Texture2D(960,540,TextureFormat.RGB24,false);
            var examples=new List<(string name,int index,bool miss,int? swing)>();
            examples.Add(("tap",Array.FindIndex(game.Map.Notes,n=>!n.Swing.HasValue && n.Hold.Length<2),false,null));
            foreach(int angle in new[]{0,90,180,270})
            {
                int index=Array.FindIndex(game.Map.Notes,n=>n.Swing.HasValue && Mathf.Repeat(n.Swing.Value,360)==angle && n.Hold.Length<2);
                // The production chart has no 0-degree flick. Exercise that direction
                // in memory for this probe only; restore it before the real recording.
                bool fixture=index<0;
                if(fixture) index=Array.FindIndex(game.Map.Notes,n=>n.Swing.HasValue && n.Hold.Length<2);
                examples.Add(("flick-"+angle+(fixture?"-fixture":""),index,false,fixture?(int?)angle:null));
            }
            examples.Add(("flick-hold",Array.FindIndex(game.Map.Notes,n=>n.Swing.HasValue && n.Hold.Length>1),false,null));
            examples.Add(("miss",examples[0].index,true,null));
            foreach(var example in examples)
            {
                Require(example.index>=0,"Missing authored example "+example.name);
                game.StartSong(); game.TogglePause();
                var note=game.Map.Notes[example.index];
                if(example.swing.HasValue)
                { overriddenNote=note; originalSwing=note.Swing; note.Swing=example.swing.Value; }
                var anchor=game.Map.WorldPosition(note,note.Beat,game.reach);
                var rotation=RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach);
                var planeRotation=Quaternion.Euler(note.Pitch,(float)game.Map.TrailAt(note.Beat).Heading+note.Yaw,0);
                var worldTarget=stage.Root.TransformPoint(anchor);
                var normal=stage.Root.rotation*planeRotation*Vector3.forward;
                transform.position=worldTarget-normal*1.1f+stage.Root.rotation*planeRotation*Vector3.right*.18f;
                transform.rotation=Quaternion.LookRotation(worldTarget-transform.position,stage.Root.rotation*Vector3.up);
                double hit=game.Map.BeatToSeconds(note.Beat);
                int sample=0;
                foreach(double d in new[]{1,.75,.5,.25,.01})
                {
                    SetTime(hit-d*game.NoteApproachSeconds);
                    RenderOnly(example.index);
                    InspectEntry(example.name,example.index,d);
                    yield return new WaitForEndOfFrame();
                    SaveFrame(example.name,sample++);
                }
                // A closer inspection camera makes millimetre-scale geometry readable.
                // Only this editor probe moves; the gameplay headset camera is unchanged.
                transform.position=worldTarget-normal*.45f+stage.Root.rotation*planeRotation*Vector3.right*.06f;
                transform.rotation=Quaternion.LookRotation(worldTarget-transform.position,stage.Root.rotation*Vector3.up);
                if(example.miss)hit+=RhythmJudge.HitWindow+.001;
                SetTime(hit);
                Step(example.index,!example.miss);
                Require(game.Judge.States[example.index] == (example.miss ? NoteState.Miss :
                    note.Hold.Length>1 ? NoteState.Holding : NoteState.Hit),"Actual judgement for "+example.name);
                foreach(double elapsed in new[]{0,.02,.025,.03,.035,.04,.045,.05,.075,.1,.125,.15,.175,.2,.225,.24,.26,.28,.3,.33,.36,.38,.405,.43})
                {
                    SetTime(hit+elapsed);
                    if(note.Hold.Length>1) Step(example.index,true);
                    RenderOnly(example.index);
                    Inspect(example.name,sample,example.index,anchor,rotation,hit,example.miss);
                    InspectParticles(example.name,example.index,example.miss);
                    if(elapsed>=.33)Require(game.HitFeedback.ActiveParticles==0,"Both head waves expire by 312.5ms");
                    yield return new WaitForEndOfFrame();
                    SaveFrame(example.name,sample++);
                    if(elapsed==.025 && !example.miss)
                    {
                        int count=game.HitFeedback.CopyParticles(0,particleBuffer);
                        Require(count>0,"Particles coexist with white head");
                        var before=particleBuffer[0];
                        yield return new WaitForSecondsRealtime(.08f);
                        game.HitFeedback.Advance(game.SongSeconds);
                        Require(game.HitFeedback.CopyParticles(0,particleBuffer)==count,"Pause delays the pending second wave");
                        Require(particleBuffer[0].position==before.position && particleBuffer[0].startColor.Equals(before.startColor),"Pause freezes actual native particles");
                    }
                }
                if(note.Hold.Length>1)
                {
                    double end=game.Map.BeatToSeconds(note.EndBeat);
                    var endPosition=stage.Root.TransformPoint(game.Map.WorldPosition(note,note.EndBeat,game.reach));
                    transform.SetPositionAndRotation(endPosition-game.head.forward*.4f,game.head.rotation);
                    int endingSample=0;
                    foreach(double remaining in new[]{.3,.2,.15,.1,.075,.05,.025,0,-.02,-.05,-.15,-.285})
                    {
                        double time=end-remaining;
                        if(time<game.SongSeconds)continue;
                        // Continue the real hold contact at small intervals; do not set
                        // judgement states or finish the hold before its authored end.
                        while(game.SongSeconds<time-1e-9)
                        { SetTime(Math.Min(time,game.SongSeconds+.025)); Step(example.index,true); }
                        SetTime(time); Step(example.index,true); RenderOnly(example.index);
                        var cursor=NoteRoot(example.index).Find("Hold cursor").GetComponent<Renderer>();
                        cursor.GetPropertyBlock(block);
                        bool shown=cursor.gameObject.activeInHierarchy && cursor.enabled;
                        float alpha=shown?block.GetColor("_BaseColor").a:0;
                        float expected=Mathf.Clamp01((float)(remaining/(game.Map.ApproachSeconds*.2)));
                        Require(Math.Abs(alpha-expected)<1e-5,"Hold cursor fades before end");
                        Require(shown==(remaining>0),"Hold cursor hidden at and after end");
                        Require(game.Judge.States[example.index]==(remaining>0?NoteState.Holding:NoteState.Hit),
                            "Visual fade preserves full hold judgement");
                        holdEnding.AppendFormat(CultureInfo.InvariantCulture,"{0},{1:F6},{2:F6},{3},{4}\n",
                            endingSample,remaining,alpha,shown,game.Judge.States[example.index]);
                        yield return new WaitForEndOfFrame(); SaveFrame("hold-ending",endingSample++);
                        InspectParticles("hold-ending",example.index,false);
                        if(remaining==.075)
                        {
                            yield return new WaitForSecondsRealtime(.08f); RenderOnly(example.index);
                            cursor.GetPropertyBlock(block);
                            Require(Math.Abs(block.GetColor("_BaseColor").a-alpha)<1e-6,"Pause freezes hold ending fade");
                        }
                    }
                }
                if(!example.miss && note.Hold.Length<2)
                {
                    SetTime(hit+.05); RenderOnly(example.index);
                    double pausedTime=game.SongSeconds;
                    var glyph=Head(example.index); var position=glyph.position;
                    yield return new WaitForSecondsRealtime(.08f);
                    RenderOnly(example.index);
                    Require(game.SongSeconds==pausedTime && glyph.position==position,"Pause freezes song and displacement");
                    game.TogglePause(); yield return new WaitForSecondsRealtime(.05f); game.TogglePause();
                    Require(game.SongSeconds>pausedTime+.02,"Resume advances song time");
                }
                game.StartSong(); game.TogglePause();
                SetTime(game.Map.BeatToSeconds(note.Beat)-game.NoteApproachSeconds*.5);
                RenderOnly(example.index);
                var restarted=Head(example.index); restarted.Find("Hit target").GetComponent<Renderer>().GetPropertyBlock(block);
                Require(restarted.localPosition==Vector3.zero && block.GetColor("_BaseColor").a==0,
                    "First rendered frame after restart is fully transparent "+example.name);
                RenderOnly(example.index);
                restarted.Find("Hit target").GetComponent<Renderer>().GetPropertyBlock(block);
                Require(block.GetColor("_BaseColor").a==0,"Paused first frame stays transparent "+example.name);
                Require(Math.Abs(RhythmNoteVisuals.SourceWidth(restarted.Find("Hit target").GetComponent<Renderer>(),block)-RhythmNoteVisuals.TargetWidth)<1e-6,
                    "Restart restores entry stroke "+example.name);
                Require(game.HitFeedback.ActiveParticles==0,"Restart clears particles "+example.name);
                RestoreNote();
            }
            File.WriteAllText(Path.Combine(directory,"frames.csv"),report.ToString());
            File.WriteAllText(Path.Combine(directory,"entry-frames.csv"),entryReport.ToString());
            File.WriteAllText(Path.Combine(directory,"hold-ending.csv"),holdEnding.ToString());
            File.WriteAllText(Path.Combine(directory,"particles.csv"),particleReport.ToString());
            Status="Passed "+checks+" live-render checks; "+directory;
            File.WriteAllText(Path.Combine(directory,"report.txt"),Status+"\nControlled song-clock inspection, not gameplay footage.\n");
            File.WriteAllText("Logs/Freeman/animation-probe-latest.txt",directory);
            Debug.Log(Status);
            Destroy(gameObject);
        }

        void SetTime(double time) { frozen.SetValue(game,time); game.HitFeedback.Advance(time); }
        Transform NoteRoot(int i) => stage.Root.Find("Note "+i+(game.Map.Notes[i].RightHand?" R":" L"));
        Transform Head(int i) => NoteRoot(i).Find(game.Map.Notes[i].Swing.HasValue?"Flick silhouette":"Tap circle");
        void Step(int index,bool contact)
        {
            var note=game.Map.Notes[index];
            var position=game.Map.WorldPosition(note,game.Judge.States[index]==NoteState.Holding?game.Beat:note.Beat,game.reach);
            var direction=note.Swing.HasValue?game.Map.WorldSwingDirection(note):Vector3.forward;
            var hand=new HandSample(contact,position,position-direction*.04f,.02f,true);
            var off=new HandSample(false,Vector3.zero,Vector3.zero,.02f);
            game.Judge.Step(game.SongSeconds,note.RightHand?off:hand,note.RightHand?hand:off);
            game.HitFeedback.FlushHaptics();
        }

        void InspectParticles(string name,int index,bool miss)
        {
            var feedback=game.HitFeedback;
            if(miss) { Require(feedback.ActiveParticles==0,"Miss creates no success particles"); return; }
            for(int slot=0;slot<RhythmHitFeedback.PoolCapacity;slot++)
            {
                var info=feedback.GetBurstInfo(slot); if(!info.Active)continue;
                Require(info.Request.NoteIndex==index,"Particles belong to selected note");
                var request=info.Request; var note=request.Note;
                var anchor=stage.Root.TransformPoint(game.Map.WorldPosition(note,request.Complete?note.EndBeat:note.Beat,game.reach));
                Require(Vector3.Distance(anchor,request.Position)<1e-6,"Original head / hold endpoint anchor");
                int count=feedback.CopyParticles(slot,particleBuffer);
                float maxError=0,planeError=0,minDot=1,maxAlpha=0,spawnError=0,circleError=0;
                float normalSpeed=!request.Complete && !note.Swing.HasValue?.9f:0;
                float age=(float)(game.SongSeconds-request.SongSeconds);
                int firstLive=0,secondLive=0;
                for(int p=0;p<count;p++)
                {
                    var particle=particleBuffer[p];
                    var offset=feedback.GetSpawnOffset(slot,particle.randomSeed);
                    float delay=feedback.GetSpawnDelay(slot,particle.randomSeed),particleAge=age-delay;
                    if(particle.randomSeed<=info.FirstWaveCount)firstLive++; else secondLive++;
                    Require(particleAge>=0 && Mathf.Abs(particle.startLifetime-particle.remainingLifetime-particleAge)<1e-6,"Each wave retains a complete lifetime from its own birth");
                    maxError=Mathf.Max(maxError,Vector3.Distance(particle.position,anchor+offset+particle.velocity*particleAge));
                    planeError=Mathf.Max(planeError,Mathf.Abs(Vector3.Dot(particle.velocity,request.Normal)-normalSpeed));
                    float minRadius=request.Complete?.01f:.025f, maxRadius=request.Complete?.025f:.05f;
                    float radius=RhythmHitFeedback.SourceSpawnRadius(request,offset);
                    spawnError=Mathf.Max(spawnError,Mathf.Max(Mathf.Abs(Vector3.Dot(offset,request.Normal)),Mathf.Max(minRadius-radius,radius-maxRadius)));
                    circleError=Mathf.Max(circleError,Mathf.Abs(particle.startSize3D.x-particle.startSize3D.y));
                    minDot=Mathf.Min(minDot,Vector3.Dot(particle.velocity.normalized,request.Direction));
                    maxAlpha=Mathf.Max(maxAlpha,particle.startColor.a/255f);
                    float u=Mathf.Clamp01(particleAge/particle.startLifetime);
                    float expectedAlpha=(1-u*u*(3-2*u))*(request.Judgement==Judgement.Good?.75f:1);
                    Require(Mathf.Abs(particle.startColor.a/255f-expectedAlpha)<1.01f/255,"Native particle smooth fade");
                }
                Require(count==info.Count && count<=(request.Complete?3:12),"Native particles remain within the fixed pool capacity");
                Require(info.SecondWaveDelay>=.0275f && info.SecondWaveDelay<=.0425f,"Second-wave interval is halved");
                if(!request.Complete)Require(info.FirstWaveCount>=4 && info.FirstWaveCount<=6 && info.TotalCount-info.FirstWaveCount>=4 && info.TotalCount-info.FirstWaveCount<=6,"Each head wave independently contains four to six circles");
                if(age<(request.Complete?.135f:.18f))
                {
                    Require(firstLive==info.FirstWaveCount,"First wave remains alive without resetting");
                    Require(secondLive==(age<info.SecondWaveDelay?0:info.TotalCount-info.FirstWaveCount),"Second wave appears only at its scheduled song time");
                }
                Require(maxError<1e-5 && planeError<1e-6,"Native particles follow distributed world paths and tap normal recoil");
                Require(spawnError<1e-6 && circleError<1e-6,"Circular particles have distributed in-plane origins");
                if(note.Swing.HasValue && !request.Complete)Require(minDot>=Mathf.Cos(30*Mathf.Deg2Rad)-1e-6,"Native flick particles follow authored cone");
                if(request.Complete)Require(count<=3,"Hold endpoint is a small three-point burst");
                particleReport.AppendFormat(CultureInfo.InvariantCulture,"{0},{1:F6},{2},{3},{4},{5},{6:F8},{7:F8},{8:F8},{9:F6},{10:F8},{11:F8},{12:F8},{13},{14},{15:F8},{16},{17}\n",
                    name,game.SongSeconds,slot,index,request.Complete,count,maxError,planeError,minDot,maxAlpha,spawnError,circleError,age,info.FirstWaveCount,info.TotalCount,info.SecondWaveDelay,firstLive,secondLive);
            }
        }
        void RenderOnly(int index)
        {
            stage.Render(default,default);
            for(int i=0;i<game.Map.Notes.Length;i++) if(i!=index)NoteRoot(i).gameObject.SetActive(false);
        }
        void InspectEntry(string name,int index,double d)
        {
            var glyph=Head(index);
            var targetLine=glyph.Find("Hit target").GetComponent<Renderer>();
            var approachLine=glyph.Find("Shrinking approach").GetComponent<Renderer>();
            targetLine.GetPropertyBlock(block); var color=block.GetColor("_BaseColor");
            approachLine.GetPropertyBlock(block); var approachColor=block.GetColor("_BaseColor");
            Require(Math.Abs(color.a-Mathf.SmoothStep(0,1,(float)(1-d)))<1e-5,"Eased entry alpha "+name);
            Require(color==approachColor,"Inner and outer colors match "+name);
            var dot=glyph.Find("Tap centre");
            if(dot!=null)
            {
                dot.GetComponent<Renderer>().GetPropertyBlock(block);
                Require(block.GetColor("_BaseColor").a==color.a,"Tap centre fades with its ring "+name);
            }
            var ribbon=NoteRoot(index).Find("Hold ribbon");
            if(ribbon!=null)
            {
                var body = ribbon.GetComponent<Renderer>();
                body.GetPropertyBlock(block);
                float expected = color.a * (body is LineRenderer ? .45f : 1f);
                if (body is MeshRenderer)
                {
                    var span = block.GetVector("_Span");
                    expected *= Mathf.Clamp01(span.y - span.x);
                }
                float alpha = body.enabled ? block.GetColor("_BaseColor").a : 0;
                Require(Math.Abs(alpha-expected)<1e-5,"Hold ribbon fades with its head "+name);
            }
            Require(Math.Abs(RhythmNoteVisuals.SourceScale(approachLine,block)-(1.1+4*d))<1e-5,"Source approach size "+name);
            Require(Math.Abs(RhythmNoteVisuals.SourceWidth(targetLine,block)-.024375f)<1e-6,"Requested 1.5x stroke "+name);
            Require(Math.Abs(RhythmNoteVisuals.SourceWidth(approachLine,block,approach:true)-RhythmNoteVisuals.SourceWidth(targetLine,block)*.5f)<1e-6,"Outer stroke is half width "+name);
            entryReport.AppendFormat(CultureInfo.InvariantCulture,"{0},{1:F6},{2:F6},{3:F6},{4:F6},{5:F6},{6:F6}\n",
                name,d,color.a,approachColor.a,RhythmNoteVisuals.SourceScale(approachLine,block),RhythmNoteVisuals.SourceWidth(targetLine,block),RhythmNoteVisuals.SourceWidth(approachLine,block,approach:true));
        }

        void Inspect(string name,int sample,int index,Vector3 anchor,Quaternion rotation,double hit,bool miss)
        {
            var note=game.Map.Notes[index]; var root=NoteRoot(index); var glyph=Head(index);
            var renderer=glyph.Find("Hit target").GetComponent<Renderer>(); renderer.GetPropertyBlock(block);
            var color=block.GetColor("_BaseColor");
            double elapsed=game.SongSeconds-hit;
            bool visible=glyph.gameObject.activeInHierarchy;
            float expectedDistance=miss?0:(float)(2*Math.Min(elapsed/game.Map.ApproachSeconds,.2))*game.reach;
            float angle=Quaternion.Angle(rotation,glyph.localRotation);
            var targetLine=renderer;
            var approachLine=glyph.Find("Shrinking approach").GetComponent<Renderer>();
            Require(Vector3.Distance(root.localPosition,anchor)<1e-6,"Fixed head anchor "+name);
            Require(angle<.001,"No head rotation "+name);
            if(elapsed < .15-1e-6)
            {
                Require(visible,"Head exit is visible "+name);
                Require(Math.Abs(glyph.localPosition.magnitude-expectedDistance)<1e-5,"Exit distance "+name);
                Require(!glyph.Find("Shrinking approach").GetComponent<Renderer>().enabled,"Approach closed "+name);
                if(!miss)Require(color.r==1 && color.g==1 && color.b==1,"White residual "+name);
                else Require(color.b>color.r,"Miss retains blue "+name);
                double cutoff=Math.Exp(note.Swing.HasValue?-1.6:-2.4);
                double w=(Math.Exp(-8*elapsed/game.Map.ApproachSeconds)-cutoff)/(1-cutoff);
                float expectedWidth=miss?RhythmNoteVisuals.TargetWidth:(float)((4+16*w)/8)*RhythmNoteVisuals.TargetWidth;
                Require(Math.Abs(RhythmNoteVisuals.SourceWidth(targetLine,block)-expectedWidth)<1e-6,"Renderer follows source stroke "+name);
                if(!miss && Math.Abs(elapsed)<1e-9)
                    Require(Math.Abs(RhythmNoteVisuals.SourceWidth(targetLine,block)-.0609375f)<1e-6,"Hit frame immediately thickens "+name);
            }
            if(elapsed>=.15-1e-6)Require(!visible || color.a<1e-5,"Transparent cutoff "+name);
            float holdError=0; bool cursorVisible=false;
            var cursor=root.Find("Hold cursor");
            if(cursor!=null)
            {
                cursorVisible=cursor.gameObject.activeInHierarchy && cursor.GetComponent<Renderer>().enabled;
                holdError=Vector3.Distance(stage.Root.InverseTransformPoint(cursor.position),game.Map.WorldPosition(note,game.Beat,game.reach));
                Require(cursorVisible && holdError<1e-5,"Independent hold cursor "+name);
            }
            report.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2:F6},{3:F6},{4:F6},{5:F6},{6:F6},{7},{8},{9:F6},{10:F6}\n",
                name,sample,game.SongSeconds,color.a,glyph.localPosition.magnitude,angle,holdError,visible,cursorVisible,RhythmNoteVisuals.SourceWidth(targetLine,block),RhythmNoteVisuals.SourceWidth(approachLine,block,approach:true));
        }
        void Require(bool condition,string message)
        {
            if(!condition) { Status="FAILED: "+message; throw new InvalidOperationException(Status); }
            checks++;
        }
        void SaveFrame(string name,int sample)
        {
            var previous=RenderTexture.active; RenderTexture.active=target;
            pixels.ReadPixels(new Rect(0,0,960,540),0,0,false); pixels.Apply(false);
            RenderTexture.active=previous;
            File.WriteAllBytes(Path.Combine(directory,$"{name}-{sample:00}.png"),pixels.EncodeToPNG());
        }
        void OnDestroy()
        {
            RestoreNote();
            foreach(var item in hidden)if(item)item.enabled=true;
            foreach(var item in hiddenRenderers)if(item)item.enabled=true;
            if(cameraView)cameraView.targetTexture=null;
            if(target){target.Release();Destroy(target);} if(pixels)Destroy(pixels);
            if(probePipeline){QualitySettings.renderPipeline=oldPipeline;Destroy(probePipeline);}
            Application.runInBackground=oldBackground;
            if(game)game.enabled=oldEnabled;
        }
        void RestoreNote()
        {
            if(overriddenNote!=null)overriddenNote.Swing=originalSwing;
            overriddenNote=null;
        }
    }
}
#endif
