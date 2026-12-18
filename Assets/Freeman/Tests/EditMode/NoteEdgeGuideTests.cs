using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine;
using Side = Freeman.NoteEdgeGuide.Side;

namespace Freeman.Tests
{
    public class NoteEdgeGuideTests
    {
        // Unity view space looks down -Z. A 90-degree square camera sees |X| <= depth.
        static NoteEdgeGuide.Frame View(double lead = .6)
        {
            var projection = Matrix4x4.Perspective(90, 1, .01f, 100);
            return new NoteEdgeGuide.Frame(lead, Matrix4x4.identity, projection, projection);
        }

        [TestCase(.6, .9001, false)]
        [TestCase(.6, .9, true)]
        [TestCase(.6, .7, true)] // Cue precedes the note renderer.
        [TestCase(.4, .7, false)]
        [TestCase(.4, 0, true)]
        [TestCase(.4, -.001, false)]
        public void LeadTracksSelectedSongTiming(double lead, double until, bool expected)
        {
            var frame = View(lead);
            frame.Include(NoteState.Pending, until, new Vector3(-2, 0, -1));
            Assert.AreEqual(expected ? Side.Left : Side.None, frame.Sides);
        }

        [Test]
        public void EachSideClearsIndependentlyWithoutCountingHitOrHeldHeads()
        {
            var l = new Vector3(-2, 0, -1);
            var r = new Vector3(2, 0, -1);
            var frame = View();
            frame.Include(NoteState.Pending, .2, l);
            frame.Include(NoteState.Pending, .3, l);
            frame.Include(NoteState.Pending, .5, r);
            Assert.AreEqual(Side.Both, frame.Sides);
            frame = View();
            frame.Include(NoteState.Hit, .1, l);
            frame.Include(NoteState.Holding, .2, l);
            frame.Include(NoteState.Pending, .4, r);
            Assert.AreEqual(Side.Right, frame.Sides);
            frame = View();
            frame.Include(NoteState.Miss, 0, r);
            frame.Include(NoteState.Pending, .3, new Vector3(.3f, 0, -1));
            Assert.AreEqual(Side.None, frame.Sides);
        }

        [TestCase(-.4f, 0, 1, (int)Side.Left)]
        [TestCase(.4f, 0, 1, (int)Side.Right)]
        [TestCase(0, 0, 1, (int)Side.Both)]
        [TestCase(0, 2, -1, (int)Side.None)]
        [TestCase(-.4f, 0, 0, (int)Side.Left)]
        [TestCase(.9f, 0, -1, (int)Side.None)]
        public void TurningHintsDoNotMirrorRearNotesOrReactToHeightAlone(float x, float y, float z, int expected)
        {
            var frame = View();
            frame.Include(NoteState.Pending, .2, new Vector3(x, y, z));
            Assert.AreEqual((Side)expected, frame.Sides);
        }

        [Test]
        public void EitherEyeSeeingTheNoteIsEnough()
        {
            var left = Matrix4x4.Frustum(-1.2f, .8f, -1, 1, 1, 100);
            var right = Matrix4x4.Frustum(-.8f, 1.2f, -1, 1, 1, 100);
            var frame = new NoteEdgeGuide.Frame(.6, Matrix4x4.identity, left, right);
            frame.Include(NoteState.Pending, .4, new Vector3(2.2f, 0, -2));
            frame.Include(NoteState.Pending, .4, new Vector3(-2.2f, 0, -2));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .4, new Vector3(2.5f, 0, -2));
            Assert.AreEqual(Side.Right, frame.Sides);
            frame.Include(NoteState.Pending, .4, new Vector3(-2.5f, 0, -2));
            Assert.AreEqual(Side.Both, frame.Sides);
        }

