using System;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal abstract class RoomCard : IDisposable
    {
        protected readonly RectTransform root;
        protected readonly WorkshopIcons icons = new WorkshopIcons();
        protected readonly Font font;
        protected static readonly Color Ink = new Color(.96f, .98f, 1);
        protected static readonly Color Muted = new Color(.74f, .81f, .91f);
        protected static readonly Color Mint = new Color(.45f, .96f, .81f);
        protected static readonly Color Amber = new Color(1, .79f, .38f);
        protected static readonly Color Dark = new Color(.046f, .066f, .09f, .98f);

        protected RoomCard(RectTransform root, Font font)
        {
            this.root = root;
            this.font = font;
        }

        protected Image Tile(string name, float x, float y, float width, float height, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(root, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            image.color = color;
            image.raycastTarget = false;
            image.sprite = icons[WorkshopIcon.Rounded];
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2;
            return image;
        }

        protected Image Disc(string name, float x, float y, int size, Color color)
        {
            var disc = Tile(name, x, y, size, size, color);
            disc.type = Image.Type.Simple;
            disc.sprite = icons[WorkshopIcon.Disc];
            return disc;
        }

        protected Text Label(string name, string text, float left, float y, float width, int size, Color color, bool center = false)
        {
            var label = RhythmStage.MakeText(name, root, new Vector2(left + width / 2, y), size, color);
            label.rectTransform.sizeDelta = new Vector2(width, size + 16);
            label.font = font;
            label.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.text = text;
            return label;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(root.gameObject);
            icons.Dispose();
        }
    }

    // This is a setup illustration, never a reading of the system boundary.
    internal sealed class RoomBoundaryGuide : RoomCard
    {
        readonly Image confirmKey;
        readonly Text confirmLabel, action;
        public bool CanConfirm { get; private set; }

        public RoomBoundaryGuide(RectTransform root, Font font, bool editor) : base(root, font)
        {
            Tile("Surface", 0, 0, 916, 436, Dark);
            Label("Title", "先设置自定义边界", -418, 164, 530, 36, Mint);
            Step(1, 102, "短按手柄 HOME 键，打开控制中心");
            Step(2, 48, "在「VR 安全」中选择「自定义边界」");
            Step(3, -6, "按提示圈出空地，远离墙面和家具");

            // Three inset corners indicate the playable rectangle and the space beyond it.
            Tile("System boundary", 276, 104, 254, 158, Mint);
            Tile("Clear space", 276, 104, 248, 152, new Color(.065f, .17f, .19f));
            Tile("Play area", 276, 104, 176, 98, new Color(.14f, .27f, .28f));
            Tile("Side", 188, 104, 3, 98, Amber);
            Tile("Base", 276, 55, 176, 3, Amber);
            Disc("Corner", 188, 153, 18, Amber);
            Disc("Corner", 188, 55, 18, Amber);
            Disc("Corner", 364, 55, 18, Amber);
            Label("Minimum size", "至少 2 × 2 米", 184, 104, 184, 23, Ink, true);
            Label("Margin", "在边界内选点，四周留出余量", 115, -7, 322, 21, Muted, true);

            Tile("Divider", 0, -47, 836, 2, new Color(.19f, .24f, .32f));
            confirmKey = Disc("Confirm key", -398, -91, 40, Mint);
            confirmLabel = Label("Confirm", "A", -418, -91, 40, 24, Dark, true);
            action = Label("Action", "", -362, -91, 762, 25, Ink);
            Tile("Auto play shortcut", -211, -163, 413, 66, new Color(.055f, .21f, .21f));
            Disc("Auto key", -380, -163, 39, Mint);
            Label("Auto key text", editor ? "F3" : "Y", -400, -163, 40, 22, Dark, true);
            Label("Auto play", "自动演奏  ·  免标定", -340, -163, 320, 26, Mint, true);
            Tile("Workshop shortcut", 219, -163, 395, 66, new Color(.10f, .14f, .215f));
            Label("Workshop", editor ? "F2  工坊测试" : "按下右摇杆  工坊测试", 22, -163, 394, 24, Ink, true);
            Hide();
        }

        void Step(int index, float y, string text)
        {
            Disc("Step", -400, y, 36, new Color(.10f, .22f, .24f));
            Label("Number", index.ToString(), -418, y, 36, 21, Mint, true);
            Label("Step " + index, text, -366, y, 498, 26, Ink);
        }

        public void Show(string waiting)
        {
            CanConfirm = waiting == null;
            confirmKey.enabled = confirmLabel.enabled = CanConfirm;
            action.text = waiting ?? "我已设好边界，开始三点标定";
            action.color = CanConfirm ? Ink : Amber;
            root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            CanConfirm = false;
            root.gameObject.SetActive(false);
        }

    }
}
