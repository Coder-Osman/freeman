using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        sealed class TutorialPoster : RoomCard
        {
            public RectTransform Rect => root;
            readonly Image border;

            public TutorialPoster(RectTransform canvas, Font font) : base(canvas, font)
            {
                root.localScale = Vector3.one * .001f;
                border = Tile("Edge", 0, 0, 680, 430, Mint);
                Tile("Panel", 0, 0, 666, 416, Dark);
                Disc("Tap", -174, 100, 48, new Color(.45f, .76f, 1));
                Disc("Flick", 0, 100, 48, new Color(1, .48f, .62f));
                Disc("Hold", 174, 100, 48, Mint);
                Label("Title", "新手教程", -300, 1, 600, 54, Ink, true).fontStyle = FontStyle.Bold;
                Label("Song", RhythmTutorial.Song, -300, -73, 600, 30, Muted, true);
                Label("Action", "指向海报，扣扳机进入", -300, -147, 600, 26, Mint, true);
            }

            public void Hover(bool value) => border.color = value ? Color.white : Mint;
        }

        TutorialPoster tutorialPoster;
        RhythmTutorial tutorial;
        RhythmPositionBeacon tutorialBeacon;
        RectTransform tutorialFacing;
        bool tutorialInvitation;
        bool TutorialActive => tutorialInvitation || tutorial != null;

        void HideTutorialLobby()
        {
            StopPreview();
            CloseSettings();
            centeredSong = focused = null;
            HideBeacons();
            posters.SetActive(false);
            lobby.SetActive(false);
        }

        void ShowTutorialInvitation() => Show(true, "练一下再开歌？",
            RhythmTutorial.Song + "\n跟着音乐学点击、滑击、长按和走位，全程约 3 分钟。\n以后也可以在大厅点击《新手教程》海报。",
            "A  开始教程        B  直接选曲");

        void EnterTutorial()
        {
            tutorial = new RhythmTutorial();
            tutorialInvitation = false;
            HideTutorialLobby();
            if (tutorial.Place(area, Metres(stepValue == 0 ? DefaultStep : stepValue), Metres(reachStep), game.countdownSeconds))
                CreateTutorialMarkers();
            UpdateTutorialMenu(false, false, true);
        }

        void CreateTutorialMarkers()
        {
            var anchor = tutorial.Anchor;
            tutorialBeacon = new RhythmPositionBeacon(presentation.transform, game.neutralMaterial, "Tutorial start");
            tutorialBeacon.SetFloorPosition(area.ToWorld(anchor, .02f));
            tutorialFacing = Canvas("Tutorial facing", presentation.transform, 360, 80);
            tutorialFacing.localScale = Vector3.one * .001f;
            var forward = RhythmRoomArea.Horizontal(tutorial.Facing * Vector3.forward);
            tutorialFacing.SetPositionAndRotation(area.ToWorld(anchor + forward * 1.35f,
                eyeHeight + .26f), area.Rotation * tutorial.Facing);
            var direction = RhythmStage.MakeText("Facing label", tutorialFacing, Vector2.zero, 30, Accent);
            direction.font = title.font;
            direction.text = "面向这里";
        }

        bool UpdateTutorialMenu(bool confirm, bool back, bool tracked)
        {
            if (applicationPaused) return false;
            ApplyBackground();
            if (back) { LeaveTutorial(); return false; }
            if (tutorialInvitation)
            {
                if (confirm && tracked)
                {
                    RememberTutorialInvitation();
                    EnterTutorial();
                }
                return false;
            }
            if (game.State == SessionState.Finished) return false;
            if (tutorial.Stride <= 0)
            {
                Show(true, "场地不足", "请返回大厅，按 X 重新标定更大的场地。", "B  返回大厅");
                return false;
            }

            var anchor = tutorial.Anchor;
            bool ready = tracked && area.CanPreview(game.head.position, anchor);
            outline.enabled = tracked;
            if (tracked)
                tutorialBeacon.UpdateLobby(Vector2.Distance(area.ToRoom(game.head.position), anchor), Time.unscaledDeltaTime, true);
            else tutorialBeacon.SetVisible(false);
            tutorialFacing.gameObject.SetActive(tracked);

            const string actions = "A  开始        B  返回大厅";
            string status = !tracked ? "请停在原地，等待位置追踪恢复。" :
                !ready ? "请走进起点圆圈，面向前方标记。" :
                "面向前方标记，留出行走和转身的空间。\n跟着提示打完整首歌，漏击也可以继续。";
            if (ready && tutorial.Music.loadState != AudioDataLoadState.Loaded)
                status = tutorial.Music.loadState == AudioDataLoadState.Failed ? "音乐加载失败，请返回大厅。" : "正在加载音乐…";
            if (ready && tutorial.Stride != Metres(stepValue))
                status += $"\n本次教程步长 {tutorial.Stride:0.00} 米/格";
            Show(true, "新手教程", RhythmTutorial.Song + "\n" + status, actions);
            if (!ready || !confirm || tutorial.Music.loadState != AudioDataLoadState.Loaded) return false;

            float reach = Metres(reachStep);
            if (!game.StartRoomChart(tutorial.Map, tutorial.Music, RhythmTutorial.Song, tutorial.Stride, reach,
                area, anchor, eyeHeight, tutorial: true)) return false;
            tutorialBeacon.SetVisible(false);
            tutorialFacing.gameObject.SetActive(false);
            outline.enabled = false;
            panel.gameObject.SetActive(false);
            return true;
        }

        static void RememberTutorialInvitation()
        {
            PlayerPrefs.SetInt(RhythmTutorial.InvitationPreference, 1);
            PlayerPrefs.Save();
        }

        void LeaveTutorial()
        {
            if (tutorialInvitation) RememberTutorialInvitation();
            if (game.TutorialPlaying) game.LeaveRoomChart();
            ClearTutorial();
            panel.gameObject.SetActive(false);
            RestorePosters();
        }

        void ClearTutorial()
        {
            tutorialInvitation = false;
            tutorial = null;
            tutorialBeacon?.SetVisible(false);
            tutorialBeacon?.Dispose();
            tutorialBeacon = null;
            if (tutorialFacing)
            {
                tutorialFacing.gameObject.SetActive(false);
                Object.Destroy(tutorialFacing.gameObject);
            }
            tutorialFacing = null;
        }

    }
}
