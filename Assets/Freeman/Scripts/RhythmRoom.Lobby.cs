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
        Vector2 exitPoint;
        bool exitArmed;

        internal bool InLobby => locked && !atHome && !WorkshopActive && !AutoPlayActive && game.State == SessionState.Ready;

        sealed class LobbyExit : RoomCard
        {
            public RectTransform Rect => root;
            readonly Image rim;
            public LobbyExit(RectTransform canvas, Font font, Material material) : base(canvas, font)
            {
                // Millimetres in the wall canvas. The entire doorway accepts the ray.
                var enamel = new Color(.027f, .15f, .16f);
                var green = new Color(.015f, .52f, .32f);
                var block = new MaterialPropertyBlock();
                void Solid(string name, float x, float y, float z, float width, float height, float depth, Color tint)
                {
                    var part = RhythmStage.MakePrimitive(name, PrimitiveType.Cube, material, canvas);
                    part.localPosition = new Vector3(x, y, z);
                    part.localScale = new Vector3(width, height, depth);
                    RhythmNoteVisuals.SetOpacity(part.GetComponent<Renderer>(), tint, 1, block);
                }
                Solid("Left jamb", -494, -84, -32, 52, 1952, 64, Mint);
                Solid("Right jamb", 494, -84, -32, 52, 1952, 64, Mint);
                Solid("Lintel", 0, 904, -32, 1040, 40, 64, Mint);
                Solid("Threshold", 0, -1050, -52, 944, 20, 104, Mint);
                Solid("Door", 0, -78, 7, 936, 1912, 12, enamel);
                Solid("Push rail", 0, -102, -34, 728, 62, 76, Ink);
                foreach (int sign in new[] { -1, 1 })
                    Solid("Rail mount", sign * 378, -102, -40, 66, 118, 80, green);
                rim = Tile("Edge", 0, 992, 1040, 162, Mint);
                Tile("Sign", 0, 992, 1020, 144, green);
                Label("Title", "安全出口", -206, 994, 540, 94, Color.white, true).fontStyle = FontStyle.Bold;
                // Running figure in an open doorway, drawn with the same crisp UI strokes as the sign.
                void Stroke(float x1, float y1, float x2, float y2, float width)
                {
                    var d = new Vector2(x2 - x1, y2 - y1);
                    var line = Tile("Exit symbol", -288 + (x1 + x2) / 2, 992 + (y1 + y2) / 2,
                        d.magnitude + width / 2, width, Color.white);
                    line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                }
                Stroke(-58,-52,-58,53,9); Stroke(-58,53,9,53,9); Stroke(9,53,9,35,9);
                Disc("Head", -270, 1025, 22, Color.white);
                Stroke(5,16,-12,-12,18); Stroke(2,15,-21,17,10); Stroke(-21,17,-36,3,10);
                Stroke(4,13,22,-2,10); Stroke(22,-2,44,7,10);
                Stroke(-10,-10,17,-19,13); Stroke(17,-19,32,-48,13);
                Stroke(-11,-10,-22,-37,13); Stroke(-22,-37,-45,-47,13);
                Tile("Return plate", 0, 390, 754, 272, new Color(.02f, .09f, .11f));
                Label("Destination", "返回主菜单", -360, 442, 720, 74, Ink, true);
                Label("Hint", "走入门前光圈  /  射线按扳机", -364, 326, 728, 44, Mint, true);
                Tile("Kick plate", 0, -920, 880, 172, new Color(.08f, .27f, .27f));
            }
            public void Hover(bool active) => rim.color = active ? Color.white : Mint;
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
            var pad = MakeLine("Return zone", lobby.transform, .025f, Accent);
            pad.sharedMaterial = game.neutralMaterial;
            pad.useWorldSpace = false;
            pad.positionCount = 64;
            RhythmNoteVisuals.SetOpacity(pad, Accent, 1, new MaterialPropertyBlock());
            for (int j = 0; j < pad.positionCount; j++)
                pad.SetPosition(j, Quaternion.Euler(0, 360f * j / pad.positionCount, 0) * Vector3.forward * ExitRadius);
            exitPad = pad.transform;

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
        }

        Transform exitPad;
        const float ExitRadius = .31f;

        void PlaceExit()
        {
            // Reserve a pad inside the boundary, away from the three standing circles.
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
                for (int slot = -3; slot <= 3; slot++)
                {
                    var point = area.Area.center + normal * (depth * .5f - .025f) +
                        tangent * ((width * .5f - RhythmRoomArea.CornerRadius - .56f) * slot / 3);
                    var pad = point - normal * .66f;
                    float clearance = float.PositiveInfinity;
                    foreach (var song in songs)
                        clearance = Mathf.Min(clearance, Vector2.Distance(pad, song.Anchor));
                    float score = Mathf.Min(clearance, 2f) - .015f * Mathf.Abs(slot);
                    if (score <= best) continue;
                    best = score;
                    wall = point;
                    facing = rotation;
                    exitPoint = pad;
                }
            }
            exit.Rect.SetPositionAndRotation(area.ToWorld(wall, 1.06f), area.Rotation * facing);
            exitPad.position = area.ToWorld(exitPoint, .018f);
            exitArmed = Vector2.Distance(area.ToRoom(game.head.position), exitPoint) > ExitRadius;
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

        bool CheckExit(MenuRay left, MenuRay right)
        {
            pointer.enabled = false;
            targetDot.gameObject.SetActive(false);
            float distance = Vector2.Distance(area.ToRoom(game.head.position), exitPoint);
            if (distance > ExitRadius) exitArmed = true;
            if (exitArmed && distance <= ExitRadius && centeredSong == null && !editing) return true;
            if (distance <= ExitRadius) exitArmed = false;
            var first = right.Pressed ? right : left;
            var second = right.Pressed ? left : right;
            bool hit = Point(first, out var pressed) || Point(second, out pressed);
            exit.Hover(hit);
            return hit && pressed;

            bool Point(MenuRay hand, out bool clicked)
            {
                clicked = hand.Pressed;
                if (!Project(exit.Rect, hand.Ray, out _, out float d)) return false;
                // A ray over a foreground button cannot activate the exit through it.
                if (Project(settingsBoard.Rect, hand.Ray, out _, out var front) && front < d ||
                    Project(rankBoard.Rect, hand.Ray, out _, out front) && front < d) return false;
                foreach (var song in songs)
                    if (Project(song.Poster, hand.Ray, out _, out front) && front < d) return false;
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
            lobbyWalls.Dispose();
            exit.Dispose();
            settingsBoard.Dispose();
            rankBoard.Dispose();
            Object.Destroy(lobby);
            lobby = null;
        }
    }
}
