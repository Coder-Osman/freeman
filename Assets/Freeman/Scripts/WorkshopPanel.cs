using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Icon = Freeman.WorkshopIcon;

namespace Freeman
{
    internal readonly struct WorkshopHandInput
    {
        public readonly bool Tracked, Held, Pressed;

        public WorkshopHandInput(bool tracked, bool held, bool pressed)
        {
            Tracked = tracked;
            Held = tracked && held;
            Pressed = tracked && pressed;
        }
    }

    internal sealed class WorkshopPanel : IDisposable
    {
        public enum Section { Notes, Path, Project, Sphere }
        internal Action<Section> OnSection;
        internal bool ShowingProject => currentSection == Section.Project;
        internal bool ShowingSphere => currentSection == Section.Sphere;
        Text gridLabel, slots;
        readonly Text shortcuts;
        WorkshopProject song;
        readonly List<Image> marks = new List<Image>();
        readonly int[] lanes = new int[110];
        readonly List<RectTransform> keys = new List<RectTransform>();
        WorkshopSphere track;
        bool keysDirty;
        enum Drag { None, Window, Time, WavePress, Wave }

        const float TimelineWidth = 876, TimelineY = 77, TimelineHeight = 70, StampWidth = 136;
        const int Bars = 146;
        const float DragThreshold = 7;
        static readonly double[] RulerSteps = { .02, .05, .1, .2, .5, 1, 2, 5, 10, 15, 30, 60, 120 };
        static readonly Rect Timeline = new Rect(-TimelineWidth / 2, TimelineY - TimelineHeight / 2, TimelineWidth, TimelineHeight);
        static readonly Rect Ruler = new Rect(-TimelineWidth / 2, Timeline.yMax - 8, TimelineWidth, 56);
        static readonly Color Ink = new Color(.93f, .96f, 1);
        static readonly Color Subtle = new Color(.64f, .71f, .81f);
        static readonly Color Accent = new Color(.49f, .8f, 1);
        static readonly Color Backdrop = new Color(.052f, .075f, .12f);
        static readonly Color Surface = new Color(.109f, .149f, .218f);
        static readonly Color Divider = new Color(.16f, .21f, .29f);
        static readonly Color Unplayed = new Color(.35f, .46f, .62f);
        static readonly Color Cursor = new Color(1f, .79f, .38f);

        sealed class Button
        {
            public Image Tile, Glyph, Indicator;
            public Text Caption;
            public Icon Icon;
            public string Hint;
            public Section? Section;
            public Action Click;
            public Func<bool> Selected;
            public Color Tint;
            public bool Primary;
        }

        readonly Transform head;
        readonly RectTransform root, editor, welcome, deletion, startMask, endMask, playhead, stamp;
        readonly Image handle, pointer;
        readonly LineRenderer ray;
        readonly Text title, time, trimStart, trimEnd, status, selection, viewLeft, viewRight;
        readonly Text deleteName, deleteDetails;
        readonly Image[] bars = new Image[Bars + 1];
        readonly RectTransform[] ticks = new RectTransform[31];
        readonly Text[] tickLabels = new Text[7];
        readonly List<Button> buttons = new List<Button>();
        readonly Font font;
        readonly WorkshopIcons icons = new WorkshopIcons();
        readonly float[] levels = new float[Bars + 1];
        float[] power;
        double waveformStart, waveformEnd, songLength;
        float barOffset;
        bool waveformDirty = true;
        int lastTick = -1;
        int playedBars, labelCount;
        Section currentSection;
        Drag drag;
        float grabDistance, scrubOffset, waveX;
        Vector3 grabOffset;
        Button hovered, pressed, confirmDelete;
        string feedback, hint;
        bool hasMusic, zoomedIn, triggerReleased;
        public bool Moving => drag == Drag.Window;
        public bool Dragging => drag != Drag.None;
        public bool Panning => drag == Drag.Wave;
        public bool AdjustingTime => drag is Drag.Time or Drag.WavePress or Drag.Wave;

