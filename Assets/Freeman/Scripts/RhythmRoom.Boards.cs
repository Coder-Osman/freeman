using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        enum BoardFocus { None, Poster, AutoPlay, Settings, History }
        BoardFocus focus;
        SettingsCard settingsBoard;
        HistoryCard rankBoard;
        bool globalSettings;
        double openedAt;
        const float SlideTime = .32f;

        abstract class SideCard : RoomCard
        {
            public RectTransform Rect => root;
            protected readonly Text heading, hint;
            readonly Image border;
            readonly CanvasGroup group;
            protected static readonly Color Surface = new Color(.085f, .123f, .17f, 1);
            protected static readonly Color Selected = new Color(.10f, .27f, .29f, 1);
            public void Hide() => root.gameObject.SetActive(false);
            public void Focus(bool selected) => border.color = selected ? Mint : new Color(.17f,.23f,.31f);
            protected SideCard(RectTransform canvas, Font font, string title, string tip) : base(canvas, font)
            {
                root.localScale = Vector3.one * .00079f;
                group = canvas.gameObject.AddComponent<CanvasGroup>();
                border = Tile("Edge", 0, 0, 800, 760, Mint);
                Tile("Panel", 0, 0, 790, 750, Dark);
                Tile("Accent", -354, 321, 8, 34, Mint);
                heading = Label("Heading", title, -328, 322, 686, 35, Ink);
                heading.fontStyle = FontStyle.Bold;
                hint = Label("Controls", tip, -376, -328, 752, 23, Muted, true);
                Hide();
            }

            public void Place(RectTransform poster, float sign, float progress, float level, float flip = 0)
            {
                var amount = Mathf.SmoothStep(0, 1, progress);
                var start = poster.position + poster.forward * .10f;
                // The two side panels flank the standing cylinder at its centre plane.
                var end = poster.position + poster.right * (.73f * sign) - poster.forward * RhythmRoomArea.PosterDistance;
                end.y = level;
                // World-space units throughout; the poster canvas itself is scaled in pixels.
                root.SetPositionAndRotation(Vector3.Lerp(start, end, amount),
                    poster.rotation * Quaternion.Euler(0, sign * 90 * amount + flip, 0));
                group.alpha = Mathf.Clamp01(amount * 1.5f);
                root.gameObject.SetActive(true);
            }

            public void OpenAt(Transform head)
            {
                var yaw = Quaternion.Euler(0, head.eulerAngles.y, 0);
                root.SetPositionAndRotation(head.position + yaw * new Vector3(0, -.14f, .91f), yaw);
                group.alpha = 1;
                root.gameObject.SetActive(true);
            }
        }

        sealed class SettingsCard : SideCard
        {
            readonly Text timings;
            readonly RectTransform brightness;
            readonly Text[] labels = new Text[Rows.Length], values = new Text[Rows.Length];
            readonly Image[] bands = new Image[Rows.Length];
            readonly Image[,] buttons = new Image[Rows.Length,2];
            readonly RectTransform[][] rowParts = new RectTransform[Rows.Length][];
            static readonly int SpeedRow = System.Array.IndexOf(Rows, Setting.Speed);
            bool compact;
            const float Pitch = 44;
            const float Top = 264;
            public SettingsCard(RectTransform canvas, Font font) : base(canvas, font, "演奏设置", "")
            {
                timings = Label("Timing", "", -120, 319, 470, 20, Muted);
                timings.alignment = TextAnchor.MiddleRight;
                for (int i = 0; i < Rows.Length; i++)
                {
                    int first = root.childCount;
                    float y = Top - i * Pitch;
                    bands[i] = Tile("Row " + i, 0, y, 740, 42, Surface);
                    labels[i] = Label("Setting " + i, "", -348, y, 290, 25, Ink);
                    values[i] = Label("Value " + i, "", 38, y, 245, 25, Mint, true);
                    if (Rows[i] == Setting.Brightness)
                    {
                        Tile("Weight track", 114, y, 128, 6, Muted * .55f);
                        brightness = Tile("Passthrough weight", 114, y, 128, 6, Mint).rectTransform;
                        brightness.pivot = new Vector2(0, .5f);
                        brightness.anchoredPosition = new Vector2(50, y);
                        values[i].rectTransform.anchoredPosition = new Vector2(239, y);
                        values[i].rectTransform.sizeDelta = new Vector2(96, 40);
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        int x = side == 0 ? -10 : 330;
                        buttons[i,side] = Tile((side == 0 ? "Decrease " : "Increase ") + i, x, y, 74, 40, Dark);
                        var arrow = Tile("Chevron", x, y, 25, 25, Ink);
                        arrow.sprite = icons[side == 0 ? WorkshopIcon.Previous : WorkshopIcon.Next];
                        arrow.type = Image.Type.Simple;
                    }
                    rowParts[i] = new RectTransform[root.childCount - first];
                    for (int j = 0; j < rowParts[i].Length; j++)
                        rowParts[i][j] = (RectTransform)root.GetChild(first + j);
                }
            }

            // The global card has no song context. Close the gap and keep ray
            // hitboxes on the same centres as their visible controls.
            static float RowY(int index, bool global) => Top - index * Pitch
                + (global ? (index > SpeedRow ? Pitch / 2 : -Pitch / 2) : 0);

            public void UpdateRows(RhythmRoom room)
            {
                brightness.localScale = new Vector3(room.realityWeight / 100f, 1, 1);
                timings.text = room.globalSettings ? "" : room.SpeedSettingText();
                heading.text = room.globalSettings ? "全局设置" : "演奏设置";
                for (int i = 0; i < Rows.Length; i++)
                {
                    bool visible = !room.globalSettings || i != SpeedRow;
                    float y = RowY(i, room.globalSettings);
                    if (compact != room.globalSettings)
                    {
                        foreach (var part in rowParts[i])
                        {
                            part.gameObject.SetActive(visible);
                            part.anchoredPosition = new Vector2(part.anchoredPosition.x, y);
                        }
                    }
                    if (!visible) continue;
                    var text = room.SettingText(Rows[i]);
                    labels[i].text = text.Label;
                    values[i].text = text.Value;
                }
                compact = room.globalSettings;
            }

            public void Highlight(int active, int hover, int direction, string message)
            {
                Focus(active >= 0);
                hint.text = message;
                for (int i = 0; i < Rows.Length; i++)
                {
                    bands[i].color = i == active ? Selected : i % 2 == 0 ? Surface : Dark;
                    labels[i].color = i == active ? Mint : Ink;
                    for (int j = 0; j < 2; j++)
                        buttons[i,j].color = i == hover && direction == (j == 0 ? -1 : 1)
                            ? new Color(.15f,.48f,.47f) : new Color(.13f,.19f,.25f);
                }
            }

            public bool ButtonAt(Vector2 point, bool global, out int index, out int direction)
            {
                index = Mathf.RoundToInt((RowY(0, global) - point.y) / Pitch);
                if (global && index >= SpeedRow) index++;
                direction = point.x < 160 ? -1 : 1;
                return index >= 0 && index < Rows.Length && Mathf.Abs(point.x - (direction < 0 ? -10 : 330)) <= 49;
            }
        }

        void BuildBoards()
        {
            settingsBoard = new SettingsCard(Canvas("Performance settings", lobby.transform, 800, 760), title.font);
            rankBoard = new HistoryCard(Canvas("Score history", lobby.transform, 800, 760), title.font);
        }

        void PlaceBoards(double now)
        {
            var selected = settingsSong;
            if (selected == null) return;
            var t = Mathf.Clamp01((float)(now - openedAt) / SlideTime);
            float level = selected.Poster.position.y;
            settingsBoard.Place(selected.Poster, 1, t, level);
            rankBoard.Animate(this, now);
            rankBoard.Place(selected.Poster, -1, t, level, rankBoard.Flip);
        }

        BoardFocus LookAtBoards(double now)
        {
            if (globalSettings) return BoardFocus.Settings;
            if (centeredSong == null) return BoardFocus.None;
            var look = new Ray(game.head.position, game.head.forward);
            bool poster = Project(centeredSong.Poster, look, out _, out float nearest);
            var next = poster ? BoardFocus.Poster : BoardFocus.None;
            if (now - openedAt >= SlideTime)
            {
                if (!poster) nearest = float.PositiveInfinity;
                if (Project(settingsBoard.Rect, look, out _, out float d) && d < nearest)
                {
                    next = BoardFocus.Settings;
                    nearest = d;
                }
                if (Project(rankBoard.Rect, look, out _, out d) && d < nearest) next = BoardFocus.History;
            }
            return next;
        }

        void ReadSettings(MenuRay left, MenuRay right, Vector2Int direction)
        {
            int hover = -1, side = 0;
            bool Button(MenuRay hand)
            {
                if (!Project(settingsBoard.Rect, hand.Ray, out var point, out float d)) return false;
                ShowRay(hand.Ray, d);
                if (settingsBoard.ButtonAt(point, globalSettings, out int index, out int change))
                {
                    hover = index;
                    side = change;
                    if (hand.Pressed)
                    {
                        row = index;
                        direction = new Vector2Int(change, 0);
                    }
                }
                return true;
            }
            if (editing)
            {
                if (right.Pressed || !Button(left)) Button(right);
                Adjust(direction);
            }
            if (settingsDirty)
            {
                settingsBoard.UpdateRows(this);
                settingsDirty = false;
            }
            string tip = globalSettings ? "A / B  完成" : "";
            settingsBoard.Highlight(editing ? row : -1, hover, side, tip);
        }

        bool Browse(bool confirm, bool back, bool pause, Vector2 stick, MenuRay left, MenuRay right)
        {
            panel.gameObject.SetActive(false);
            if (pause) { ResetCalibration(); return false; }
            if (!lobby.activeSelf) exit.Reset(game.head.position);
            lobby.SetActive(true);
            pointer.enabled = false;
            targetDot.gameObject.SetActive(false);
            outline.enabled = true;
            var direction = ReadStick(stick);
            double now = Time.unscaledTimeAsDouble;
            if (exit.ApproachDoor(game.head.position))
            {
                BackOneLevel();
                return false;
            }
            if (selectedChapter == null)
            {
                if (BrowseChapters(now, !globalSettings && !back, confirm)) return false;
            }
            else
            {
                posters.SetActive(true);
                if (UpdateLaunch(now)) return false;
                UpdateLobbyBeacons(Time.unscaledDeltaTime);
            }
            var configurable = centeredSong?.IsTutorial == true ? null : centeredSong;
            if (settingsSong != configurable)
            {
                notice = null;
                DisplaySettings(configurable);
                openedAt = now;
                row = 0;
            }
            if (globalSettings && (back || confirm))
            {
                CloseSettings();
                return false;
            }
            if (centeredSong == null && centeredChapter == null && back)
            {
                globalSettings = true;
                settingsBoard.OpenAt(game.head);
                row = 0;
                settingsDirty = true;
                direction = default;
            }
            PlaceBoards(now);
            var menu = centeredSong?.AutoMenu;
            focus = menu?.Focused == true ? BoardFocus.AutoPlay : LookAtBoards(now);
            // Once selected, the stick owns Auto Play until the player returns or leaves the song.
            if (focus == BoardFocus.AutoPlay ||
                (menu != null && direction.x > 0 && (focus == BoardFocus.Poster || focus == BoardFocus.None)))
            {
                menu.Read(direction, confirm, back, now);
                focus = menu.Focused ? BoardFocus.AutoPlay : BoardFocus.Poster;
                direction = default;
                confirm = back = false;
                notice = null;
            }
            editing = focus == BoardFocus.Settings;
            focused = focus == BoardFocus.Poster ? centeredSong : null;
            if (focused != null && !focused.IsTutorial && direction.y != 0)
            {
                int before = focused.Selected;
                SelectDifficulty(focused, -direction.y);
                if (before != focused.Selected)
                {
                    notice = null;
                    row = 0;
                    RefreshPreview(focused);
                }
            }
            foreach (var song in selectedChapter?.Songs ?? System.Array.Empty<Song>())
            {
                bool autoFocused = focus == BoardFocus.AutoPlay && song == centeredSong;
                bool showActions = song == focused || autoFocused;
                song.ShowDifficulties(song == centeredSong);
                song.FocusFrame.SetActive(song == focused);
                song.Actions.gameObject.SetActive(showActions);
                song.ActionBand.SetActive(showActions);
                if (autoFocused)
                {
                    song.Actions.text = menu.Actions;
                    song.Actions.color = Color.white;
                }
            }
            if (editing && back) row = 0;
            if (settingsSong != null || globalSettings) ReadSettings(left, right, direction);
            rankBoard.Focus(focus == BoardFocus.History);
            if (focus == BoardFocus.History) rankBoard.Read(this, direction, confirm, now);
            UpdatePreview(centeredSong, AudioSettings.dspTime);
            preview?.Render(now, game.head, previewAudio.isPlaying && previewAudio.clip
                ? previewAudio.timeSamples / (double)previewAudio.clip.frequency : (double?)null);
            if (focused != null)
            {
                if (focused.IsTutorial)
                {
                    focused.Actions.text = focused.Fits ? "A  开始" : "场地不足，请调整步长或重新标定";
                    return confirm && focused.Fits && EnterTutorial(focused);
                }
                if (confirm)
                {
                    if (focused.Fits || focused.AutoMenu.Mode.Enabled) return Start(focused);
                    notice = pendingLayout ? "走出圆圈刷新站位，或缩短步长" :
                        $"需要 {focused.Footprint.width:0.0} × {focused.Footprint.height:0.0} 米，请缩短步长或伸手距离";
                }
                focused.Actions.text = notice ?? "A  开始        →  Auto Play";
                focused.Actions.color = notice == null ? Color.white : Amber;
            }
            return false;
        }
    }
}
