using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using static Freeman.WorkshopProject;
using Object = UnityEngine.Object;
using Icon = Freeman.WorkshopIcon;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop : IDisposable
    {
        enum Tool { Tap, Flick, Hold, Select, Point, AttachTap, AttachFlick, Move, Strike, Draw }

        sealed class Marker
        {
            public LineRenderer ring, arrow, path, direction;
        }

        [Serializable]
        sealed class ImportResult
        {
            public string status, name, audio;
        }

        const float TipOffset = .08f;
        const float SelectionRadius = .22f;
        const double Frame = .01;
        internal const float PreviewVolume = .55f;
        const long MaxFileSize = 128L * 1024 * 1024;
        readonly RhythmGame game;
        readonly Func<string, string> musicTitle;
        readonly Func<string, Beatmap> timing;
        internal readonly RhythmRoomArea Area;
        readonly WorkshopLibrary library;
        readonly WorkshopPanel panel;
        readonly AudioSource preview, hitPreview;
        readonly WorkshopScrubAudio scrubAudio;
        readonly Dictionary<Note, double> scrubHits = new Dictionary<Note, double>();
        const double FlashDuration = .13;
        double nextTap, nextFlick, dragFrom, dragElapsed;
        readonly Transform scene;
        readonly SpaceGrid grid;
        readonly LineRenderer activeSegment, placementCursor;
        readonly List<Note> visibleHolds = new List<Note>();
        readonly List<LineRenderer> holdCursors = new List<LineRenderer>();
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        readonly List<Marker> markers = new List<Marker>();
        readonly Func<Beatmap, AudioClip, bool> test;
        readonly List<Vector3> drawing = new List<Vector3>();
        WorkshopProject project;
        string folder, importFolder;
        (string Folder, DateTime Saved)? pendingDeletion;
        AudioClip clip;
        Note selected, pendingHold;
        Note deleteCandidate;
        Tool tool;
        double time, nextRedraw, viewStart, drawTime, drawFrom, drawTo, nextStroke, playDsp, playFrom;
        int zoom;
        bool busy, picking, visible = true, controlsVisible = true, playing, dirty = true, saveFailed;
        Coroutine load, waveform;
        UnityWebRequest request;
        string message = "";
        public bool ExitRequested { get; private set; }
        public bool CanLeave => !busy && !saveFailed;

        public RhythmWorkshop(RhythmGame game, RhythmRoomArea area, Func<Beatmap, AudioClip, bool> test,
            WorkshopLibrary library = null, float initialRadius = .7f, Func<string, string> musicTitle = null,
            Func<string, Beatmap> timing = null)
        {
            this.game = game;
            this.musicTitle = musicTitle;
            this.timing = timing;
            Area = area;
            this.test = test;
            this.library = library ?? new WorkshopLibrary(Path.Combine(Application.persistentDataPath, "Workshop"));
            scene = new GameObject("Workshop preview").transform;
            scene.SetParent(game.transform, false);
            scene.SetPositionAndRotation(area.Origin, area.Rotation);
            grid = new SpaceGrid(scene, true);
            this.initialRadius = initialRadius;
            guideMaterial = RhythmNoteVisuals.TransparentMaterial(game.neutralMaterial);
            globe = new WorkshopGlobe(scene, guideMaterial);
            preview = scene.gameObject.AddComponent<AudioSource>();
            preview.playOnAwake = false;
            preview.spatialBlend = 0;
            preview.volume = PreviewVolume;
            hitPreview = scene.gameObject.AddComponent<AudioSource>();
            hitPreview.playOnAwake = false;
            hitPreview.spatialBlend = 0;
            var dragAudio = new GameObject("Workshop drag audio");
            scrubAudio = dragAudio.AddComponent<WorkshopScrubAudio>();
            dragAudio.transform.SetParent(scene, false);
            pendingLine = MakeLine("Pending hold path", .008f);
            pendingLine.enabled = false;
            RhythmNoteVisuals.SetOpacity(pendingLine, WorkshopIcons.Mint, .72f, tint);
            activeSegment = MakeLine("Workshop selected segment", .029f);
            activeSegment.positionCount = 2;
            activeSegment.enabled = false;
            placementCursor = RhythmNoteVisuals.Shape("Workshop right placement cursor", scene, guideMaterial, false, .004f, .027f);
            RhythmNoteVisuals.SetOpacity(placementCursor, WorkshopIcons.Blue, .9f, tint);
            placementCursor.enabled = false;
            panel = new WorkshopPanel(game.head, game.neutralMaterial, Resources.Load<Font>("FreemanUI/NotoSansSC-Regular"), game.transform);
            AddButtons();
            RefreshGrid();
        }

        void RefreshGrid()
        {
            grid.Place(project?.DisplayBounds() ?? new Rect(-2, -2, 4, 4));
            globe.Path(Track);
            panel.SetTrack(Track);
        }

        void AddButtons()
        {
            AddSphereTools();
            void Exit() => ExitRequested = CanLeave;
            const string homeHint = "返回主菜单";
            panel.AddWelcome(Import, () => OpenProject(1), Exit, homeHint);
            panel.AddHeader(Icon.Import, "导入新音乐", 0, Import);
            panel.AddHeader(Icon.Test, "试玩当前谱面", 1, Test);
            panel.AddHeader(Icon.Home, homeHint, 2, Exit);
            panel.AddTransport(Icon.Back, "后退 0.01 秒", -401, () => Seek(time - Frame));
            panel.AddTransport(Icon.Play, "试听", -312, TogglePlay, () => playing);
            panel.AddTransport(Icon.Forward, "前进 0.01 秒", -223, () => Seek(time + Frame));
            panel.AddTransport(Icon.TrimStart, "设为裁剪起点", -119, () => SetTrim(true));
            panel.AddTransport(Icon.TrimEnd, "设为裁剪终点", 201, () => SetTrim(false));
            panel.AddSpeed(CycleSpeed);
            panel.AddGrid(ChangeGrid, StartCalibration);
            panel.AddTransport(Icon.Zoom, "缩放时间轴", 402, Zoom);

            var notes = WorkshopPanel.Section.Notes;
            AddMode(Icon.Tap, "点击音符", notes, 0, Tool.Tap);
            AddMode(Icon.Flick, "滑击音符", notes, 1, Tool.Flick);
            AddMode(Icon.Hold, "长条音符", notes, 2, Tool.Hold);
            AddMode(Icon.Select, "选中音符", notes, 3, Tool.Select);
            AddMode(Icon.Move, "移动音符", notes, 4, Tool.Move);
            panel.AddTool(Icon.Facing, "定位球心", notes, 5, LocateCenter);
            AddMode(Icon.Strike, "设置滑击的打击方向", notes, 6, Tool.Strike);
            panel.AddTool(Icon.Jump, "跳到选中音符的时间", notes, 7, () => { if (selected != null) Seek(selected.time); });
            panel.AddTool(Icon.Retime, "将选中的音符移到此时", notes, 8, Retiming);
            panel.AddTool(Icon.Delete, "删除选中的音符", notes, 9, Remove);

            var path = WorkshopPanel.Section.Path;
            AddMode(Icon.Point, "编辑轨迹点", path, 0, Tool.Point);
            panel.AddTool(Icon.Split, "在当前时间插入断点", path, 1, Split);
            AddMode(Icon.Draw, "手绘轨迹段", path, 2, Tool.Draw);
            AddMode(Icon.AttachTap, "在长条上附加点击", path, 3, Tool.AttachTap);
            AddMode(Icon.AttachFlick, "在长条上附加滑击", path, 4, Tool.AttachFlick);
            panel.AddTool(Icon.HoldEnd, "设置长条终点时间", path, 5, RetimeHoldEnd);
            panel.AddTool(Icon.DeletePoint, "删除轨迹点", path, 6, RemovePoint);
            panel.AddTool(Icon.Cancel, "取消当前操作", path, 7, () => Choose(Tool.Select));

            var projectTools = WorkshopPanel.Section.Project;
            panel.AddTool(Icon.Previous, "上个谱面", projectTools, 0, () => OpenProject(-1));
            panel.AddTool(Icon.Next, "下个谱面", projectTools, 1, () => OpenProject(1));
            panel.AddTool(Icon.Save, "保存谱面", projectTools, 2, () => Save(true));
            panel.AddChartTransfer(false, () => TransferChart(false));
            panel.AddChartTransfer(true, () => TransferChart(true));
            panel.AddProjectDelete(RequestProjectDeletion, CancelProjectDeletion, ConfirmProjectDeletion);
        }

        void AddMode(Icon icon, string hint, WorkshopPanel.Section section, int index, Tool mode) =>
            panel.AddTool(icon, hint, section, index, () => Choose(mode), () => tool == mode);

        public void Update(WorkshopHandInput left, WorkshopHandInput right, bool inArea, bool play, bool toggleControls,
            Vector2 stick, bool recallPanel, bool back, bool followHeld = false, Vector2 direction = default, bool undo = false)
        {
            PollImport();
            pendingLine.enabled = false;
            if (!visible || ExitRequested) return;
            if (calibration.HasValue && back)
            {
                calibration = null;
                message = "";
                dirty = true;
                return;
            }
            if (drawing.Count > 0 && (back || !inArea || !right.Tracked || toggleControls || recallPanel))
            {
                drawing.Clear();
                message = "";
                back = false;
            }
            if (UpdateFollow(followHeld, inArea && right.Tracked, back))
            {
                placementCursor.enabled = false;
                if (controlsVisible) panel.Input(default, default, 0, Scrub, PanTimeline);
                UpdateVisuals(inArea);
                return;
            }
            bool wasAdjustingTime = panel.AdjustingTime;
            bool wasConfirming = pendingDeletion.HasValue;
            bool dismiss = wasConfirming && (back || toggleControls || recallPanel || !inArea);
            if (dismiss) CancelProjectDeletion();
            if (back && !wasConfirming && !wasAdjustingTime && CanLeave)
            {
                if (pendingHold == null) ExitRequested = true;
                else
                {
                    Choose(Tool.Hold);
                    dirty = true;
                    UpdateVisuals(inArea);
                }
                return;
            }
            if (toggleControls || recallPanel)
            {
                controlsVisible = recallPanel || !controlsVisible;
                if (recallPanel) panel.Recenter();
                panel.SetVisible(controlsVisible);
            }
            if (!inArea) Pause();
            if (play && inArea && drawing.Count == 0 && !wasConfirming && !wasAdjustingTime) TogglePlay();
            Advance();
            double beforeDrag = time;

            var panelHand = game.leftController;
            var ray = new Ray(panelHand.position, panelHand.forward);
#if UNITY_EDITOR
            if (game.RoomPreview && Mouse.current != null)
            {
                var mouse = Mouse.current;
                if (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame || mouse.leftButton.wasReleasedThisFrame ||
                    (mouse.delta.ReadValue() != Vector2.zero && !left.Held))
                {
                    ray = game.head.GetComponent<Camera>().ScreenPointToRay(mouse.position.ReadValue());
                    left = new WorkshopHandInput(true, mouse.leftButton.isPressed, mouse.leftButton.wasPressedThisFrame);
                }
                if (mouse.rightButton.isPressed || mouse.rightButton.wasPressedThisFrame)
                    right = new WorkshopHandInput(true, mouse.rightButton.isPressed, mouse.rightButton.wasPressedThisFrame);
            }
#endif
            if (controlsVisible)
                panel.Input(ray, inArea && !busy && !dismiss && drawing.Count == 0 ? left : default, stick.y, Scrub, PanTimeline);
            if (wasAdjustingTime && !panel.AdjustingTime)
            {
                FinishTimelineDrag();
                if (HasMusic && GridOn) Seek(SnapTime(time));
            }
            if (!visible || ExitRequested) return;

            // Consume both the opening and closing frames so neither hand can edit through the dialog.
            if (wasConfirming || pendingDeletion.HasValue)
            {
                placementCursor.enabled = false;
                if (!pendingDeletion.HasValue) Refresh(inArea);
                return;
            }

            bool stickSeek = inArea && drawing.Count == 0 && !wasAdjustingTime && !panel.Dragging && !recallPanel &&
                Mathf.Abs(stick.x) > .18f && HasMusic && !busy;
            if (undo && inArea && HasMusic && !busy && !panel.Dragging && !wasAdjustingTime)
            {
                Undo();
                UpdateVisuals(inArea);
                return;
            }
            if (GridOn) StepBeat(stickSeek ? stick.x : 0);
            else if (stickSeek)
                Seek(time + stick.x * (Mathf.Abs(stick.x) > .8f ? 4 : .5) * Time.unscaledDeltaTime);

            // A press on the ruler and a tap on the waveform are jumps, not sweeps across the song.
            if (stickSeek || (wasAdjustingTime && panel.AdjustingTime))
                PreviewDrag(beforeDrag, time, Time.unscaledDeltaTime, stickSeek);
            else dragElapsed = 0;

            var position = scene.InverseTransformPoint(game.rightController.TransformPoint(Vector3.forward * TipOffset));
            bool canEdit = right.Tracked && inArea && HasMusic && !busy &&
                !panel.Dragging && !wasAdjustingTime && !panel.ShowingProject;
            if (canEdit && !playing && tool is Tool.Tap or Tool.Flick or Tool.Hold or Tool.Move or Tool.Point)
                position = Stabilize(position);
            else sampleCount = 0;
            stickSwing = canEdit && !followHeld ? StickAngle(direction) : null;
            Quaternion facing = Quaternion.identity;
            if (panel.ShowingSphere) canEdit = false;
            else if (canEdit && !ProjectToSurface(ref position, out facing))
            {
                if (right.Pressed) message = "右手过于靠近球心";
                canEdit = false;
            }
            placementCursor.enabled = canEdit && Inside(Area, position);
            if (canEdit)
            {
                // Preview and commit the exact same point, including a snap onto a Hold.
                double? attachment = null;
                if ((tool is Tool.AttachTap or Tool.AttachFlick) && selected?.kind == NoteKind.Hold)
                {
                    double stamp = NearestOnHold(selected, position, out float distance);
                    // Another point on the same Hold may be outside the current
                    // sphere. Let the real tip touch that part of the path too.
                    Vector3 raw = scene.InverseTransformPoint(game.rightController.TransformPoint(Vector3.forward * TipOffset));
                    double other = NearestOnHold(selected, raw, out float rawDistance);
                    if (rawDistance < distance) { stamp = other; distance = rawDistance; }
                    if (distance <= SelectionRadius * SelectionRadius)
                    {
                        attachment = stamp;
                        position = selected.Sample(stamp);
                        facing = FacingFrom(Track.At(stamp).Center, position);
                    }
                }
                if (placementCursor.enabled) ShowTarget(position, facing);
                if (tool == Tool.Hold && pendingHold != null && time > pendingHold.time + .01)
                    ShowPendingPath(position);
                if (right.Pressed)
                {
                    dirty = true;
                    if (tool == Tool.Draw) StartDrawing(position);
                    else Place(position, attachment);
                }
            }
            if (drawing.Count > 0)
            {
                if (!right.Held) FinishDrawing();
                else if (canEdit && Inside(Area, position) && drawing.Count < MaximumPoints && Time.unscaledTimeAsDouble >= nextStroke)
                {
                    nextStroke = Time.unscaledTimeAsDouble + 1d / 24;
                    if ((position - drawing[drawing.Count - 1]).sqrMagnitude > .0001f) drawing.Add(position);
                }
            }

            UpdateVisuals(inArea);
        }

        void UpdateVisuals(bool inArea)
        {
            if (Track != null)
            {
                var key = Track.At(time);
                globe.Show(key, inArea && WorkshopFollow.Centered(Eye, key.Center));
            }
            if (dirty || Time.unscaledTimeAsDouble >= nextRedraw)
            {
                nextRedraw = Time.unscaledTimeAsDouble + 1d / 25;
                dirty = false;
                if (follow != null)
                {
                    if (pendingHold != null) Track.Resolve(pendingHold, null);
                    globe.Path(Track);
                    panel.SetTrack(Track);
                }
                Refresh(inArea);
            }
            if (controlsVisible) panel.SetPlayhead(time);
            UpdateHoldCursors();
        }

        bool HasMusic => clip != null && project != null;
        double Duration => clip ? clip.length : 0;
        double ViewLength => Math.Min(Duration, zoom == 0 ? Duration : zoom == 1 ? 30 : 5);

        void Refresh(bool inArea)
        {
            var heading = HasMusic ? project.title : "创意工坊";
            string detail = selected == null ? "" : $"    选中 {KindName(selected.kind)} {WorkshopPanel.Clock(selected.time)}" +
                (selected.kind == NoteKind.Hold ? $" — {WorkshopPanel.Clock(selected.End)}" : "");
            string selection = HasMusic ? $"{project.notes.Count} 个音符{detail}" : "";
            if (Track != null)
            {
                var k = Track.At(time);
                selection = panel.ShowingSphere ? $"半径 {Track.Radius:0.00} m    方向 {k.Heading:0}°    {Track.Keys.Count} 帧" :
                    selected == null ? selection : $"{KindName(selected.kind)}   {WorkshopPanel.Clock(selected.time)}    {selected.angles.x:0}° / {selected.angles.y:0}°";
            }
            const string unavailable = "正在等待位置追踪";
            if (HasMusic)
            {
                var hands = project.HandsAt(PlacementTime);
                panel.ShowGrid(project, calibration.HasValue, hands, time, Hint());
            }
            panel.ShowSpeed(follow != null ? 1 : PreviewSpeed);
            panel.Display(heading, inArea ? message : unavailable, selection,
                project?.start ?? 0, project?.end ?? 0, viewStart, viewStart + ViewLength, Duration, zoom);
            DrawScene();
        }

        static string KindName(NoteKind kind) => kind == NoteKind.Hold ? "长条" : kind == NoteKind.Flick ? "滑击" : "点击";

        void Scrub(float fraction) => Seek(viewStart + fraction * ViewLength);

        internal static bool Crossed(double from, double to, double stamp) =>
            from < to ? from < stamp && stamp <= to : to <= stamp && stamp < from;

        void PreviewDrag(double from, double to, double elapsed, bool stick)
        {
            if (!HasMusic || elapsed <= 0) return;
            // Accumulate tiny movements so hand tremor is quiet and a slow sweep keeps its speed.
            if (dragElapsed == 0) dragFrom = from;
            if (to == from) { dragElapsed = 0; return; }
            dragElapsed += elapsed;
            if (!stick && Math.Abs(to - dragFrom) < Math.Min(.01, ViewLength * .00035)
                && to > 0 && to < Duration) return;
            from = dragFrom;
            scrubAudio.Move(from, to, dragElapsed);
            dragElapsed = 0;
            double now = Time.unscaledTimeAsDouble;
            bool tap = false, flick = false;
            foreach (var note in project.notes)
            {
                // Check the whole interval, even if a fast sweep skips the note's visual window.
                if (!Crossed(from, to, note.time)) continue;
                if (note.IsFlick) flick = true;
                else tap = true;
                if (scrubHits.Count < 16 || scrubHits.ContainsKey(note)) scrubHits[note] = now;
            }
            // Merge simultaneous attacks and limit repeated hits during controller jitter.
            if (tap && now >= nextTap && game.tapHitSound)
            {
                hitPreview.PlayOneShot(game.tapHitSound, game.hitSoundVolume);
                nextTap = now + .035;
            }
            if (flick && now >= nextFlick && game.flickHitSound)
            {
                hitPreview.PlayOneShot(game.flickHitSound, game.hitSoundVolume);
                nextFlick = now + .035;
            }
        }

        void StopDragAudio()
        {
            dragElapsed = 0;
            scrubAudio.Stop();
            hitPreview.Stop();
            nextTap = nextFlick = 0;
        }

        void PanTimeline(float fraction)
        {
            if (!HasMusic || busy) return;
            Pause();
            double length = ViewLength;
            double next = Math.Clamp(time + fraction * length, 0, Duration);
            if (next == time) return;
            // Move the song under the needle, allowing temporary blank space at either end.
            // Limit it to half the view so the waveform never disappears during a long drag.
            viewStart = Math.Clamp(viewStart + (next - time), -length / 2, Duration - length / 2);
            time = next;
            dirty = true;
        }

        void FinishTimelineDrag()
        {
            double start = Math.Clamp(viewStart, 0, Duration - ViewLength);
            if (start == viewStart) return;
            viewStart = start;
            dirty = true;
        }

        public void Suspend()
        {
            if (followPressed != null) waitForRelease = true;
            StopFollow();
            Pause();
            StopDragAudio();
            scrubHits.Clear();
            CancelProjectDeletion();
            panel.ClearPointer();
            FinishTimelineDrag();
        }

        void Seek(double where)
        {
            if (!HasMusic || busy) return;
            Pause();
            time = Math.Max(0, Math.Min(Duration, where));
            sampleCount = 0;
            if (message == HandsFull || message.StartsWith("长条中途")) message = "";
            if (time < viewStart || time > viewStart + ViewLength) CenterView();
            dirty = true;
        }

        int SampleIndex(double seconds) => Mathf.Clamp((int)Math.Round(seconds * clip.frequency), 0, clip.samples - 1);

        void Zoom()
        {
            if (!HasMusic) return;
            zoom = (zoom + 1) % 3;
            CenterView();
        }

        void CenterView()
        {
            viewStart = Math.Max(0, Math.Min(Duration - ViewLength, time - ViewLength / 2));
            dirty = true;
        }

        void Advance()
        {
            if (!playing) return;
            time = playFrom + Math.Max(0, AudioSettings.dspTime - playDsp) * preview.pitch;
            if (time >= project.end) { time = project.end; Pause(); }
            if (time > viewStart + ViewLength) CenterView();
        }

        void TogglePlay()
        {
            if (!HasMusic || busy) return;
            if (playing) { Pause(); return; }
            if (time < project.start || time >= project.end) Seek(project.start);
            PlayAt(PreviewSpeed);
        }

        static readonly float[] Speeds = { 1, .75f, .5f, .25f, 1.25f, 1.5f };
        int speedIndex;
        float PreviewSpeed => Speeds[speedIndex];

        void CycleSpeed()
        {
            Advance();
            speedIndex = (speedIndex + 1) % Speeds.Length;
            if (playing) PlayAt(PreviewSpeed);
            message = "";
            dirty = true;
        }

        void PlayAt(float speed)
        {
            Pause();
            StopDragAudio();
            preview.pitch = speed;
            playFrom = time;
            playDsp = AudioSettings.dspTime + .025;
            preview.timeSamples = SampleIndex(time);
            preview.PlayScheduled(playDsp);
            preview.SetScheduledEndTime(playDsp + (project.end - time) / speed);
            playing = true;
            dirty = true;
        }

        public void Pause()
        {
            if (!playing) return;
            playing = false;
            preview.Stop();
            dirty = true;
        }

        void SetTrim(bool first)
        {
            if (!HasMusic || busy) return;
            Pause();
            if (!project.SetRange(first ? time : project.start, first ? project.end : time, Duration))
            { message = "裁剪起止至少相隔 0.10 秒"; return; }
            message = "";
            Save();
        }

        void Save(bool explicitSave = false)
        {
            if (!HasMusic || busy) return;
            project.Resolve();
            if (pendingHold != null) Track.Resolve(pendingHold, null);
            RefreshGrid();
            try
            {
                bool crowded = repairing && !project.FitsHands();
                var json = WorkshopLibrary.Save(folder, project, crowded);
                repairing = crowded;
                Remember(json);
                saveFailed = false;
                if (explicitSave) message = "谱面已保存到头显";
            }
            catch (Exception error)
            {
                saveFailed = true;
                message = "保存失败，请检查存储空间后重试";
                Debug.LogWarning(error.Message);
            }
            dirty = true;
        }

        void RequestProjectDeletion()
        {
            if (!HasMusic || busy || pendingDeletion.HasValue) return;
            if (drawing.Count > 0) { message = "请先完成手绘"; return; }
            if (saveFailed) { message = "请先重试保存，再删除谱面"; return; }
            Pause();
            StopDragAudio();
            deleteCandidate = null;
            try
            {
                var saved = library.LastSaved(folder);
                pendingDeletion = (folder, saved);
                panel.ShowDeleteConfirmation(project.title,
                    $"{project.notes.Count} 个音符    ·    {WorkshopPanel.Clock(project.start)} — {WorkshopPanel.Clock(project.end)}    ·    保存于 {saved:yyyy-MM-dd HH:mm:ss}");
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                message = "无法读取当前谱面，请检查存储空间";
                Debug.LogWarning(error.Message);
            }
        }

        public void CancelProjectDeletion()
        {
            if (!pendingDeletion.HasValue) return;
            pendingDeletion = null;
            panel.CloseDeleteConfirmation();
            message = "";
            dirty = true;
        }

        void ConfirmProjectDeletion()
        {
            if (!pendingDeletion.HasValue) return;
            var target = pendingDeletion.Value;
            CancelProjectDeletion();
            if (!HasMusic || busy || folder != target.Folder) return;
            bool cleanedUp;
            try
            {
                if (library.LastSaved(folder) != target.Saved)
                {
                    message = "谱面已更改，请重新打开后再删除";
                    return;
                }
                library.Delete(target.Folder, out cleanedUp);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                message = "删除失败，请检查存储权限后重试";
                Debug.LogWarning(error.Message);
                return;
            }

            ReleaseClip();
            project = null;
            ResetEditing();
            RefreshGrid();
            folder = null;
            selected = null;
            time = viewStart = 0;
            zoom = 0;
            Choose(Tool.Tap);
            panel.SetSection(WorkshopPanel.Section.Notes);
            panel.SetWaveform(null);
            message = cleanedUp ? "已删除谱面，原始音乐已保留" : "谱面已删除，项目文件未完全清理";
        }

        void ReleaseClip()
        {
            StopDragAudio();
            scrubHits.Clear();
            scrubAudio.Bind(null);
            if (waveform != null) game.StopCoroutine(waveform);
            waveform = null;
            preview.clip = null;
            if (clip) Object.Destroy(clip);
            clip = null;
        }

        string IncomingChart => Path.Combine(Application.temporaryCachePath, "freeman-incoming.json");

        void TransferChart(bool export)
        {
            if (busy || !HasMusic || saveFailed) return;
            if (pendingHold != null) { message = "请先完成长条或取消操作"; return; }
            if (export && !project.FitsHands()) { message = HandsFull; return; }
            Pause();
            StopDragAudio();
            try
            {
                string file = Path.Combine(folder, "chart.json");
#if UNITY_ANDROID && !UNITY_EDITOR
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var picker = new AndroidJavaClass("com.freeman.rhythmroom.WorkshopAudioPicker");
                picker.CallStatic("chart", activity, export ? file : IncomingChart, export);
                busy = picking = true;
                message = export ? "请选择 JSON 保存位置" : "请选择与当前音乐配套的 JSON";
#elif UNITY_EDITOR
                if (export)
                {
                    var dest = UnityEditor.EditorUtility.SaveFilePanel("导出工坊谱面", "", "chart", "json");
                    if (string.IsNullOrEmpty(dest)) return;
                    File.Copy(file, dest, true);
                    message = "已导出 JSON，音乐单独保留";
                }
                else
                {
                    var source = UnityEditor.EditorUtility.OpenFilePanel("导入工坊谱面", "", "json");
                    if (!string.IsNullOrEmpty(source)) ImportChart(source);
                }
#else
                message = "请使用 PICO 或 Unity 编辑器";
#endif
            }
            catch (Exception error)
            {
                busy = picking = false;
                message = "无法打开谱面文件";
                Debug.LogWarning(error.Message);
            }
        }

        void ImportChart(string file)
        {
            try
            {
                var item = WorkshopChart.Read(file);
                // MP3 decoders may disagree by a few frames at the end of a song.
                // Only shorten trailing silence. Out-of-range events still fail validation.
                if (item.end > Duration && item.end - Duration <= .08) item.end = Duration;
                item.title = SafeTitle(item.title);
                folder = library.ImportCopy(folder, project.audio, item, Duration);
                project = item;
                ResetEditing();
                selected = null;
                scrubHits.Clear();
                Choose(Tool.Tap);
                RefreshGrid();
                panel.SetSection(WorkshopPanel.Section.Notes);
                Seek(item.start);
                CenterView();
                message = "已用当前音乐另存新谱，原谱保留";
            }
            catch (FormatException error) { message = error.Message; }
            catch (Exception error)
            {
                message = "导入失败，请检查 JSON 和可用空间";
                Debug.LogWarning(error.Message);
            }
        }

        void Import()
        {
            if (busy || saveFailed) return;
            Pause();
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                importFolder = library.NewFolder();
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var picker = new AndroidJavaClass("com.freeman.rhythmroom.WorkshopAudioPicker");
                picker.CallStatic("open", activity, importFolder);
                busy = picking = true;
                message = "等待系统文件选择器";
#elif UNITY_EDITOR
                string source = UnityEditor.EditorUtility.OpenFilePanelWithFilters("导入音乐", "", new[] { "支持的音频", "mp3,wav,ogg" });
                if (string.IsNullOrEmpty(source)) return;
                if (new FileInfo(source).Length > MaxFileSize) { message = "音频不能超过 128 MB"; return; }
                importFolder = library.NewFolder();
                string name = "audio" + Path.GetExtension(source).ToLowerInvariant();
                File.Copy(source, Path.Combine(importFolder, name));
                LoadAudio(importFolder, NewSong(ImportedTitle(source), name), true);
#else
                message = "请在 PICO 或 Unity 编辑器里导入本地音乐";
#endif
            }
            catch (Exception error)
            {
                busy = picking = false;
                message = "无法打开音频文件";
                Debug.LogWarning(error.Message);
            }
        }

        void PollImport()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!picking) return;
            string json;
            using (var picker = new AndroidJavaClass("com.freeman.rhythmroom.WorkshopAudioPicker"))
                json = picker.CallStatic<string>("consume");
            if (string.IsNullOrEmpty(json)) return;
            busy = picking = false;
            var result = JsonUtility.FromJson<ImportResult>(json);
            if (result.status == "imported")
            {
                ImportChart(IncomingChart);
                try { File.Delete(IncomingChart); } catch (IOException e) { Debug.LogWarning(e.Message); }
            }
            else if (result.status == "exported") message = "已导出 JSON，音乐单独保留";
            else if (result.status == "transfer") message = "文件读写失败，请检查权限和文件大小";
            else if (result.status == "ok")
                LoadAudio(importFolder, NewSong(ImportedTitle(result.name), result.audio), true);
            else
            {
                message = result.status switch
                {
                    "cancel" => "",
                    "picker" => "头显没有可用的文件选择器",
                    "format" => "请选择 MP3、WAV 或 OGG",
                    "size" => "音频不能超过 128 MB",
                    _ => "无法读取所选音频"
                };
            }