        public WorkshopPanel(Transform head, Material material, Font font, Transform owner = null)
        {
            this.font = font;
            this.head = head;
            var canvas = new GameObject("Workshop controls", typeof(RectTransform), typeof(Canvas));
            root = (RectTransform)canvas.transform;
            root.SetParent(owner, false);
            root.localScale = Vector3.one * .00105f;
            root.sizeDelta = new Vector2(960, 524);
            var ui = canvas.GetComponent<Canvas>();
            ui.renderMode = RenderMode.WorldSpace;
            ui.sortingOrder = 2;
            ui.referencePixelsPerUnit = 100;

            Tile(root, "Outline", 0, 0, 960, 524, new Color(.24f, .32f, .43f), 1.4f);
            Tile(root, "Background", 0, 0, 957, 521, Backdrop, 1.4f);
            handle = Tile(root, "Drag handle", 0, 242, 118, 8, Unplayed, 7);
            Glyph(root, Icon.Wave, -422, 198, 38, Accent);
            title = Label(root, "Title", -386, 198, 544, 50, 32, Ink);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 18;
            title.resizeTextMaxSize = 32;
            title.supportRichText = false;

            welcome = Layer("Welcome");
            editor = Layer("Editor");
            deletion = Layer("Delete confirmation");
            deleteName = Label(deletion, "Project name", -415, 104, 830, 58, 36, Ink, TextAnchor.MiddleCenter);
            deleteName.supportRichText = false;
            deleteName.resizeTextForBestFit = true;
            deleteName.resizeTextMinSize = 18;
            deleteName.resizeTextMaxSize = 36;
            deleteDetails = Label(deletion, "Details", -435, 47, 870, 44, 22, Subtle, TextAnchor.MiddleCenter);
            Label(deletion, "Warning", -430, -15, 860, 50, 24, Ink, TextAnchor.MiddleCenter).text =
                "将删除这份谱面和它的音频副本，原始音乐和其他谱面会保留。";
            Label(deletion, "Back", 230, -229, 208, 42, 21, Subtle, TextAnchor.MiddleRight).text = "B 取消";
            deletion.gameObject.SetActive(false);
            viewLeft = Label(editor, "Visible start", Timeline.xMin, 141, 120, 38, 19, Subtle);
            viewRight = Label(editor, "Visible end", Timeline.xMax - 120, 141, 120, 38, 19, Subtle, TextAnchor.MiddleRight);

            Tile(editor, "Timeline", 0, TimelineY, TimelineWidth + 22, TimelineHeight + 6, new Color(.08f, .11f, .17f));
            const float spacing = TimelineWidth / Bars;
            for (int i = 0; i < bars.Length; i++)
                bars[i] = Tile(editor, "Waveform", Timeline.xMin + (i + .5f) * spacing, TimelineY - 4, spacing - 2, 3, Unplayed, 14);
            var mask = new Color(Backdrop.r, Backdrop.g, Backdrop.b, .78f);
            startMask = Fill(editor, "Before trim", 0, 0, 0, 0, mask).rectTransform;
            endMask = Fill(editor, "After trim", 0, 0, 0, 0, mask).rectTransform;
            for (int i = 0; i < ticks.Length; i++)
                ticks[i] = Fill(editor, "Tick", 0, 0, 2, 4, Unplayed).rectTransform;
            for (int i = 0; i < tickLabels.Length; i++)
                tickLabels[i] = Label(editor, "Time mark", -50, 141, 100, 32, 18, Subtle, TextAnchor.MiddleCenter);
            playhead = Fill(editor, "Playhead", 0, TimelineY, 9, TimelineHeight + 6, Backdrop).rectTransform;
            Fill(playhead, "Position", 0, 0, 4, TimelineHeight + 8, Cursor);
            Glyph(playhead, Icon.Disc, 0, -TimelineHeight / 2, 13, Cursor);
            Glyph(playhead, Icon.Pin, 0, TimelineHeight / 2 + 7, 21, Cursor);
            stamp = Tile(editor, "Time tag", 0, 141, StampWidth, 36, Cursor, 3.6f).rectTransform;
            time = Label(stamp, "Current time", -StampWidth / 2, 0, StampWidth, 38, 25, Backdrop, TextAnchor.MiddleCenter);
            trimStart = Label(editor, "Trim start", -80, -2, 108, 42, 21, Ink, TextAnchor.MiddleCenter);
            trimEnd = Label(editor, "Trim end", 54, -2, 108, 42, 21, Ink, TextAnchor.MiddleCenter);
            Fill(editor, "Range divider", 41, -2, 2, 24, Divider);

            Fill(editor, "Divider", 0, -42, 876, 2, Divider);
            AddTab("音符", Section.Notes, Icon.Notes, -376);
            AddTab("轨迹", Section.Path, Icon.Path, -233);
            AddTab("项目", Section.Project, Icon.Project, -90);
            AddTab("球心", Section.Sphere, Icon.Disc, 53).Tile.name = "Sphere";
            selection = Label(editor, "Selection", 130, -80, 308, 40, 19, Subtle, TextAnchor.MiddleRight);
            selection.resizeTextForBestFit = true;
            selection.resizeTextMinSize = 14;
            selection.resizeTextMaxSize = 19;

            Fill(root, "Status divider", 0, -201, 876, 2, Divider);
            status = Label(root, "Status", -438, -229, 668, 42, 21, Ink);
            shortcuts = Label(editor, "Shortcuts", 0, -229, 438, 42, 19, Subtle, TextAnchor.MiddleRight);
            shortcuts.text = "X 试听    Y 显隐";
            shortcuts.resizeTextForBestFit = true;
            shortcuts.resizeTextMinSize = 15;
            shortcuts.resizeTextMaxSize = 19;
            status.rectTransform.sizeDelta = new Vector2(427, 42);
            status.rectTransform.anchoredPosition = new Vector2(-224.5f, -229);
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 14;
            status.resizeTextMaxSize = 21;
            editor.gameObject.SetActive(false);

            pointer = Glyph(root, Icon.Disc, 0, 0, 10, Ink);
            ray = new GameObject("Workshop left pointer", typeof(LineRenderer)).GetComponent<LineRenderer>();
            ray.transform.SetParent(owner, false);
            ray.sharedMaterial = material;
            RhythmNoteVisuals.SetOpacity(ray, Accent, .86f, new MaterialPropertyBlock());
            ray.widthMultiplier = .002f;
            ray.positionCount = 2;
            Recenter();
        }

