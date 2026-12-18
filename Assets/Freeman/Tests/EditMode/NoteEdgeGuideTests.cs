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

        [TestCase(.6, 1.03, 0)]
        [TestCase(.6, 1.02, 0)]
        [TestCase(.6, .99, .25f)]
        [TestCase(.6, .96, .5f)]
        [TestCase(.6, .93, .75f)]
        [TestCase(.6, .90, 1)]
        [TestCase(.6, .7, 1)]
        [TestCase(.4, .7, 0)]
        [TestCase(.4, .64, .5f)]
        [TestCase(.4, 0, 1)]
        [TestCase(.4, -.001, 0)]
        public void LeadTracksSelectedSongTiming(double lead, double until, float expected)
        {
            var frame = View(lead);
            frame.Include(NoteState.Pending, until, new Vector3(-2, 0, -1));
            Assert.AreEqual(expected, frame.Left, .00001f);
            Assert.AreEqual(expected > 0 ? Side.Left : Side.None, frame.Sides);
        }

        [Test]
        public void BothSidesKeepTheirStrongestCueRegardlessOfOrder()
        {
            var frame = View();
            frame.Include(NoteState.Pending, .99, Vector3.forward);
            Assert.AreEqual(Side.Both, frame.Sides);
            frame.Include(NoteState.Pending, .96, new Vector3(2, 0, -1));
            frame.Include(NoteState.Pending, .9, new Vector3(-2, 0, -1));
            frame.Include(NoteState.Pending, .99, new Vector3(-2, 0, -1));
            Assert.AreEqual(1, frame.Left, .00001f);
            Assert.AreEqual(.5f, frame.Right, .00001f);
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
            frame.Include(NoteState.Pending, 1.03, new Vector3(sign * 1.5f, 0, -1));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .9, new Vector3(sign * .75f, -1, -.5f));
            Assert.AreEqual((Side)expected, frame.Sides);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void TurnCueStartsBeyondTheConfirmedRedLine(int sign)
        {
            // A 50° red line is saved as 40° per side. The intervening 10°
            // remain inside the trigger even though the marker is farther in.
            var frame = new NoteEdgeGuide.Frame(.6, Matrix4x4.identity, default, default, 40);
            Vector3 At(float degrees) => new Vector3(sign * Mathf.Tan(degrees * Mathf.Deg2Rad), 3, -1);
            frame.Include(NoteState.Pending, .5, At(40.1f));
            frame.Include(NoteState.Pending, .5, At(49.9f));
            frame.Include(NoteState.Pending, .5, At(50));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .5, At(50.1f));
            Assert.AreEqual(sign < 0 ? Side.Left : Side.Right, frame.Sides);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void MaximumCalibrationIncludesTheExactSideButNotBehind(int sign)
        {
            var frame = new NoteEdgeGuide.Frame(.6, Matrix4x4.identity, default, default, 80);
            frame.Include(NoteState.Pending, .5, new Vector3(sign, 0, -.001f));
            frame.Include(NoteState.Pending, .5, new Vector3(sign, 0, 0));
            Assert.AreEqual(Side.None, frame.Sides);
            frame.Include(NoteState.Pending, .5, new Vector3(sign, 0, .001f));
            Assert.AreEqual(sign < 0 ? Side.Left : Side.Right, frame.Sides);
            frame.Include(NoteState.Pending, .5, Vector3.forward);
            Assert.AreEqual(Side.Both, frame.Sides);
        }

        [Test]
        public void LogUsesProjectedTriangleCentersEvenWhenAnEyeClipsTheCalibratedView()
        {
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1));
            var clip = Matrix4x4.Perspective(90, 1, .01f, 100) * view;
            string fields = NoteEdgeLog.Ranges(clip, 40);
            StringAssert.Contains("visibleDeg=[-40.00,40.00]", fields);
            StringAssert.Contains("leftTriangleDeg=-33.06 rightTriangleDeg=33.06", fields);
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
                StringAssert.Contains("playerDeg=[-40.00,40.00] fovDeg=80.00 triggerDeg=[-50.00,50.00] triangleInsetDeg=4.00 circumdiameterDeg=5.00 triangleAlpha=1.00 fadeStart=1.7 fadeComplete=1.5", rows[0]);
                StringAssert.Contains("event=play", rows[2]);
                StringAssert.Contains("triggerDeg=[-50.00,50.00]", rows[2]);
                StringAssert.Contains("eye=Mono", rows[3]);
                StringAssert.Contains("leftTriangleDeg=-33.06 rightTriangleDeg=33.06", rows[3]);
                foreach (var side in new[] { Side.None, Side.Left, Side.Left, Side.Both, Side.Right, Side.None })
                    log.Marker(side);
                log.Flush();
                rows = File.ReadAllLines(file);
                Assert.AreEqual(8, rows.Length);
                StringAssert.EndsWith("event=triangle side=Left", rows[4]);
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

        static void CheckTrianglesOnly(Texture2D pixels, Side sides, float left, float right, float level = 1)
        {
            float span = right - left;
            // Project the three expected vertices independently of the shader.
            // These cameras have a 90 degree square frustum, even on non-square targets.
            int width = pixels.width, height = pixels.height;
            foreach (Side side in new[] { Side.Left, Side.Right })
            {
                float sign = side == Side.Left ? -1 : 1;
                float anchor = side == Side.Left ? left + span / 20 : right - span / 20;
                float yaw = Mathf.Atan(2 * anchor / width - 1) - sign * 4 * Mathf.Deg2Rad;
                var axis = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
                var outward = sign * new Vector3(axis.z, 0, -axis.x);
                Vector2 Vertex(float degrees)
                {
                    float rad = degrees * Mathf.Deg2Rad;
                    var v = axis + Mathf.Tan(2.5f * Mathf.Deg2Rad) *
                        (Mathf.Cos(rad) * outward + Mathf.Sin(rad) * Vector3.up);
                    return new Vector2((v.x / v.z + 1) * width / 2, (v.y / v.z + 1) * height / 2);
                }

                Vector2 tip = Vertex(0), top = Vertex(120), bottom = Vertex(240);
                float Distance(Vector2 a, Vector2 b, Vector2 pos) =>
                    sign * Vector2.Dot(Vector2.Perpendicular(b - a).normalized, pos - a);
                int start = side == Side.Left ? 0 : width / 2;
                int end = start + width / 2;
                int count = 0;
                float darkest = 1, brightest = 0;
                for (int y = 0; y < height; y++)
                for (int x = start; x < end; x++)
                {
                    var pos = new Vector2(x + .5f, y + .5f);
                    float distance = Mathf.Min(Distance(tip, top, pos),
                        Mathf.Min(Distance(top, bottom, pos), Distance(bottom, tip, pos)));
                    if ((sides & side) != 0 && Mathf.Abs(distance) < 1.25f) continue; // Anti-aliased edge.
                    var c = pixels.GetPixel(x, y);
                    if ((sides & side) != 0 && distance > 0)
                    {
                        count++;
                        // A bright bevel and a dark centre share the same opacity.
                        if (Mathf.Abs(c.a - level) > .01f || c.g < c.r - .01f ||
                            c.g < c.b - .01f || c.g > c.a + .01f)
                            Assert.Fail($"Expected {side} jade crystal at {x},{y} with alpha {level}, got {c}");
                        darkest = Mathf.Min(darkest, c.g / level);
                        brightest = Mathf.Max(brightest, c.g / level);
                    }
                    else if (c.a > .01f || c.maxColorComponent > .01f)
                        Assert.Fail($"Expected a clear background at {x},{y}, got {c}");
                }
                if ((sides & side) != 0)
                {
                    Assert.Greater(count, 0);
                    Assert.Greater(brightest - darkest, .25f, "Missing contrast between bevel and centre");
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
                var both = View();
                both.Include(NoteState.Pending, .3, Vector3.forward);
                guide.Draw(both);
                Read();
                float extent = size * .5f * Mathf.Tan(30 * Mathf.Deg2Rad);
                CheckTrianglesOnly(pixels, Side.Both, size * .5f - extent, size * .5f + extent);
                Assert.AreEqual(1f, pixels.GetPixel(145, 256).a, .01f);
                Assert.AreEqual(1f, pixels.GetPixel(366, 256).a, .01f);
                Assert.Less(pixels.GetPixel(256, 256).g, .01f);

                // A transparent note near the edge must keep its original color and alpha.
                var ice = skin.Part("Edge overlap", camera.transform, false, false);
                ice.transform.localPosition = new Vector3(-.535f, .25f, 1);
                ice.transform.localScale = Vector3.one * .065f;
                Read();
                Color withGuide = pixels.GetPixel(119, 320);
                yield return null;
                Read();
                Color original = pixels.GetPixel(119, 320);
                Assert.Greater(original.a, .1f);
                Assert.Less(original.r, .95f);
                Assert.AreEqual(original, withGuide);
                Assert.Less(pixels.GetPixel(120, 100).a, .01f);

                // With a 15° disappearance angle the saved half-view is only 5°.
                // Check halfway through the fade so double blending would give 75% opacity.
                guide.Dispose();
                guide = new NoteEdgeGuide(camera, 5);
                var fading = View();
                fading.Include(NoteState.Pending, .96, Vector3.forward);
                guide.Draw(fading);
                Read();
                Assert.AreEqual(.5f, pixels.GetPixel(255, 256).a, .01f);
                Assert.AreEqual(.5f, pixels.GetPixel(256, 256).a, .01f);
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
        public IEnumerator OnlyTrianglesFadeInAndClearImmediately()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("The triangle test requires a graphics device.");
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
                    double until = side == Side.None ? -.1 : side == Side.Both ? .96 : .8;
                    frame.Include(NoteState.Pending, until, Quaternion.Euler(0, -60, 0) * Vector3.forward);
                    frame.Include(NoteState.Pending, until, Quaternion.Euler(0, 60, 0) * Vector3.forward);
                    Assert.AreEqual(side, frame.Sides);
                    guide.Draw(frame);
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    CheckTrianglesOnly(pixels, side, 0, width, side == Side.Both ? .5f : 1);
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
