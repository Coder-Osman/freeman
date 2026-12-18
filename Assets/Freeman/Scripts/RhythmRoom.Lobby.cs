using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed partial class RhythmRoom
    {
        GameObject lobby;
        PlayfieldWalls lobbyWalls;
        LobbyExit exit;
        LineRenderer pointer;
        Transform targetDot;

        internal bool InLobby => locked && !atHome && !WorkshopActive &&
            !TutorialActive && game.State == SessionState.Ready;

        sealed class LobbyExit : RoomCard
        {
            public RectTransform Rect => root;

            // Local -Z points into the hall. The frame projects from the wall towards the player.
            public const float HalfWidth = .52f, FrameDepth = .6f;
            const float Approach = 2.6f, RearmMargin = .12f;
            const float HingeX = 450, RailDepth = 56; // millimetres
            const float PassageHalfWidth = (HingeX - RailDepth) * .001f;
            readonly CanvasGroup destination;
            readonly Text destinationLabel;
            readonly Image destinationIcon;
            readonly Transform left, right;
            bool armed;
            float openAmount;

            public LobbyExit(RectTransform canvas, Font font, Material material) : base(canvas, font)
            {
                // Millimetres in the wall canvas.
                const float depth = FrameDepth * 1000, width = HalfWidth * 2000;
                var enamel = new Color(.025f, .20f, .20f);
                var trim = new Color(.06f, .34f, .31f);
                var green = new Color(.015f, .52f, .32f);
                var shade = new Color(.018f, .085f, .108f);
                var block = new MaterialPropertyBlock();
                void Solid(string name, float x, float y, float z, float w, float h, float d, Color tint, Transform parent = null)
                {
                    var part = RhythmStage.MakePrimitive(name, PrimitiveType.Cube, material, parent ? parent : canvas);
                    part.localPosition = new Vector3(x, y, z);
                    part.localScale = new Vector3(w, h, d);
                    RhythmNoteVisuals.SetOpacity(part.GetComponent<Renderer>(), tint, 1, block);
                }
                Solid("Recess", 0, -84, 10, width, 1952, 12, shade);
                Solid("Lintel", 0, 978, -depth / 2, width, 160, depth, shade);
                Solid("Left jamb", -494, -81, -depth / 2, 52, 1958, depth, enamel);
                Solid("Right jamb", 494, -81, -depth / 2, 52, 1958, depth, enamel);
                Solid("Sill", 0, -1052, -depth / 2, 936, 16, depth, shade);
                Solid("Threshold", 0, -1050, -depth + 13, 960, 20, 26, Mint);
                foreach (int side in new[] { -1, 1 })
                {
                    Solid("Face trim", side * 494, -81, -depth + 10, 54, 1958, 22, trim);
                    Solid("Jamb light", side * 477, -71, -depth - 2, 14, 1938, 4, Mint);
                    Solid("Rear trim", side * 464, -71, -8, 12, 1938, 16, trim);
                }

                Transform Leaf(string name, int side)
                {
                    // Pivot on the jamb. Both panels swing into the recess, away from the player.
                    var leaf = new GameObject(name).transform;
                    leaf.SetParent(canvas, false);
                    leaf.localPosition = new Vector3(side * HingeX, 0, -depth + 60);
                    const float span = HingeX - 2;
                    float center = -side * span / 2;
                    Solid("Panel", center, -72, 0, span, 1928, 26, enamel, leaf);
                    Solid("Window frame", center, 420, -16, 304, 506, 8, trim, leaf);
                    Solid("Window", center, 420, -22, 280, 482, 6, shade, leaf);
                    Solid("Leading edge", -side * (span - 10), -72, -18, 10, 1928, 10, Mint, leaf);
                    Solid("Push rail", center, -102, -RailDepth + 22, 336, 42, 44, Ink, leaf);
                    Solid("Kick plate", center, -916, -16, 382, 152, 8, trim, leaf);
                    return leaf;
                }
                left = Leaf("Left leaf", -1);
                right = Leaf("Right leaf", 1);

                Tile("Edge", 0, 978, width, 162, Mint);
                Tile("Sign", 0, 978, width - 20, 144, green);
                Label("Title", "安全出口", -206, 980, 540, 94, Color.white, true).fontStyle = FontStyle.Bold;
                // Running figure in an open doorway, drawn with the same crisp UI strokes as the sign.
                void Stroke(float x1, float y1, float x2, float y2, float width)
                {
                    var d = new Vector2(x2 - x1, y2 - y1);
                    var line = Tile("Exit symbol", -288 + (x1 + x2) / 2, 978 + (y1 + y2) / 2,
                        d.magnitude + width / 2, width, Color.white);
                    line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                }
                Stroke(-58,-52,-58,53,9); Stroke(-58,53,9,53,9); Stroke(9,53,9,35,9);
                Disc("Head", -270, 1011, 22, Color.white);
                Stroke(5,16,-12,-12,18); Stroke(2,15,-21,17,10); Stroke(-21,17,-36,3,10);
                Stroke(4,13,22,-2,10); Stroke(22,-2,44,7,10);
                Stroke(-10,-10,17,-19,13); Stroke(17,-19,32,-48,13);
                Stroke(-11,-10,-22,-37,13); Stroke(-22,-37,-45,-47,13);
                // Keep the whole sign on the front fascia. The destination is revealed behind the leaves.
                foreach (Transform part in canvas)
                    if (part is RectTransform) part.localPosition += Vector3.back * (depth + 2);

                destinationIcon = Tile("Home", 0, 420, 164, 164, Mint);
                destinationIcon.type = Image.Type.Simple;
                destination = destinationIcon.gameObject.AddComponent<CanvasGroup>();
                destination.alpha = 0;
                destinationLabel = Label("Destination", "", -310, -142, 620, 70, Ink, true);
                destinationLabel.rectTransform.SetParent(destinationIcon.transform, false);
            }

            public void SetDestination(bool toChapters)
            {
                destinationIcon.sprite = icons[toChapters ? WorkshopIcon.Library : WorkshopIcon.Home];
                destinationLabel.text = toChapters ? "返回章节选择" : "返回主菜单";
            }

            Vector2 Distances(Vector3 head)
            {
                var delta = head - root.position;
                return new Vector2(Mathf.Abs(Vector3.Dot(delta, root.right)), -Vector3.Dot(delta, root.forward));
            }

            static bool InsideFrame(Vector2 d, float margin = 0) =>
                d.y >= 0 && d.y <= FrameDepth + margin && d.x <= PassageHalfWidth + margin;

            public void Reset(Vector3 head)
            {
                // Keep the doorway open around a returning player, but require a fresh entry to exit.
                armed = !InsideFrame(Distances(head));
                ApproachDoor(head);
            }

            public bool ApproachDoor(Vector3 head)
            {
                var d = Distances(head);
                if (!InsideFrame(d, RearmMargin)) armed = true;
                float depth = Mathf.InverseLerp(Approach, FrameDepth, d.y);
                float lateral = Mathf.InverseLerp(HalfWidth + .7f, PassageHalfWidth, d.x);
                Open(d.y < 0 ? 0 : Mathf.SmoothStep(0, 1, depth * lateral));
                return armed && InsideFrame(d);
            }

            void Open(float amount)
            {
                if (openAmount == amount) return;
                openAmount = amount;
                left.localRotation = Quaternion.Euler(0, -90 * amount, 0);
                right.localRotation = Quaternion.Euler(0, 90 * amount, 0);
                // A hinged door clears the centre more slowly than it turns.
                destination.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .82f, amount));
            }
        }

        void BuildLobby()
        {
            lobby = new GameObject("Selection hall");
            lobby.transform.SetParent(presentation.transform, false);
            lobby.transform.SetPositionAndRotation(area.Origin, area.Rotation);
            lobbyWalls = new PlayfieldWalls(lobby.transform, lobby: true);
            lobbyWalls.Place(area.Area, area.Origin.y, area.Origin.y + eyeHeight, RhythmRoomArea.CornerRadius);
            exit = new LobbyExit(Canvas("Return to menu", lobby.transform, 1040, 2140), title.font, game.neutralMaterial);
            exit.Rect.localScale = Vector3.one * .001f;

            pointer = MakeLine("Lobby ray", lobby.transform, .003f, Accent);
            pointer.positionCount = 2;
            pointer.loop = false;
            pointer.enabled = false;
            targetDot = RhythmStage.MakePrimitive("Lobby cursor", PrimitiveType.Sphere, game.neutralMaterial, lobby.transform);
            targetDot.localScale = Vector3.one * .014f;
            targetDot.gameObject.SetActive(false);
            RhythmNoteVisuals.SetOpacity(pointer, Accent, .94f, new MaterialPropertyBlock());
            RhythmNoteVisuals.SetOpacity(targetDot.GetComponent<Renderer>(), Color.white, 1, new MaterialPropertyBlock());
            BuildBoards();
            tutorialPoster = new TutorialPoster(Canvas("Tutorial poster", lobby.transform, 680, 430), title.font);
        }

        void PlaceExit()
        {
            // The entire swing fits within the frame. Reserve its footprint away from song circles and posters.
            float best = -1;
            Vector2 wall = default;
            Quaternion facing = default;
            for (int side = 0; side < 4; side++)
            {
                var rotation = Quaternion.Euler(0, side * 90, 0);
                float width = side % 2 == 0 ? area.Area.width : area.Area.height;
                float depth = side % 2 == 0 ? area.Area.height : area.Area.width;
                var normal = RhythmRoomArea.Horizontal(rotation * Vector3.forward);
                var tangent = RhythmRoomArea.Horizontal(rotation * Vector3.right);
                float travel = Mathf.Max(0, width * .5f - RhythmRoomArea.CornerRadius - LobbyExit.HalfWidth);
                for (int slot = -3; slot <= 3; slot++)
                {
                    var point = area.Area.center + normal * (depth * .5f - .025f) + tangent * (travel * slot / 3);
                    float Clearance(Vector2 position)
                    {
                        var delta = point - position;
                        float x = Mathf.Max(0, Mathf.Abs(Vector2.Dot(delta, tangent)) - LobbyExit.HalfWidth);
                        float z = Vector2.Dot(delta, normal);
                        z -= Mathf.Clamp(z, 0, LobbyExit.FrameDepth);
                        return Mathf.Sqrt(x * x + z * z);
                    }
                    float clearance = float.PositiveInfinity;
                    foreach (var song in songs)
                    {
                        clearance = Mathf.Min(clearance, Clearance(song.Anchor) - song.Beacon.RingRadius);
                        clearance = Mathf.Min(clearance, Clearance(area.ToRoom(song.Landing)) - RhythmRoomArea.PosterHalfWidth);
                    }
                    foreach (var chapter in chapters)
                    {
                        clearance = Mathf.Min(clearance, Clearance(chapter.Anchor) - RhythmRoomArea.StartRadius);
                        clearance = Mathf.Min(clearance, Clearance(area.ToRoom(chapter.Rect.position)) - ChapterCard.HalfWidth);
                    }
                    // Prefer a side wall so the landing covers do not mask the exit sign.
                    float score = Mathf.Min(clearance, 1.25f) - .015f * Mathf.Abs(slot);
                    if (side % 2 == 0) score -= .12f;
                    if (score <= best) continue;
                    best = score;
                    wall = point;
                    facing = rotation;
                }
            }
            exit.Rect.SetPositionAndRotation(area.ToWorld(wall, 1.06f), area.Rotation * facing);
            exit.Reset(game.head.position);
            var towardExit = RhythmRoomArea.Horizontal(facing * Vector3.forward);
            float halfDepth = Vector2.Dot(area.Area.size * .5f, new Vector2(Mathf.Abs(towardExit.x), Mathf.Abs(towardExit.y)));
            var tutorialWall = area.Area.center - towardExit * (halfDepth - .08f);
            tutorialPoster.Rect.SetPositionAndRotation(area.ToWorld(tutorialWall, Mathf.Max(.85f, eyeHeight - .13f)),
                area.Rotation * facing * Quaternion.Euler(0, 180, 0));
        }

        static bool Project(RectTransform rect, Ray ray, out Vector2 local, out float d)
        {
            local = default;
            d = 0;
            if (!rect || !rect.gameObject.activeInHierarchy || Vector3.Dot(rect.forward, ray.direction) <= .001f ||
                !new Plane(rect.forward, rect.position).Raycast(ray, out d)) return false;
            local = rect.InverseTransformPoint(ray.GetPoint(d));
            return rect.rect.Contains(local);
        }

        bool CheckWallCard(RectTransform card, MenuRay left, MenuRay right, out bool hit)
        {
            var first = right.Pressed ? right : left;
            var second = right.Pressed ? left : right;
            hit = Point(first, out var pressed) || Point(second, out pressed);
            return hit && pressed;

            bool Point(MenuRay hand, out bool clicked)
            {
                clicked = hand.Pressed;
                if (!Project(card, hand.Ray, out _, out float d)) return false;
                // Foreground controls take priority over wall cards.
                if (Project(settingsBoard.Rect, hand.Ray, out _, out var front) && front < d ||
                    Project(rankBoard.Rect, hand.Ray, out _, out front) && front < d) return false;
                foreach (var song in songs)
                    if (Project(song.Poster, hand.Ray, out _, out front) && front < d) return false;
                foreach (var chapter in chapters)
                    if (Project(chapter.Rect, hand.Ray, out _, out front) && front < d ||
                        Project(chapter.TrackList.Rect, hand.Ray, out _, out front) && front < d) return false;
                ShowRay(hand.Ray, d);
                return true;
            }
        }

        void ShowRay(Ray ray, float distance)
        {
            pointer.enabled = true;
            pointer.SetPosition(0, ray.origin);
            var point = ray.GetPoint(Mathf.Max(0, distance - .012f));
            pointer.SetPosition(1, point);
            targetDot.position = point;
            targetDot.gameObject.SetActive(true);
        }

        void RemoveLobby()
        {
            if (!lobby) return;
            lobby.SetActive(false);
            foreach (var chapter in chapters)
            {
                chapter.Beacon.Dispose();
                chapter.TrackList.Dispose();
                chapter.Dispose();
            }
            chapters = null;
            selectedChapter = null;
            launching = false;
            lobbyWalls.Dispose();
            exit.Dispose();
            tutorialPoster.Dispose();
            tutorialPoster = null;
            settingsBoard.Dispose();
            rankBoard.Dispose();
            Object.Destroy(lobby);
            lobby = null;
        }
    }
}
