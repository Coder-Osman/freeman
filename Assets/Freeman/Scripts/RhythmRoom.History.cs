using System;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        ScoreHistory scores = new ScoreHistory(Application.persistentDataPath);
        int player = 1;

        // Called on the Playing -> Finished edge, including each replay. No polling
        // of the result screen, which would otherwise append once per rendered frame.
        internal void RecordPerformance()
        {
            if (playingSong == null || game.AutoPlaying || game.AutomaticHits || WorkshopActive || game.State != SessionState.Finished) return;
            scores.Add(playingSong.Id, playingSong.Current.Key, player, game.Judge.Result, game.Judge.MaxCombo, DateTime.UtcNow);
        }

        sealed class HistoryCard : SideCard
        {
            const int PageSize = 6;
            const double Duration = .32;
            readonly Text playerLabel, pageLabel, empty;
            readonly Text[,] rows = new Text[PageSize, 6];
            readonly RankIcon[] grades = new RankIcon[PageSize];
            readonly Text[] tabs = new Text[3];
            readonly Image[] pills = new Image[3];
            ScoreHistory.Entry[] records;
            ScoreHistory.Order order;
            int page, pages, step, chartMaximum;
            double began;
            bool changed;
            public float Flip { get; private set; }
            public bool Turning => step != 0;

            public HistoryCard(RectTransform canvas, Font font) : base(canvas, font, "本机排行榜", "")
            {
                playerLabel = Label("Player", "", 64, 320, 286, 25, Mint);
                playerLabel.alignment = TextAnchor.MiddleRight;
                string[] names = { "最高成绩", "最近游玩", "玩家最佳" };
                for (int i = 0; i < names.Length; i++)
                {
                    float x = (i - 1) * 242;
                    pills[i] = Tile("Tab " + i, x, 238, 232, 60, Surface);
                    tabs[i] = Label("Order " + i, names[i], x - 115, 238, 230, 26, Ink, true);
                }
                int[] xPos = { -326, -231, -104, 7, 100, 256 };
                int[] widths = { 72, 118, 136, 86, 100, 212 };
                string[] columns = { "序号", "玩家", "得分", "评级", "连击", "日期" };
                for (int r = -1; r < PageSize; r++)
                {
                    int y = 165 - (r + 1) * 61;
                    if (r >= 0) Tile("Band " + r, 0, y, 724, 56, r % 2 == 0 ? Surface : Dark);
                    for (int c = 0; c < columns.Length; c++)
                    {
                        int width = widths[c];
                        var label = Label(r < 0 ? columns[c] : $"Cell {r} {c}", r < 0 ? columns[c] : "",
                            xPos[c] - width / 2, y, width, r < 0 ? 21 : c == 5 ? 20 : 24,
                            r < 0 ? Muted : c == 2 ? Mint : Ink, true);
                        if (r >= 0) rows[r,c] = label;
                        if (r >= 0 && c == 3) grades[r] = new RankIcon(label.rectTransform, 84);
                    }
                }
                empty = Label("Empty", "暂无成绩", -352, -55, 704, 25, Muted, true);
                pageLabel = Label("Page", "", -350, -269, 700, 23, Mint, true);
            }

            public void Reset(RhythmRoom room)
            {
                step = page = 0;
                Flip = 0;
                order = ScoreHistory.Order.Score;
                Load(room);
                Draw(room);
            }

            void Load(RhythmRoom room)
            {
                var song = room.centeredSong;
                chartMaximum = ChartScore.MaximumFor(song.Current.Map);
                records = room.scores.Read(song.Id, song.Current.Key, order, chartMaximum);
                pages = Math.Max(1, (records.Length + PageSize - 1) / PageSize);
            }

            void Draw(RhythmRoom room)
            {
                playerLabel.text = $"当前玩家   {room.player:00}";
                for (int i = 0; i < tabs.Length; i++)
                {
                    pills[i].color = i == (int)order ? Mint : Surface;
                    tabs[i].color = i == (int)order ? Dark : Muted;
                }
                empty.enabled = records.Length == 0;
                for (int r = 0; r < PageSize; r++)
                {
                    int index = page * PageSize + r;
                    bool visible = index < records.Length;
                    for (int col = 0; col < rows.GetLength(1); col++) rows[r,col].enabled = visible;
                    if (!visible) { grades[r].Show(null); continue; }
                    var item = records[index];
                    rows[r,0].text = (index + 1).ToString("00");
                    rows[r,1].text = $"玩家 {item.player:00}";
                    var result = item.Result(chartMaximum);
                    rows[r,2].text = result.PercentText;
                    rows[r,3].text = result.Grade;
                    rows[r,3].enabled = !grades[r].Show(result.Grade);
                    rows[r,4].text = item.combo.ToString();
                    rows[r,5].text = new DateTime(item.utc, DateTimeKind.Utc).ToLocalTime().ToString("yy/MM/dd HH:mm");
                }
                pageLabel.text = room.scores.WriteError ? "有成绩未写入本机" : room.scores.ReadError ? "已跳过无法读取的成绩" :
                    $"难度 {room.centeredSong.Current.Level}       {page + 1} / {pages} 页";
                hint.text = "A  切换玩家";
            }

            public void Read(RhythmRoom room, Vector2Int direction, bool confirm, double now)
            {
                if (Turning) return;
                if (confirm)
                {
                    room.player = room.player % ScoreHistory.Players + 1;
                    Draw(room);
                    return;
                }
                if (direction == Vector2Int.zero) return;
                step = direction.x != 0 ? direction.x : -2 * direction.y;
                began = now;
                changed = false;
            }

            public void Animate(RhythmRoom room, double now)
            {
                if (!Turning) return;
                float t = Mathf.Clamp01((float)((now - began) / Duration));
                // At the edge-on frame, swap content and face the reverse side
                // towards the reader so glyphs on the back are never mirrored.
                if (!changed && t >= .5f)
                {
                    changed = true;
                    int next = page + step;
                    if (Math.Abs(step) == 2 || next < 0 || next >= pages)
                    {
                        order = (ScoreHistory.Order)(((int)order + Math.Sign(step) + 3) % 3);
                        Load(room);
                        page = step == -1 ? pages - 1 : 0;
                    }
                    else page = next;
                    Draw(room);
                }
                Flip = Math.Sign(step) * 180 * (Mathf.SmoothStep(0, 1, t) - (changed ? 1 : 0));
                if (t >= 1) step = 0;
            }
        }
    }
}
