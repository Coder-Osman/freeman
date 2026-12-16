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
        bool draggingCenter;
        Vector3 gripStart;
        WorkshopSphere.Key priorKey;
        int priorIndex;
        WorkshopSphere Track => project?.sphere;

        WorkshopProject NewSong(string title, string audio) =>
            WorkshopProject.NewSong(title, audio, scene.InverseTransformPoint(game.head.position), initialRadius);

        void AddSphereTools()
        {
            var tab = WorkshopPanel.Section.Sphere;
            panel.OnSection = section =>
            {
                if (section == tab)
                {
                    Pause();
                    message = "按住右扳机拖动球心，松手记录。定位图标移到脚下";
                }
                else if (Track != null)
                    message = pendingHold == null ? "移动右手选择球面落点，按右扳机确认" : "请继续放置长条终点";
                dirty = true;
            };
            panel.AddTool(Icon.Pin, "将球心移到我的站位，记录此刻朝向", tab, 0, () => SetCenter(true));
            panel.AddTool(Icon.Point, "在此刻插入关键帧，保持当前球心位置", tab, 1,
                () => Turn(0), () => Track != null && Track.Find(time) >= 0);
            panel.AddTool(Icon.Facing, "保持位置，记录我面朝的方向", tab, 2, () => SetCenter(false));
            panel.AddTool(Icon.Back, "球面向左转 15°", tab, 3, () => Turn(-15));
            panel.AddTool(Icon.Forward, "球面向右转 15°", tab, 4, () => Turn(15));
            panel.AddTool(Icon.ZoomOut, "全曲半径缩小 5 厘米", tab, 5, () => Resize(-.05f));
            panel.AddTool(Icon.Zoom, "全曲半径增大 5 厘米", tab, 6, () => Resize(.05f));
            panel.AddTool(Icon.Previous, "跳到上个球心关键帧", tab, 7, () => JumpKey(false));
            panel.AddTool(Icon.Next, "跳到下个球心关键帧", tab, 8, () => JumpKey(true));
            panel.AddTool(Icon.DeletePoint, "删除此刻的球心关键帧", tab, 9, DeleteKey);
        }

        void SetCenter(bool move)
        {
            var key = Track.At(time);
            Vector3 forward = scene.InverseTransformDirection(game.head.forward);
            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            CommitKey(move ? scene.InverseTransformPoint(game.head.position) : key.Center,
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
            message = "已记录球心和朝向，拖动时间轴可预览";
            Save();
        }

        void Resize(float delta)
        {
            Track.Radius = Mathf.Clamp(Mathf.Round((Track.Radius + delta) * 100) / 100,
                WorkshopSphere.MinRadius, Mathf.Min(WorkshopSphere.MaxRadius, Track.Height));
            message = $"全曲球面半径  {Track.Radius:0.00} 米";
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
            if (k < 0) { message = "请先跳到需要删除的关键帧"; return; }
            if (Track.Keys.Count == 1) { message = "请保留至少一个球心关键帧"; return; }
            Pause();
            Track.Keys.RemoveAt(k);
            message = "已删除球心关键帧，音符角度保留";
            Save();
        }

        void CancelDrag()
        {
            if (!draggingCenter) return;
            draggingCenter = false;
            if (priorIndex >= 0) Track.Keys[priorIndex] = priorKey;
            else Track.Keys.RemoveAt(Track.Find(time));
            project.Resolve();
            RefreshGrid();
            dirty = true;
        }

        // Do not accumulate controller jitter or write every frame to storage.
        void DragCenter(WorkshopHandInput hand, Vector3 grip)
        {
            if (hand.Pressed && !draggingCenter && !panel.Dragging && !busy)
            {
                Pause();
                priorIndex = Track.Find(time);
                priorKey = priorIndex >= 0 ? Track.Keys[priorIndex] : Track.At(time);
                if (!Track.Set(time, priorKey.Center, priorKey.Heading)) { message = "球心关键帧已达上限"; return; }
                gripStart = grip;
                draggingCenter = true;
            }
            if (!draggingCenter) return;
            if (!hand.Held)
            {
                draggingCenter = false;
                message = "已记录球心位置";
                Save();
                return;
            }
            Track.Set(time, priorKey.Center + (grip - gripStart), priorKey.Heading);
            project.Resolve();
            globe.Path(Track);
            dirty = true;
        }

        // Moving an existing note edits its own time slice even if the playhead
        // is elsewhere. Selecting and attaching can also reach past/future paths.
        bool ProjectToSurface(ref Vector3 tip, out Quaternion facing)
        {
            double stamp = tool == Tool.Move && selected != null ? selected.time : time;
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
            var axis = Quaternion.Inverse(selected.facing) * scene.InverseTransformDirection(game.rightController.forward);
            if (axis.x * axis.x + axis.y * axis.y < .003f) { message = "请沿球面指向滑击方向"; return; }
            selected.swing = Mathf.Repeat(Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg, 360);
            message = $"滑击方向  {selected.swing:0}°";
            Save();
        }
    }
}
