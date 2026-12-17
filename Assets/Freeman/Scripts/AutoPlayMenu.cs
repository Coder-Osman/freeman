using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed class AutoPlayMenu : FloatingMenu
    {
        internal enum Action { Previous, Next, Easier, Harder, Follow, Free, Back, Play }
        readonly RawImage cover;
        readonly Text track, title, metadata, difficulty, play, motion;
        readonly Text[] captions = new Text[8];
        readonly Image[] arrows = new Image[4];
        readonly bool editor;
        bool multiple, free;

        public AutoPlayMenu(RectTransform root, Font font, Material material, bool editor, bool free)
            : base(root, font, material)
        {
            this.editor = editor;
            this.free = free;
            Tile("Surface", 0, 0, 976, 640, Dark);
            Icon("Mode", WorkshopIcon.Play, -412, 256, 42, Mint);
            Label("Heading", "Auto Play", -372, 256, 300, 40, Mint).fontStyle = FontStyle.Bold;
            track = Label("Track", "", 112, 256, 320, 24, Muted);
            track.alignment = TextAnchor.MiddleRight;
            cover = new GameObject("Cover", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            cover.rectTransform.SetParent(root, false);
            cover.rectTransform.anchoredPosition = new Vector2(-271, 38);
            cover.rectTransform.sizeDelta = new Vector2(322, 322);
            cover.raycastTarget = false;
            title = Label("Title", "", 16, 158, 318, 42, Ink, true);
            title.resizeTextForBestFit = true;
            title.resizeTextMaxSize = 42;
            title.resizeTextMinSize = 24;
            metadata = Label("Details", "", -72, 98, 498, 24, Muted, true);
            difficulty = Label("Difficulty", "", 16, 28, 318, 28, Ink, true);
            for (int i = 0; i < 4; i++)
            {
                bool prev = i % 2 == 0;
                int x = prev ? -42 : 392, y = i < 2 ? 158 : 28;
                Button(((Action)i).ToString(), x, y, 80, 76);
                arrows[i] = Icon("Direction", prev ? WorkshopIcon.Previous : WorkshopIcon.Next, x, y, 42, Ink);
            }
            Choice(Action.Follow, "跟随视角", 43, -83, 250);
            Choice(Action.Free, "自由视角", 307, -83, 250);
            motion = Label("Motion notice", "", -440, -163, 880, 24, Amber, true);
            Choice(Action.Back, editor ? "F5   返回" : "B   返回", -306, -245, 250);
            play = Choice(Action.Play, "", 138, -245, 588);
            focus = (int)Action.Play;
        }

        Text Choice(Action action, string text, int x, int y, int width)
        {
            Button(action.ToString(), x, y, width, 82);
            return captions[(int)action] = Label(action + " label", text, x - width / 2, y, width, 30, Ink, true);
        }

        public void Select(int index, int count, Texture2D image, Beatmap map, string level, bool multiple)
        {
            this.multiple = multiple;
            cover.texture = image;
            float aspect = (float)image.width / image.height;
            cover.uvRect = aspect >= 1 ? new Rect(.5f - .5f / aspect, 0, 1 / aspect, 1)
                : new Rect(0, .5f - aspect * .5f, 1, aspect);
            track.text = $"曲目    {index + 1:00}    /    {count:00}";
            title.text = map.Title;
            metadata.text = $"{map.Bpm:0.##} BPM     ·     {map.Notes.Length} 个音符";
            difficulty.text = level == "DEBUG" ? "调试谱面" : $"难度   {level}";
            for (int i = 2; i < 4; i++) buttons[i].enabled = arrows[i].enabled = multiple;
            Highlight();
        }

        public void ShowSelection(AudioDataLoadState state)
        {
            Show();
            play.text = state switch
            {
                AudioDataLoadState.Loaded => editor ? "回车   开始演奏" : "A   开始演奏",
                AudioDataLoadState.Failed => "音频加载失败",
                _ => "正在加载音频"
            };
        }

        public void SetView(bool free)
        {
            this.free = free;
            Highlight();
        }

        protected override int Navigate(Vector2Int step)
        {
            if (step.x != 0) return focus ^ 1;
            int row = (focus / 2 - step.y + 4) % 4;
            if (!multiple && row == 1) row -= step.y;
            return row * 2 + focus % 2;
        }

        protected override void Highlight()
        {
            int view = (int)(free ? Action.Free : Action.Follow);
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].color = i == focus ? Mint : i == view ? new Color(.09f,.27f,.27f) : Surface;
                var color = i == focus ? Dark : i == view ? Mint : Ink;
                if (i < 4) arrows[i].color = color;
                else captions[i].color = color;
            }
            captions[4].text = free ? "跟随视角" : "●  跟随视角";
            captions[5].text = free ? "●  自由视角" : "自由视角";
            motion.text = free ? "请留在原地，自动移动和打击，转头控制朝向" : "请留在原地，自动移动、转向和打击";
        }
    }
}
