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
            cursor = Disc("Pointer", 0, 0, 14, Ink);
            var outline = cursor.gameObject.AddComponent<Outline>();
            outline.effectColor = Dark;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            Hide();
        }

        protected Image Button(string name, float x, float y, float width, float height)
        {
            var tile = Tile(name, x, y, width, height, Surface);
            buttons.Add(tile);
            return tile;
        }

        protected abstract int Navigate(Vector2Int step);
        protected abstract void Highlight(float delta);

        public void Show()
        {
            if (root.gameObject.activeSelf) return;
            root.gameObject.SetActive(true);
            cursor.transform.SetAsLastSibling();
            Highlight(float.PositiveInfinity);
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

        public int Read(Vector2Int step, bool confirm, MenuRay left, MenuRay right, float? delta = null)
        {
            Vector2 a = Project(left), b = Project(right);
            int first = Target(a), second = Target(b);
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
            Highlight(delta ?? Time.unscaledDeltaTime);
            var point = activeHand == 0 ? a : b;
            beam.enabled = cursor.enabled = activeHand >= 0 && root.rect.Contains(point);
            if (beam.enabled)
            {
                cursor.rectTransform.anchoredPosition = point;
                beam.SetPosition(0, (activeHand == 0 ? left : right).Ray.origin);
                beam.SetPosition(1, root.TransformPoint(point));
            }
            return pressed || confirm ? focus : -1;
        }
    }

    internal sealed class StartMenu : FloatingMenu
    {
        internal const int Start = 0, Workshop = 1;
        readonly Text[] labels = new Text[2];
        readonly Text[] captions = new Text[2];
        readonly Material plate = Resources.Load<Material>("Freeman/EntranceKey");
        readonly Text trackingWarning;
        float selection;
        int lastFocus = -1;

        public StartMenu(RectTransform root, Font font, Material material) : base(root, font, material)
        {
            var title = new GameObject("Title");
            title.transform.SetParent(root, false);
            title.AddComponent<EntranceTitle>();
            // Rasterize the small subheadings at twice their canvas resolution.
            root.GetComponent<Canvas>().scaleFactor = 2f;

            Add(Start, "Start", "开始游戏", "G A M E   S T A R T");
            Add(Workshop, "Workshop", "创意工坊", "W O R K S H O P");
            trackingWarning = Label("Tracking", "正在等待地面追踪", -400, -220, 800, 25, Amber, true);
            trackingWarning.enabled = false;
        }

        void Add(int index, string id, string title, string caption)
        {
            int y = 24 - index * 128;
            var key = Button(id, 0, y, 408, 124);
            key.sprite = null;
            key.type = Image.Type.Simple;
            key.material = plate;
            labels[index] = Label(id + " label", title, -88, y + 11, 200, 36, Ink, true);
            labels[index].fontStyle = FontStyle.BoldAndItalic;
            captions[index] = Label(id + " caption", caption, -90, y - 22, 200, 14, Ink, true);
            captions[index].fontStyle = FontStyle.Bold;
        }

        public void SetTracking(bool tracked, bool calibrated)
        {
            labels[Start].text = calibrated ? "选择章节" : "开始游戏";
            captions[Start].text = calibrated ? "C H A P T E R S" : "G A M E   S T A R T";
            trackingWarning.enabled = !tracked;
        }

        protected override int Navigate(Vector2Int step) => (focus + step.x - step.y + buttons.Count) % buttons.Count;
        protected override void Highlight(float delta)
        {
            if (lastFocus == focus && selection == focus) return;
            lastFocus = focus;
            selection = Mathf.MoveTowards(selection, focus, delta / .16f);
            float blend = Mathf.SmoothStep(0, 1, selection);
            for (int i = 0; i < buttons.Count; i++)
            {
                float weight = i == Workshop ? blend : 1 - blend;
                var tint = i == Start ? new Color(.10f, .66f, 1) : new Color(1, .23f, .56f);
                // The fins confirm focus immediately. Ease the glass and type together.
                // Target() uses the unscaled rect, so the edge cannot steal focus.
                var glass = tint * Mathf.Lerp(.51f, 1, weight);
                glass.a = i == focus ? 1 : .6f;
                buttons[i].color = glass;
                labels[i].color = Color.Lerp(new Color(.81f, .85f, .94f), Color.white, weight);
                captions[i].color = Color.Lerp(tint, Color.white, .44f + .3f * weight);
                var scale = Vector3.one * Mathf.Lerp(.935f, 1, weight);
                buttons[i].rectTransform.localScale = scale;
                labels[i].rectTransform.localScale = captions[i].rectTransform.localScale = scale;
                float y = buttons[i].rectTransform.anchoredPosition.y;
                labels[i].rectTransform.anchoredPosition = new Vector2(12*scale.x, y + 11*scale.y);
                captions[i].rectTransform.anchoredPosition = new Vector2(10*scale.x, y - 22*scale.y);
            }
        }
    }
}
