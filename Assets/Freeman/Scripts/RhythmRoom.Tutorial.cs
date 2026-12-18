using UnityEngine;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        enum TutorialState { None, Invitation, Lesson }
        readonly RhythmTutorial tutorial = new RhythmTutorial();
        TutorialState tutorialState;
        float tutorialStride;
        float PreferredTutorialStride => Metres(stepValue == 0 ? DefaultStep : stepValue);
        (RhythmRoomArea Field, Vector2 Anchor, float Stride) tutorialStart;
        bool TutorialActive => tutorialState != TutorialState.None;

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
            RhythmTutorial.Song + "\n跟着音乐学点击、滑击、长按和走位，全程约 3 分钟。\n以后可在「正式谱」中选择「新手教程」。",
            "A  开始教程        B  选择章节");

        bool EnterTutorial(Song poster = null)
        {
            if (poster == null)
            {
                RememberTutorialInvitation();
                tutorialStart = tutorial.FitInvitation(area, game.head, PreferredTutorialStride,
                    Metres(reachStep), game.countdownSeconds);
            }
            else
            {
                var field = area.TurnLeft();
                tutorialStart = (field, field.ToRoom(area.ToWorld(poster.Anchor)), tutorialStride);
            }
            tutorialState = TutorialState.Lesson;
            HideTutorialLobby();
            return StartTutorial(true);
        }

        bool UpdateTutorialMenu(bool confirm, bool back, bool tracked)
        {
            if (applicationPaused) return false;
            ApplyBackground();
            if (back) { LeaveTutorial(); return false; }
            if (tutorialState == TutorialState.Invitation)
                return confirm && tracked && area.ContainsLocal(area.ToRoom(game.head.position)) && EnterTutorial();
            return game.State == SessionState.Ready && StartTutorial(tracked);
        }

        // A single confirmation also covers audio that finishes loading on a later frame.
        bool StartTutorial(bool tracked)
        {
            var (field, anchor, stride) = tutorialStart;
            if (stride <= 0)
            {
                Show(true, "场地不足", "请在正式谱中选择新手教程，或重新标定更大的场地。", "B  返回大厅");
                return false;
            }
            if (!tracked || !area.ContainsLocal(area.ToRoom(game.head.position)))
            {
                Show(true, "新手教程", tracked ? "请返回已校准的区域" : "正在等待位置追踪", "B  返回大厅");
                return false;
            }
            if (!game.StartRoomChart(tutorial.Map, tutorial.Music, RhythmTutorial.Song, stride, Metres(reachStep),
                field, anchor, eyeHeight, tutorial: true))
            {
                Show(true, "新手教程", tutorial.Music.loadState == AudioDataLoadState.Failed
                    ? "音乐加载失败，请返回大厅。" : "正在加载音乐…", "B  返回大厅");
                return false;
            }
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
            if (tutorialState == TutorialState.Invitation) RememberTutorialInvitation();
            if (game.TutorialPlaying) game.LeaveRoomChart();
            ClearTutorial();
            panel.gameObject.SetActive(false);
            RestorePosters();
        }

        void ClearTutorial()
        {
            tutorialState = TutorialState.None;
            tutorialStart = default;
        }
    }
}