        [TestCase(-1, (int)Side.Left)]
        [TestCase(1, (int)Side.Right)]
        public void CueStartsOnlyBeyondTheHeadsetOuterEdge(int direction, int expected)
        {
            // At 1 m depth the center camera sees 1 m to each side. With 64 mm
            // between the two cameras the headset still renders out to 1.032 m.
            var projection = Matrix4x4.Frustum(-1, 1, -1, 1, 1, 100);
            var left = projection * Matrix4x4.Translate(Vector3.right * .032f);
            var right = projection * Matrix4x4.Translate(Vector3.left * .032f);
            var frame = new NoteEdgeGuide.Frame(.6, Matrix4x4.identity, left, right);
            frame.Include(NoteState.Pending, .3, new Vector3(direction * 1.031f, 0, -1));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .3, new Vector3(direction * 1.033f, 0, -1));
            Assert.AreEqual((Side)expected, frame.Sides);
        }

        [TestCase(-1, (int)Side.Left)] [TestCase(1, (int)Side.Right)]
        public void SavedBearingOverridesRenderFrustumAtEveryDepth(int sign, int expected)
        {
            var projection = Matrix4x4.Perspective(120, 1, .01f, 100);
            var frame = new NoteEdgeGuide.Frame(.6, Matrix4x4.identity, projection, projection, 45);
            frame.Include(NoteState.Pending, .9, new Vector3(sign, 2, -1));
            frame.Include(NoteState.Pending, .91, new Vector3(sign * 1.5f, 0, -1));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .9, new Vector3(sign * .51f, -1, -.5f));
            Assert.AreEqual((Side)expected, frame.Sides);
        }

        [Test]
        public void LogUsesProjectedBandWidthsEvenWhenAnEyeClipsTheCalibratedView()
        {
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1));
            var clip = Matrix4x4.Perspective(90, 1, .01f, 100) * view;
            string fields = NoteEdgeLog.Ranges(clip, 40);
            StringAssert.Contains("visibleDeg=[-40.00,40.00]", fields);
            StringAssert.Contains("leftDeg=[-40.00,-26.72]", fields);
            StringAssert.Contains("leftSolidDeg=[-40.00,-36.44]", fields);
            StringAssert.Contains("rightFadeDeg=[26.72,36.44]", fields);
            StringAssert.Contains("rightSolidDeg=[36.44,40.00]", fields);
            var shifted = Matrix4x4.Frustum(-1.2f, .8f, -1, 1, 1, 100) * view;
            StringAssert.Contains("visibleDeg=[-40.00,38.66]", NoteEdgeLog.Ranges(shifted, 40));
            StringAssert.Contains("visibleDeg=[-50.19,38.66]", NoteEdgeLog.Ranges(shifted, 0));
        }

        [Test]
        public void LogPersistsCalibrationAndOnlyChangesOfSide()
        {
            string dir = Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var camera = new GameObject("Log camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                camera.aspect = 1;
                camera.fieldOfView = 90;
                camera.transform.SetPositionAndRotation(new Vector3(12, 5, -1), Quaternion.Euler(23, 70, 10));
                var log = new NoteEdgeLog(dir);
                log.View(camera, 40, true);
                log.Begin(camera, 40);
                log.Begin(camera, 40);
                string file = Path.Combine(dir, "edge-guide.log");
                var rows = File.ReadAllLines(file);
                Assert.AreEqual(4, rows.Length);
                StringAssert.Contains("disappearedDeg=50", rows[0]);
                StringAssert.Contains("playerDeg=[-40.00,40.00] fovDeg=80.00 band=3/50+7/50 peakAlpha=0.70", rows[0]);
                StringAssert.Contains("event=play", rows[2]);
                StringAssert.Contains("eye=Mono", rows[3]);
                StringAssert.Contains("rightDeg=[26.72,40.00]", rows[3]);
                foreach (var side in new[] { Side.None, Side.Left, Side.Left, Side.Both, Side.Right, Side.None })
                    log.Light(side);
                log.Flush();
                rows = File.ReadAllLines(file);
                Assert.AreEqual(8, rows.Length);
                StringAssert.EndsWith("side=Left", rows[4]);
                StringAssert.EndsWith("side=Both", rows[5]);
                StringAssert.EndsWith("side=Right", rows[6]);
                StringAssert.EndsWith("side=None", rows[7]);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                Directory.Delete(dir, true);
            }
        }

        // A transparent render target exposes the actual opacity. The outer 6%
        // stays at 70%, including in the dark stroke around the white triangle.
        static void CheckLightProfile(Texture2D pixels, Side sides, float left, float right)
        {
            float span = right - left;
            float tip = .025f * span;
            float triangle = .022f * Mathf.Min(span, pixels.height);
            float stroke = Mathf.Clamp(.1f * triangle, 1.5f, 3.5f) + .5f;
            foreach (int y in new[] { 1, pixels.height / 2, pixels.height - 2 })
            {
                for (int x = 0; x < pixels.width; x++)
                {
                    float fromLeft = x + .5f - left, fromRight = right - (x + .5f);
                    float inset = Mathf.Min((sides & Side.Left) != 0 ? fromLeft : float.PositiveInfinity,
                        (sides & Side.Right) != 0 ? fromRight : float.PositiveInfinity);
                    float expected = .7f * Mathf.Clamp01((.20f - inset / span) / .14f);
                    Color c = pixels.GetPixel(x, y);
                    if (Mathf.Abs(c.a - expected) > .01f)
                        Assert.Fail($"{sides} at ({x}, {y}): expected opacity {expected}, got {c.a}.");
                    // Only the outline can differ from premultiplied white.
                    if (y == pixels.height / 2 && inset >= tip - 1.5f * stroke && inset <= tip + triangle + stroke)
                        continue;
                    if (Mathf.Abs(c.r - expected) > .01f || Mathf.Abs(c.g - expected) > .01f ||
                        Mathf.Abs(c.b - expected) > .01f)
                        Assert.Fail($"{sides} at ({x}, {y}): expected white at {expected}, got {c}.");
                }
            }
        }

        [UnityTest]
        public IEnumerator CalibrationLinesAndArrowsShareAngularProjection()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            const int size = 512;
            var camera = new GameObject("Calibration test camera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.allowHDR = false;
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.aspect = 1;
            camera.fieldOfView = 90;
            var guide = new NoteEdgeGuide(camera, 30);
            var skin = IceNoteSkin.Create(true);
            void Read()
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            }
            bool Red(int x)
            {
                var c = pixels.GetPixel(x, 256);
                return c.r > .9f && c.g < .2f;
            }
            try
            {
                guide.DrawCalibration(0);
                Read();
                Assert.IsTrue(Red(256));
                yield return null;
                camera.transform.SetPositionAndRotation(new Vector3(3,2,-4), Quaternion.Euler(20,68,0));
                guide.DrawCalibration(30);
                Read();
                Assert.True(Red(108) && Red(403));
                Assert.False(Red(256));
                yield return null;
                guide.DrawCalibration(50);
                Read();
                for (int x = 0; x < size; x++) Assert.False(Red(x));
                yield return null;
                guide.Draw(Side.Both);
                Read();
                float extent = size * .5f * Mathf.Tan(30 * Mathf.Deg2Rad);
                CheckLightProfile(pixels, Side.Both, size * .5f - extent, size * .5f + extent);
                Assert.AreEqual(.7f, pixels.GetPixel(118, 256).g, .01f);
                Assert.AreEqual(.7f, pixels.GetPixel(393, 256).g, .01f);
                Assert.Less(pixels.GetPixel(256, 256).g, .01f);

                // A real transparent note should retain 30% of its original
                // contribution under the outer band and return to normal when it clears.
                var ice = skin.Part("Edge overlap", camera.transform, false, false);
                ice.transform.localPosition = new Vector3(-.535f, .25f, 1);
                ice.transform.localScale = Vector3.one * .065f;
                Read();
                Color blended = pixels.GetPixel(119, 320);
                yield return null;
                Read();
                Color original = pixels.GetPixel(119, 320);
                Assert.Greater(original.a, .1f);
                Assert.Less(original.r, .95f);
                Assert.AreEqual(.7f + .3f * original.r, blended.r, .015f);
                Assert.AreEqual(.7f + .3f * original.a, blended.a, .015f);
                Assert.Less(pixels.GetPixel(120, 100).a, .01f);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                guide.Dispose();
                skin.Dispose();
                Object.Destroy(pixels);
                Object.Destroy(target);
                Object.Destroy(camera.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OuterSixPercentStaysAtSeventyOpacityAndNextFourteenPercentFadesLinearly()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("The gradient test requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            const int width = 900, height = 360;
            var camera = new GameObject("Edge test camera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.allowHDR = false;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            var guide = new NoteEdgeGuide(camera);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.aspect = 1;
            camera.fieldOfView = 90;
            var stage = new GameObject("Moving chart").transform;
            stage.SetPositionAndRotation(new Vector3(4, 1, -7), Quaternion.Euler(0, 35, 0));
            camera.transform.position = stage.position;
            try
            {
                foreach (var side in new[] { Side.Left, Side.Both, Side.Right, Side.None })
                {
                    float turn = side == Side.Left ? 30 : side == Side.Right ? -30 : 0;
                    camera.transform.rotation = stage.rotation * Quaternion.Euler(0, turn, 0);
                    var frame = guide.BeginFrame(stage, .6);
                    double until = side == Side.None ? -.1 : .8;
                    frame.Include(NoteState.Pending, until, Quaternion.Euler(0, -60, 0) * Vector3.forward);
                    frame.Include(NoteState.Pending, until, Quaternion.Euler(0, 60, 0) * Vector3.forward);
                    Assert.AreEqual(side, frame.Sides);
                    guide.Draw(frame.Sides);
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    CheckLightProfile(pixels, side, 0, width);
                    // In this 900 x 360 view the triangle starts 22.5 px in
                    // from the edge and widens toward its base at 30.42 px.
                    foreach (var edge in new[] { Side.Left, Side.Right })
                    {
                        float Light(int inset, int dy)
                        {
                            int x = edge == Side.Left ? inset : width - 1 - inset;
                            return pixels.GetPixel(x, height / 2 + dy).r;
                        }
                        if ((side & edge) == 0) continue;
                        Assert.AreEqual(.7f, Light(18, 0), .01f);
                        Assert.Less(Light(21, 0), .3f, "Point outline");
                        Assert.AreEqual(.7f, Light(25, 0), .01f, "White triangle");
                        Assert.Less(Light(31, 0), .3f, "Base outline");
                        Assert.AreEqual(.7f, Light(34, 0), .01f);
                        foreach (int dy in new[] { -5, 4 })
                        {
                            Assert.Less(Light(25, dy), .3f, "Sloping outline");
                            Assert.AreEqual(.7f, Light(29, dy), .01f);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                guide.Dispose();
                target.Release();
                Object.Destroy(target);
                Object.Destroy(pixels);
                Object.Destroy(stage.gameObject);
                Object.Destroy(camera.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void MovingStageUsesHeadSpaceAndTheActualProjection()
        {
            var view = Matrix4x4.TRS(new Vector3(2, 0, -1), Quaternion.Euler(0, -90, 0), Vector3.one);
            var narrow = Matrix4x4.Perspective(60, 1, .01f, 100) * view;
            var wide = Matrix4x4.Perspective(110, 1, .01f, 100) * view;
            var target = Vector3.forward;
            var frame = new NoteEdgeGuide.Frame(.6, view, narrow, narrow);
            frame.Include(NoteState.Pending, .2, target);
            Assert.AreEqual(Side.Right, frame.Sides);
            frame = new NoteEdgeGuide.Frame(.6, view, wide, wide);
            frame.Include(NoteState.Pending, .2, target);
            Assert.AreEqual(Side.None, frame.Sides);
        }
    }
}
