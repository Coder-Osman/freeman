using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    // A repeating example, not a minimap. The numbered stops and the real
    // progress on the right stay put while the white walker follows the path.
    internal sealed class CalibrationDiagram : RoomCard
    {
        readonly RectTransform walker, halo;
        readonly Image first, second, closing, bottom, pulse;
        readonly Text caption;
        readonly RectTransform[] dots = new RectTransform[3], numbers = new RectTransform[3];
        readonly Image[] steps = new Image[3];
        readonly Color inactive = new Color(.25f, .35f, .45f);
        readonly Vector2[] stops = new Vector2[3];
        bool review;
        float started;

        public CalibrationDiagram(RectTransform parent, Font font) : base(parent, font)
        {
            Tile("Divider", 151, 0, 2, 182, new Color(.24f, .34f, .43f));
            caption = Label("Caption", "行走示范", -135, 88, 270, 22, Muted, true);
            first = Tile("First edge", 0, 0, 5, 1, inactive);
            second = Tile("Second edge", 0, 0, 1, 5, inactive);
            closing = Tile("Last edge", 0, 0, 4, 1, inactive);
            bottom = Tile("Base", 0, 0, 1, 4, inactive);
            for (int i = 0; i < 3; i++)
            {
                steps[i] = Disc("Point " + (i + 1), 0, 0, 39, CalibrationShell.Blue);
                dots[i] = steps[i].rectTransform;
                var number = Label("Number", (i + 1).ToString(), -22, 0, 44, 24, Ink, true);
                number.fontStyle = FontStyle.Bold;
                numbers[i] = number.rectTransform;
            }
            pulse = Disc("Pulse", 0, 0, 64, Ink);
            halo = pulse.rectTransform;
            walker = Disc("Walker", 0, 0, 22, Ink).rectTransform;
            Layout(92, 58);
        }

        void Layout(float x, float y)
        {
            var center = new Vector2(0, -17);
            stops[0] = center + new Vector2(-x, -y);
            stops[1] = center + new Vector2(-x, y);
            stops[2] = center + new Vector2(x, y);
            for (int i = 0; i < 3; i++)
                dots[i].anchoredPosition = numbers[i].anchoredPosition = stops[i];
            first.rectTransform.anchoredPosition = center + Vector2.left * x;
            second.rectTransform.anchoredPosition = center + Vector2.up * y;
            closing.rectTransform.anchoredPosition = center + Vector2.right * x;
            bottom.rectTransform.anchoredPosition = center + Vector2.down * y;
            first.rectTransform.sizeDelta = closing.rectTransform.sizeDelta = new Vector2(5, y * 2);
            second.rectTransform.sizeDelta = bottom.rectTransform.sizeDelta = new Vector2(x * 2, 5);
        }

        public void Show(bool visible)
        {
            root.gameObject.SetActive(visible);
            started = Time.unscaledTime;
        }

        public void Draw(int count, Rect area, float now)
        {
            if (review != (count == 3))
            {
                review = count == 3;
                caption.text = review ? "场地预览" : "行走示范";
                if (review)
                {
                    float scale = Mathf.Min(92 / area.width, 58 / area.height);
                    Layout(Mathf.Max(30, area.width * scale), Mathf.Max(30, area.height * scale));
                }
                else Layout(92, 58);
                walker.gameObject.SetActive(!review);
                halo.gameObject.SetActive(!review);
            }
            float time = Mathf.Repeat(now - started, 4.6f);
            float a = Mathf.SmoothStep(0, 1, (time - .55f) / 1.12f);
            float b = Mathf.SmoothStep(0, 1, (time - 2.2f) / 1.36f);
            var blue = CalibrationShell.Blue;
            first.color = review || a >= 1 ? blue : a > 0 ? CalibrationShell.Green : inactive;
            second.color = review || b >= 1 ? blue : b > 0 ? CalibrationShell.Green : inactive;
            closing.color = bottom.color = review || b >= 1 ? blue : inactive;
            for (int i = 0; i < 3; i++)
                steps[i].color = review || i == 0 || (i == 1 ? a : b) >= 1 ? blue : inactive;
            if (review) return;
            // Leave the numbers legible during the pause at each stop.
            Vector2 pos = b > 0 ? Vector2.Lerp(stops[1], stops[2], b) : Vector2.Lerp(stops[0], stops[1], a);
            walker.anchoredPosition = halo.anchoredPosition = pos;
            bool moving = (a > 0 && a < 1) || (b > 0 && b < 1);
            walker.gameObject.SetActive(moving);
            float wave = .5f + .5f * Mathf.Cos(time * 8);
            halo.localScale = Vector3.one * (moving ? .7f : .95f + .18f * wave);
            pulse.color = new Color(.63f, .97f, 1, moving ? .32f : .14f + .14f * wave);
        }
    }
}