        public void Recenter()
        {
            ClearPointer();
            var yaw = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var offset = yaw * new Vector3(-.76f, -.175f, 1.24f);
            root.position = head.position + offset;
            FaceViewer();
        }

        void FaceViewer()
        {
            // The window stays anchored in the room. Only the eye position matters, never headset roll.
            if ((root.position - head.position).sqrMagnitude > .0001f)
                root.rotation = WorkshopProject.FacingFrom(head.position, root.position);
        }

        public void AddWelcome(Action import, Action open, Action exit, string homeHint)
        {
            Add(welcome, Icon.Home, homeHint, 402, 198, 78, 56, 35, exit);
            Add(welcome, Icon.Import, null, -132, 17, 211, 161, 87, import, primary: true);
            Add(welcome, Icon.Library, null, 132, 17, 211, 161, 77, open, tint: Accent);
            Label(welcome, "Import caption", -238, -104, 212, 44, 25, Ink, TextAnchor.MiddleCenter).text = "导入音乐";
            Label(welcome, "Library caption", 26, -104, 212, 44, 25, Ink, TextAnchor.MiddleCenter).text = "打开谱面";
        }

        Button AddTab(string name, Section section, Icon icon, float x)
        {
            var button = Add(editor, icon, name, x, -80, 132, 54, 30, () => SetSection(section),
                selected: () => currentSection == section);
            var tile = button.Tile.rectTransform;
            button.Glyph.rectTransform.anchoredPosition = new Vector2(-32, 0);
            button.Caption = Label(tile, "Section", -6, 0, 60, 41, 22, Ink, TextAnchor.MiddleCenter);
            button.Caption.text = name;
            button.Indicator = Tile(tile, "Active section", 0, -27, 96, 4, Accent, 14);
            Style(button);
            return button;
        }

        internal void SetTrack(WorkshopSphere sphere)
        {
            track = sphere;
            keysDirty = true;
            if (track == null && ShowingSphere) SetSection(Section.Notes);
        }

        void DrawKeys(double from, double to)
        {
            int count = 0;
            float last = -1000;
            if (track != null)
                foreach (var frame in track.Keys)
                {
                    if (frame.Time < from || frame.Time > to) continue;
                    float x = Position(frame.Time, from, to);
                    if (x - last < 11) continue;
                    last = x;
                    if (count == keys.Count)
                    {
                        var marker = Fill(editor, "Sphere key", 0, Timeline.yMin - 3, 7, 7, WorkshopIcons.Mint).rectTransform;
                        marker.localRotation = Quaternion.Euler(0, 0, 45);
                        marker.SetSiblingIndex(playhead.GetSiblingIndex());
                        keys.Add(marker);
                    }
                    keys[count].gameObject.SetActive(true);
                    keys[count++].anchoredPosition = new Vector2(x, Timeline.yMin - 3);
                }
            for (; count < keys.Count; count++) keys[count].gameObject.SetActive(false);
            keysDirty = false;
        }

        public void AddHeader(Icon icon, string hint, int column, Action click) =>
            Add(editor, icon, hint, 218 + column * 92, 198, 78, 56, 36, click, primary: icon == Icon.Test);

        public void AddTransport(Icon icon, string hint, float x, Action click, Func<bool> selected = null) =>
            Add(editor, icon, hint, x, -2, 78, 56, 33, click, selected: selected, primary: icon == Icon.Play);

        Text speedLabel;

        public void AddGrid(Action change, Action calibrate)
        {
            var button = Add(editor, Icon.Wave, "节拍吸附 · 半拍、四分之一拍、整拍、自由", -90, 198,
                180, 52, 1, change, selected: () => song?.division > 0);
            button.Tile.name = "Beat grid";
            button.Glyph.enabled = false;
            gridLabel = Label(button.Tile.rectTransform, "Grid", -88, 0, 176, 46, 21, Accent, TextAnchor.MiddleCenter);
            gridLabel.resizeTextForBestFit = true;
            gridLabel.resizeTextMinSize = 16;
            gridLabel.resizeTextMaxSize = 21;
            slots = Label(editor, "Hand slots", 6, 198, 166, 46, 21, Ink, TextAnchor.MiddleCenter);
            slots.resizeTextForBestFit = true;
            slots.resizeTextMinSize = 15;
            slots.resizeTextMaxSize = 21;
            var set = Add(editor, Icon.Wave, "在第 1 拍和第 9 拍各点一次，设置节拍", -74, -153,
                92, 72, 32, calibrate, Section.Project, tint: Accent);
            set.Tile.name = "Set tempo";
            set.Glyph.rectTransform.anchoredPosition = new Vector2(0, 12);
            Label(set.Tile.rectTransform, "Caption", -45, -16, 90, 28, 18, Accent, TextAnchor.MiddleCenter).text = "对拍";
        }

