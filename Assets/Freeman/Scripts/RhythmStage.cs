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
        bool ChineseResults => game.AutoPlaying || game.TutorialPlaying;
        readonly PlayfieldWalls walls;
        readonly GameObject resultsPanel;
        readonly Text resultSong, resultScore, resultCombo, resultMeta, resultNotes, resultHoldStatus;
        readonly RankAssets ranks = new RankAssets();
        readonly RankWord resultGrade;
        double resultStart;
        readonly Text[,] resultCells = new Text[3, 4];
        readonly Transform prompts;
        readonly MovementCorridor corridor;
        readonly ChartHandPath[] autoPaths;
        readonly Transform[] autoHands;
        readonly Material handMaterial;
        Vector3 viewingPosition;
        float viewingYaw;
        Quaternion initialRotation;
        readonly Material tap, flick, holdMaterial;
        readonly IceNoteSkin skin;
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
            noteRadius = RhythmRoom.NoteRadius;
            noteHeightOffset = RhythmRoom.NoteHeightOffset;
            float radiusScale = RhythmNoteVisuals.RadiusScale(noteRadius);
            Root = new GameObject("Freeman Playfield (Runtime)").transform;
            Root.SetParent(owner.transform, false);
            floor = MakePrimitive("Ground reference grid", PrimitiveType.Plane, game.floorMaterial, Root);
            walls = new PlayfieldWalls(Root, ranks: ranks);
            // V2 keys are metres already. The room pose keeps zero grid stride.
            if (game.Map.Sphere?.Keys.Count > 1)
                corridor = new MovementCorridor(Root, game.Map, 1, game.reach, game.NoteApproachSeconds);
            else if (!game.Map.AudioEnd.HasValue)
                corridor = new MovementCorridor(Root, game.Map, game.Stride, game.reach, game.NoteApproachSeconds);
            if (game.AutoPlaying)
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
                view.Head = new RhythmNoteVisuals.Head(view.Root, material, flick, noteRadius, skin,
                    game.goldChords && game.Map.IsChordHead(i));
                if (note.Hold.Length > 1)
                {
                    view.GoldHold = view.Head.Gold && game.Map.IsPairedHold(i);
                    // Source render.ts separates the initial flick from a circular hold cursor.
                    view.HoldCursor = RhythmNoteVisuals.Shape("Hold cursor",view.Root,holdMaterial,false,.005f * radiusScale,view.Head.DisplayRadius);
                    view.Trail = MakeLine("Hold ribbon", holdMaterial, view.Root, RhythmNoteVisuals.HoldRibbonWidthAt(noteRadius), 25);
                }
                view.Root.gameObject.SetActive(false);
                views[i] = view;
            }
            var panel = new GameObject("Playback prompts", typeof(RectTransform), typeof(Canvas));
            // Prompts exist only for starting, pausing and resuming. No head-locked display during play.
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

            var mint = new Color(.46f, .95f, .81f);
            var silver = new Color(.75f, .84f, .96f);
            var rule = new Color(.39f, .56f, .73f, .3f);
            Bar("Top edge", 0, 359, 930, 2, mint);
            Bar("Song rule", 0, 225, 930, 2, rule);
            Bar("Stats rule", 0, 16, 930, 2, rule);
            Bar("Controls rule", 0, -282, 930, 2, rule);
            var heading = MakeResultText("Result heading", resultsRect, -140, 307, 640, 38, mint, TextAnchor.MiddleLeft);
            heading.text = "CHART COMPLETE";
            resultMeta = MakeResultText("Run summary", resultsRect, 295, 307, 330, 26, mint, TextAnchor.MiddleRight);
            resultSong = MakeResultText("Song and difficulty", resultsRect, 0, 253, 920, 26, Color.white, TextAnchor.MiddleLeft);
            resultSong.resizeTextForBestFit = true;
            resultSong.resizeTextMinSize = 15;
            resultSong.resizeTextMaxSize = 26;
            resultGrade = new RankWord(ranks, resultsRect, "Final grade", new Vector2(-227, 118), 367, 153);
            MakeResultText("Score label", resultsRect, 199, 201, 390, 22, silver).text = "SCORE";
            resultScore = MakeResultText("Final score", resultsRect, 199, 144, 425, 84, Color.white);
            MakeResultText("Combo label", resultsRect, 84, 84, 220, 20, mint).text = "MAX COMBO";
            MakeResultText("Notes label", resultsRect, 314, 84, 220, 20, silver).text = "NOTES";
            resultCombo = MakeResultText("Max combo", resultsRect, 84, 48, 220, 40, mint);
            resultNotes = MakeResultText("Total notes", resultsRect, 314, 48, 220, 40, Color.white);
            resultScore.horizontalOverflow = resultCombo.horizontalOverflow = HorizontalWrapMode.Overflow;
            MakeResultText("Type heading", resultsRect, -319, -12, 250, 22, new Color(.7f,.78f,.86f), TextAnchor.MiddleLeft).text = ChineseResults ? "音符类型" : "NOTE TYPE";
            MakeResultText("Perfect heading", resultsRect, -90, -12, 210, 22, new Color(.46f,.95f,.81f)).text = ChineseResults ? "完美" : "PERFECT";
            MakeResultText("Good heading", resultsRect, 150, -12, 210, 22, new Color(1,.78f,.38f)).text = ChineseResults ? "良好" : "GOOD";
            MakeResultText("Miss heading", resultsRect, 370, -12, 180, 22, new Color(1,.43f,.47f)).text = ChineseResults ? "漏击" : "MISS";
            string[] rowLabels = { "TAP", "FLICK", "HOLD" };
            Color[] rowColors = { new Color(.45f,.76f,1), new Color(1,.48f,.42f), new Color(.83f,.86f,.92f) };
            for (int row = 0; row < rowLabels.Length; row++)
            {
                float y = -63 - row * 61;
                Bar(rowLabels[row] + " row", 0, y, 930, 53, new Color(.145f, .21f, .30f, .32f));
                Bar(rowLabels[row] + " accent", -463, y, 4, 53, rowColors[row]);
                resultCells[row, 0] = MakeResultText(rowLabels[row] + " label", resultsRect, -319, y, 250, 25, rowColors[row], TextAnchor.MiddleLeft);
                resultCells[row, 0].text = row == 2 ? "HOLD (HEAD)" : rowLabels[row];
                resultCells[row, 1] = MakeResultText(rowLabels[row] + " perfect", resultsRect, -90, y, 210, 25, new Color(.46f,.95f,.81f));
                resultCells[row, 2] = MakeResultText(rowLabels[row] + " good", resultsRect, 150, y, 210, 25, new Color(1,.78f,.38f));
                resultCells[row, 3] = MakeResultText(rowLabels[row] + " miss", resultsRect, 370, y, 180, 25, new Color(1,.43f,.47f));
            }
            resultHoldStatus = MakeResultText("Hold path summary", resultsRect, 0, -248, 900, 23, new Color(.83f,.86f,.92f));
            var resultActions = MakeResultText("Result actions", resultsRect, 0, -320, 900, 22, new Color(.68f,.78f,.88f));
            resultActions.text = game.UsesRoom ? "A AT START MARK: REPLAY     /     B: SONG SELECT" : "ENTER / A: REPLAY";
            // Built-in songs also have CJK titles in the HUD, pause and results views.
            title.font = resultSong.font = resultScore.font = resultCombo.font = resultNotes.font = songFont;
            resultSong.supportRichText = title.supportRichText = false;
            if (ChineseResults || game.Map.AudioEnd.HasValue)
            {
                var font = songFont;
                title.font = resultSong.font = resultActions.font = hint.font = message.font = font;
                resultActions.text = game.AutoPlaying ? "A  再播一次        B  返回选曲" : "A 重试    /    B 返回工坊";
                if (ChineseResults)
                {
                    title.text = (game.TutorialPlaying ? "新手教程   /   " : "自动演奏   /   ") + game.DisplayTitle;
                    foreach (var label in resultsPanel.GetComponentsInChildren<Text>()) label.font = font;
                    heading.text = game.TutorialPlaying ? "新手教程完成" : "自动演奏结束";
                    resultCells[0, 0].text = "点击";
                    resultCells[1, 0].text = "滑击";
                    resultCells[2, 0].text = "长按";
                    if (game.TutorialPlaying) resultActions.text = game.RoomPreview ? "F5  返回大厅" : "B  返回大厅";
                    else if (game.RoomPreview) resultActions.text = "回车  再播一次        F5  返回选曲";
                }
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
            prompts.gameObject.SetActive(true);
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
            viewingPosition = game.head.position;
            viewingYaw = game.head.eulerAngles.y;
            var pose = PlayfieldPose(game.Map, viewingPosition, viewingYaw, -game.countdownSeconds, game.Stride);
            initialRotation = pose.rotation;
            PlacePlayfield(pose, game.AutoPlaying ? viewingPosition.y - 1.65f : game.transform.position.y, null);
        }

        void RenderAutoPlay(double beat, bool active)
        {
            // Apply the inverse of the authored player pose to the whole stage. The
            // headset keeps its own tracked pose and can look around independently.
            var pose = game.Map.TrailAt(beat);
            var rotation = game.FreeView ? initialRotation : Quaternion.Euler(0, viewingYaw - (float)pose.Heading, 0);
            // Translation and heading are independent. Free view moves the chart under
            // the spectator at the initial yaw, leaving all turns to physical head tracking.
            var stagePosition = viewingPosition + Vector3.up * (noteHeightOffset - .05f) - rotation * pose.Position(game.Stride);
            Root.SetPositionAndRotation(stagePosition, rotation);
            for (int i = 0; i < autoHands.Length; i++)
            {
                bool visible = autoPaths[i].TryPosition(beat, 1, out var position);
                autoHands[i].localPosition = position;
                autoHands[i].gameObject.SetActive(active && visible);
            }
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
            corridor?.Place(floorHeight, pose.position.y + (game.Map.Sphere?.Height ?? .05f), clip);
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
            if (game.AutoPlaying) RenderAutoPlay(beat, active);
            corridor?.BeginFrame();
            bool playing = game.State == SessionState.Playing && seconds >= 0;
            var lesson = demo != null ? RhythmTutorial.At(beat) : null;
            if (demo != null)
            {
                demo.Render(lesson, beat, playing, floorY);
                captionGroup.alpha = playing && lesson != null ? CaptionOpacity * lesson.Opacity(beat) : 0;
                if (lesson != null) caption.text = lesson.Caption(beat);
            }
            if (active) ranks.SetTime(seconds);
            walls.Render(game.State, game.Judge, playing && !game.AutomaticHits && game.Feedback != "GET READY"
                ? game.Feedback : "", seconds);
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
                // Keep the head's anchor fixed. Hold motion must never move its residual.
                Vector3 target = game.Map.WorldPosition(note,note.Beat,game.reach,game.Stride);
                view.Root.localPosition = target;
                view.Head.Glyph.localRotation = RhythmNoteVisuals.Rotation(game.Map,note,note.Beat,game.reach);
                view.Head.Glyph.localPosition = RhythmNoteVisuals.ExitOffset(game.Map,note,frame,game.reach);
                corridor?.ProtectHead(target + view.Head.Glyph.localPosition, view.Head.DisplayRadius, note.Swing.HasValue, frame);
                if (view.Trail != null)
                {
                    view.HoldCursor.enabled = holdCursor;
                    double sampleBeat = RhythmNoteVisuals.VisualSampleBeat(note,state,beat);
                    view.HoldCursor.transform.localPosition = game.Map.WorldPosition(note,sampleBeat,game.reach,game.Stride)-target;
                    if (game.AutoPlaying && state == NoteState.Holding)
                        autoHands[note.RightHand ? 1 : 0].localPosition = target + view.HoldCursor.transform.localPosition;
                    // A nondirectional circle faces the viewer; no old flick arrow rotates here.
                    view.HoldCursor.transform.rotation = game.head.rotation;
                    float ribbonAlpha = state == NoteState.Pending ? frame.Alpha * .45f : state == NoteState.Hit ? tailAlpha * .75f : .75f;
                    RhythmNoteVisuals.SetOpacity(view.Trail, view.GoldHold ? IceNoteSkin.GoldRibbon : holdColor,
                        ribbonAlpha, opacityBlock);
                    RhythmNoteVisuals.SetOpacity(view.HoldCursor, view.GoldHold ? IceNoteSkin.GoldCursor : holdColor,
                        holdOpacity, opacityBlock);
                    double from = game.AutomaticHits ? (state == NoteState.Holding ? seconds : path.Start) : game.Judge.HoldFrontier(i);
                    double to = game.Judge.VisibleEnd(i, seconds);
                    view.Trail.enabled = (state == NoteState.Pending || state == NoteState.Holding || tailAlpha > 0) && from < to;
                    if (holdCursor) corridor?.Protect(target + view.HoldCursor.transform.localPosition, view.Head.DisplayRadius * 1.35f);
                    if (view.Trail.enabled)
                    {
                        path.Draw(view.Trail, from, to, target);
                        if (state == NoteState.Holding || frame.Alpha > .01f)
                            corridor?.ProtectRibbon(view.Trail, target, noteRadius);
                    }
                }
            }
            corridor?.Render(seconds, game.State, lesson != null || (unbounded && game.Map.Sphere == null));
            var judge = game.Judge;
            if (game.State == SessionState.Finished)
            {
                prompts.gameObject.SetActive(false);
                resultSong.text = game.UsesRoom ? game.DisplayTitle : $"{game.DisplayTitle}  /  {game.Map.Name}";
                var result = judge.Result;
                resultScore.text = result.PercentText;
                resultCombo.text = judge.MaxCombo.ToString("00");
                resultNotes.text = game.Map.Notes.Length.ToString();
                bool fullCombo = judge.MaxCombo > 0 && judge.MaxCombo == game.Map.Notes.Length && judge.Misses == 0;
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
                resultHoldStatus.text = ChineseResults ? $"长按完成  {judge.HoldsCompleted}     /     中断  {judge.HoldsBroken}"
                    : $"HOLD PATH   COMPLETE  {judge.HoldsCompleted}     /     BROKEN  {judge.HoldsBroken}";
                resultsPanel.SetActive(true);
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
            resultGrade.Show(game.Judge.Result.Grade, elapsed);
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
            skin?.Dispose();
            Object.Destroy(tap); Object.Destroy(flick);
            Object.Destroy(holdMaterial);
            if (handMaterial) Object.Destroy(handMaterial);
            corridor?.Dispose();
            walls.Dispose();
            ranks.Dispose();
            if (prompts != null) Object.Destroy(prompts.gameObject);
            if (resultsPanel != null) Object.Destroy(resultsPanel);
            if (Root != null) Object.Destroy(Root.gameObject);
        }
    }
}
