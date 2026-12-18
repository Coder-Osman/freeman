using System;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        enum Chapter { Official, Test }

        sealed class ChapterCard : RoomCard
        {
            public const float HalfWidth = .30f;
            public readonly Chapter Id;
            public readonly string Title;
            public readonly Song[] Songs;
            public readonly Vector2 Anchor;
            public readonly RhythmPositionBeacon Beacon;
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
                for (int i = 0; i < Songs.Length; i++)
                {
                    float slot = i - (Songs.Length - 1) * .5f;
                    var frame = Tile("Sleeve", slot * 108, 47 - Mathf.Abs(slot) * 14, 284, 284, Ink);
                    frame.rectTransform.localRotation = Quaternion.Euler(0, 0, slot * -10);
                    var art = new GameObject(Songs[i].Key, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                    art.rectTransform.SetParent(frame.transform, false);
                    art.rectTransform.sizeDelta = Vector2.one * 274;
                    art.texture = Songs[i].Cover;
                    art.raycastTarget = false;
                    var ratio = (float)art.texture.width / art.texture.height;
                    float w = Mathf.Min(1, 1 / ratio), h = Mathf.Min(1, ratio);
                    art.uvRect = new Rect((1 - w) / 2, (1 - h) / 2, w, h);
                }
                Label("Title", title, -270, -214, 540, 84, Ink, true).fontStyle = FontStyle.Bold;
                rule = Tile("Rule", 0, -294, 112, 7, tint).gameObject;
                enter = Label("Action", "A  进入章节", -240, -294, 480, 28, tint, true).gameObject;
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
                    break;
                }
            }

            var target = centeredChapter;
            bool focused = false;
            if (target != null)
            {
                focused = area.CanStart(head.position, head.forward, target.Anchor, target.Rect);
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
