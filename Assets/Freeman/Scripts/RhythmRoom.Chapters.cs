using System;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        enum Chapter { Official, Test }

        sealed class TrackListCard : SideCard
        {
            public TrackListCard(RectTransform canvas, Font font, string title, Song[] songs, Color tint)
                : base(canvas, font, title, "")
            {
                var count = Label("Song count", $"{songs.Length} 首", 170, 322, 176, 26, tint);
                count.alignment = TextAnchor.MiddleRight;
                float pitch = 620f / songs.Length;
                for (int i = 0; i < songs.Length; i++)
                {
                    var song = songs[i];
                    float y = 276 - (i + .5f) * pitch;
                    float size = Mathf.Min(pitch - 50, 220);
                    float line = Mathf.Min(51, pitch * .28f);
                    Tile("Row " + i, 0, y, 738, pitch - 16, Surface);
                    var image = new GameObject("Cover " + i, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                    image.rectTransform.SetParent(root, false);
                    image.rectTransform.anchoredPosition = new Vector2(-346 + size / 2, y);
                    image.texture = song.Cover;
                    image.raycastTarget = false;
                    float scale = size / Mathf.Max(song.Cover.width, song.Cover.height);
                    image.rectTransform.sizeDelta = new Vector2(song.Cover.width, song.Cover.height) * scale;

                    float x = -320 + size, width = 344 - x;
                    var name = Label("Song " + i, song.Title, x, y + line, width, 32, Ink);
                    name.fontStyle = FontStyle.Bold;
                    Fit(name, 20);
                    Fit(Label("Artist " + i, song.Artist, x, y + 2, width - 130, 24, Muted), 18);
                    var tempo = Label("Tempo " + i, $"{song.Charts[0].Map.Bpm:0.##} BPM", 207, y + 2, 137, 23, tint);
                    tempo.alignment = TextAnchor.MiddleRight;

                    float badge = Mathf.Min(222, (width + 10) / song.Charts.Length - 10);
                    foreach (var difficulty in song.PosterDifficulties)
                    {
                        if (!difficulty.Supported) continue;
                        string level = song.Charts[difficulty.ChartIndex].Level;
                        string text = difficulty.Name == level ? level : $"{difficulty.Name} {level}";
                        float left = x + difficulty.ChartIndex * (badge + 10);
                        Color color = difficulty.Rank < 0 ? new Color(.18f, .23f, .31f) : DifficultyRankColor(difficulty.Rank);
                        Tile("Difficulty", left + badge / 2, y - line, badge, 40, color);
                        Fit(Label("Level " + i, text, left + 5, y - line, badge - 10, 22,
                            difficulty.Rank == 4 ? Dark : Ink, true), 16);
                    }
                }
            }

            static void Fit(Text label, int minSize)
            {
                label.supportRichText = false;
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = minSize;
                label.resizeTextMaxSize = label.fontSize;
            }
        }

        sealed class ChapterCard : RoomCard
        {
            public const float HalfWidth = .30f;
            public readonly Chapter Id;
            public readonly string Title;
            public readonly Song[] Songs;
            public readonly Vector2 Anchor;
            public readonly RhythmPositionBeacon Beacon;
            public readonly TrackListCard TrackList;
            readonly GameObject enter, rule;
            public RectTransform Rect => root;
            readonly Image edge;
            readonly Color tint;

            public ChapterCard(RhythmRoom room, Chapter id, string title, int number, Color tint, Vector2 anchor)
                : base(Canvas(title + " poster", room.lobby.transform, 600, 680), room.title.font)
            {
                Id = id;
                Title = title;
                Songs = Array.FindAll(room.songs, song => song.Chapter == id);
                Anchor = anchor;
                this.tint = tint;
                root.localScale = Vector3.one * .001f;
                var position = anchor + Vector2.up * RhythmRoomArea.PosterDistance;
                root.SetPositionAndRotation(room.area.ToWorld(position, Mathf.Max(.85f, room.eyeHeight - .13f)),
                    room.area.Rotation);
                Beacon = new RhythmPositionBeacon(room.lobby.transform, room.game.neutralMaterial,
                    title + " position beacon", tint);
                Beacon.SetFloorPosition(room.area.ToWorld(anchor, .012f));

                edge = Tile("Edge", 0, 0, 600, 680, tint);
                Tile("Panel", 0, 0, 590, 670, Dark);
                Label("Index", $"FREEMAN    /    {number:00}", -254, 277, 360, 26, tint);
                Tile("Badge", 186, 275, 134, 56, tint);
                Label("Count", Songs.Length + " 首", 119, 277, 134, 28, Dark, true).fontStyle = FontStyle.Bold;

                // Fan the actual sleeves out like a stack of records.
                float sleeve = Songs.Length > 3 ? 238 : 284;
                for (int i = 0; i < Songs.Length; i++)
                {
                    float slot = i - (Songs.Length - 1) * .5f;
                    var frame = Tile("Sleeve", slot * sleeve * .38f, 47 - Mathf.Abs(slot) * 14, sleeve, sleeve, Ink);
                    frame.rectTransform.localRotation = Quaternion.Euler(0, 0, slot * -10);
                    var art = new GameObject(Songs[i].Key, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                    art.rectTransform.SetParent(frame.transform, false);
                    art.rectTransform.sizeDelta = Vector2.one * (sleeve - 10);
                    art.texture = Songs[i].Cover;
                    art.raycastTarget = false;
                    var ratio = (float)art.texture.width / art.texture.height;
                    float w = Mathf.Min(1, 1 / ratio), h = Mathf.Min(1, ratio);
                    art.uvRect = new Rect((1 - w) / 2, (1 - h) / 2, w, h);
                }
                Label("Title", title, -270, -214, 540, 84, Ink, true).fontStyle = FontStyle.Bold;
                rule = Tile("Rule", 0, -294, 112, 7, tint).gameObject;
                enter = Label("Action", "A  进入章节", -240, -294, 480, 28, tint, true).gameObject;
                TrackList = new TrackListCard(Canvas(title + " track list", room.lobby.transform, 800, 760),
                    font, title, Songs, tint);
            }

            public void Present(Vector2 player, Vector3 head, bool visible, bool focused)
            {
                float distance = Vector2.Distance(player, Anchor);
                Beacon.UpdateLobby(distance, Time.unscaledDeltaTime, visible);
                root.gameObject.SetActive(visible);
                if (!visible) return;
                edge.color = focused ? Color.white : tint;
                enter.SetActive(focused);
                rule.SetActive(!focused);
                // Keep the chapter name readable when approaching from the far wall.
                bool behind = Vector3.Dot(head - root.position, root.forward) > 0;
                root.localScale = new Vector3(behind ? -.001f : .001f, .001f, .001f);
            }
        }

        ChapterCard[] chapters;
        ChapterCard centeredChapter, selectedChapter;
        bool launching;
        double launchStart;
        Vector3 launchOrigin;
        const float LaunchSeconds = .72f, SongDelay = .075f;

        void BuildChapters()
        {
            var bounds = area.Interior;
            var center = bounds.center - Vector2.up * Mathf.Clamp((bounds.height - 3) * .40f, .4f, 1.95f);
            var side = Vector2.right * Mathf.Clamp(bounds.width * .13f, .75f, .95f);
            chapters = new[]
            {
                new ChapterCard(this, Chapter.Official, "正式谱", 1, Accent, center - side),
                new ChapterCard(this, Chapter.Test, "测试谱", 2, Amber, center + side)
            };
            // Only neighbours in the same chapter compete for the available floor space.
            float spacing = Mathf.Clamp(bounds.width * .20f, SongStartSpacing, 1.85f);
            foreach (var chapter in chapters)
            {
                var members = chapter.Songs;
                for (int i = 0; i < members.Length; i++)
                {
                    float index = i - (members.Length - 1) * .5f;
                    members[i].PreferredAnchor = bounds.center + Vector2.right * (index * spacing);
                }
            }
        }

        void BackOneLevel()
        {
            if (selectedChapter == null) ReturnHome();
            else ShowChapters();
        }

        void ShowChapters()
        {
            StopPreview();
            CloseSettings();
            pointer.enabled = false;
            targetDot.gameObject.SetActive(false);
            centeredSong = focused = null;
            selectedChapter = null;
            launching = false;
            posters.SetActive(false);
            HideBeacons();
            if (pendingLayout) UpdateSongPositions();
            lobbyWalls.SetLobbyChapter(null);
            exit.SetDestination(false);
            exit.Reset(game.head.position);
            BrowseChapters(Time.unscaledTimeAsDouble, false, false);
        }

        void CloseChapterPreview()
        {
            centeredChapter?.TrackList.Hide();
            centeredChapter = null;
        }

        bool BrowseChapters(double now, bool allowEntry, bool confirm)
        {
            var head = game.head;
            Vector2 player = area.ToRoom(head.position);
            if (centeredChapter != null && !area.CanPreview(head.position, centeredChapter.Anchor))
                CloseChapterPreview();
            if (centeredChapter == null && allowEntry)
            {
                foreach (var chapter in chapters)
                {
                    if (!CanSelectPoster(player, chapter.Anchor, chapter.Rect)) continue;
                    centeredChapter = chapter;
                    openedAt = now;
                    break;
                }
            }

            var target = centeredChapter;
            bool focused = false;
            if (target != null)
            {
                var look = new Ray(head.position, head.forward);
                var list = target.TrackList;
                float progress = Mathf.Clamp01((float)(now - openedAt) / SlideTime);
                list.Place(target.Rect, -1, progress, target.Rect.position.y);
                bool reading = progress >= 1 && Project(list.Rect, look, out _, out _);
                list.Focus(reading);
                focused = !reading && area.CanStart(head.position, head.forward, target.Anchor, target.Rect);
            }
            foreach (var chapter in chapters)
                chapter.Present(player, head.position, target == null || chapter == target, focused && chapter == target);

            if (!allowEntry || !focused || !confirm) return false;
            CloseChapterPreview();
            selectedChapter = target;
            foreach (var chapter in chapters)
            {
                chapter.Rect.gameObject.SetActive(false);
                chapter.Beacon.SetVisible(false);
            }
            lobbyWalls.SetLobbyChapter(target.Title);
            exit.SetDestination(true);
            RestorePosters();
            foreach (var song in target.Songs)
            {
                song.ShowDifficulties(false);
                song.Actions.gameObject.SetActive(false);
                song.ActionBand.SetActive(false);
            }
            launchOrigin = area.ToWorld(player, .035f);
            launchStart = now;
            launching = true;
            posters.SetActive(true);
            UpdateLaunch(now);
            return true;
        }

        bool UpdateLaunch(double now)
        {
            if (!launching) return false;
            var members = selectedChapter.Songs;
            for (int i = 0; i < members.Length; i++)
            {
                var song = members[i];
                float t = Mathf.Clamp01(((float)(now - launchStart) - i * SongDelay) / LaunchSeconds);
                // Use the captured feet and the absolute landing pose, even if the player keeps walking.
                float ease = 1 - (1 - t) * (1 - t);
                song.Poster.position = Vector3.Lerp(launchOrigin, song.Landing, ease) + Vector3.up * (2.4f * t * (1 - t));
                song.Poster.localScale = Vector3.one * (PosterScale * Mathf.Lerp(.06f, 1, ease));
                song.PosterGroup.alpha = Mathf.Min(1, t * 6);
                if (i == members.Length - 1) launching = t < 1;
            }
            return true;
        }
    }
}