        public void ShowGrid(WorkshopProject project, bool calibrating, int hands, double time, string tip)
        {
            if (song != project) { song = project; keysDirty = true; }
            bool snap = song.division != 0 && !calibrating;
            string division = song.division == 1 ? "整拍" : $"1/{song.division} 拍";
            gridLabel.text = calibrating ? "对拍 · 终点" : song.bpm == 0 ? "自由 · 对拍" :
                snap ? $"{song.bpm:0.##} BPM · {division}" : "自由 · 吸附关";
            string beat = snap ? $"{(time - song.beatZero) * song.bpm / 60:0.##} 拍" : "占用";
            slots.text = $"{beat}  {hands}/2 手";
            slots.color = hands >= 2 ? Cursor : Ink;
            shortcuts.text = tip + "    A 撤销";
        }

        void DrawNotes(double from, double to)
        {
            int count = 0;
            void Mark(float x, float y, float w, float h, Color color)
            {
                if (marks.Count == count)
                {
                    var m = Fill(editor, "Beat or note", 0, 0, 0, 0, color);
                    m.rectTransform.SetSiblingIndex(playhead.GetSiblingIndex());
                    marks.Add(m);
                }
                var mark = marks[count++];
                mark.enabled = true;
                mark.color = color;
                mark.rectTransform.anchoredPosition = new Vector2(x, y);
                mark.rectTransform.sizeDelta = new Vector2(w, h);
            }
            if (song != null && song.division > 0 && to > from)
            {
                double step = 60 / (song.bpm * song.division);
                if ((to - from) / step <= 88)
                {
                    var start = (int)Math.Ceiling((Math.Max(0, from) - song.beatZero) / step);
                    for (int i = start; i <= start + 88; i++)
                    {
                        double t = song.beatZero + i * step;
                        if (t > to) break;
                        bool beat = i % song.division == 0;
                        Mark(Position(t, from, to), TimelineY, beat ? 2 : 1, 66,
                            new Color(.5f, .8f, 1, beat ? .36f : .15f));
                    }
                }
            }
            Array.Clear(lanes, 0, lanes.Length);
            if (song != null)
                foreach (var n in song.notes)
                {
                    if (n.time < from || n.time > to) continue;
                    float x = Position(n.time, from, to);
                    int lane = lanes[Mathf.Clamp((int)((x - Timeline.xMin) / 8), 0, lanes.Length - 1)]++;
                    if (lane >= 2) continue;
                    Mark(x, Timeline.yMin + 8 + lane * 10, 7, 8,
                        n.kind == WorkshopProject.NoteKind.Hold ? WorkshopIcons.Mint :
                        n.IsFlick ? WorkshopIcons.Coral : WorkshopIcons.Blue);
                }
            for (; count < marks.Count; count++) marks[count].enabled = false;
        }

        public void AddSpeed(Action change)
        {
            var button = Add(editor, Icon.Play, null, 300, -2, 96, 56, 1, change);
            button.Tile.name = "Speed";
            button.Glyph.enabled = false;
            speedLabel = Label(button.Tile.rectTransform, "Playback speed", -48, 0, 96, 48, 24, Accent, TextAnchor.MiddleCenter);
        }

        public void ShowSpeed(float speed) => speedLabel.text = $"{speed:0.##}×";

        public void AddProjectDelete(Action request, Action cancel, Action confirm)
        {
            var bin = Add(editor, Icon.Delete, "删除当前自制谱面", 327, -153, 92, 72, 39,
                request, Section.Project, tint: WorkshopIcons.Coral);
            bin.Tile.name = "Delete project";
            Fill(bin.Tile.rectTransform, "Divider", -85, 0, 2, 44, Divider);

            // Keep confirmation away from the bin so a double-click cannot delete the project.
            Button Decision(Icon icon, string label, float x, Action click)
            {
                var button = Add(deletion, icon, label, x, -112, 250, 78, 32, click);
                var tile = button.Tile.rectTransform;
                button.Glyph.rectTransform.anchoredPosition = new Vector2(-72, 0);
                button.Caption = Label(tile, "Action", -49, 0, 144, 52, 27, Ink, TextAnchor.MiddleCenter);
                button.Caption.text = label;
                return button;
            }
            Decision(Icon.Cancel, "取消", -148, cancel);
            confirmDelete = Decision(Icon.Delete, "确认删除", 148, confirm);
        }