#endif
        }

        void OpenProject(int direction)
        {
            if (busy || saveFailed) return;
            try
            {
                var projects = library.Projects();
                if (projects.Length == 0) { message = "还没有保存的谱面"; return; }
                int current = Array.IndexOf(projects, folder);
                int next = current < 0 ? (direction > 0 ? 0 : projects.Length - 1) : (current + direction + projects.Length) % projects.Length;
                var item = WorkshopLibrary.Read(projects[next]);
                if (item == null) { message = "无法读取谱面"; return; }
                LoadAudio(projects[next], item, false);
            }
            catch (Exception error)
            {
                message = "无法打开本地谱面";
                Debug.LogWarning(error.Message);
            }
        }

        string ImportedTitle(string file)
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            return SafeTitle(musicTitle?.Invoke(stem) ?? stem);
        }

        static string SafeTitle(string raw)
        {
            var name = new string((raw ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').Take(32).ToArray()).Trim();
            return name.Length == 0 ? "本地音乐" : name;
        }

        void LoadAudio(string directory, WorkshopProject item, bool fresh)
        {
            AudioType type = item.audio switch
            {
                "audio.mp3" => AudioType.MPEG,
                "audio.wav" => AudioType.WAV,
                "audio.ogg" => AudioType.OGGVORBIS,
                _ => AudioType.UNKNOWN
            };
            if (type == AudioType.UNKNOWN) { message = "请选择 MP3、WAV 或 OGG"; return; }
            Pause();
            busy = true;
            message = "正在读取音频";
            load = game.StartCoroutine(Decode(directory, item, type, fresh));
        }

        IEnumerator Decode(string directory, WorkshopProject item, AudioType type, bool fresh)
        {
            using (var decoding = UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.Combine(directory, item.audio)).AbsoluteUri, type))
            {
                request = decoding;
                try
                {
                    yield return decoding.SendWebRequest();
                    if (decoding.result != UnityWebRequest.Result.Success)
                    {
                        message = "音频无法解码，请换一个文件";
                        yield break;
                    }
                    var decoded = DownloadHandlerAudioClip.GetContent(decoding);
                    if (!decoded || decoded.length < .1f || decoded.length > 600f)
                    {
                        if (decoded) Object.Destroy(decoded);
                        message = "请选择 0.1 秒至 10 分钟的音乐";
                        yield break;
                    }
                    if (fresh) item.SetRange(0, decoded.length, decoded.length);
                    if (!item.Validate(decoded.length, allowCrowdedDraft: !fresh))
                    {
                        Object.Destroy(decoded);
                        message = "谱面数据无效或音频已损坏";
                        yield break;
                    }
                    ReleaseClip();
                    clip = decoded;
                    preview.clip = clip;
                    scrubAudio.Bind(clip);
                    project = item;
                    ResetEditing();
                    folder = directory;
                    item.title = SafeTitle(item.title);
                    time = item.start;
                    zoom = 0;
                    CenterView();
                    selected = pendingHold = null;
                    saveFailed = false;
                    Choose(Tool.Tap);
                    if (fresh) panel.SetSection(WorkshopPanel.Section.Notes);
                    panel.SetWaveform(null);
                    waveform = game.StartCoroutine(ReadWaveform(clip));
                }
                finally
                {
                    busy = false;
                    request = null;
                    load = null;
                }
                if (fresh) Save();
                else RefreshGrid();
            }
        }

        IEnumerator ReadWaveform(AudioClip source)
        {
            int barCount = Mathf.Clamp(source.samples / 32, 100, 8192);
            // Average sample power preserves quiet passages even when a mix repeatedly hits its peak.
            var power = new float[barCount];
            var counts = new int[barCount];
            const int frames = 4096;
            var block = new float[frames * source.channels];
            for (int offset = 0; offset < source.samples; offset += frames)
            {
                if (!source.GetData(block, offset)) yield break;
                int count = Math.Min(frames, source.samples - offset);
                for (int frame = 0; frame < count; frame += 4)
                {
                    int bar = (int)((long)(offset + frame) * barCount / source.samples);
                    for (int channel = 0; channel < source.channels; channel++)
                    {
                        var sample = block[frame * source.channels + channel];
                        power[bar] += sample * sample;
                    }
                    counts[bar] += source.channels;
                }
                if (offset % (8 * frames) == 0) yield return null;
            }
            for (int i = 0; i < barCount; i++) power[i] /= Mathf.Max(1, counts[i]);
            panel.SetWaveform(power);
            waveform = null;
        }

        void Test()
        {
            if (!HasMusic || busy || saveFailed) return;
            if (pendingHold != null) { message = "请先放置长条终点或取消操作"; return; }
            if (!project.FitsHands()) { message = HandsFull; return; }
            Pause();
            try
            {
                if (test(project.ToBeatmap(Area, Duration), clip)) SetVisible(false);
                else message = "音频仍在加载，请稍后再试";
            }
            catch (InvalidOperationException error) { message = error.Message; }
        }

        public void SetVisible(bool enabled)
        {
            Pause();
            StopDragAudio();
            scrubHits.Clear();
            panel.SetVisible(enabled);
            scene.gameObject.SetActive(enabled);
            controlsVisible = enabled;
            visible = enabled;
        }

        void Choose(Tool next)
        {
            pendingHold = deleteCandidate = null;
            drawing.Clear();
            tool = next;
            sampleCount = 0;
            var cursor = next switch
            {
                Tool.Tap or Tool.AttachTap => WorkshopIcons.Blue,
                Tool.Flick or Tool.AttachFlick => WorkshopIcons.Coral,
                Tool.Hold or Tool.Point or Tool.Draw => WorkshopIcons.Mint,
                _ => Color.white
            };
            cursorFlick = next is Tool.Flick or Tool.AttachFlick;
            RhythmNoteVisuals.SetOutline(placementCursor, cursorFlick, .027f);
            RhythmNoteVisuals.SetOpacity(placementCursor, cursor, .9f, tint);
            message = "";
        }

        void Place(Vector3 position, double? attachment)
        {
            deleteCandidate = null;
            message = "";
            if (tool == Tool.Select) { Select(position); return; }

            if (tool == Tool.Strike)
            {
                if (selected?.IsFlick != true) { message = "未选中滑击音符"; return; }
                SetSwing();
                return;
            }
            if (tool is Tool.AttachTap or Tool.AttachFlick)
            {
                Attach(attachment, position);
                return;
            }

            if (!Inside(Area, position))
            {
                message = Area.IsUnbounded ? "手柄低于地面" : "手柄超出校准区域";
                return;
            }
            if (tool == Tool.Move)
            {
                if (selected == null || !string.IsNullOrEmpty(selected.parent))
                { message = "仅可移动独立音符"; return; }
                selected.angles = Track.Angles(selected.time, position);
                Save();
                return;
            }
            if (tool == Tool.Point)
            {
                if (selected?.SetPoint(time, position) != true)
                { message = "超出长条时间范围"; return; }
                Save();
                return;
            }
            if (time < project.start || time > project.end)
            { message = "超出裁剪范围"; return; }
            double stamp = PlacementTime;

            switch (tool)
            {
                case Tool.Tap: Add(NoteKind.Tap, stamp, position); break;
                case Tool.Flick: Add(NoteKind.Flick, stamp, position); break;
                case Tool.Hold:
                    if (pendingHold == null)
                    {
                        if (project.notes.Count >= MaximumNotes) { message = "已达到音符数量上限"; return; }
                        if (project.HandsAt(stamp) >= 2) { message = HandsFull; return; }
                        pendingHold = MakeNote(NoteKind.Hold, stamp, position);
                        message = "长条 · 终点";
                    }
                    else if (stamp <= pendingHold.time + .01) message = "终点必须晚于起点";
                    else
                    {
                        pendingHold.path.Add(new Point { position = position, time = stamp, angles = Track.Angles(stamp, position) });
                        if (!project.FitsHands(pendingHold))
                        {
                            pendingHold.path.Clear();
                            message = "长条中途双手已占用，缩短长条或按 B 取消";
                            return;
                        }
                        project.notes.Add(selected = pendingHold);
                        pendingHold = null;
                        Save();
                    }
                    break;
            }
        }

        Note MakeNote(NoteKind kind, double stamp, Vector3 position)
        {
            var note = new Note { kind = kind, time = stamp, angles = Track.Angles(stamp, position),
                flickHead = kind == NoteKind.Hold && stickSwing.HasValue, swing = stickSwing ?? 0 };
            Track.Resolve(note, null);
            return note;
        }

        void Add(NoteKind kind, double stamp, Vector3 position, string parent = null)
        {
            if (project.notes.Count >= MaximumNotes) { message = "已达到音符数量上限"; return; }
            var note = MakeNote(kind, stamp, position);
            note.parent = parent;
            if (!project.FitsHands(note)) { message = HandsFull; return; }
            project.notes.Add(selected = note);
            Save();
        }

        void Attach(double? attachment, Vector3 position)
        {
            if (selected?.kind != NoteKind.Hold) { message = "未选中长条"; return; }
            if (attachment is not double stamp) { message = "超出长条吸附范围"; return; }
            var hold = selected;
            if (stamp < project.start || stamp > project.end) { message = "此处超出裁剪范围"; return; }
            Add(tool == Tool.AttachTap ? NoteKind.Tap : NoteKind.Flick, stamp, position, hold.id);
            if (selected?.parent == hold.id)
            {
                selected = hold;
            }
        }

        double NearestOnHold(Note hold, Vector3 position, out float distance)
        {
            double best = hold.time, from = hold.time;
            var start = hold.position;
            distance = float.PositiveInfinity;
            foreach (var point in hold.Curve)
            {
                var offset = point.position - start;
                float along = offset.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector3.Dot(position - start, offset) / offset.sqrMagnitude)
                    : Mathf.Clamp01((float)((time - from) / (point.time - from)));
                float error = (start + offset * along - position).sqrMagnitude;
                double stamp = from + (point.time - from) * along;
                if (error < distance - .00001f || (Mathf.Abs(error - distance) <= .00001f && Math.Abs(stamp - time) < Math.Abs(best - time)))
                {
                    distance = error;
                    best = stamp;
                }
                start = point.position;
                from = point.time;
            }
            return best;
        }

        void Select(Vector3 position)
        {
            Note nearest = null;
            double stamp = 0, best = double.PositiveInfinity;
            float radius = RhythmRoom.NoteRadius;
            foreach (var note in project.notes)
            {
                double t = note.time;
                float distance;
                if (note.kind == NoteKind.Hold) t = NearestOnHold(note, position, out distance);
                else distance = (project.PositionOf(note) - position).sqrMagnitude;
                if (distance > SelectionRadius * SelectionRadius) continue;
                double score = distance + Math.Min(5, Math.Abs(t - time)) * .001;
                // At the same point on a Hold, let the attached note win so its strike can be edited.
                if (!string.IsNullOrEmpty(note.parent) && distance < radius * radius) score -= radius * radius;
                if (score >= best) continue;
                best = score;
                stamp = t;
                nearest = note;
            }
            if (nearest == null) { message = "附近没有可选音符"; return; }
            selected = nearest;
            Seek(stamp);
        }

        void Split()
        {
            if (!HasMusic || busy || selected?.kind != NoteKind.Hold ||
                time <= selected.time + MinimumGap || time >= selected.End - MinimumGap)
            { message = "未选中可切分的长条段"; return; }
            if (!selected.SetPoint(time, selected.Sample(time))) { message = "轨迹点已达到上限"; return; }
            message = "";
            Save();
        }

        void StartDrawing(Vector3 grip)
        {
            if (selected?.kind != NoteKind.Hold || !Inside(Area, grip)) { message = "未选中可手绘的长条段"; return; }
            double previous = selected.time;
            foreach (var point in selected.path)
            {
                if (time >= previous && time < point.time)
                {
                    Pause();
                    drawTime = time;
                    drawFrom = previous;
                    drawTo = point.time;
                    drawing.Add(grip);
                    nextStroke = Time.unscaledTimeAsDouble;
                    message = "手绘中";
                    return;
                }
                previous = point.time;
            }
            message = "当前时间不在轨迹段内";
        }

        void FinishDrawing()
        {
            int room = MaximumPoints - selected.path.Count;
            int count = Math.Min(room, drawing.Count);
            if (count < 2 || drawTo - drawFrom <= .01)
            { drawing.Clear(); message = "轨迹太短或轨迹点已达到上限"; return; }
            for (int i = 0; i < count; i++)
            {
                int sample = (int)((long)i * (drawing.Count - 1) / (count - 1));
                double stamp = drawFrom + (drawTo - drawFrom) * (i + 1d) / (count + 1d);
                if (stamp - drawFrom > MinimumGap && drawTo - stamp > MinimumGap)
                    selected.SetPoint(stamp, Track.Position(stamp, Track.Angles(drawTime, drawing[sample])));
            }
            drawing.Clear();
            message = "";
            Save();
        }

        void Retiming()
        {
            if (!HasMusic || busy || selected == null) return;
            if (!project.MoveTime(selected, time)) { message = project.FitsHands(moving: selected, shift: time - selected.time) ? "超出裁剪范围或所属长条" : HandsFull; return; }
            message = "";
            Save();
        }

        void RetimeHoldEnd()
        {
            if (!HasMusic || busy || selected == null) return;
            if (!project.SetHoldEnd(selected, time)) { message = project.FitsHands(moving: selected, tail: time) ? "终点须晚于最后一个断点及附加音符" : HandsFull; return; }
            message = "";
            Save();
        }

        void RemovePoint()
        {
            if (!HasMusic || busy || selected?.kind != NoteKind.Hold || selected.path.Count < 2) return;
            int closest = -1;
            double gap = .05;
            for (int i = 0; i < selected.path.Count - 1; i++)
            {
                double distance = Math.Abs(selected.path[i].time - time);
                if (distance >= gap) continue;
                closest = i;
                gap = distance;
            }
            if (closest < 0) { message = "当前时间没有内部轨迹点"; return; }
            selected.path.RemoveAt(closest);
            message = "";
            Save();
        }

        void Remove()
        {
            if (!HasMusic || busy || selected == null) return;
            if (selected.kind == NoteKind.Hold && deleteCandidate != selected && project.notes.Any(note => note.parent == selected.id))
            {
                deleteCandidate = selected;
                message = "再按一次删除，会同时删除该长条上的附加音符";
                return;
            }
            project.Remove(selected);
            scrubHits.Clear();
            selected = deleteCandidate = null;
            message = "";
            Save();
        }

        Marker GetMarker(int index)
        {
            if (index == markers.Count)
            {
                markers.Add(new Marker
                {
                    ring = RhythmNoteVisuals.Shape("Workshop tap", scene, guideMaterial, false, .006f),
                    arrow = RhythmNoteVisuals.Shape("Workshop flick", scene, guideMaterial, true, .006f),
                    path = MakeLine("Workshop hold", .018f),
                    direction = MakeLine("Workshop orientation", .008f)
                });
            }
            return markers[index];
        }

        LineRenderer MakeLine(string name, float width)
        {
            var item = new GameObject(name, typeof(LineRenderer));
            item.transform.SetParent(scene, false);
            var line = item.GetComponent<LineRenderer>();
            line.sharedMaterial = guideMaterial;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            return line;
        }

        void DrawScene()
        {
            int count = 0;
            visibleHolds.Clear();
            if (project != null)
            {
                double now = Time.unscaledTimeAsDouble;
                foreach (var note in project.notes)
                {
                    float flash = 0;
                    if (scrubHits.TryGetValue(note, out double crossed))
                    {
                        flash = Mathf.Clamp01(1 - (float)((now - crossed) / FlashDuration));
                        if (flash <= 0) scrubHits.Remove(note);
                    }
                    double window = !playing && GridOn ? Math.Min(.65, 60 / project.bpm) : .65;
                    if (flash > 0 || note == selected || note.time <= time + window && note.End >= time - window)
                    {
                        // During a take, refresh only visible geometry. Save resolves the full chart once.
                        if (follow != null) Track.Resolve(note, project.ParentOf(note));
                        if (note.kind == NoteKind.Hold) visibleHolds.Add(note);
                        DrawNote(note, GetMarker(count++), flash);
                    }
                }
            }
            if (pendingHold != null) DrawNote(pendingHold, GetMarker(count++));
            if (drawing.Count > 0)
            {
                var stroke = GetMarker(count++);
                Hide(stroke);
                stroke.path.enabled = true;
                stroke.path.positionCount = drawing.Count;
                for (int i = 0; i < drawing.Count; i++) stroke.path.SetPosition(i, drawing[i]);
            }
            for (int i = count; i < markers.Count; i++) Hide(markers[i]);
            DrawSelectedSegment();
        }

        void UpdateHoldCursors()
        {
            // Only pool rings for simultaneous active Holds, independent of the selection.
            int count = 0;
            foreach (var hold in visibleHolds)
            {
                if (time < hold.time || time > hold.End) continue;
                if (count == holdCursors.Count)
                {
                    var ring = RhythmNoteVisuals.Shape("Workshop position at time", scene, guideMaterial, false, .008f, .045f);
                    RhythmNoteVisuals.SetOpacity(ring, Color.white, 1, tint);
                    holdCursors.Add(ring);
                }
                var cursor = holdCursors[count++];
                var position = hold.Sample(time);
                cursor.transform.SetLocalPositionAndRotation(position, FacingFrom(Track.At(time).Center, position));
                cursor.enabled = true;
            }
            for (int i = count; i < holdCursors.Count; i++) holdCursors[i].enabled = false;
        }

        void DrawSelectedSegment()
        {
            activeSegment.enabled = selected?.kind == NoteKind.Hold && time >= selected.time && time <= selected.End;
            if (!activeSegment.enabled) return;
            var origin = selected.position;
            double from = selected.time;
            foreach (var point in selected.path)
            {
                if (time <= point.time)
                {
                    RhythmNoteVisuals.SetOpacity(activeSegment, new Color(1, .65f, .22f), 1, tint);
                    var curve = selected.Curve;
                    int first = 0;
                    while (curve[first].time <= from) first++;
                    int last = first;
                    while (curve[last].time < point.time) last++;
                    activeSegment.positionCount = last - first + 2;
                    activeSegment.SetPosition(0, origin);
                    for (int i = first; i <= last; i++) activeSegment.SetPosition(i - first + 1, curve[i].position);
                    break;
                }
                origin = point.position;
                from = point.time;
            }
        }

        void DrawNote(Note note, Marker marker, float flash = 0)
        {
            bool flick = note.IsFlick;
            var position = project.PositionOf(note);
            var facing = note.facing;
            if (flick)
            {
                var local = Quaternion.Inverse(facing) * note.strike;
                facing *= Quaternion.AngleAxis(-Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg, Vector3.forward);
            }
            marker.ring.enabled = !flick;
            marker.arrow.enabled = flick;
            var glyph = flick ? marker.arrow : marker.ring;
            glyph.transform.SetLocalPositionAndRotation(position, facing);
            var color = note.kind == NoteKind.Hold ? WorkshopIcons.Mint : flick ? WorkshopIcons.Coral : WorkshopIcons.Blue;
            glyph.transform.localScale = Vector3.one * (1 + .25f * flash);
            glyph.widthMultiplier = (note == selected ? .009f : .006f) + .009f * flash;
            float opacity = !playing && note != selected && note != pendingHold &&
                (time + MinimumGap < note.time || time - MinimumGap > note.End) ? .28f : 1;
            opacity = Mathf.Max(flash, opacity);
            RhythmNoteVisuals.SetOpacity(glyph, Color.Lerp(color, Color.white, flash), opacity, tint);
            marker.path.enabled = note.path.Count > 0;
            if (marker.path.enabled)
            {
                RhythmNoteVisuals.SetOpacity(marker.path, color, opacity, tint);
                var curve = note.Curve;
                marker.path.positionCount = curve.Count + 1;
                marker.path.SetPosition(0, position);
                for (int i = 0; i < curve.Count; i++) marker.path.SetPosition(i + 1, curve[i].position);
            }
            marker.direction.enabled = flick;
            if (marker.direction.enabled)
            {
                RhythmNoteVisuals.SetOpacity(marker.direction, note == selected ? Color.white : color, opacity, tint);
                marker.direction.positionCount = 2;
                marker.direction.SetPosition(0, position);
                marker.direction.SetPosition(1, position + note.strike * .19f);
            }
        }

        static void Hide(Marker marker) => marker.ring.enabled = marker.arrow.enabled = marker.path.enabled = marker.direction.enabled = false;

        public void Dispose()
        {
            StopFollow();
            Pause();
            request?.Abort();
            if (load != null) game.StopCoroutine(load);
            ReleaseClip();
            grid.Dispose();
            Object.Destroy(guideMaterial);
            panel.Dispose();
            Object.Destroy(scene.gameObject);
        }
    }
}
