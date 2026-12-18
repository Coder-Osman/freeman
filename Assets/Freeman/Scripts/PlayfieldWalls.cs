using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Freeman
{
    // All transforms are in chart space. The room is stationary in manual play
    // and shares the stage's inverse walking pose when spectating.
    internal sealed class PlayfieldWalls
    {
        const int Count = 4;
        readonly Transform root;
        readonly Material material;
        readonly Transform[] walls = new Transform[Count];
        readonly Transform[] grids = new Transform[Count];
        readonly Mesh[] curved = new Mesh[Count];
        readonly Renderer[] renderers = new Renderer[Count];
        readonly RectTransform[] boards = new RectTransform[Count];
        readonly Text[] scores = new Text[Count], combos = new Text[Count], feedback = new Text[Count];
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        int lastScore = -1, lastCombo = -1;
        string lastFeedback;

        public PlayfieldWalls(Transform parent, bool lobby = false)
        {
            root = new GameObject(lobby ? "Lobby walls" : "Playfield walls").transform;
            root.SetParent(parent, false);
            material = new Material(Resources.Load<Shader>("Freeman/WallGrid"));
            material.SetFloat("_Lobby", lobby ? 1 : 0);
            var font = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            var mint = new Color(.38f, 1, .83f);
            var ice = new Color(.91f, .96f, 1);
            for (int i = 0; i < Count; i++)
            {
                var wall = walls[i] = new GameObject("Wall " + i).transform;
                wall.SetParent(root, false);
                // Unity quads and world-space UI are read from their -Z side.
                wall.localRotation = Quaternion.Euler(0, 90 * i, 0);
                grids[i] = RhythmStage.MakePrimitive("Grid", PrimitiveType.Quad, material, wall);
                renderers[i] = grids[i].GetComponent<Renderer>();
                renderers[i].sortingOrder = -2;
                var board = boards[i] = new GameObject(lobby ? "Selection guide" : "Scoreboard", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
                board.SetParent(wall, false);
                board.sizeDelta = new Vector2(640, 210);
                var canvas = board.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = -1;
                if (lobby)
                {
                    Label("Title", 0, 4, 51, ice).text = "选曲大厅";
                    Label("Controls", 0, -106, 24, ice).text = "B  设置      X  重新标定      Y  主菜单";
                    continue;
                }
                Label("Score label", -112, 56, 34, new Color(.61f, .81f, .96f)).text = "得 分";
                Label("Combo label", 180, 62, 38, mint).text = "连 击";
                scores[i] = Label("Score", -112, -16, 79, ice);
                combos[i] = Label("Combo", 180, -16, 112, mint);
                feedback[i] = Label("Judgement", 0, -106, 32, new Color(1, .84f, .46f));

                Text Label(string name, int x, int y, int size, Color color)
                {
                    var label = RhythmStage.MakeText(name, board, new Vector2(x, y), size, color);
                    label.font = font;
                    label.fontStyle = FontStyle.Bold;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow;
                    return label;
                }
            }
        }

        public void Place(Rect area, float floorY, float eyeY, float radius)
        {
            root.localPosition = new Vector3(area.center.x, floorY - root.parent.position.y, area.center.y);
            float eye = eyeY - floorY;
            float span = Mathf.Min(area.width, area.height);
            float cell = Mathf.Clamp(span / 9, .4f, 1.2f);
            for (int i = 0; i < Count; i++)
            {
                float width = i % 2 == 0 ? area.width : area.height;
                float depth = i % 2 == 0 ? area.height : area.width;
                float size = Mathf.Min(Mathf.Max(depth * .00051f, .00145f), (width - 2 * radius) / 690);
                float level = eye + Mathf.Clamp(depth * .20f, .43f, 3f);
                float height = level + Mathf.Max(.72f, size * 220);
                if (radius > 0)
                {
                    float longest = Mathf.Max(area.width, area.height);
                    height = eye + Mathf.Clamp(longest * .20f, .43f, 3f) + Mathf.Max(.72f, longest * .00051f * 220);
                    Curve(i, width, radius);
                }
                walls[i].localPosition = walls[i].localRotation * Vector3.forward * (depth * .5f);
                grids[i].localPosition = Vector3.up * (height * .5f);
                grids[i].localScale = new Vector3(width, height, 1);
                boards[i].localPosition = new Vector3(0, level, -.012f);
                boards[i].localScale = Vector3.one * size;
                properties.SetVector("_Wall", new Vector4(width, height, cell, level));
                properties.SetFloat("_Unit", size);
                renderers[i].SetPropertyBlock(properties);
            }
        }

        // Keep the straight centre section planar for the score. Each end
        // contributes 45 degrees to the bend shared with the adjacent wall.
        void Curve(int index, float width, float radius)
        {
            const int n = RhythmRoomArea.SideSamples;
            if (!curved[index])
            {
                curved[index] = new Mesh { name = "Rounded grid" };
                grids[index].GetComponent<MeshFilter>().sharedMesh = curved[index];
            }
            var vertices = new Vector3[n * 2];
            var indices = new int[(n - 1) * 6];
            for (int i = 0; i < n; i++)
            {
                var p = RhythmRoomArea.WallPoint(width, radius, i);
                p.x /= width;
                int v = 2 * i;
                vertices[v] = p - Vector3.up * .5f;
                vertices[v + 1] = p + Vector3.up * .5f;
                if (i == 0) continue;
                int k = (i - 1) * 6;
                indices[k] = v - 2; indices[k + 1] = v - 1; indices[k + 2] = v;
                indices[k + 3] = v; indices[k + 4] = v - 1; indices[k + 5] = v + 1;
            }
            curved[index].vertices = vertices;
            curved[index].triangles = indices;
        }

        public void Render(SessionState state, RhythmJudge judge, string judgement, bool showScores = true)
        {
            bool visible = state == SessionState.Playing || state == SessionState.Paused;
            if (visible != root.gameObject.activeSelf) root.gameObject.SetActive(visible);
            if (!visible) return;
            // Tutorial captions can cross any of the four boards as the player turns.
            // Keep the grid visible while the instructor has the floor.
            if (boards[0].gameObject.activeSelf != showScores)
                foreach (var board in boards) board.gameObject.SetActive(showScores);
            if (!showScores) return;
            if (lastScore != judge.Score)
            {
                lastScore = judge.Score;
                Set(scores, lastScore.ToString("000000"));
            }
            if (lastCombo != judge.Combo)
            {
                lastCombo = judge.Combo;
                string digits = lastCombo.ToString("00");
                foreach (var combo in combos)
                {
                    combo.fontSize = Mathf.Min(112, 410 / digits.Length);
                    combo.text = digits;
                }
            }
            if (lastFeedback != judgement)
            {
                lastFeedback = judgement;
                Set(feedback, judgement);
            }
        }

        static void Set(Text[] labels, string value)
        {
            foreach (var label in labels) label.text = value;
        }

        public void Dispose()
        {
            foreach (var mesh in curved) if (mesh) Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
