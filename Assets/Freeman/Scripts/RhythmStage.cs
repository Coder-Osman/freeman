using UnityEngine;
using UnityEngine.UI;

namespace Freeman
{
    // Allocated once per scene; note objects are reused for restarts and toggled by the song clock.
    public sealed class RhythmStage
    {
        sealed class View
        {
            public Transform Root, Glyph;
            public LineRenderer Target, Approach, Trail, HoldCursor;
            public Renderer Dot;
            public Color Color;
            public RhythmNoteVisuals.Animation Animation;
        }
        readonly RhythmGame game;
        readonly View[] views;
        readonly Transform[] hands = new Transform[2];
        readonly LineRenderer[] tapPredictionRays = new LineRenderer[2];
        readonly ChartHandPath[] handPaths = new ChartHandPath[2];
        readonly Material handMaterial;
        readonly Text title, score, message, hint;
        readonly int holdCount;
        readonly Transform hudRoot;
        readonly Material tap, flick, holdMaterial;
        readonly float noteRadius;
        readonly Color holdColor = new Color(.78f,.84f,.92f,1);
        readonly MaterialPropertyBlock opacityBlock = new MaterialPropertyBlock();
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        const int GroundCells = 7;
        readonly Transform floor;
        public Transform Root { get; }
        public double RenderSeconds { get; private set; }