        public void ShowDeleteConfirmation(string name, string details)
        {
            triggerReleased = false;
            editor.gameObject.SetActive(false);
            deletion.gameObject.SetActive(true);
            title.text = "删除这份自制谱面？";
            deleteName.text = name;
            deleteDetails.text = details;
            feedback = "删除后无法恢复";
            ClearPointer();
            RefreshButtons();
        }

        public void CloseDeleteConfirmation()
        {
            deletion.gameObject.SetActive(false);
            editor.gameObject.SetActive(hasMusic);
            ClearPointer();
        }

        public void AddTool(Icon icon, string hint, Section section, int index, Action click, Func<bool> selected = null)
        {
            bool note = section == Section.Notes && index < 3;
            float x = section switch
            {
                Section.Notes => note ? -399 + 97 * index : -89 + (index - 3) * 82,
                Section.Path => (index - 3.5f) * 106,
                Section.Sphere => (index - 4.5f) * 87,
                _ => -390 + index * 105
            };
            Color tint = icon switch
            {
                Icon.Tap or Icon.AttachTap => WorkshopIcons.Blue,
                Icon.Flick or Icon.AttachFlick or Icon.Delete or Icon.DeletePoint => WorkshopIcons.Coral,
                Icon.Hold or Icon.Save => WorkshopIcons.Mint,
                _ => Ink
            };
            int width = section == Section.Notes ? (note ? 86 : 73) : 92;
            if (section == Section.Sphere) width = 76;
            var b = Add(editor, icon, hint, x, -153, width, 72, note ? 52 : 39, click, section, selected, tint);
            if (section == Section.Sphere) b.Tile.name = "Sphere " + icon;
        }

        public void AddChartTransfer(bool export, Action click)
        {
            var tint = export ? WorkshopIcons.Mint : Accent;
            var button = Add(editor, Icon.Next, export ? "导出 JSON，在电脑上编辑" : "导入 JSON，配当前音乐另存为新谱",
                export ? 157 : 49, -153, 92, 72, 32, click, Section.Project, tint: tint);
            var tile = button.Tile.rectTransform;
            tile.name = export ? "Export chart" : "Import chart";
            button.Glyph.rectTransform.localRotation = Quaternion.Euler(0, 0, export ? 90 : -90);
            button.Glyph.rectTransform.anchoredPosition = new Vector2(0, export ? 19 : 8);
            Fill(tile, "Shaft", 0, 13, 3, 20, tint);
            Label(tile, "Format", -43, -15, 86, 27, 19, tint, TextAnchor.MiddleCenter).text = "JSON";
        }

        Button Add(RectTransform parent, Icon icon, string hint, float x, float y, int width, int height, int size,
            Action click, Section? section = null, Func<bool> selected = null, Color? tint = null, bool primary = false)
        {
            var tile = Tile(parent, icon.ToString(), x, y, width, height, Surface, height > 100 ? 1.5f : 2.4f);
            var button = new Button
            {
                Tile = tile, Glyph = Glyph(tile.rectTransform, icon, 0, 0, size, Ink), Icon = icon, Tint = tint ?? Ink,
                Hint = hint, Click = click, Section = section, Selected = selected, Primary = primary
            };
            buttons.Add(button);
            tile.gameObject.SetActive(section == null || section == currentSection);
            Style(button);
            return button;
        }

        public void SetSection(Section section)
        {
            currentSection = section;
            foreach (var button in buttons)
                button.Tile.gameObject.SetActive(button.Section == null || button.Section == section);
            OnSection?.Invoke(section);
            RefreshButtons();
        }

        void RefreshButtons()
        {
            foreach (var button in buttons)
                if (button.Tile.gameObject.activeInHierarchy) Style(button);
        }

        void Style(Button button)
        {
            bool selected = button.Selected?.Invoke() == true;
            bool over = hovered == button;
            var icon = button.Icon;
            if (icon == Icon.Play && selected) icon = Icon.Pause;
            if (icon == Icon.Zoom && zoomedIn) icon = Icon.ZoomOut;
            button.Glyph.sprite = icons[icon];
            if (button == confirmDelete)
            {
                button.Tile.color = over ? Color.Lerp(WorkshopIcons.Coral, Ink, .28f) : WorkshopIcons.Coral;
                button.Glyph.color = button.Caption.color = Backdrop;
                return;
            }
            if (button.Indicator)
            {
                button.Tile.color = over ? Surface : Color.clear;
                button.Indicator.enabled = selected;
                button.Glyph.color = button.Caption.color = selected ? Accent : over ? Ink : Subtle;
                return;
            }
            var tint = button.Tint == Ink && selected ? Accent : button.Tint;
            var parent = button.Tile.transform.parent;
            Color background = button.Section.HasValue || parent == welcome || parent == deletion ? Surface : Color.clear;
            if (selected) background = Color.Lerp(Backdrop, tint, .27f);
            if (over) background = Color.Lerp(Surface, tint, selected ? .44f : .18f);
            button.Tile.color = button.Primary ? (over ? Ink : Accent) : background;
            button.Glyph.color = button.Primary ? Backdrop : tint;
        }

