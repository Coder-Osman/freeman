using UnityEngine;
using UnityEngine.UI;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Freeman.Tests")]

namespace Freeman
{
    // Allocated once per scene; note objects are reused for restarts and toggled by the song clock.
    public sealed class RhythmStage
    {
        internal const float DialogHeightOffset = -.18f;

        sealed class View
        {
            public Transform Root;
            public RhythmNoteVisuals.Head Head;
            public LineRenderer Trail, HoldCursor;
            public RhythmNoteVisuals.Animation Animation;
        }
        readonly RhythmGame game;
        readonly View[] views;
        readonly LineRenderer[] tapPredictionRays = new LineRenderer[2];
        readonly Text title, score, message, hint;
        readonly GameObject resultsPanel;
        readonly Text resultSong, resultScore, resultMeta, resultHoldStatus;
        readonly Text[,] resultCells = new Text[3, 4];
        readonly Transform hudRoot;
        readonly MovementCorridor corridor;
        readonly Material tap, flick, holdMaterial;
        readonly float noteRadius, noteHeightOffset;
        readonly Color holdColor = new Color(.78f,.84f,.92f,1);
        readonly MaterialPropertyBlock opacityBlock = new MaterialPropertyBlock();
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly Transform floor;
        bool unbounded;
        public Transform Root { get; }
        public double RenderSeconds { get; private set; }
        public RhythmStage(RhythmGame owner)
        {
            game = owner;
            noteRadius = RhythmRoom.NoteRadius;
            noteHeightOffset = RhythmRoom.NoteHeightOffset;
            float radiusScale = RhythmNoteVisuals.RadiusScale(noteRadius);
            Root = new GameObject("Freeman Playfield (Runtime)").transform;
            Root.SetParent(owner.transform, false);
            floor = MakePrimitive("Ground reference grid", PrimitiveType.Plane, game.floorMaterial, Root);
            // Workshop charts store note positions directly and have no authored walking trail.
            if (!game.Map.AudioEnd.HasValue)
                corridor = new MovementCorridor(Root, game.Map, game.Stride, game.reach, game.NoteApproachSeconds);
            Recenter();
            tap = RhythmNoteVisuals.TransparentMaterial(game.leftMaterial);
            flick = RhythmNoteVisuals.TransparentMaterial(game.rightMaterial);
            holdMaterial = RhythmNoteVisuals.TransparentMaterial(game.neutralMaterial);
            holdMaterial.SetColor(BaseColor,holdColor);
            for (int index = 0; index < tapPredictionRays.Length; index++)
            {
                var rayColor = index == 0 ? new Color32(136,255,204,220) : new Color32(255,204,136,220);
                var ray = MakeLine(index == 0 ? "Left Tap prediction ray" : "Right Tap prediction ray",
                    game.neutralMaterial, Root, .008f, 2);
                ray.startColor = ray.endColor = rayColor;
                ray.gameObject.SetActive(false);
                tapPredictionRays[index] = ray;
            }
            views = new View[game.Map.Notes.Length];
            for (int i = 0; i < views.Length; i++)
            {
                var note = game.Map.Notes[i];
                bool flick = note.Swing.HasValue;
                var material = RhythmNoteVisuals.MaterialFor(note,tap,this.flick);
                var view = new View { Root = new GameObject("Note " + i + (note.RightHand ? " R" : " L")).transform };
                view.Root.SetParent(Root, false);
                view.Head = new RhythmNoteVisuals.Head(view.Root, material, flick, noteRadius);
                if (note.Hold.Length > 1)
                {
                    // Source render.ts separates the initial flick from a circular hold cursor.
                    view.HoldCursor = RhythmNoteVisuals.Shape("Hold cursor",view.Root,holdMaterial,false,.005f * radiusScale,noteRadius);
                    view.Trail = MakeLine("Hold ribbon", holdMaterial, view.Root, RhythmNoteVisuals.HoldRibbonWidthAt(noteRadius), 25);
                }
                view.Root.gameObject.SetActive(false);
                views[i] = view;
            }
            var panel = new GameObject("Freeman HUD", typeof(RectTransform), typeof(Canvas));
            // Keep status legible while the player physically walks and turns in the world.
            panel.transform.SetParent(owner.head, false);
            hudRoot = panel.transform;
            panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = panel.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1000, 330);
            rect.localScale = Vector3.one * .002f;
            rect.localPosition = new Vector3(0, .8f, 1.65f);
            title = MakeText("Title", rect, new Vector2(0, 110), 36, new Color(.45f,.85f,1));
            score = MakeText("Score", rect, new Vector2(0, 42), 38, Color.white);
            message = MakeText("Feedback", rect, new Vector2(0, -24), 30, new Color(1,.85f,.4f));
            hint = MakeText("Instructions", rect, new Vector2(0, -104), 23, new Color(.7f,.8f,.9f));
            title.text = "FREEMAN / " + game.DisplayTitle;