        public RhythmStage(RhythmGame owner)
        {
            game = owner;
            noteRadius = RhythmRoom.NoteRadius;
            float radiusScale = RhythmNoteVisuals.RadiusScale(noteRadius);
            Root = new GameObject("Freeman Playfield (Runtime)").transform;
            Root.SetParent(owner.transform, false);
            floor = MakePrimitive("Ground reference grid", PrimitiveType.Plane, game.floorMaterial, Root);
            Recenter();
            tap = RhythmNoteVisuals.TransparentMaterial(game.leftMaterial);
            flick = RhythmNoteVisuals.TransparentMaterial(game.rightMaterial);
            holdMaterial = RhythmNoteVisuals.TransparentMaterial(game.neutralMaterial);
            holdMaterial.SetColor(BaseColor,holdColor);
            handMaterial = new Material(owner.handDotShader);
            for (int index = 0; index < hands.Length; index++)
            {
                handPaths[index] = new ChartHandPath(owner.Map, index == 1, owner.reach, owner.Stride);
                var hand = new GameObject(index == 0 ? "Left hit point" : "Right hit point").transform;
                hand.SetParent(Root, false); hands[index] = hand;
                HandDisc(hand, "Outline", 18, new Color32(0, 0, 0, 153), 0);
                HandDisc(hand, "Fill", 14, index == 0 ? new Color32(136,255,204,255) : new Color32(255,204,136,255), index + 1);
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
                if (note.Hold.Length > 1) holdCount++;
                bool flick = note.Swing.HasValue;
                var material = RhythmNoteVisuals.MaterialFor(note,tap,this.flick);
                var view = new View { Root = new GameObject("Note " + i + (note.RightHand ? " R" : " L")).transform };
                view.Root.SetParent(Root, false);
                view.Glyph = new GameObject(flick ? "Flick silhouette" : "Tap circle").transform;
                view.Glyph.SetParent(view.Root,false);
                view.Target = RhythmNoteVisuals.Shape("Hit target",view.Glyph,material,flick,
                    RhythmNoteVisuals.TargetWidthAt(noteRadius),noteRadius);
                view.Approach = RhythmNoteVisuals.Shape("Shrinking approach",view.Glyph,material,flick,
                    RhythmNoteVisuals.ApproachWidthAt(noteRadius),noteRadius);
                view.Color = material.GetColor(BaseColor);
                if (!flick)
                {
                    // A centre dot, never a directional arrow, identifies tap.
                    var dot = MakePrimitive("Tap centre",PrimitiveType.Sphere,material,view.Glyph);
                    dot.localScale = Vector3.one * (.012f * radiusScale);
                    view.Dot = dot.GetComponent<Renderer>();
                }
                if (note.Hold.Length > 1)
                {
                    // Source render.ts separates the initial flick from a circular hold cursor.
                    view.HoldCursor = RhythmNoteVisuals.Shape("Hold cursor",view.Root,holdMaterial,false,.005f * radiusScale,noteRadius);
                    view.Trail = MakeLine("Hold ribbon",holdMaterial,view.Root,RhythmNoteVisuals.HoldRibbonWidthAt(noteRadius),25);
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
        }

        public void OnJudged(int index, Judgement judgement, double songSeconds)
        {
            views[index].Animation.OnJudged(judgement,songSeconds);
        }

        public void ResetAnimations()
        {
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
            Root.SetPositionAndRotation(pose.position,pose.rotation);
            PlaceGrid(game.transform.position.y, null);
        }

        public void Place(Pose pose, RhythmRoomArea room)
        {
            Root.SetPositionAndRotation(pose.position, pose.rotation);
            PlaceGrid(room.Origin.y + .012f, RhythmRoomArea.Translate(room.Area, -room.ToRoom(pose.position)));
        }

        void PlaceGrid(float height, Rect? clip)
        {
            float side = GroundCells * game.Stride;
            if (side <= .0001f)
            {
                floor.gameObject.SetActive(false);
                return;
            }
            floor.gameObject.SetActive(true);
            var center = Root.TransformPoint(new Vector3(side * .5f, 0, side * .5f));
            center.y = height;
            floor.position = center;
            floor.localScale = new Vector3(side / 10f, 1, side / 10f);
            var grid = new MaterialPropertyBlock();
            grid.SetFloat("_Cells", GroundCells);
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
            for (int index = 0; index < hands.Length; index++)
            {
                var sample = index == 0 ? left : right;
                var velocity = sample.Velocity;
                bool showRay = game.showTapPredictionRay && sample.Tracked && velocity.magnitude >= RhythmJudge.MinimumTapPredictionSpeed &&
                    game.Judge.TapPredictionSeconds > 0;
                tapPredictionRays[index].gameObject.SetActive(showRay);
                if (showRay)
                {
                    tapPredictionRays[index].SetPosition(0, sample.Position);
                    tapPredictionRays[index].SetPosition(1, sample.Position + velocity * game.Judge.TapPredictionSeconds);
                }
                var position = sample.Position;
                bool visible = game.showChartHands ? handPaths[index].TryPosition(beat, 1, out position) : sample.Tracked;
                hands[index].gameObject.SetActive(visible);
                if (visible) hands[index].localPosition = position;
            }
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i]; var note = game.Map.Notes[i]; var state = game.Judge.States[i];
                double until = game.Map.BeatToSeconds(note.Beat) - seconds;
                if (active && state == NoteState.Pending && until <= game.NoteApproachSeconds)
                    view.Animation.BeginApproach(until);
                var frame = RhythmNoteVisuals.Evaluate(until,game.Map.ApproachSeconds,seconds,view.Animation,note.Swing.HasValue,game.NoteApproachSeconds);
                float holdOpacity = RhythmNoteVisuals.HoldOpacity(game.Map.BeatToSeconds(note.EndBeat)-seconds,game.Map.ApproachSeconds);
                bool holdCursor = RhythmNoteVisuals.ShowHoldCursor(note,state) && holdOpacity > 0;
                bool visible = active && (frame.Visible || holdCursor);
                view.Root.gameObject.SetActive(visible);
                if (!visible) continue;
                Color color = frame.White ? Color.white : view.Color;
                SetOpacity(view.Target,color,frame.Alpha);
                SetOpacity(view.Approach,view.Color,frame.Alpha);
                if (view.Dot != null) SetOpacity(view.Dot,color,frame.Alpha);
                view.Glyph.gameObject.SetActive(frame.Visible);
                // Keep the head's anchor fixed. Hold motion must never move its residual.
                Vector3 target = game.Map.WorldPosition(note,note.Beat,game.reach,game.Stride);
                view.Root.localPosition = target;
                view.Glyph.localRotation = RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach);
                view.Glyph.localPosition = RhythmNoteVisuals.ExitOffset(game.Map,note,frame,game.reach);
                view.Approach.enabled = frame.ApproachVisible;
                view.Approach.transform.localScale = Vector3.one * frame.ApproachScale;
                view.Target.widthMultiplier = RhythmNoteVisuals.TargetWidthAt(noteRadius)*frame.WidthScale;
                if (view.Trail != null)
                {
                    view.HoldCursor.enabled = holdCursor;
                    double sampleBeat = RhythmNoteVisuals.VisualSampleBeat(note,state,beat);
                    view.HoldCursor.transform.localPosition = game.Map.WorldPosition(note,sampleBeat,game.reach,game.Stride)-target;
                    // A nondirectional circle faces the viewer; no old flick arrow rotates here.
                    view.HoldCursor.transform.rotation = game.head.rotation;
                    SetOpacity(view.Trail,holdColor,(state == NoteState.Pending ? frame.Alpha*.45f : .75f));
                    SetOpacity(view.HoldCursor,holdColor,holdOpacity);
                    view.Trail.enabled = state == NoteState.Pending || state == NoteState.Holding;
                    double from = state == NoteState.Holding ? System.Math.Min(note.EndBeat, beat) : note.Beat;
                    // Preview only the approach horizon, as in render.ts, not the full hold.
                    double to = System.Math.Min(note.EndBeat,beat + game.NoteApproachSeconds*game.Map.Bpm/60);
                    for (int j = 0; j < 25; j++)
                    {
                        double t = from + System.Math.Max(0,to - from) * j / 24;
                        view.Trail.SetPosition(j, game.Map.WorldPosition(note, t, game.reach, game.Stride) - target);
                    }
                }
            }
            var judge = game.Judge;
            score.text = $"{judge.Score:000000}     /     {judge.Combo:00} COMBO";
            if (game.State == SessionState.Ready)
            {
                message.text = "ENTER / A TO START";
                hint.text = "BLUE = TAP   /   RED = FLICK\nStrike as the outer outline reaches its smallest size.";
            }
            else if (game.State == SessionState.Paused)
            { message.text = "PAUSED"; hint.text = game.UsesRoom ? "X  RESUME     B  LOBBY" : "P / X = RESUME     F5 / B = RESTART"; }
            else if (game.State == SessionState.Finished)
            {
                message.text = "CHART COMPLETE";
                hint.text = $"PERFECT {judge.Perfect}  GOOD {judge.Good}  MISS {judge.Misses}   HOLDS {judge.HoldsCompleted}/{holdCount}\nENTER / A = REPLAY     Original chart: {game.Map.Notes.Length} notes";
            }
            else
            {
                message.text = seconds < game.Map.OffsetSeconds ? $"READY  {System.Math.Max(1, System.Math.Ceiling(game.Map.OffsetSeconds - seconds))}" : game.Feedback;
                hint.text = $"BEAT {System.Math.Max(0, beat):0.0} / {game.Map.EndBeat:0}    L {(game.LeftTracked ? "ON" : "LOST")}  R {(game.RightTracked ? "ON" : "LOST")}\n" +
                    (game.UsesRoom ? "X  PAUSE" : "P / X = PAUSE     F5 / B = RESTART");
            }
        }