        public void SetVisible(bool visible)
        {
            root.gameObject.SetActive(visible);
            if (visible) FaceViewer();
            ClearPointer();
        }

        public void ClearPointer()
        {
            ray.enabled = pointer.enabled = false;
            drag = Drag.None;
            Hover(null, false);
        }

        void Hover(Button button, bool header)
        {
            if (hovered != button)
            {
                pressed = null;
                hovered = button;
                RefreshButtons();
            }
            handle.color = header ? Accent : Unplayed;
            // Give unlabeled icons a name on hover. The rest of the panel
            // already displays its value, caption or drag feedback.
            hint = button == null || button == pressed || button.Caption || button.Hint == null ? null :
                button.Icon == Icon.Play && button.Selected?.Invoke() == true ? "暂停试听" : button.Hint;
            status.text = feedback == WorkshopProject.HandsFull || (feedback?.StartsWith("长条中途") ?? false) ? feedback : hint ?? feedback;
            status.color = hint == null ? Ink : Accent;
        }

        public void Input(Ray aim, WorkshopHandInput left, float push, Action<float> scrub, Action<float> pan)
        {
            // A walk can bring the controller origin behind the panel. Recover
            // only at close range, never while the author is dragging it.
            if (hasMusic && !Dragging && !deletion.gameObject.activeSelf &&
                (head.position - root.position).sqrMagnitude < .65f * .65f) Recenter();
            // Rotate before hit testing, including frames with no tracked controller.
            FaceViewer();
            if (!left.Tracked) { ClearPointer(); return; }
            if (deletion.gameObject.activeSelf && !left.Held && !left.Pressed) triggerReleased = true;
            if (!left.Held)
            {
                if (drag == Drag.WavePress) scrub(waveX / TimelineWidth + .5f);
                drag = Drag.None;
            }
            if (Moving)
            {
                if (Mathf.Abs(push) > .25f)
                    grabDistance = Mathf.Clamp(grabDistance + push * Time.unscaledDeltaTime, .68f, 2.8f);
                // Turning around the centre shifts an off-centre grip. Correct the pivot while dragging.
                var grab = aim.GetPoint(grabDistance);
                for (int i = 0; i < 3; i++)
                {
                    root.position = grab - root.rotation * grabOffset;
                    FaceViewer();
                }
                root.position = grab - root.rotation * grabOffset;
                ray.SetPosition(0, aim.origin);
                ray.SetPosition(1, grab);
                return;
            }
            var plane = new Plane(root.forward, root.position);
            if (plane.GetSide(aim.origin) || !plane.Raycast(aim, out float distance))
            {
                ClearPointer();
                return;
            }
            var target = aim.GetPoint(distance);
            Vector2 local = root.InverseTransformPoint(target);
            if (!root.rect.Contains(local) && drag == Drag.None) { ClearPointer(); return; }

            Button over = null;
            if (drag == Drag.None)
            {
                foreach (var button in buttons)
                {
                    if (!button.Tile.gameObject.activeInHierarchy) continue;
                    var tile = button.Tile.rectTransform;
                    var area = tile.rect;
                    if (tile.parent == welcome && button.Icon != Icon.Home) area.yMin -= 64; // Include the caption.
                    if (!area.Contains(local - tile.anchoredPosition)) continue;
                    over = button;
                    break;
                }
            }

            bool header = over == null && drag == Drag.None && local.y >= 166;
            bool canSeek = hasMusic && !deletion.gameObject.activeSelf && over == null;
            bool onStamp = canSeek && stamp.rect.Contains(local - stamp.anchoredPosition);
            bool onLine = canSeek && Mathf.Abs(local.x - playhead.anchoredPosition.x) <= 10 &&
                Mathf.Abs(local.y - TimelineY) <= TimelineHeight / 2 + 7;
            bool onRuler = canSeek && Ruler.Contains(local);
            bool onWave = canSeek && Timeline.Contains(local);
            Hover(over, header);
            if (left.Pressed && header)
            {
                drag = Drag.Window;
                grabDistance = distance;
                grabOffset = Quaternion.Inverse(root.rotation) * (target - root.position);
            }
            else if (left.Pressed && (onStamp || onLine || onRuler))
            {
                drag = Drag.Time;
                scrubOffset = onStamp || onLine ? local.x - playhead.anchoredPosition.x : 0;
            }
            else if (left.Pressed && onWave)
            {
                // A click seeks on release. A horizontal grab starts from the original play time.
                waveX = local.x;
                drag = Drag.WavePress;
                pan(0);
            }

            ray.enabled = pointer.enabled = true;
            ray.SetPosition(0, aim.origin);
            ray.SetPosition(1, target);
            pointer.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(local.x, -465, 465), Mathf.Clamp(local.y, -250, 250));
            if (drag == Drag.Time) scrub(Mathf.Clamp01((local.x - scrubOffset) / TimelineWidth + .5f));
            else if (drag == Drag.Wave || (drag == Drag.WavePress && Mathf.Abs(local.x - waveX) >= DragThreshold))
            {
                drag = Drag.Wave;
                pan((waveX - local.x) / TimelineWidth);
                waveX = local.x;
            }
            else if (left.Pressed && over != null && (over != confirmDelete || triggerReleased))
            {
                pressed = over;
                Hover(over, false);
                over.Click();
                RefreshButtons();
            }
        }