            resultsPanel = new GameObject("Freeman Results", typeof(RectTransform), typeof(Canvas));
            resultsPanel.transform.SetParent(owner.head, false);
            var resultsCanvas = resultsPanel.GetComponent<Canvas>();
            resultsCanvas.renderMode = RenderMode.WorldSpace;
            resultsCanvas.sortingOrder = 10;
            var resultsRect = resultsPanel.GetComponent<RectTransform>();
            resultsRect.sizeDelta = new Vector2(1000, 720);
            resultsRect.localScale = Vector3.one * .0014f;
            resultsRect.localPosition = new Vector3(0, DialogHeightOffset, 1.55f);
            var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(resultsRect, false);
            var backgroundRect = background.GetComponent<RectTransform>();
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            var backgroundImage = background.GetComponent<Image>();
            backgroundImage.color = new Color(.025f, .045f, .075f, .94f);
            backgroundImage.raycastTarget = false;
            MakeResultText("Result heading", resultsRect, 0, 296, 900, 44, new Color(.46f,.95f,.81f)).text = "CHART COMPLETE";
            resultSong = MakeResultText("Song and difficulty", resultsRect, 0, 240, 900, 26, Color.white);
            resultScore = MakeResultText("Final score", resultsRect, 0, 170, 900, 50, Color.white);
            resultMeta = MakeResultText("Run summary", resultsRect, 0, 112, 900, 24, new Color(.75f,.82f,.9f));
            MakeResultText("Type heading", resultsRect, -335, 32, 250, 22, new Color(.7f,.78f,.86f), TextAnchor.MiddleLeft).text = "NOTE TYPE";
            MakeResultText("Perfect heading", resultsRect, -90, 32, 210, 22, new Color(.46f,.95f,.81f)).text = "PERFECT";
            MakeResultText("Good heading", resultsRect, 150, 32, 210, 22, new Color(1,.78f,.38f)).text = "GOOD";
            MakeResultText("Miss heading", resultsRect, 370, 32, 180, 22, new Color(1,.43f,.47f)).text = "MISS";
            string[] rowLabels = { "TAP", "FLICK", "HOLD" };
            Color[] rowColors = { new Color(.45f,.76f,1), new Color(1,.48f,.42f), new Color(.83f,.86f,.92f) };
            for (int row = 0; row < rowLabels.Length; row++)
            {
                float y = -42 - row * 68;
                var strip = new GameObject(rowLabels[row] + " row", typeof(RectTransform), typeof(Image));
                strip.transform.SetParent(resultsRect, false);
                var stripRect = strip.GetComponent<RectTransform>();
                stripRect.sizeDelta = new Vector2(930, 58);
                stripRect.anchoredPosition = new Vector2(0, y);
                var stripImage = strip.GetComponent<Image>();
                stripImage.color = new Color(rowColors[row].r, rowColors[row].g, rowColors[row].b, .11f);
                stripImage.raycastTarget = false;
                resultCells[row, 0] = MakeResultText(rowLabels[row] + " label", resultsRect, -335, y, 250, 25, rowColors[row], TextAnchor.MiddleLeft);
                resultCells[row, 0].text = row == 2 ? "HOLD (HEAD)" : rowLabels[row];
                resultCells[row, 1] = MakeResultText(rowLabels[row] + " perfect", resultsRect, -90, y, 210, 25, new Color(.46f,.95f,.81f));
                resultCells[row, 2] = MakeResultText(rowLabels[row] + " good", resultsRect, 150, y, 210, 25, new Color(1,.78f,.38f));
                resultCells[row, 3] = MakeResultText(rowLabels[row] + " miss", resultsRect, 370, y, 180, 25, new Color(1,.43f,.47f));
            }
            resultHoldStatus = MakeResultText("Hold path summary", resultsRect, 0, -258, 900, 23, new Color(.83f,.86f,.92f));
            var resultActions = MakeResultText("Result actions", resultsRect, 0, -320, 900, 22, new Color(.68f,.78f,.88f));
            resultActions.text = game.UsesRoom ? "A AT START MARK: REPLAY     /     B: SONG SELECT" : "ENTER / A: REPLAY";
            if (game.Map.AudioEnd.HasValue)
            {
                var font = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
                title.font = resultSong.font = resultActions.font = hint.font = message.font = font;
                resultActions.text = "A 重试    /    B 返回工坊";
            }
            resultsPanel.SetActive(false);
        }

