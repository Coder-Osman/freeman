using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal readonly struct MenuRay
    {
        public readonly Ray Ray;
        public readonly bool Pressed;
        public MenuRay(Ray ray, bool pressed) { Ray = ray; Pressed = pressed; }
    }

    // All menu buttons are on the same world-space plane. The controller that
    // moves onto a target wins, but a resting pointer never undoes a stick step.
    internal abstract class FloatingMenu : RoomCard
    {
        protected readonly List<Image> buttons = new List<Image>();
        readonly LineRenderer beam;
        readonly Image cursor;
        int activeHand = -1;
        Vector2 leftPoint, rightPoint;
        protected int focus;
        protected static readonly Color Surface = new Color(.078f, .12f, .16f, .99f);

        protected FloatingMenu(RectTransform root, Font font, Material material) : base(root, font)
        {
            beam = new GameObject("Menu ray", typeof(LineRenderer)).GetComponent<LineRenderer>();
            beam.transform.SetParent(root, false);
            beam.sharedMaterial = material;
            beam.positionCount = 2;
            beam.widthMultiplier = .0026f;
            beam.useWorldSpace = true;
            RhythmNoteVisuals.SetOpacity(beam, Mint, .88f, new MaterialPropertyBlock());
            cursor = Disc("Pointer", 0, 0, 16, Ink);
            Hide();
        }

        protected Image Button(string name, float x, float y, float width, float height)
        {
            var tile = Tile(name, x, y, width, height, Surface);
            buttons.Add(tile);
            return tile;
        }

        protected Image Icon(string name, WorkshopIcon icon, int x, int y, int side, Color color)
        {
            var image = Tile(name, x, y, side, side, color);
            image.type = Image.Type.Simple;
            image.sprite = icons[icon];
            return image;
        }

        protected abstract int Navigate(Vector2Int step);
        protected abstract void Highlight();

        public void Show()
        {
            if (root.gameObject.activeSelf) return;
            root.gameObject.SetActive(true);
            cursor.transform.SetAsLastSibling();
            Highlight();
        }

        public void Hide()
        {
            activeHand = -1;
            beam.enabled = cursor.enabled = false;
            leftPoint = rightPoint = new Vector2(-10000, -10000);
            root.gameObject.SetActive(false);
        }

        Vector2 Project(MenuRay hand)
        {
            var plane = new Plane(root.forward, root.position);
            if (!plane.GetSide(hand.Ray.origin) && plane.Raycast(hand.Ray, out float distance))
            {
                Vector2 point = root.InverseTransformPoint(hand.Ray.GetPoint(distance));
                if (root.rect.Contains(point)) return point;
            }
            return new Vector2(-10000, -10000);
        }

        int Target(Vector2 point)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var rect = buttons[i].rectTransform;
                if (buttons[i].enabled && rect.rect.Contains(point - rect.anchoredPosition)) return i;
            }
            return -1;
        }

        public int Read(Vector2Int step, bool confirm, MenuRay left, MenuRay right)
        {
            Vector2 a = Project(left), b = Project(right);
            int first = Target(a), second = Target(b);
            int old = focus;
            bool pressed = false;
            if (step != Vector2Int.zero)
            {
                activeHand = -1;
                focus = Navigate(step);
                leftPoint = a;
                rightPoint = b;
            }
            else
            {
                // Ignore controller tremor, including small changes after using the stick.
                if (right.Pressed && second >= 0) { activeHand = 1; pressed = true; }
                else if (left.Pressed && first >= 0) { activeHand = 0; pressed = true; }
                else if (root.rect.Contains(b) && (b - rightPoint).sqrMagnitude > 24 * 24) activeHand = 1;
                else if (root.rect.Contains(a) && (a - leftPoint).sqrMagnitude > 24 * 24) activeHand = 0;
                if (activeHand >= 0 || !root.rect.Contains(a)) leftPoint = a;
                if (activeHand >= 0 || !root.rect.Contains(b)) rightPoint = b;
                int target = activeHand == 0 ? first : activeHand == 1 ? second : -1;
                if (target >= 0) focus = target;
            }
            if (old != focus) Highlight();
            var point = activeHand == 0 ? a : b;
            beam.enabled = cursor.enabled = activeHand >= 0 && root.rect.Contains(point);
            if (beam.enabled)
            {
                cursor.color = buttons[focus].color == Mint ? Dark : Mint;
                cursor.rectTransform.anchoredPosition = point;
                beam.SetPosition(0, (activeHand == 0 ? left : right).Ray.origin);
                beam.SetPosition(1, root.TransformPoint(point));
            }
            return pressed || confirm ? focus : -1;
        }
    }

    internal sealed class StartMenu : FloatingMenu
    {
        internal const int Start = 0, Auto = 1, Workshop = 2;
        readonly Text[] labels = new Text[3];
        readonly Image[] symbols = new Image[3], arrows = new Image[3];
        readonly Text trackingWarning;

        public StartMenu(RectTransform root, Font font, Material material) : base(root, font, material)
        {
            var logo = Label("Title", "FREEMAN", -213, 221, 535, 100, Ink, true);
            logo.fontStyle = FontStyle.BoldAndItalic;
            int[] bars = { 36, 73, 94, 56, 28 };
            for (int i = 0; i < bars.Length; i++)
                Tile("Wave", -278 + i * 19, 221, 13, bars[i], Mint).rectTransform.localRotation = Quaternion.Euler(0, 0, -12);

            Add(Start, "Start", WorkshopIcon.Tap, "开始游戏");
            Add(Auto, "Auto Play", WorkshopIcon.Play, "Auto Play");
            Add(Workshop, "Workshop", WorkshopIcon.Draw, "创意工坊");
            trackingWarning = Label("Tracking", "地面追踪中断，仍可使用 Auto Play", -400, -265, 800, 25, Amber, true);
            trackingWarning.enabled = false;
        }

        void Add(int index, string id, WorkshopIcon icon, string text)
        {
            int y = 62 - index * 126;
            Tile("Edge", 0, y, 754, 104, new Color(.19f,.26f,.32f));
            Button(id, 0, y, 750, 100);
            symbols[index] = Icon(id + " icon", icon, -308, y, 58, Mint);
            labels[index] = Label(id + " label", text, -236, y, 490, 43, Ink);
            labels[index].fontStyle = FontStyle.Bold;
            arrows[index] = Icon(id + " arrow", WorkshopIcon.Next, 321, y, 38, Ink);
        }

        public void SetTracking(bool tracked, bool calibrated)
        {
            labels[Start].text = calibrated ? "继续选曲" : "开始游戏";
            trackingWarning.enabled = !tracked;
        }

        protected override int Navigate(Vector2Int step) => (focus + step.x - step.y + 3) % 3;
        protected override void Highlight()
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                bool on = i == focus;
                buttons[i].color = on ? Mint : Surface;
                labels[i].color = on ? Dark : Ink;
                arrows[i].color = on ? Dark : Muted;
                symbols[i].color = on ? Dark : Mint;
            }
        }
    }
}