        public void SetWaveform(float[] samplePower)
        {
            power = samplePower;
            waveformDirty = true;
        }

        static int Centiseconds(double seconds) => (int)Math.Round(seconds * 100, MidpointRounding.AwayFromZero);
        static string FormatTick(int tick) => $"{tick / 6000:00}:{tick / 100 % 60:00}.{tick % 100:00}";
        internal static string Clock(double seconds) => FormatTick(Centiseconds(seconds));

        static float Position(double seconds, double start, double end) =>
            Mathf.Clamp01((float)((seconds - start) / Math.Max(.001, end - start))) * TimelineWidth + Timeline.xMin;

        // The playhead uses the audio clock each frame, independently of the slower waveform redraw.
        public void SetPlayhead(double seconds)
        {
            if (!hasMusic) return;
            int tick = Centiseconds(seconds);
            if (tick != lastTick)
            {
                time.text = FormatTick(tick);
                lastTick = tick;
            }
            float cursor = Position(seconds, waveformStart, waveformEnd);
            playhead.anchoredPosition = new Vector2(cursor, TimelineY);
            float tagX = Mathf.Clamp(cursor, Timeline.xMin + StampWidth / 2, Timeline.xMax - StampWidth / 2);
            stamp.anchoredPosition = new Vector2(tagX, 141);
            viewLeft.enabled = waveformStart >= 0 && tagX - StampWidth / 2 > Timeline.xMin + 112;
            viewRight.enabled = waveformEnd <= songLength && tagX + StampWidth / 2 < Timeline.xMax - 112;
            for (int i = 0; i < labelCount; i++)
                tickLabels[i].enabled = Mathf.Abs(tickLabels[i].rectTransform.anchoredPosition.x - tagX) > StampWidth / 2 + 50;
            int played = Mathf.Clamp(Mathf.RoundToInt((cursor - Timeline.xMin) * Bars / TimelineWidth - barOffset), 0, bars.Length);
            for (int i = Math.Min(played, playedBars); i < Math.Max(played, playedBars); i++)
                bars[i].color = i < played ? Accent : Unplayed;
            playedBars = played;
        }

        public void Display(string heading, string message, string selectionLabel,
            double first, double last, double viewStart, double viewEnd, double duration, int zoom)
        {
            if (deletion.gameObject.activeSelf) return;
            title.text = heading;
            title.rectTransform.sizeDelta = new Vector2(duration > 0 ? 187 : 544, 50);
            title.rectTransform.anchoredPosition = new Vector2(duration > 0 ? -292.5f : -114, 198);
            feedback = message;
            status.text = feedback == WorkshopProject.HandsFull || (feedback?.StartsWith("长条中途") ?? false) ? feedback : hint ?? feedback;
            if (hasMusic != (duration > 0))
            {
                hasMusic = duration > 0;
                welcome.gameObject.SetActive(!hasMusic);
                editor.gameObject.SetActive(hasMusic);
                ClearPointer();
            }
            if (!hasMusic) return;
            trimStart.text = Clock(first);
            trimEnd.text = Clock(last);
            selection.text = selectionLabel;
            zoomedIn = zoom == 2;
            RefreshButtons();

            SetMask(startMask, Timeline.xMin, Position(first, viewStart, viewEnd));
            SetMask(endMask, Position(last, viewStart, viewEnd), Timeline.xMax);
            if (keysDirty || waveformStart != viewStart || waveformEnd != viewEnd)
            {
                DrawKeys(viewStart, viewEnd);
                DrawNotes(viewStart, viewEnd);
            }

            if (!waveformDirty && waveformStart == viewStart && waveformEnd == viewEnd) return;
            waveformDirty = false;
            waveformStart = viewStart;
            waveformEnd = viewEnd;
            songLength = duration;
            DrawRuler();

            // Keep each bar tied to a fixed interval in the song. Offset the partial bar at
            // the left edge so a drag slides peaks smoothly instead of resampling them in place.
            double secondsPerBar = (viewEnd - viewStart) / Bars;
            double firstBar = Math.Floor(viewStart / secondsPerBar);
            barOffset = (float)(firstBar - viewStart / secondsPerBar);
            float maximum = .0001f;
            for (int i = 0; i < bars.Length; i++)
            {
                double from = (firstBar + i) * secondsPerBar;
                double to = from + secondsPerBar;
                float x = Timeline.xMin + (i + .5f + barOffset) * (TimelineWidth / Bars);
                bars[i].enabled = from >= 0 && from < duration && x >= Timeline.xMin && x <= Timeline.xMax;
                if (!bars[i].enabled) continue;
                bars[i].rectTransform.anchoredPosition = new Vector2(x, TimelineY - 4);
                levels[i] = 0;
                if (power == null || power.Length == 0) continue;
                int begin = Mathf.Clamp((int)(from / duration * power.Length), 0, power.Length - 1);
                int end = Mathf.Clamp((int)Math.Ceiling(to / duration * power.Length), begin + 1, power.Length);
                float sum = 0, peak = 0;
                for (int j = begin; j < end; j++)
                {
                    sum += power[j];
                    peak = Mathf.Max(peak, power[j]);
                }
                levels[i] = Mathf.Lerp(sum / (end - begin), peak, .35f);
                maximum = Mathf.Max(maximum, levels[i]);
            }
            for (int i = 0; i < bars.Length; i++)
                if (bars[i].enabled)
                    bars[i].rectTransform.sizeDelta = new Vector2(TimelineWidth / Bars - 2, 3 + levels[i] / maximum * (TimelineHeight - 20));
        }

