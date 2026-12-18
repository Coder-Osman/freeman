using System;
using UnityEngine;
using static Freeman.WorkshopProject;
using Icon = Freeman.WorkshopIcon;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop
    {
        readonly WorkshopGlobe globe;
        readonly Material guideMaterial;
        readonly float initialRadius;
        WorkshopFollow follow;
        double? followPressed;
        bool waitForRelease;
        Vector3 Eye => scene.InverseTransformPoint(game.head.position);
        WorkshopSphere Track => project?.sphere;

        WorkshopProject NewSong(string title, string audio)
        {
            var song = WorkshopProject.NewSong(title, audio, Eye, initialRadius);
            var source = timing?.Invoke(title);
            if (source != null)
            {
                song.bpm = source.Bpm;
                song.beatZero = source.OffsetSeconds;
                song.division = 2;
            }
            return song;
        }

        void AddSphereTools()
        {
            var tab = WorkshopPanel.Section.Sphere;
            panel.OnSection = _ =>
            {
                message = pendingHold == null ? "" : "长条 · 终点";
                dirty = true;
            };
            panel.AddTool(Icon.Pin, "定位球心", tab, 0, LocateCenter);
            panel.AddTool(Icon.Point, "插入球心关键帧", tab, 1,
                () => Turn(0), () => Track != null && Track.Find(time) >= 0);
            panel.AddTool(Icon.Facing, "记录朝向", tab, 2, SetHeading);
            panel.AddTool(Icon.Back, "球面向左转 15°", tab, 3, () => Turn(-15));
            panel.AddTool(Icon.Forward, "球面向右转 15°", tab, 4, () => Turn(15));
            panel.AddTool(Icon.ZoomOut, "全曲半径缩小 5 厘米", tab, 5, () => Resize(-.05f));
            panel.AddTool(Icon.Zoom, "全曲半径增大 5 厘米", tab, 6, () => Resize(.05f));
            panel.AddTool(Icon.Previous, "跳到上个球心关键帧", tab, 7, () => JumpKey(false));
            panel.AddTool(Icon.Next, "跳到下个球心关键帧", tab, 8, () => JumpKey(true));
            panel.AddTool(Icon.DeletePoint, "删除此刻的球心关键帧", tab, 9, DeleteKey);
        }

        void LocateCenter()
        {
            Vector3 delta = Track.At(time).Center - Eye;
            delta.y = 0;
            Vector3 local = game.head.InverseTransformDirection(scene.TransformDirection(delta));
            float turn = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            message = WorkshopFollow.Centered(Eye, Track.At(time).Center)
                ? "已在球心"
                : $"球心在{(turn < 0 ? "左" : "右")}侧 {Mathf.Abs(turn):0}°，距离 {delta.magnitude:0.00} 米";
            dirty = true;
        }

        void SetHeading()
        {
            var key = Track.At(time);
            Vector3 forward = scene.InverseTransformDirection(game.head.forward);
            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            CommitKey(key.Center,
                key.Heading + Mathf.DeltaAngle(key.Heading, yaw));
        }

        void Turn(int degrees)
        {
            var key = Track.At(time);
            CommitKey(key.Center, key.Heading + degrees);
        }

        void CommitKey(Vector3 center, float heading)
        {
            Pause();
            if (!Track.Set(time, center, heading)) { message = "球心关键帧已达上限"; return; }
            message = "";
            Save();
        }

        void Resize(float delta)
        {
            Track.Radius = Mathf.Clamp(Mathf.Round((Track.Radius + delta) * 100) / 100,
                WorkshopSphere.MinRadius, Mathf.Min(WorkshopSphere.MaxRadius, Track.Height));
            message = "";
            Save();
        }

        void JumpKey(bool next)
        {
            int i = next ? Track.After(time + MinimumGap) : Track.After(time - MinimumGap) - 1;
            if (i < 0 || i >= Track.Keys.Count) { message = next ? "没有更晚的关键帧" : "没有更早的关键帧"; return; }
            Seek(Track.Keys[i].Time);
        }

        void DeleteKey()
        {
            int k = Track.Find(time);
            if (k < 0) { message = "当前时间没有关键帧"; return; }
            if (Track.Keys.Count == 1) { message = "至少需要一个球心关键帧"; return; }
            Pause();
            Track.Keys.RemoveAt(k);
            Track.RefreshHeadings();
            message = "";
            Save();
        }

        bool UpdateFollow(bool held, bool tracked, bool back)
        {
            // A disconnected controller reporting "up" is not a physical release.
            if (!held && tracked) waitForRelease = false;
            if (!held || !tracked) followPressed = null;
            if (follow != null)
            {
                Advance();
                string error = null;
                if (!tracked) error = "追踪中断，已停止跟随";
                else follow.Record(time, Eye, out error);
                if (error != null) time = follow.LastTime;
                if (!held || back || !playing || error != null)
                    StopFollow(error);
                return true;
            }

            if (!held || waitForRelease) return false;
            if (!tracked || back || !HasMusic || busy || panel.Dragging || pendingDeletion.HasValue || drawing.Count > 0)
            {
                waitForRelease = true;
                return false;
            }
            if (!WorkshopFollow.Centered(Eye, Track.At(time).Center))
            {
                message = "超出球心录制范围";
                waitForRelease = true;
                dirty = true;
                return false;
            }
            followPressed ??= Time.unscaledTimeAsDouble;
            if (Time.unscaledTimeAsDouble - followPressed.Value < WorkshopFollow.HoldSeconds) return false;

            waitForRelease = true;
            Advance();
            if (time < project.start || time >= project.end - MinimumGap)
            {
                message = "超出裁剪范围";
                dirty = true;
                return false;
            }
            var key = Track.At(time);
            if (!WorkshopFollow.Centered(Eye, key.Center)) return false;
            panel.ClearPointer();
            follow = new WorkshopFollow(Track, time, Eye);
            if (!playing || preview.pitch != 1) PlayAt(1);
            message = "跟随录制中  ·  1×";
            dirty = true;
            return true;
        }

        void StopFollow(string error = null)
        {
            if (follow == null) return;
            bool save = follow.Recorded;
            follow.Finish();
            follow = null;
            Pause();
            preview.pitch = PreviewSpeed;
            dirty = true;
            message = error ?? "";
            if (save) Save();
        }

        // Moving an existing note edits its own time slice even if the playhead
        // is elsewhere. Selecting and attaching can also reach past/future paths.
        bool ProjectToSurface(ref Vector3 tip, out Quaternion facing)
        {
            double stamp = tool == Tool.Move && selected != null ? selected.time :
                tool is Tool.Tap or Tool.Flick or Tool.Hold ? PlacementTime : time;
            var center = Track.At(stamp).Center;
            var d = tip - center;
            facing = FacingFrom(center, tip);
            if (tool == Tool.Strike) return true;
            if (d.sqrMagnitude < .0004f) return false;
            tip = center + d.normalized * Track.Radius;
            return true;
        }

        void SetSwing()
        {
            if (stickSwing.HasValue)
            {
                selected.swing = stickSwing.Value;
                Save();
                return;
            }
            var axis = Quaternion.Inverse(selected.facing) * scene.InverseTransformDirection(game.rightController.forward);
            if (axis.x * axis.x + axis.y * axis.y < .003f) { message = "滑击方向无效"; return; }
            selected.swing = Mathf.Repeat(Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg, 360);
            message = $"滑击方向  {selected.swing:0}°";
            Save();
        }
    }
}