        public void OnJudged(int index, Judgement judgement, double songSeconds)
        {
            views[index].Animation.OnJudged(judgement,songSeconds);
        }

        public void ResetAnimations()
        {
            resultsPanel.SetActive(false);
            hudRoot.gameObject.SetActive(true);
            foreach (var view in views)
            {
                view.Animation = default;
                view.Root.gameObject.SetActive(false);
            }
        }

        public static Pose PlayfieldPose(Beatmap map, Vector3 headPosition, float headYaw, double startSeconds, float reach)
        {
            double beat = map.SecondsToBeat(startSeconds);
            var rotation = Quaternion.Euler(0, headYaw - (float)map.TrailAt(beat).Heading, 0);
            return new Pose(headPosition + Vector3.down * .05f - rotation * map.TrailPosition(beat, reach), rotation);
        }

        public void Recenter()
        {
            // Transform the authored origin/heading once; retain original chart coordinates.
            var pose = PlayfieldPose(game.Map,game.head.position,game.head.eulerAngles.y,-game.countdownSeconds,game.reach);
            PlacePlayfield(pose, game.transform.position.y, null);
        }

        public void Place(Pose pose, RhythmRoomArea room)
        {
            unbounded = room.IsUnbounded;
            PlacePlayfield(pose, room.Origin.y + .012f,
                unbounded ? null : RhythmRoomArea.Translate(room.Area, -room.ToRoom(pose.position)));
        }

        void PlacePlayfield(Pose pose, float floorHeight, Rect? clip)
        {
            var offset = game.Map.AudioEnd.HasValue ? Vector3.zero : Vector3.up * noteHeightOffset;
            Root.SetPositionAndRotation(pose.position + offset, pose.rotation);
            corridor?.Place(floorHeight, clip);
            float side = RhythmRoomArea.GroundCells * game.Stride;
            if (side <= .0001f)
            {
                floor.gameObject.SetActive(false);
                return;
            }
            floor.gameObject.SetActive(true);
            var center = Root.TransformPoint(new Vector3(side * .5f, 0, side * .5f));
            center.y = floorHeight;
            floor.position = center;
            floor.localScale = new Vector3(side / 10f, 1, side / 10f);
            var grid = new MaterialPropertyBlock();
            grid.SetFloat("_Cells", RhythmRoomArea.GroundCells);
            grid.SetFloat("_Spacing", game.Stride);
            if (clip is Rect rect) grid.SetVector("_ClipRect", new Vector4(rect.xMin, rect.yMin, rect.xMax, rect.yMax) / side);
            floor.GetComponent<Renderer>().SetPropertyBlock(grid);
        }