        void DrawRuler()
        {
            // Up to six major intervals, each divided into five minor ticks.
            double major = RulerSteps[RulerSteps.Length - 1];
            foreach (var step in RulerSteps)
                if (step * 6 >= waveformEnd - waveformStart) { major = step; break; }
            viewLeft.text = Clock(Math.Max(0, waveformStart));
            viewRight.text = Clock(Math.Min(songLength, waveformEnd));
            int count = 0;
            labelCount = 0;
            int first = (int)Math.Ceiling(Math.Max(0, waveformStart) * 5 / major);
            for (int mark = first; count < ticks.Length; mark++)
            {
                double seconds = mark * major / 5;
                if (seconds > waveformEnd || seconds > songLength) break;
                float x = Position(seconds, waveformStart, waveformEnd);
                bool primary = mark % 5 == 0;
                var tick = ticks[count++];
                float height = primary ? 9 : 4;
                tick.anchoredPosition = new Vector2(x, Timeline.yMax - height / 2);
                tick.sizeDelta = new Vector2(primary ? 2 : 1.5f, height);
                if (!primary || x < Timeline.xMin + 156 || x > Timeline.xMax - 156) continue;
                var label = tickLabels[labelCount++];
                label.rectTransform.anchoredPosition = new Vector2(x, 141);
                label.text = major < 1 ? Clock(seconds) : $"{(int)seconds / 60:00}:{(int)seconds % 60:00}";
            }
            for (int i = count; i < ticks.Length; i++) ticks[i].sizeDelta = Vector2.zero;
            for (int i = labelCount; i < tickLabels.Length; i++) tickLabels[i].enabled = false;
        }

        static void SetMask(RectTransform rect, float left, float right)
        {
            rect.anchoredPosition = new Vector2((left + right) / 2, TimelineY);
            rect.sizeDelta = new Vector2(right - left, TimelineHeight);
        }

        RectTransform Layer(string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(root, false);
            rect.sizeDelta = root.sizeDelta;
            return rect;
        }

        // Text coordinates start at the left edge. All hit areas use the same centred rects as the artwork.
        Text Label(RectTransform parent, string name, float left, float y, float width, float height, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var text = RhythmStage.MakeText(name, parent, new Vector2(left + width / 2, y), size, color);
            text.font = font;
            text.rectTransform.sizeDelta = new Vector2(width, height);
            text.alignment = alignment;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        static Image Fill(RectTransform parent, string name, float x, float y, float width, float height, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            var image = obj.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        Image Tile(RectTransform parent, string name, float x, float y, float width, float height, Color color, float density = 2)
        {
            var tile = Fill(parent, name, x, y, width, height, color);
            tile.sprite = icons[Icon.Rounded];
            tile.type = Image.Type.Sliced;
            tile.pixelsPerUnitMultiplier = density;
            return tile;
        }

        Image Glyph(RectTransform parent, Icon icon, float x, float y, float size, Color color)
        {
            var glyph = Fill(parent, "Icon", x, y, size, size, color);
            glyph.sprite = icons[icon];
            return glyph;
        }

        public void Dispose()
        {
            Object.Destroy(root.gameObject);
            Object.Destroy(ray.gameObject);
            icons.Dispose();
        }
    }
}
