using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed class AutoPlayMenu : RoomCard
    {
        readonly RawImage cover;
        readonly Text track, title, metadata, difficulty, difficultyHint, play;

        public AutoPlayMenu(RectTransform root, Font font, bool editor) : base(root, font)
        {
            Tile("Surface", 0, 0, 916, 482, Dark);
            var icon = Tile("Mode", -397, 184, 40, 40, Mint);
            icon.type = Image.Type.Simple;
            icon.sprite = icons[WorkshopIcon.Play];
            Label("Heading", "自动演奏", -360, 184, 260, 34, Mint);
            track = Label("Track", "", 152, 184, 263, 24, Muted);
            track.alignment = TextAnchor.MiddleRight;
            cover = new GameObject("Cover", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            cover.rectTransform.SetParent(root, false);
            cover.rectTransform.anchoredPosition = new Vector2(-288, 9);
            cover.rectTransform.sizeDelta = new Vector2(252, 252);
            cover.raycastTarget = false;
            title = Label("Title", "", -120, 102, 536, 43, Ink);
            metadata = Label("Details", "", -118, 46, 532, 23, Muted);
            Tile("Difficulty background", 148, -17, 532, 60, new Color(.09f,.14f,.20f));
            difficulty = Label("Difficulty", "", -98, -17, 270, 25, Mint);
            difficultyHint = Label("Difficulty controls", "", 158, -17, 234, 21, Muted);
            difficultyHint.alignment = TextAnchor.MiddleRight;
            Label("Motion notice", "请留在原地，视角会自动移动和转向", -118, -88, 540, 24, Amber);
            Tile("Divider", 0, -139, 830, 2, new Color(.19f, .24f, .32f));
            Tile("Play button", -276, -189, 278, 62, Mint);
            play = Label("Play", "", -415, -189, 278, 26, Dark, true);
            Label("Controls", editor ? "左右选曲     P 暂停     F5 返回" : "右摇杆左右选曲      X 暂停      B 返回",
                -101, -189, 515, 24, Ink, true);
        }

        public void Select(int index, int count, Texture2D image, Beatmap map, string level, bool multiple)
        {
            cover.texture = image;
            float aspect = (float)image.width / image.height;
            cover.uvRect = aspect >= 1 ? new Rect(.5f - .5f / aspect, 0, 1 / aspect, 1)
                : new Rect(0, .5f - aspect * .5f, 1, aspect);
            track.text = $"曲目    {index + 1:00}    /    {count:00}";
            title.text = map.Title;
            metadata.text = $"{map.Bpm:0.##} BPM     ·     {map.Notes.Length} 个音符";
            difficulty.text = level == "DEBUG" ? "调试谱面" : $"难度   {level}";
            difficultyHint.text = multiple ? "上下切换难度" : "单一难度";
        }

        public void Show(bool editor, AudioDataLoadState state)
        {
            root.gameObject.SetActive(true);
            play.text = state switch
            {
                AudioDataLoadState.Loaded => editor ? "回车   开始演奏" : "A   开始演奏",
                AudioDataLoadState.Failed => "音频加载失败",
                _ => "正在加载音频"
            };
        }

        public void Hide() => root.gameObject.SetActive(false);
    }
}
