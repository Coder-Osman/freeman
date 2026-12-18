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
        readonly RankWord[] grades = new RankWord[Count];
        readonly bool lobby;
        readonly Text[] primary = new Text[Count], secondary = new Text[Count], feedback = new Text[Count];
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        int lastHundredths = int.MinValue, lastCombo = -1;
        string lastFeedback, penalty;
        double penaltyUntil;
        int lastMisses;
        RhythmJudge lastJudge;

        public PlayfieldWalls(Transform parent, bool lobby = false, RankAssets ranks = null)
        {
            this.lobby = lobby;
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
                board.sizeDelta = lobby ? new Vector2(640, 210) : new Vector2(1000, 300);
                var canvas = board.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = -1;
                if (lobby)
                {
                    primary[i] = Label("Title", 0, 4, 51, ice);
                    secondary[i] = Label("Controls", 0, -106, 24, ice);
                    continue;
                }
                grades[i] = new RankWord(ranks, board, "Grade", new Vector2(-323, 14), 227, 144);
                Label("Score label", -6, 63, 30, new Color(.74f, .87f, 1)).text = "得 分";
                Label("Combo label", 339, 63, 30, mint).text = "连 击";
                primary[i] = Label("Score", -6, -14, 88, ice);
                secondary[i] = Label("Combo", 339, -14, 112, mint);
                feedback[i] = Label("Judgement", 0, -115, 35, ice);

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

        public void SetLobbyChapter(string chapter)
        {
            Set(primary, chapter ?? "选择章节");
            Set(secondary, "B  设置      X  重新标定");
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
                float size = Mathf.Min(Mathf.Max(depth * .00051f, .00145f), Mathf.Max(.1f, width - 2 * radius) / (lobby ? 690 : 1000));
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

        public void Render(SessionState state, RhythmJudge judge, string judgement, double seconds)
        {
            bool visible = state == SessionState.Playing || state == SessionState.Paused;
            if (visible != root.gameObject.activeSelf) root.gameObject.SetActive(visible);
            if (!visible) return;
            var result = judge.LiveResult;
            if (judge != lastJudge)
            {
                lastJudge = judge;
                lastHundredths = 10000;
                lastMisses = 0;
                penalty = null;
                lastCombo = -1;
            }
            if (lastCombo < 0 || lastHundredths != result.Hundredths)
            {
                int delta = lastHundredths - result.Hundredths;
                if (delta > 0 && result.Hundredths >= 0)
                {
                    string label = judge.Misses > lastMisses ? (judgement == "HOLD BREAK" ? judgement : "MISS") : "GOOD";
                    penalty = label + "   −" + ChartScore.FormatPercent(delta);
                    penaltyUntil = seconds + .67;
                }
                lastMisses = judge.Misses;
                lastHundredths = result.Hundredths;
                foreach (var word in grades) word.Show(result.LiveGrade);
                Set(primary, result.PercentText);
            }
            if (lastCombo != judge.Combo)
            {
                lastCombo = judge.Combo;
                string digits = lastCombo.ToString("00");
                foreach (var combo in secondary)
                {
                    combo.fontSize = Mathf.Min(112, 391 / digits.Length);
                    combo.text = digits;
                }
            }
            if (penalty != null && seconds < penaltyUntil && state == SessionState.Playing) judgement = penalty;
            if (lastFeedback != judgement)
            {
                lastFeedback = judgement;
                var color = judgement.StartsWith("GOOD", System.StringComparison.Ordinal) ? new Color(1, .81f, .43f)
                    : judgement.StartsWith("MISS", System.StringComparison.Ordinal) || judgement.StartsWith("HOLD BREAK", System.StringComparison.Ordinal)
                        ? new Color(1, .43f, .53f) : new Color(.45f, 1, .84f);
                foreach (var label in feedback) label.color = color;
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
