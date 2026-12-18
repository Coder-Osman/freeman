using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    internal sealed class CalibrationDiagram : RoomCard
    {
        // The panel runs one scripted example on its own clock. The measured
        // corners and the headset pose only affect the room and its status text.
        internal const float Loop = 9.25f;
        const float FirstLock = 1f, SecondLock = 4f, ThirdLock = 8f;
        const float Length = 3.4f, Width = 5.6f;
        static readonly Vector3 First = Vector3.zero;
        static readonly Vector3 Second = Vector3.forward * Length;
        static readonly Vector3 Third = Second + Vector3.right * Width;
        static readonly float Scale = Mathf.Min(242 / (Width + 2 * RhythmRoomArea.CornerRadius),
            164 / (Length + 2 * RhythmRoomArea.CornerRadius));

        internal static Vector2 Project(Vector3 point) =>
            new Vector2((point.x - Width * .5f) * Scale, (point.z - Length * .5f) * Scale - 19);

        readonly CalibrationOutline example = new CalibrationOutline();
        readonly CalibrationPlanGraphic plan;
        readonly Image pulse, walker;
        readonly Text[] numbers = new Text[3];
        readonly Image[] dots = new Image[3];
        readonly Vector2[] stops = { Project(First), Project(Second), Project(Third) };
        static readonly Color Inactive = new Color(.18f, .26f, .35f);
        float started;

        public CalibrationDiagram(RectTransform parent, Font font) : base(parent, font)
        {
            Tile("Divider", 151, 0, 2, 182, new Color(.24f, .34f, .43f));
            Label("Caption", "行走示范", -135, 90, 270, 22, Muted, true);
            plan = new GameObject("Boundary plan", typeof(RectTransform)).AddComponent<CalibrationPlanGraphic>();
            plan.rectTransform.SetParent(root, false);
            plan.rectTransform.sizeDelta = root.sizeDelta;
            plan.raycastTarget = false;
            pulse = Disc("Pulse", 0, 0, 46, Ink);
            for (int i = 0; i < 3; i++)
            {
                dots[i] = Disc("Point " + (i + 1), 0, 0, 32, Inactive);
                numbers[i] = Label("Number", (i + 1).ToString(), -21, 0, 42, 23, Ink, true);
                numbers[i].fontStyle = FontStyle.Bold;
                dots[i].rectTransform.anchoredPosition = numbers[i].rectTransform.anchoredPosition = stops[i];
            }
            walker = Disc("Walker", 0, 0, 16, Ink);
        }

        public void Show(bool visible)
        {
            if (root.gameObject.activeSelf == visible) return;
            root.gameObject.SetActive(visible);
            if (visible) started = Time.unscaledTime;
        }

        public void Draw(float now)
        {
            float time = Mathf.Repeat(now - started, Loop);
            int count = time < FirstLock ? 0 : time < SecondLock ? 1 : time < ThirdLock ? 2 : 3;
            float a = Mathf.SmoothStep(0, 1, (time - 1.5f) / 2f);
            float b = Mathf.SmoothStep(0, 1, (time - 4.6f) / 2.9f);
            Vector3 walkerPosition = count < 2 ? Vector3.Lerp(First, Second, a) : Vector3.Lerp(Second, Third, b);
            // Deliberately cut the corner, then straighten up. The real
            // perpendicular-distance and angle checks decide when red clears.
            if (b > 0 && b < 1)
                walkerPosition.z -= Mathf.Sin(Mathf.PI * b) * 1.5f;
            bool valid = RhythmRoomArea.EdgeLength(First, walkerPosition) >= RhythmRoomArea.MinimumSide;
            RhythmRoomArea area = default;
            if (count >= 2)
                valid = RhythmRoomArea.Extend(First, Second, walkerPosition, out area) == RhythmRoomArea.Check.Valid;
            example.Build(count, First, Second, walkerPosition, area, valid, false);
            plan.Set(example, stops);

            Vector2 here = Project(walkerPosition);
            bool atTarget = count < 3 && Vector2.Distance(here, stops[count]) < 15;
            bool onMark = count > 0 && Vector2.Distance(here, stops[count - 1]) < 22;
            for (int i = 0; i < stops.Length; i++)
            {
                bool marked = i < count;
                bool active = i == count && atTarget;
                dots[i].color = marked ? CalibrationShell.Blue : active ? example.Tint : Inactive;
                numbers[i].color = marked || active ? Dark : Muted;
            }
            walker.rectTransform.anchoredPosition = here;
            pulse.rectTransform.anchoredPosition = atTarget ? stops[count] : here;
            walker.gameObject.SetActive(count < 3 && !atTarget && !onMark);
            pulse.enabled = count < 3;
            if (!pulse.enabled) return;
            float wave = .5f + .5f * Mathf.Cos(time * 8);
            pulse.rectTransform.localScale = Vector3.one * (atTarget || onMark ? .92f + .17f * wave : .70f);
            var color = example.Pending.Count > 0 ? example.Tint : CalibrationShell.Blue;
            color.a = .38f + .15f * wave;
            pulse.color = color;
        }
    }
}
