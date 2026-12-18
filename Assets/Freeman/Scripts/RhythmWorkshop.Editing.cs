using System;
using System.Collections.Generic;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop
    {
        readonly LineRenderer pendingLine;
        readonly Vector3[] samples = new Vector3[6];
        int sampleCount, sampleIndex, stepDirection;
        double nextStep;
        bool cursorFlick, repairing;
        float? stickSwing;
        double? calibration;
        bool GridOn => project != null && project.division > 0 && !calibration.HasValue;
        double PlacementTime => playing && GridOn ? SnapTime(time) : time;

        double SnapTime(double raw)
        {
            double t = project.Snap(raw);
            if (raw <= 0 || raw >= Duration) return raw;
            if (raw >= project.start && raw <= project.end) return Math.Clamp(t, project.start, project.end);
            return Math.Clamp(t, 0, Duration);
        }

        void ChangeGrid()
        {
            if (!HasMusic || busy) return;
            if (calibration.HasValue || project.bpm <= 0) { StartCalibration(); return; }
            Pause();
            project.division = project.division switch { 0 => 2, 2 => 4, 4 => 1, _ => 0 };
            if (GridOn) Seek(SnapTime(time));
            message = "";
            Save();
        }

        void StartCalibration()
        {
            if (!HasMusic || busy) return;
            Pause();
            if (!calibration.HasValue)
            {
                calibration = time;
                message = "移到 8 拍后，再点一次对拍。B 取消";
            }
            else
            {
                double interval = time - calibration.Value;
                if (interval < .5 || interval > 24)
                { message = "选择同一段音乐中相隔 8 拍的两个位置"; dirty = true; return; }
                project.beatZero = calibration.Value;
                project.bpm = Math.Round(480 / interval, 2);
                project.division = 2;
                calibration = null;
                message = "已开启半拍吸附";
                Save();
            }
            dirty = true;
        }

        void StepBeat(float input)
        {
            int direction = Mathf.Abs(input) < .35f ? 0 : input > 0 ? 1 : -1;
            if (direction == 0) { stepDirection = 0; return; }
            double now = Time.unscaledTimeAsDouble;
            if (stepDirection == direction && now < nextStep) return;
            nextStep = now + (stepDirection != direction ? .36 : .12);
            stepDirection = direction;
            double gap = 60 / (project.bpm * project.division);
            double next = project.Snap(time);
            if ((next - time) * direction <= MinimumGap) next += direction * gap;
            Seek(next);
        }

        // Filter just the last few stationary tip samples. Large moves,
        // transport changes and tracking loss must never drag a new note back.
        Vector3 Stabilize(Vector3 raw)
        {
            if (sampleCount > 0 && (raw - samples[(sampleIndex + samples.Length - 1) % samples.Length]).sqrMagnitude > .035f * .035f)
                sampleCount = 0;
            if (sampleCount == 0) sampleIndex = 0;
            samples[sampleIndex] = raw;
            sampleIndex = (sampleIndex + 1) % samples.Length;
            sampleCount = Math.Min(samples.Length, sampleCount + 1);
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < sampleCount; i++) sum += samples[i];
            Vector3 average = sum / sampleCount;
            return Vector3.Lerp(average, raw, Mathf.InverseLerp(.018f, .038f, (raw - average).magnitude));
        }

        internal static float? StickAngle(Vector2 axis)
        {
            if (axis.sqrMagnitude < .45f * .45f) return null;
            float angle = Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg;
            float cardinal = Mathf.Round(angle / 45) * 45;
            return Mathf.Repeat(Mathf.Abs(angle - cardinal) < 7 ? cardinal : Mathf.Round(angle / 5) * 5, 360);
        }

        void ShowTarget(Vector3 position, Quaternion facing)
        {
            bool flick = tool is Tool.Flick or Tool.AttachFlick ||
                (tool == Tool.Hold && pendingHold == null && stickSwing.HasValue);
            if (flick != cursorFlick)
            {
                RhythmNoteVisuals.SetOutline(placementCursor, flick, .027f);
                cursorFlick = flick;
            }
            if (flick) facing *= Quaternion.AngleAxis(-stickSwing.GetValueOrDefault(), Vector3.forward);
            placementCursor.transform.SetLocalPositionAndRotation(position, facing);
        }

        void ShowPendingPath(Vector3 end)
        {
            double stamp = PlacementTime;
            if (stamp <= pendingHold.time) return;
            var a = pendingHold.angles;
            var b = Track.Angles(stamp, end);
            pendingLine.enabled = true;
            const int steps = 24;
            pendingLine.positionCount = steps + 1;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                double t = pendingHold.time + (stamp - pendingHold.time) * u;
                pendingLine.SetPosition(i, Track.Position(t, new Vector2(
                    Mathf.LerpAngle(a.x, b.x, u), Mathf.Lerp(a.y, b.y, u))));
            }
        }

        string Hint()
        {
            if (repairing) return "有重叠音符，请移走或删除";
            if (calibration.HasValue) return "定位到 8 拍后，再点对拍";
            if (panel.ShowingSphere) return "站入蓝圈，按住右摇杆录制走位";
            if (panel.ShowingProject) return "X 试听    Y 显隐";
            if (pendingHold != null) return "移动时间，再按右扳机定终点";
            return tool switch
            {
                Tool.Hold => stickSwing.HasValue ? $"滑击起手 {stickSwing:0}°" : "右扳机定起点，推右摇杆改滑击",
                Tool.Flick or Tool.AttachFlick => $"右摇杆定方向  {stickSwing.GetValueOrDefault():0}°",
                Tool.Tap => GridOn ? "左摇杆逐格移动，右扳机放置" : "左手定位时间，右扳机放置",
                _ => "X 试听    Y 显隐"
            };
        }

        // Reuse the JSON already generated for local autosave. Keep a hard
        // memory bound and never carry history across songs or delete a file.
        readonly List<string> history = new List<string>();
        int historyChars;

        void ResetEditing()
        {
            history.Clear();
            historyChars = stepDirection = sampleCount = 0;
            calibration = null;
            repairing = project != null && !project.FitsHands();
            if (project != null) Remember(WorkshopChart.Encode(project, repairing));
        }

        void Remember(string json)
        {
            if (history.Count > 0 && history[history.Count - 1] == json) return;
            history.Add(json);
            historyChars += json.Length;
            while (history.Count > 1 && (history.Count > 21 || historyChars > 4 * 1024 * 1024))
            {
                historyChars -= history[0].Length;
                history.RemoveAt(0);
            }
        }

        void Undo()
        {
            Pause();
            dirty = true;
            if (drawing.Count > 0 || pendingHold != null) { Choose(tool); return; }
            if (history.Count < 2 && !saveFailed) { message = "没有可撤销的操作"; return; }
            if (!saveFailed)
            {
                historyChars -= history[history.Count - 1].Length;
                history.RemoveAt(history.Count - 1);
            }
            project = WorkshopChart.Decode(history[history.Count - 1], allowCrowdedDraft: true);
            repairing = !project.FitsHands();
            selected = deleteCandidate = null;
            calibration = null;
            scrubHits.Clear();
            sampleCount = 0;
            message = "已撤销";
            Save();
        }
    }
}
