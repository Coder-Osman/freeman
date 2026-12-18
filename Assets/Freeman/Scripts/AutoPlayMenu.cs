using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    // The master switch always supplies translation. Spectating uses a separate
    // automatic performer and leaves the two first-person switches off.
    internal struct AutoPlayOptions
    {
        internal enum Switch { Master, Turn, Hit, ThirdPerson }
        public bool Enabled { get; private set; }
        public bool Turn { get; private set; }
        public bool Hit { get; private set; }
        public bool ThirdPerson { get; private set; }

        public AutoPlayOptions(bool turn, bool hit) : this() { Turn = turn; Hit = hit; }

        public bool IsOn(Switch control) => control switch
        {
            Switch.Master => Enabled,
            Switch.Turn => Turn,
            Switch.Hit => Hit,
            Switch.ThirdPerson => ThirdPerson,
            _ => false
        };

        public void Set(Switch control, bool on)
        {
            if (on && (control == Switch.Turn || control == Switch.Hit)) ThirdPerson = false;
            switch (control)
            {
                case Switch.Master: Enabled = on; break;
                case Switch.Turn: Turn = on; break;
                case Switch.Hit: Hit = on; break;
                case Switch.ThirdPerson:
                    ThirdPerson = on;
                    if (on) Turn = Hit = false;
                    break;
            }
        }
    }

    internal sealed class AutoPlayMenu : RoomCard
    {
        const int ButtonSize = 108, DrawerWidth = 232, DrawerHeight = 210, Gap = 14;
        const int MenuWidth = ButtonSize + Gap + DrawerWidth;
        readonly Image[] rows = new Image[4], tracks = new Image[4], knobs = new Image[4];
        readonly Text[] labels = new Text[4];
        readonly CanvasGroup options;
        readonly RectTransform drawer;
        bool expanded;
        double opened;
        AutoPlayOptions.Switch? hover, stickRow;
        AutoPlayOptions.Switch? Selection => stickRow ?? hover;
        AutoPlayOptions mode = new AutoPlayOptions(true, true);
        internal AutoPlayOptions Mode => mode;
        internal RectTransform Rect => root;

        static RectTransform Group(string name, Transform parent, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        internal AutoPlayMenu(RectTransform poster, Font font)
            : base(Group("Auto Play", poster, MenuWidth, DrawerHeight), font)
        {
            // The menu's lower left corner meets the lower right corner of the poster.
            root.anchorMin = root.anchorMax = Vector2.right;
            root.anchoredPosition = root.sizeDelta * .5f;
            drawer = Group("Options", root, DrawerWidth, DrawerHeight);
            options = drawer.gameObject.AddComponent<CanvasGroup>();
            var background = Tile("Panel", 0, 0, DrawerWidth, DrawerHeight, Dark);
            background.rectTransform.SetParent(drawer, false);
            Add(0, "Master", "Auto Play", root, (ButtonSize - MenuWidth) / 2,
                (ButtonSize - DrawerHeight) / 2, ButtonSize, ButtonSize);
            Add(1, "Turn", "自动转向", drawer, 0, 66, 212, 60);
            Add(2, "Hit", "自动打击", drawer, 0, 0, 212, 60);
            Add(3, "Third person", "第三人称", drawer, 0, -66, 212, 60);
            Draw();
            Hide();
        }

        void Add(int i, string name, string title, RectTransform parent, int x, int y, int w, int h)
        {
            var row = rows[i] = Tile(name, x, y, w, h, Dark);
            row.rectTransform.SetParent(parent, false);
            bool master = i == 0;
            var text = labels[i] = master
                ? Label("Label", title, -w / 2 + 4, 21, w - 8, 20, Ink, true)
                : Label("Label", title, -w / 2 + 13, 0, w - 80, 22, Ink);
            text.rectTransform.SetParent(row.rectTransform, false);
            text.fontStyle = FontStyle.Bold;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 18;
            text.resizeTextMaxSize = text.fontSize;
            tracks[i] = Tile("Switch", master ? 0 : w / 2 - 37, master ? -20 : 0, 48, 26, Mint);
            tracks[i].rectTransform.SetParent(row.rectTransform, false);
            knobs[i] = Disc("Knob", 0, 0, 20, Ink);
            knobs[i].rectTransform.SetParent(tracks[i].rectTransform, false);
        }

        void Draw()
        {
            Paint(0, mode.Enabled);
            Paint(1, mode.Turn);
            Paint(2, mode.Hit);
            Paint(3, mode.ThirdPerson);
        }

        void Paint(int i, bool on)
        {
            bool selected = Selection == (AutoPlayOptions.Switch)i;
            rows[i].color = selected ? Mint : new Color(.10f, .15f, .21f);
            labels[i].color = selected ? Dark : on ? Mint : Ink;
            tracks[i].color = on ? selected ? new Color(.025f, .39f, .33f) : Mint : new Color(.32f, .39f, .48f);
            knobs[i].color = on && !selected ? Dark : Ink;
            knobs[i].rectTransform.anchoredPosition = new Vector2(on ? 11 : -11, 0);
        }

        internal void Hide()
        {
            expanded = false;
            if (Selection.HasValue)
            {
                stickRow = hover = null;
                Draw();
            }
            drawer.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        // The expanded menu owns the gap, but only visible switches accept confirmation.
        internal bool Look(Vector2 point, double now)
        {
            var button = rows[0].rectTransform;
            bool master = button.rect.Contains(point - button.anchoredPosition);
            bool crossing = expanded && root.rect.Contains(point);
            if (master && mode.Enabled && !expanded) { expanded = true; opened = now; }
            if (!mode.Enabled || (!master && !crossing)) expanded = false;
            drawer.gameObject.SetActive(expanded);
            var before = Selection;
            if (!master && !crossing) stickRow = null;
            hover = master ? AutoPlayOptions.Switch.Master : null;
            if (expanded)
            {
                float progress = Mathf.SmoothStep(0, 1, Mathf.Clamp01((float)(now - opened) / .14f));
                options.alpha = .6f + .4f * progress;
                drawer.anchoredPosition = new Vector2((MenuWidth - DrawerWidth) / 2 - Gap * .5f * (1 - progress), 0);
                var local = point - drawer.anchoredPosition;
                for (int i = 1; i < rows.Length; i++)
                    if (rows[i].rectTransform.rect.Contains(local - rows[i].rectTransform.anchoredPosition))
                        hover = (AutoPlayOptions.Switch)i;
            }
            if (before != Selection) Draw();
            return master || crossing;
        }

        internal void Read(Vector2Int direction, bool confirm, double now)
        {
            // Gaze owns the panel, not the row, once the stick has moved.
            // Crossing another switch while reading must not move the highlight.
            if (direction != Vector2Int.zero)
            {
                int current = (int)(Selection ?? AutoPlayOptions.Switch.Master);
                int last = mode.Enabled ? rows.Length - 1 : 0;
                stickRow = (AutoPlayOptions.Switch)Mathf.Clamp(current - direction.y, 0, last);
                if (direction.x != 0) Set(stickRow.Value, direction.x > 0, now);
                Draw();
            }
            else if (confirm && hover is AutoPlayOptions.Switch control)
            {
                // An explicit gaze + A shortcut returns control to the pointed switch.
                stickRow = null;
                Set(control, !mode.IsOn(control), now);
                Draw();
            }
        }

        void Set(AutoPlayOptions.Switch control, bool on, double now)
        {
            mode.Set(control, on);
            if (control == AutoPlayOptions.Switch.Master)
                Look(rows[0].rectTransform.anchoredPosition, now);
        }
    }
}
