using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Freeman.Tests
{
    public class RankWordTests
    {
        static readonly string[] Grades = { "D", "C", "B", "A", "AA", "AAA", "S", "SS", "SSS", "牛" };

        [Test]
        public void OnlyTheTopFourRanksEnterAndAllEndInTheWallPose()
        {
            var movements = new HashSet<RankPose>();
            foreach (var grade in Grades)
            {
                bool enters = grade == "S" || grade == "SS" || grade == "SSS" || grade == "牛";
                if (enters) Assert.IsTrue(movements.Add(RankPose.At(grade, 0, .2f)), grade);
                for (int i = 0; i < grade.Length; i++)
                {
                    var start = RankPose.At(grade, i, 0);
                    var end = RankPose.At(grade, i, 1.63f);
                    if (!enters) Assert.IsFalse(RankImpact.At(grade, i, .23f).Active);
                    Assert.IsFalse(RankImpact.At(grade, i, 1.63f).Active);
                    if (enters) Assert.Zero(start.Opacity);
                    else Assert.AreEqual(end, start, grade);
                    Assert.AreEqual(Vector3.zero, end.Rotation);
                    Assert.AreEqual(1, end.Scale);
                    Assert.AreEqual(1, end.Opacity);
                    Assert.AreEqual(1, end.Casting);
                }
            }
            Assert.Less(RankPose.At("SS", 1, .1f).Rotation.y, 0);
            Assert.Greater(RankPose.At("SS", 0, .1f).Rotation.y, 0);
            Assert.Less(RankPose.At("SSS", 0, .47f).Rotation.y, RankPose.At("SSS", 2, .47f).Rotation.y);
        }

        [TestCase("S", 0, .48f)]
        [TestCase("SS", 0, .64f)]
        [TestCase("SS", 1, .92f)]
        [TestCase("SSS", 0, .64f)]
        [TestCase("SSS", 1, .92f)]
        [TestCase("SSS", 2, 1.20f)]
        [TestCase("牛", 0, .70f)]
        public void LandingLocksTheGlyphWhileLightFades(string grade, int i, float contact)
        {
            float duration = grade.Length > 1 ? .24f : .155f;
            var pull = RankImpact.At(grade, i, contact - duration - .025f);
            Assert.Greater(pull.Approach, RankImpact.At(grade, i, contact - .36f).Approach);
            Assert.AreEqual(.875f, RankImpact.At(grade, i, contact - duration * .5f).Approach, .00001f);
            var falling = RankImpact.At(grade, i, contact - .1f);
            Assert.Greater(falling.Approach, .65f);
            Assert.Zero(falling.Flash);
            var land = RankImpact.At(grade, i, contact);
            Assert.AreEqual(0, land.Age, .00001f);
            Assert.AreEqual(0, land.Approach, .00001f);
            Assert.Greater(land.Shadow, falling.Shadow);
            Assert.Greater(RankImpact.At(grade, i, contact + .032f).Flash, .6f);
            for (int ms = 1; ms <= 450; ms += 5)
            {
                var frame = RankImpact.At(grade, i, contact + ms * .001f);
                Assert.Zero(frame.Approach);
                if (ms >= 120) Assert.Zero(frame.Flash);
            }
            var end = RankImpact.At(grade, i, contact + .45f);
            Assert.Zero(end.Approach);
            Assert.Zero(end.Shadow);
            Assert.IsFalse(end.Active);
        }

        [TestCase("SS")]
        [TestCase("SSS")]
        public void EachDescentStartsAfterThePreviousImpact(string grade)
        {
            for (int i = 1; i < grade.Length; i++)
            {
                float start = .40f + .28f * i;
                Assert.Zero(RankPose.At(grade, i, .28f * i).Opacity);
                Assert.Zero(RankImpact.At(grade, i - 1, start).Approach);
                Assert.AreEqual(1f, RankImpact.At(grade, i, start).Approach, .00001f);
                Assert.Greater(RankImpact.At(grade, i - 1, start).Flash, 0);
                Assert.Zero(RankImpact.At(grade, i, start).Flash);
                Assert.Less(RankPose.At(grade, 0, start + .24f).Casting, 1);
            }
        }

        // Sampled from the side-view study in design units, before panel placement.
        // The right vector also checks the in-flight turn, roll and uniform scale.
        [TestCase("S", 0, .30f, -31.08615f, 14.13623f, 97.52755f, .75268f, -.06474f, .86342f)]
        [TestCase("SS", 0, .52f, -64.15727f, 14.11936f, 74.27118f, .84506f, -.01524f, .67004f)]
        [TestCase("SS", 1, .52f, 43.80972f, 12.30254f, 134.40454f, 1.00492f, .14297f, -.04259f)]
        [TestCase("SSS", 1, .68f, 4.10538f, 18.10427f, 155.59819f, .69215f, -.05281f, .75891f)]
        [TestCase("SSS", 2, .96f, 87.70128f, 18.10427f, 214.02494f, .71281f, -.12258f, .73122f)]
        [TestCase("SSS", 2, 1.20f, 77.04691f, 0f, 53.84954f, .81965f, 0f, .57287f)]
        public void SideViewMatchesPreview(string grade, int i, float time, float x, float y, float z,
            float rightX, float rightY, float rightZ)
        {
            var letter = new GameObject("Letter").transform;
            try
            {
                var view = RankView.Side;
                view.Apply(letter, RankPose.At(grade, i, time), RankImpact.At(grade, i, time), grade,
                    (i - (grade.Length - 1) * .5f) * 94);
                var centre = view.Rotation * letter.localPosition;
                var right = view.Rotation * letter.TransformVector(Vector3.right);
                Assert.Less(Vector3.Distance(centre, new Vector3(x, y, -z)), .001f);
                Assert.Less(Vector3.Distance(right, new Vector3(rightX, rightY, -rightZ)), .0001f);
            }
            finally { Object.DestroyImmediate(letter.gameObject); }
        }

        [UnityTest]
        public IEnumerator OffCentrePanelMatchesOrthographicStudyDuringFlightAndContact()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Rank projection requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            const int width = 768, height = 384;
            var camera = new GameObject("Study").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.farClipPlane = 2000;
            camera.orthographicSize = height / 2;
            var canvas = new GameObject("Panel", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var assets = new RankAssets();
            var word = new RankWord(assets, canvas.transform, "Grade", new Vector2(-156, 0), 367, 136);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            var asyncCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            try
            {
                Color32[] Capture(float distance, bool orthographic)
                {
                    camera.transform.position = Vector3.back * distance;
                    camera.orthographic = orthographic;
                    camera.fieldOfView = 2 * Mathf.Atan(camera.orthographicSize / distance) * Mathf.Rad2Deg;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    return pixels.GetPixels32();
                }

                foreach (float t in new[] { .52f, .68f, .96f, 1.24f, 2f })
                {
                    assets.SetTime(t);
                    word.Show("SSS", t);
                    var reference = Capture(900, true);
                    foreach (float distance in new[] { 850f, 1500f })
                    {
                        var frame = Capture(distance, false);
                        int lit = 0, changed = 0;
                        for (int i = 0; i < frame.Length; i++)
                        {
                            var a = reference[i];
                            var b = frame[i];
                            if (a.r + a.g + a.b > 90) lit++;
                            if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 60) changed++;
                        }
                        Assert.Greater(lit, 2000);
                        Assert.Less(changed, lit * .02f, $"Projection drift at {t}s, distance {distance}");
                    }
                }
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = asyncCompilation;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(camera.gameObject);
                Object.Destroy(canvas.gameObject);
                assets.Dispose();
            }
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AllTenRanksShareOneMaterialAndReplayWithoutStaleLetters()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var parent = new GameObject("Board", typeof(Canvas));
            var assets = new RankAssets();
            var word = new RankWord(assets, parent.transform, "Grade", Vector2.zero, 245, 145);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, parent.transform.Find("Grade").localRotation), 10f);
            var props = new MaterialPropertyBlock();
            var letters = parent.GetComponentsInChildren<MeshRenderer>();
            Assert.AreEqual(3, letters.Length);
            float chroma = 0;
            for (int j = 0; j < Grades.Length; j++)
            {
                string grade = Grades[j];
                word.Show(grade);
                var tilt = parent.transform.Find("Grade").localRotation;
                var target = grade == "牛" ? Quaternion.Euler(-.16f * Mathf.Rad2Deg, .31f * Mathf.Rad2Deg, 0)
                                            : Quaternion.Euler(-.23f * Mathf.Rad2Deg, .61f * Mathf.Rad2Deg, 0);
                Assert.Less(Quaternion.Angle(tilt, target), .1f, grade);
                for (int i = 0; i < letters.Length; i++)
                {
                    var mesh = letters[i].GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreEqual(i < grade.Length, letters[i].enabled);
                    if (i >= grade.Length) { Assert.IsNull(mesh); continue; }
                    Assert.AreEqual(grade, mesh.name);
                    Assert.Positive(mesh.bounds.size.z);
                    Assert.AreSame(assets.Material, letters[i].sharedMaterial);
                    letters[i].GetPropertyBlock(props);
                    var panel = props.GetMatrix("_RankToPanel");
                    var right = panel.MultiplyVector(Vector3.right);
                    Assert.Less(Vector3.Distance(right, target * Vector3.right), .0001f);
                    var style = props.GetVector("_Rank");
                    Assert.AreEqual(j, style.x);
                    Assert.Greater(style.y, chroma);
                    Assert.AreEqual(1, style.w);
                }
                chroma = props.GetVector("_Rank").y;
                word.Show(grade, 0);
                Assert.AreEqual(j < 6, letters[0].enabled);
                word.Show(grade, 1.63f);
                Assert.IsTrue(letters[0].enabled);
            }
            // The first letter must stay rigid even as the next two strike.
            word.Show("SSS");
            var first = letters[0].transform;
            var rest = first.localPosition;
            foreach (float dt in new[] { 0f, .016f, .032f, .071f, .11f, .153f, .251f, .35f })
            {
                word.Show("SSS", .64f + dt);
                Assert.AreEqual(rest, first.localPosition);
                Assert.AreEqual(Quaternion.identity, first.localRotation);
                Assert.AreEqual(Vector3.one, first.localScale);
            }
            word.Show("SSS", .68f);
            var plane = parent.transform.Find("Grade/Impact 0").GetComponent<MeshRenderer>();
            Assert.IsTrue(plane.enabled);
            Assert.AreEqual(Vector3.one * 196, plane.transform.localScale);
            plane.GetPropertyBlock(props);
            Assert.Greater(props.GetFloat("_RankPanelZ"), 0);
            Assert.Less(plane.sortingOrder, letters[0].sortingOrder);
            Assert.IsTrue(assets.ImpactMaterial.shader.isSupported);
            letters[0].GetPropertyBlock(props);
            Assert.Positive(props.GetFloat("_ImpactFlash"));
            letters[1].GetPropertyBlock(props);
            Assert.Zero(props.GetFloat("_ImpactFlash"));
            Assert.Less(letters[2].transform.localPosition.z, 0);
            word.Show("D");
            Assert.IsFalse(plane.enabled);
            Assert.AreEqual(Vector3.one, letters[0].transform.localScale);
            letters[0].GetPropertyBlock(props);
            Assert.Zero(props.GetFloat("_ImpactFlash"));
            word.Show("牛", .73f);
            Assert.IsTrue(plane.enabled);
            word.Show("牛");
            Assert.IsFalse(plane.enabled);
            Assert.AreEqual(Vector3.zero, letters[0].transform.localPosition);
            word.Show("—");
            foreach (var letter in letters) Assert.IsFalse(letter.enabled);
            assets.Dispose();
            Object.Destroy(parent);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