        void HandDisc(Transform hand, string name, float radius, Color tint, int order)
        {
            var disc = MakePrimitive(name, PrimitiveType.Quad, handMaterial, hand).GetComponent<Renderer>();
            disc.sortingOrder = order;
            var style = new MaterialPropertyBlock();
            style.SetFloat("_Radius", radius);
            style.SetVector("_Tint", QualitySettings.activeColorSpace == ColorSpace.Linear ? tint.linear : tint);
            disc.SetPropertyBlock(style);
        }

        static Transform MakePrimitive(string name, PrimitiveType type, Material material, Transform parent)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = name; obj.transform.SetParent(parent, false);
            Object.Destroy(obj.GetComponent<Collider>());
            var renderer = obj.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            return obj.transform;
        }

        void SetOpacity(Renderer renderer, Color color, float opacity)
        {
            color.a *= opacity;
            opacityBlock.SetColor(BaseColor,color);
            renderer.SetPropertyBlock(opacityBlock);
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

        public void Dispose()
        {
            Object.Destroy(tap); Object.Destroy(flick);
            Object.Destroy(holdMaterial);
            Object.Destroy(handMaterial);
            if (hudRoot != null) Object.Destroy(hudRoot.gameObject);
            if (Root != null) Object.Destroy(Root.gameObject);
        }
    }
}