        public void Render(HandSample left, HandSample right, double? songSeconds = null)
        {
            bool active = game.State == SessionState.Playing || game.State == SessionState.Paused;
            double seconds = songSeconds ?? game.SongSeconds;
            double beat = game.Map.SecondsToBeat(seconds);
            RenderSeconds = seconds;
            corridor?.Render(seconds, game.State, unbounded);
            if (game.State == SessionState.Finished && resultsPanel.activeSelf) return;
            for (int index = 0; index < tapPredictionRays.Length; index++)
            {
                var sample = index == 0 ? left : right;
                var velocity = sample.Velocity;
                bool showRay = game.State != SessionState.Finished && game.showTapPredictionRay && sample.Tracked && velocity.magnitude >= RhythmJudge.MinimumTapPredictionSpeed &&
                    game.Judge.TapPredictionSeconds > 0;
                tapPredictionRays[index].gameObject.SetActive(showRay);
                if (showRay)
                {
                    tapPredictionRays[index].SetPosition(0, sample.Position);
                    tapPredictionRays[index].SetPosition(1, sample.Position + velocity * game.Judge.TapPredictionSeconds);
                }
            }
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i]; var note = game.Map.Notes[i]; var state = game.Judge.States[i];
                double until = game.Map.BeatToSeconds(note.Beat) - seconds;
                if (active && state == NoteState.Pending && until <= game.NoteApproachSeconds)
                    view.Animation.BeginApproach(until);
                var frame = RhythmNoteVisuals.Evaluate(until,game.Map.ApproachSeconds,seconds,view.Animation,note.Swing.HasValue,game.NoteApproachSeconds);
                float holdOpacity = RhythmNoteVisuals.HoldOpacity(game.Map.BeatToSeconds(note.EndBeat)-seconds,game.Map.ApproachSeconds);
                bool manualHold = state == NoteState.Holding && !game.RecordingAutoplay;
                if (manualHold) holdOpacity = Mathf.Max(holdOpacity, .35f);
                bool holdCursor = RhythmNoteVisuals.ShowHoldCursor(note,state) && holdOpacity > 0;
                bool visible = active && (frame.Visible || holdCursor || manualHold);
                view.Root.gameObject.SetActive(visible);
                if (!visible) continue;
                view.Head.Draw(frame, opacityBlock);
                // Keep the head's anchor fixed. Hold motion must never move its residual.
                Vector3 target = game.Map.WorldPosition(note,note.Beat,game.reach,game.Stride);
                view.Root.localPosition = target;
                view.Head.Glyph.localRotation = RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach);
                view.Head.Glyph.localPosition = RhythmNoteVisuals.ExitOffset(game.Map,note,frame,game.reach);
                if (view.Trail != null)
                {
                    view.HoldCursor.enabled = holdCursor;
                    double sampleBeat = RhythmNoteVisuals.VisualSampleBeat(note,state,beat);
                    view.HoldCursor.transform.localPosition = game.Map.WorldPosition(note,sampleBeat,game.reach,game.Stride)-target;
                    // A nondirectional circle faces the viewer; no old flick arrow rotates here.
                    view.HoldCursor.transform.rotation = game.head.rotation;
                    RhythmNoteVisuals.SetOpacity(view.Trail,holdColor,(state == NoteState.Pending ? frame.Alpha*.45f : .75f),opacityBlock);
                    RhythmNoteVisuals.SetOpacity(view.HoldCursor,holdColor,holdOpacity,opacityBlock);
                    var path = game.Judge.Path(i);
                    double from = game.RecordingAutoplay ? (state == NoteState.Holding ? seconds : path.Start) : game.Judge.HoldFrontier(i);
                    double to = game.Judge.VisibleEnd(i, seconds);
                    view.Trail.enabled = (state == NoteState.Pending || state == NoteState.Holding) && from < to;
                    if (view.Trail.enabled) path.Draw(view.Trail, from, to, target);
                }
            }
            var judge = game.Judge;
            if (game.State == SessionState.Finished)
            {
                hudRoot.gameObject.SetActive(false);
                resultSong.text = game.UsesRoom ? game.DisplayTitle : $"{game.DisplayTitle}  /  {game.Map.Name}";
                resultScore.text = $"{judge.Score:000000}";
                resultMeta.text = $"MAX COMBO  {judge.MaxCombo}     /     NOTES  {game.Map.Notes.Length}";
                resultCells[0, 1].text = judge.TapPerfect.ToString();
                resultCells[0, 2].text = judge.TapGood.ToString();
                resultCells[0, 3].text = judge.TapMiss.ToString();
                resultCells[1, 1].text = judge.FlickPerfect.ToString();
                resultCells[1, 2].text = judge.FlickGood.ToString();
                resultCells[1, 3].text = judge.FlickMiss.ToString();
                resultCells[2, 1].text = judge.HoldPerfect.ToString();
                resultCells[2, 2].text = judge.HoldGood.ToString();
                resultCells[2, 3].text = judge.HoldMiss.ToString();
                resultHoldStatus.text = $"HOLD PATH   COMPLETE  {judge.HoldsCompleted}     /     BROKEN  {judge.HoldsBroken}";
                resultsPanel.SetActive(true);
                return;
            }
            score.text = $"{judge.Score:000000}     /     {judge.Combo:00} COMBO";
            if (game.State == SessionState.Ready)
            {
                message.text = "ENTER / A TO START";
                hint.text = "BLUE = TAP   /   RED = FLICK\nStrike as the outer outline reaches its smallest size.";
            }
            else if (game.State == SessionState.Paused)
            {
                // Workshop pause instructions are already shown in the room panel.
                message.text = game.Map.AudioEnd.HasValue ? "" : "PAUSED";
                hint.text = game.Map.AudioEnd.HasValue ? "" :
                    game.UsesRoom ? "X  RESUME     B  LOBBY" : "P / X = RESUME     F5 / B = RESTART";
            }
            else
            {
                message.text = seconds < game.Map.OffsetSeconds ? $"READY  {System.Math.Max(1, System.Math.Ceiling(game.Map.OffsetSeconds - seconds))}" : game.Feedback;
                hint.text = $"BEAT {System.Math.Max(0, beat):0.0} / {game.Map.EndBeat:0}    L {(game.LeftTracked ? "ON" : "LOST")}  R {(game.RightTracked ? "ON" : "LOST")}\n" +
                    (game.UsesRoom ? "X  PAUSE" : "P / X = PAUSE     F5 / B = RESTART");
            }
        }

        internal static Transform MakePrimitive(string name, PrimitiveType type, Material material, Transform parent)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = name; obj.transform.SetParent(parent, false);
            var collider = obj.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = obj.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            return obj.transform;
        }

        static LineRenderer MakeLine(string name, Material material, Transform parent, float width, int count)
        {
            var obj = new GameObject(name); obj.transform.SetParent(parent, false);
            var line = obj.AddComponent<LineRenderer>(); line.sharedMaterial = material;
            line.useWorldSpace = false; line.widthMultiplier = width; line.positionCount = count;
            line.numCapVertices = 3; line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        internal static Text MakeText(string name, RectTransform parent, Vector2 position, int size, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(1000, 80); rect.anchoredPosition = position;
            var text = obj.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size; text.color = color; text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow; text.raycastTarget = false;
            return text;
        }

        static Text MakeResultText(string name, RectTransform parent, float x, float y, float width, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var text = MakeText(name, parent, new Vector2(x, y), size, color);
            text.rectTransform.sizeDelta = new Vector2(width, 54);
            text.alignment = alignment;
            text.fontStyle = FontStyle.Bold;
            return text;
        }

        public void Dispose()
        {
            Object.Destroy(tap); Object.Destroy(flick);
            Object.Destroy(holdMaterial);
            corridor?.Dispose();
            if (hudRoot != null) Object.Destroy(hudRoot.gameObject);
            if (resultsPanel != null) Object.Destroy(resultsPanel);
            if (Root != null) Object.Destroy(Root.gameObject);
        }
    }
}
