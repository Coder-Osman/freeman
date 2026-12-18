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
            public Vector3 Target;
            public RhythmNoteVisuals.Head Head;
            public LineRenderer Trail;
            public Renderer HoldCursor;
            public IceHold Prism;
            public bool GoldHold;
            public RhythmNoteVisuals.Animation Animation;
        }
        readonly RhythmGame game;
        readonly View[] views;
        readonly LineRenderer[] tapPredictionRays = new LineRenderer[2];
        readonly Text title, message, hint;
        readonly TutorialDemo demo;
        float floorY;
        readonly Text caption;
        readonly CanvasGroup captionGroup;
        const float CaptionOpacity = .85f;
        readonly PlayfieldWalls walls;
        readonly GameObject resultsPanel;
        readonly Material resultBacking;
        readonly Text resultSong, resultScore, resultCombo, resultMeta, resultNotes, resultHoldStatus;
        readonly RankAssets ranks = new RankAssets();
        readonly RankWord resultGrade;
        ResultGyroscope gyroscope;
        ResultWave lettersWave;
        static readonly Vector3 PanelHome = new Vector3(0, DialogHeightOffset, 1.55f);
        double resultStart;
        readonly Text[,] resultCells = new Text[3, 4];
        readonly Transform prompts;
        readonly MovementGuide movementGuide;
        readonly NoteEdgeGuide edgeGuide;
        readonly ChartHandPath[] autoPaths;
        readonly Transform[] autoHands;
        readonly Transform actor;
        readonly TutorialFigure performer;
        float walked;
        double lastActorBeat = double.NaN;
        readonly Material handMaterial;
        Vector3 viewingPosition;
        float viewingYaw;
        Quaternion initialRotation;
        readonly Material tap, flick, holdMaterial;
        readonly IceNoteSkin skin;
        readonly IceHoldSkin holdSkin;
        internal bool UsesIce => skin != null;
        internal bool IsGold(int index, Judgement judgement) =>
            judgement == Judgement.HoldComplete ? views[index].GoldHold : views[index].Head.Gold;
        internal Material IceParticles => skin?.Shards;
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
            skin = IceNoteSkin.Create(game.useIceNotes);
            if (skin != null) holdSkin = IceHoldSkin.Create();
            noteRadius = RhythmRoom.NoteRadius;
            noteHeightOffset = RhythmRoom.NoteHeightOffset;
            float radiusScale = RhythmNoteVisuals.RadiusScale(noteRadius);
            Root = new GameObject("Freeman Playfield (Runtime)").transform;
            Root.SetParent(owner.transform, false);
            floor = MakePrimitive("Ground reference grid", PrimitiveType.Plane, game.floorMaterial, Root);
            walls = new PlayfieldWalls(Root, ranks: ranks);
            if (!game.ThirdPerson && game.head.TryGetComponent<Camera>(out var camera))
                edgeGuide = new NoteEdgeGuide(camera, NoteEdgeGuide.SavedHalfAngle);
            if (game.Map.Sphere?.Keys.Count > 1 || !game.Map.AudioEnd.HasValue)
                movementGuide = new MovementGuide(Root, game.Map, game.Stride, game.reach, game.NoteApproachSeconds);
            if (game.AutoPlaying && game.AutomaticHits)
            {
                autoPaths = new ChartHandPath[2];
                autoHands = new Transform[2];
                handMaterial = new Material(game.handDotShader);
                for (int i = 0; i < 2; i++)
                {
                    autoPaths[i] = new ChartHandPath(game.Map, i == 1, game.reach, game.Stride);
                    var dot = MakePrimitive(i == 0 ? "Auto left hand" : "Auto right hand", PrimitiveType.Quad, handMaterial, Root);
                    var tint = new MaterialPropertyBlock();
                    tint.SetVector("_Tint", i == 0 ? new Vector4(.25f, 1, .60f, 1) : new Vector4(1, .60f, .25f, 1));
                    dot.GetComponent<Renderer>().SetPropertyBlock(tint);
                    dot.gameObject.SetActive(false);
                    autoHands[i] = dot;
                }
            }
            Recenter();
            tap = RhythmNoteVisuals.TransparentMaterial(game.leftMaterial);
            flick = RhythmNoteVisuals.TransparentMaterial(game.rightMaterial);
            holdMaterial = RhythmNoteVisuals.TransparentMaterial(game.neutralMaterial);
            holdMaterial.SetColor(BaseColor,holdColor);
            if (game.ThirdPerson)
            {
                actor = new GameObject("Auto player").transform;
                actor.SetParent(Root, false);
                performer = new TutorialFigure(actor, holdMaterial, .82f, faceForward: true);
            }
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
                // The stage moves in Auto Play, but each head is fixed in chart space.
                view.Target = game.Map.WorldPosition(note, note.Beat, game.reach, game.Stride);
                view.Root.localPosition = view.Target;
                view.Head = new RhythmNoteVisuals.Head(view.Root, material, flick, noteRadius, skin,
                    game.goldChords && game.Map.IsChordHead(i));
                if (note.Hold.Length > 1)
                {
                    view.GoldHold = view.Head.Gold && game.Map.IsPairedHold(i);
                    if (holdSkin != null)
                    {
                        view.Prism = new IceHold(holdSkin, view.Root, view.Head.DisplayRadius, flick, view.GoldHold);
                        view.HoldCursor = view.Prism.Cursor;
                    }
                    else
                    {
                        view.HoldCursor = RhythmNoteVisuals.Shape("Hold cursor", view.Root, holdMaterial, false,
                            .005f * radiusScale, view.Head.DisplayRadius);
                        view.Trail = MakeLine("Hold ribbon", holdMaterial, view.Root,
                            RhythmNoteVisuals.HoldRibbonWidthAt(noteRadius), 25);
                    }
                }
                view.Root.gameObject.SetActive(false);
                views[i] = view;
            }
            var panel = new GameObject("Playback prompts", typeof(RectTransform), typeof(Canvas));
            // Prompts exist only for starting, pausing and resuming. The edge cue is drawn separately.
            panel.transform.SetParent(owner.head, false);
            prompts = panel.transform;
            panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = panel.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1000, 330);
            rect.localScale = Vector3.one * .002f;
            rect.localPosition = new Vector3(0, DialogHeightOffset, 1.65f);
            title = MakeText("Title", rect, new Vector2(0, 88), 36, new Color(.45f,.85f,1));
            message = MakeText("Feedback", rect, new Vector2(0, -24), 30, new Color(1,.85f,.4f));
            hint = MakeText("Instructions", rect, new Vector2(0, -104), 23, new Color(.7f,.8f,.9f));
            title.text = "FREEMAN / " + game.DisplayTitle;
            var songFont = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            if (game.TutorialPlaying)
            {
                var banner = new GameObject("Tutorial captions", typeof(RectTransform), typeof(Canvas), typeof(Image), typeof(CanvasGroup));
                var strip = banner.GetComponent<RectTransform>();
                demo = new TutorialDemo(game, Root, tap, flick, holdMaterial, strip);
                strip.sizeDelta = new Vector2(338, 160);
                banner.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var tint = banner.GetComponent<Image>();
                // The strip is about half opaque after the caption group fades in.
                tint.color = new Color(.025f, .045f, .075f, .6f);
                tint.raycastTarget = false;
                captionGroup = banner.GetComponent<CanvasGroup>();
                captionGroup.alpha = 0;
                caption = MakeText("Caption", strip, Vector2.zero, 29, Color.white);
                caption.rectTransform.sizeDelta = new Vector2(308, 144);
                caption.font = songFont;
                caption.supportRichText = true;
                var outline = caption.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, .01f, .025f, .95f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }

            resultsPanel = new GameObject("Freeman Results", typeof(RectTransform), typeof(Canvas));
            resultsPanel.transform.SetParent(owner.head, false);
            var resultsCanvas = resultsPanel.GetComponent<Canvas>();
            resultsCanvas.renderMode = RenderMode.WorldSpace;
            resultsCanvas.sortingOrder = 10;
            // A world-space canvas otherwise rasterizes dynamic glyphs at one atlas
            // pixel per panel unit, even on a high-density display.
            resultsCanvas.scaleFactor = 3f;
            var resultsRect = resultsPanel.GetComponent<RectTransform>();
            resultsRect.sizeDelta = new Vector2(1000, 720);
            resultsRect.localScale = Vector3.one * .0014f;
            resultsRect.localPosition = PanelHome;
            var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(resultsRect, false);
            var backgroundRect = background.GetComponent<RectTransform>();
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            var backgroundImage = background.GetComponent<Image>();
            resultBacking = new Material(Resources.Load<Shader>("Freeman/ResultPanel"));
            resultBacking.SetVector("_PanelSize", resultsRect.sizeDelta);
            backgroundImage.material = resultBacking;
            backgroundImage.raycastTarget = false;
            void Bar(string name, float x, float y, float width, float height, Color tint)
            {
                var bar = new GameObject(name, typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(resultsRect, false);
                var barRect = bar.GetComponent<RectTransform>();
                barRect.sizeDelta = new Vector2(width, height);
                barRect.anchoredPosition = new Vector2(x, y);
                var image = bar.GetComponent<Image>();
                image.color = tint;
                image.raycastTarget = false;
            }

            var mint = new Color32(96,255,209,255);
            var silver = new Color32(172,198,227,255);
            var gold = new Color32(255,207,114,255);
            var rose = new Color32(255,121,175,255);
            var rule = new Color32(65,92,124,160);
            const TextAnchor left = TextAnchor.MiddleLeft, right = TextAnchor.MiddleRight;

            Text Label(string name, string value, float x, float y, float w, int size, Color tint,
                       TextAnchor alignment = TextAnchor.MiddleCenter)
            {
                var label = MakeResultText(name, resultsRect, x, y, w, size, tint, alignment);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.text = value;
                return label;
            }

            var kicker = Label("Chart complete", "CHART COMPLETE", -292, 311, 316, 31, mint, left);
            kicker.fontStyle = FontStyle.BoldAndItalic;
            Label("Result heading", game.TutorialPlaying ? "新手教程完成" :
                game.Map.AudioEnd.HasValue ? "试玩完成" : "演奏结算", -77, 310, 140, 17,
                new Color32(222,237,255,255), left);
            Bar("Headline hairline", 130, 310, 374, 1.3f, rule);
            Label("Play mode", game.AutoPlaying ? "自动演奏" : game.TutorialPlaying ? "新手教程" : "自由演奏",
                405, 311, 90, 16, silver, right);
            int[] bars = { 8, 17, 12, 6 };
            for (int i=0;i<bars.Length;i++) Bar("Equalizer",342+i*5,310,3,bars[i],mint);

            var cover = game.music && !game.Map.AudioEnd.HasValue
                ? Resources.Load<Texture2D>("FreemanSongs/" + (game.TutorialPlaying ? "Tutorial" : game.music.name) + "/Cover")
                : null;
            if (cover)
            {
                var art = new GameObject("Song jacket", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                art.transform.SetParent(resultsRect, false);
                art.rectTransform.sizeDelta = new Vector2(63,63);
                art.rectTransform.anchoredPosition = new Vector2(-418,239);
                art.texture = cover;
                art.raycastTarget = false;
            }
            float songX = cover ? -369 : -450;
            resultSong = Label("Song and difficulty", game.Map.Title, songX+268, 254, 536, 28, Color.white, left);
            resultSong.horizontalOverflow = HorizontalWrapMode.Wrap;
            resultSong.resizeTextForBestFit = true;
            resultSong.resizeTextMinSize = 14;
            resultSong.resizeTextMaxSize = 28;
            string display = game.DisplayTitle ?? "";
            int split = display.LastIndexOf('/');
            string difficulty = split<0 ? game.Map.Name : display.Substring(split+1).Trim();
            if (!string.IsNullOrEmpty(game.Map.DifficultyName) && !difficulty.StartsWith(game.Map.DifficultyName))
                difficulty = game.Map.DifficultyName + " " + difficulty;
            int duration = Mathf.CeilToInt((float)((game.Map.AudioEnd ?? game.music.length)-game.Map.AudioStart));
            string scope = game.Map.AudioEnd.HasValue ? "试玩片段" : "完整谱面";
            Label("Chart info", $"{difficulty}   ·   {scope}   ·   {duration/60:00}:{duration%60:00}",
                songX+264, 222, 528, 16, new Color32(155,171,201,255), left).supportRichText = false;
            resultMeta = Label("Run summary", "", 312, 240, 276, 22, gold, right);

            resultGrade = new RankWord(ranks, resultsRect, "Final grade", new Vector2(-241, 83), 346, 146);
            Label("Score label", "S C O R E", 113, 195, 206, 18, silver, left);
            resultScore = Label("Final score", "", 227, 105, 442, 110, new Color32(244,250,255,255), left);
            Label("Combo label", "MAX  COMBO", 102, 26, 184, 17, mint, left);
            Label("Notes label", "NOTES", 310, 26, 184, 17, silver, left);
            resultCombo = Label("Max combo", "", 101, -11, 184, 44, mint, left);
            resultNotes = Label("Total notes", "", 309, -11, 184, 44, Color.white, left);

            Bar("Stats rule", 0,-62,900,1.4f,rule);
            Label("Type heading","判定",-310,-94,220,17,silver,left);
            Label("Perfect heading","PERFECT",-112,-94,210,18,mint);
            Label("Good heading","GOOD",112,-94,210,18,gold);
            Label("Miss heading","MISS",337,-94,205,18,rose);
            string[] rowLabels = { "TAP", "FLICK", "HOLD" };
            Color[] rowColors = { new Color32(116,219,255,255), new Color32(255,144,190,255), new Color32(211,226,238,255) };
            Color[] fills = { new Color32(18,41,65,221), new Color32(31,30,50,221), new Color32(20,32,51,221) };
            for (int row = 0; row < rowLabels.Length; row++)
            {
                float y = -136 - row * 45;
                string name = rowLabels[row];
                Bar(name + " row",0,y,900,40,fills[row]);
                Bar(name + " accent",-448,y,4,40,rowColors[row]);
                resultCells[row,0] = Label(name + " label",name,-310,y,220,18,rowColors[row],left);
                resultCells[row,1] = Label(name + " perfect","",-112,y,210,24,mint);
                resultCells[row,2] = Label(name + " good","",112,y,210,24,gold);
                resultCells[row,3] = Label(name + " miss","",337,y,205,24,rose);
            }
            resultScore.gameObject.AddComponent<ResultDigits>().Score=true;
            resultCombo.gameObject.AddComponent<ResultDigits>();
            resultNotes.gameObject.AddComponent<ResultDigits>();
            for (int row=0;row<3;row++)
                for (int col=1;col<4;col++) resultCells[row,col].gameObject.AddComponent<ResultDigits>();
            Bar("Controls rule",0,-263,900,1.4f,rule);
            resultHoldStatus = Label("Hold path summary","",-221,-307,458,17,silver,left);
            resultHoldStatus.fontStyle = FontStyle.Normal;
            if (game.UsesRoom && !game.TutorialPlaying)
                Label("Result back", (game.RoomPreview ? "F5" : "B") + (game.Map.AudioEnd.HasValue ? "    返回工坊" : "    返回选曲"),
                    175,-307,172,17,silver,right);
            Label("Result actions",ResultActions(),372,-307,158,17,new Color32(4,34,53,255));
            if (!game.TutorialPlaying && !game.AutoPlaying && game.UsesRoom && !game.Map.AudioEnd.HasValue)
                Label("Return to start","回到起点后重试",16,-307,160,15,silver);
            title.font = hint.font = message.font = songFont;
            foreach (var label in resultsPanel.GetComponentsInChildren<Text>()) label.font = songFont;
            resultSong.supportRichText = title.supportRichText = false;
            if (game.TutorialPlaying || game.AutoPlaying)
                title.text = (game.TutorialPlaying ? "新手教程   /   " : "自动演奏   /   ") + game.DisplayTitle;
            resultsPanel.SetActive(false);
        }

        string ResultActions()
        {
            string confirm = game.RoomPreview || !game.UsesRoom ? "回车" : "A";
            if (game.TutorialPlaying) return (game.RoomPreview ? "F5" : "B") + "    返回大厅";
            if (game.AutoPlaying) return $"{confirm}    再播一次";
            if (game.Map.AudioEnd.HasValue) return $"{confirm}    重新试玩";
            return $"{confirm}    再来一次";
        }

        public void OnJudged(int index, Judgement judgement, double songSeconds)
        {
            views[index].Animation.OnJudged(judgement,songSeconds);
        }

        public void ResetAnimations()
        {
            walked = 0;
            lastActorBeat = double.NaN;
            gyroscope?.Hide();
            lettersWave?.Hide();
            resultsPanel.transform.SetLocalPositionAndRotation(PanelHome, Quaternion.identity);
            resultsPanel.SetActive(false);
            prompts.gameObject.SetActive(true);
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i];
                if (view.Prism != null)
                {
                    var note = game.Map.Notes[i];
                    var rotation = RhythmNoteVisuals.Rotation(game.Map, note, note.Beat, game.reach);
                    view.Prism.Prepare(game.Judge.Path(i), rotation * Vector3.forward);
                }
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
            viewingPosition = game.head.position;
            viewingYaw = game.head.eulerAngles.y;
            var pose = PlayfieldPose(game.Map, viewingPosition, viewingYaw, -game.countdownSeconds, game.Stride);
            initialRotation = pose.rotation;
            PlacePlayfield(pose, game.AutoPlaying ? viewingPosition.y - 1.65f : game.transform.position.y, null);
        }

        internal void FollowPlayer(double beat)
        {
            // Apply the inverse of the authored player pose to the whole stage. The
            // headset keeps its own tracked pose and can look around independently.
            var pose = game.Map.TrailAt(beat);
            var rotation = game.AutomaticTurn ? Quaternion.Euler(0, viewingYaw - (float)pose.Heading, 0) : initialRotation;
            // Translation and heading are independent. Free view moves the chart under
            // the spectator at the initial yaw, leaving all turns to physical head tracking.
            var stagePosition = viewingPosition + Vector3.up * (noteHeightOffset - .05f) - rotation * pose.Position(game.Stride);
            Root.SetPositionAndRotation(stagePosition, rotation);
        }

        void RenderAutoHands(double beat, bool active)
        {
            for (int i = 0; i < autoHands.Length; i++)
            {
                bool visible = autoPaths[i].TryPosition(beat, 1, out var position);
                autoHands[i].localPosition = position;
                autoHands[i].gameObject.SetActive(active && visible);
            }
        }

        void RenderPerformer(double beat, bool active)
        {
            var pose = game.Map.TrailAt(beat);
            var center = pose.Position(game.Stride) + Vector3.down * .14f;
            if (beat > lastActorBeat) walked += Vector3.Distance(center, actor.localPosition);
            else if (beat < lastActorBeat) walked = 0;
            lastActorBeat = beat;
            var rotation = Quaternion.Euler(0, (float)pose.Heading, 0);
            actor.SetLocalPositionAndRotation(center, rotation);
            actor.gameObject.SetActive(active);
            if (!active) return;

            Vector3 Hand(int i)
            {
                var target = autoHands[i].localPosition - center;
                if (!autoHands[i].gameObject.activeSelf) return performer.Rest(2 * i - 1);
                // During long rests the hand spline can span several steps.
                // Avoid stretching the arms across the room between strikes.
                target = Vector3.ClampMagnitude(target, game.reach + .23f);
                autoHands[i].localPosition = center + target;
                return Quaternion.Inverse(rotation) * target;
            }

            float distance = RhythmRoomArea.Horizontal(game.head.position - actor.position).magnitude;
            performer.Pose(Vector3.zero, walked, floorY - actor.position.y, Hand(0), Hand(1),
                Mathf.SmoothStep(0, .90f, Mathf.InverseLerp(.18f, .58f, distance)));
        }

        public void Place(Pose pose, RhythmRoomArea room)
        {
            floorY = room.Origin.y;
            unbounded = room.IsUnbounded;
            PlacePlayfield(pose, room.Origin.y + .012f,
                unbounded ? null : RhythmRoomArea.Translate(room.Area, -room.ToRoom(pose.position)));
        }

        void PlacePlayfield(Pose pose, float floorHeight, Rect? clip)
        {
            var offset = game.Map.AudioEnd.HasValue ? Vector3.zero : Vector3.up * noteHeightOffset;
            Root.SetPositionAndRotation(pose.position + offset, pose.rotation);
            // The authored note origin sits 5 cm below the reference eyes, before any player height offset.
            movementGuide?.Place(pose.position.y + (game.Map.Sphere?.Height ?? .05f), clip);
            float side = RhythmRoomArea.GroundCells * game.Stride;
            // In the workshop the chart origin is the floor, not the player's eyes.
            float eyes = game.Map.AudioEnd.HasValue ? game.head.position.y : pose.position.y + .05f;
            walls.Place(clip ?? VirtualWalls(side), floorHeight, eyes, clip.HasValue ? RhythmRoomArea.CornerRadius : 0);
            if (game.TutorialPlaying || side <= .0001f)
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
            if (clip is Rect rect)
            {
                grid.SetVector("_ClipRect", new Vector4(rect.xMin, rect.yMin, rect.xMax, rect.yMax) / side);
                grid.SetFloat("_CornerRadius", RhythmRoomArea.CornerRadius / side);
            }
            floor.GetComponent<Renderer>().SetPropertyBlock(grid);
        }

        Rect VirtualWalls(float side)
        {
            // A visual backdrop only. It never changes room checks or limits free play.
            if (game.Map.AudioEnd.HasValue) return game.Map.WorkshopBounds;
            float span = Mathf.Max(4, side + 2 * Mathf.Max(.85f, game.reach));
            float edge = (side - span) * .5f;
            return new Rect(edge, edge, span, span);
        }

        public void Render(HandSample left, HandSample right, double? songSeconds = null)
        {
            bool active = game.State == SessionState.Playing || game.State == SessionState.Paused;
            double seconds = songSeconds ?? game.SongSeconds;
            double beat = game.Map.SecondsToBeat(seconds);
            RenderSeconds = seconds;
            if (autoHands != null) RenderAutoHands(beat, active);
            bool playing = game.State == SessionState.Playing && seconds >= 0;
            var lesson = demo != null ? RhythmTutorial.At(beat) : null;
            if (demo != null)
            {
                demo.Render(lesson, beat, playing, floorY);
                captionGroup.alpha = playing && lesson != null ? CaptionOpacity * lesson.Opacity(beat) : 0;
                if (lesson != null) caption.text = lesson.Text;
            }
            if (active) ranks.SetTime(seconds);
            walls.Render(game.State, game.Judge, playing && !game.AutomaticHits && game.Feedback != "GET READY"
                ? game.Feedback : "", seconds);
            if (game.State == SessionState.Finished && resultsPanel.activeSelf) return;
            var edges = edgeGuide != null && game.State == SessionState.Playing && lesson == null
                ? edgeGuide.BeginFrame(Root, game.NoteApproachSeconds) : default;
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
                edges.Include(state, until, view.Target);
                if (active && state == NoteState.Pending && until <= game.NoteApproachSeconds)
                    view.Animation.BeginApproach(until);
                var frame = RhythmNoteVisuals.Evaluate(until,game.Map.ApproachSeconds,seconds,view.Animation,note.Swing.HasValue,game.NoteApproachSeconds);
                float holdOpacity = RhythmNoteVisuals.HoldOpacity(game.Map.BeatToSeconds(note.EndBeat)-seconds,game.Map.ApproachSeconds);
                bool manualHold = state == NoteState.Holding && !game.AutomaticHits;
                if (manualHold) holdOpacity = Mathf.Max(holdOpacity, .35f);
                bool holdCursor = RhythmNoteVisuals.ShowHoldCursor(note,state) && holdOpacity > 0;
                var path = game.Judge.Path(i);
                // Credited points remain on the ribbon until the hand crosses them.
                // An untouched tail fades out during the existing catch-up window.
                float tailAlpha = !game.AutomaticHits && state == NoteState.Hit && path?.Flicks is { Cleared: false }
                    ? Mathf.Clamp01((float)(1 - (seconds - path.End) / RhythmJudge.HoldGraceSeconds)) : 0;
                bool visible = active && (frame.Visible || holdCursor || manualHold || tailAlpha > 0);
                view.Root.gameObject.SetActive(visible);
                if (!visible) continue;
                view.Head.Draw(frame, opacityBlock);
                Vector3 target = view.Target;
                view.Head.Glyph.localRotation = RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach);
                view.Head.Glyph.localPosition = RhythmNoteVisuals.ExitOffset(game.Map,note,frame,game.reach);
                if (view.HoldCursor != null)
                {
                    view.HoldCursor.enabled = holdCursor;
                    double sampleBeat = RhythmNoteVisuals.VisualSampleBeat(note,state,beat);
                    view.HoldCursor.transform.localPosition = game.Map.WorldPosition(note,sampleBeat,game.reach,game.Stride)-target;
                    if (autoHands != null && state == NoteState.Holding)
                        autoHands[note.RightHand ? 1 : 0].localPosition = target + view.HoldCursor.transform.localPosition;
                    // A nondirectional circle faces the viewer; no old flick arrow rotates here.
                    view.HoldCursor.transform.rotation = game.head.rotation;
                    double from = game.AutomaticHits ? (state == NoteState.Holding ? seconds : path.Start) : game.Judge.HoldFrontier(i);
                    double to = game.Judge.VisibleEnd(i, seconds);
                    bool draw = (state == NoteState.Pending || state == NoteState.Holding || tailAlpha > 0) && from < to;
                    if (view.Prism != null)
                    {
                        // Manual play keeps the unstruck tail through the catch-up window.
                        float fade = Mathf.Clamp01((float)((path.End - seconds) / (.14 * game.NoteApproachSeconds)));
                        float opacity = state == NoteState.Pending ? frame.Alpha : state == NoteState.Hit ? tailAlpha :
                            manualHold ? Mathf.Max(.35f, fade) : fade;
                        float contact = holdOpacity * Mathf.Clamp01((float)(seconds - view.Animation.HeadSeconds) / .032f);
                        view.Prism.Draw(from, to, (float)(seconds - path.Start), (float)game.NoteApproachSeconds,
                            draw ? opacity : 0, contact, opacityBlock);
                    }
                    else
                    {
                        float ribbonAlpha = state == NoteState.Pending ? frame.Alpha * .45f : state == NoteState.Hit ? tailAlpha * .75f : .75f;
                        RhythmNoteVisuals.SetOpacity(view.Trail, view.GoldHold ? IceNoteSkin.GoldRibbon : holdColor,
                            ribbonAlpha, opacityBlock);
                        RhythmNoteVisuals.SetOpacity(view.HoldCursor, view.GoldHold ? IceNoteSkin.GoldCursor : holdColor,
                            holdOpacity, opacityBlock);
                        view.Trail.enabled = draw;
                        if (draw) path.Draw(view.Trail, from, to, target);
                    }
                }
            }
            edgeGuide?.Draw(edges.Sides);
            if (actor) RenderPerformer(beat, active);
            movementGuide?.Render(seconds, game.State, lesson != null || (unbounded && game.Map.Sphere == null));
            var judge = game.Judge;
            if (game.State == SessionState.Finished)
            {
                prompts.gameObject.SetActive(false);
                var result = judge.Result;
                resultScore.text = result.PercentText;
                resultCombo.text = judge.MaxCombo.ToString("00");
                resultNotes.text = game.Map.Notes.Length.ToString();
                bool fullCombo = judge.MaxCombo > 0 && judge.MaxCombo == game.Map.Notes.Length && judge.Misses == 0;
                resultMeta.color = result.IsPerfect ? new Color(1, .81f, .31f)
                    : fullCombo ? new Color(.46f, .95f, .81f) : new Color(1, .65f, .67f);
                resultMeta.text = result.IsPerfect ? "ALL PERFECT" : fullCombo ? "FULL COMBO"
                    : result.Hundredths < 0 ? "" : "−" + ChartScore.FormatPercent(10000 - result.Hundredths);
                resultCells[0, 1].text = judge.TapPerfect.ToString();
                resultCells[0, 2].text = judge.TapGood.ToString();
                resultCells[0, 3].text = judge.TapMiss.ToString();
                resultCells[1, 1].text = judge.FlickPerfect.ToString();
                resultCells[1, 2].text = judge.FlickGood == 0 ? "—" : judge.FlickGood.ToString();
                resultCells[1, 3].text = judge.FlickMiss.ToString();
                resultCells[2, 1].text = judge.HoldPerfect.ToString();
                resultCells[2, 2].text = judge.HoldGood == 0 ? "—" : judge.HoldGood.ToString();
                resultCells[2, 3].text = judge.HoldMiss.ToString();
                resultHoldStatus.text = $"长按完成   {judge.HoldsCompleted}       中断   {judge.HoldsBroken}";
                resultsPanel.SetActive(true);
                resultsPanel.transform.Find("Final grade").gameObject.SetActive(!result.IsPerfect);
                if (result.IsPerfect && gyroscope == null)
                    gyroscope = new ResultGyroscope(resultsPanel.transform);
                if (result.Grade=="SSS" && lettersWave==null)
                    lettersWave = new ResultWave(resultsPanel.transform);
                resultStart = Time.unscaledTimeAsDouble;
                AnimateResults(resultStart);
                return;
            }
            // Manual and workshop pauses share the room panel, including tracking warnings.
            bool roomPause = game.State == SessionState.Paused && game.UsesRoom && !game.AutoPlaying;
            bool showPrompt = !playing && !roomPause;
            if (prompts.gameObject.activeSelf != showPrompt) prompts.gameObject.SetActive(showPrompt);
            if (!showPrompt) return;
            if (game.AutoPlaying)
            {
                bool paused = game.State == SessionState.Paused;
                message.text = paused ? "自动演奏已暂停" : System.Math.Ceiling(-seconds).ToString();
                hint.text = paused ? (game.RoomPreview ? "P  继续        F5  返回选曲" : "X  继续        B  返回选曲") : "";
                return;
            }
            if (game.State == SessionState.Ready)
            {
                message.text = "ENTER / A TO START";
                hint.text = "";
            }
            else if (game.State == SessionState.Paused)
            {
                message.text = "PAUSED";
                hint.text = "P / X = RESUME     F5 / B = RESTART";
            }
            else
            {
                message.text = System.Math.Ceiling(-seconds).ToString();
                hint.text = "";
            }
        }

        internal void AnimateResults(double now)
        {
            if (!resultsPanel.activeSelf) return;
            float elapsed = Mathf.Max(0, (float)(now - resultStart));
            ranks.SetTime(elapsed);
            var result=game.Judge.Result;
            if (result.IsPerfect || result.Grade=="SSS")
            {
                // Move the world-space canvas itself, never the headset or the camera.
                var motion=ResultWave.Recoil(elapsed,result.IsPerfect);
                var panel=resultsPanel.transform;
                var offset=new Vector3(motion.x,motion.y,0)*panel.localScale.x;
                panel.SetLocalPositionAndRotation(PanelHome+offset,Quaternion.AngleAxis(motion.z,Vector3.forward));
            }
            if (result.IsPerfect) gyroscope.Show(elapsed);
            else resultGrade.Show(result.Grade, elapsed);
            if (result.Grade=="SSS") lettersWave.Show(elapsed);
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

        internal static LineRenderer MakeLine(string name, Material material, Transform parent, float width, int count)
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
            foreach (var view in views) view.Prism?.Dispose();
            holdSkin?.Dispose();
            gyroscope?.Dispose();
            lettersWave?.Dispose();
            skin?.Dispose();
            Object.Destroy(tap); Object.Destroy(flick);
            Object.Destroy(holdMaterial);
            if (handMaterial) Object.Destroy(handMaterial);
            edgeGuide?.Dispose();
            movementGuide?.Dispose();
            walls.Dispose();
            ranks.Dispose();
            Object.Destroy(resultBacking);
            if (prompts != null) Object.Destroy(prompts.gameObject);
            if (resultsPanel != null) Object.Destroy(resultsPanel);
            if (Root != null) Object.Destroy(Root.gameObject);
        }
    }
}
