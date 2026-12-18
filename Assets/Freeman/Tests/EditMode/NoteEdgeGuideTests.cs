using System.Collections;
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
            camera.backgroundColor = Color.black;
            var target = new RenderTexture(size, size, 24);
            var pixels = new Texture2D(size, size, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.aspect = 1;
            camera.fieldOfView = 90;
            var guide = new NoteEdgeGuide(camera, 30);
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
                Assert.Greater(pixels.GetPixel(118, 256).g, .95f);
                Assert.Greater(pixels.GetPixel(393, 256).g, .95f);
                Assert.Less(pixels.GetPixel(256, 256).g, .01f);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                guide.Dispose();
                Object.Destroy(pixels);
                Object.Destroy(target);
                Object.Destroy(camera.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator LightAndOutwardArrowStayInTheOuterQuarterAndClearTogether()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("The gradient test requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            const int width = 900, height = 360;
            var camera = new GameObject("Edge test camera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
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
                    // At 900 x 360 each arrow starts 22.5 px from its edge.
                    // The point is narrower than the base both above and below center.
                    foreach (var edge in new[] { Side.Left, Side.Right })
                    {
                        bool IsWhite(int inset, int dy)
                        {
                            int x = edge == Side.Left ? inset : width - 1 - inset;
                            Color c = pixels.GetPixel(x, height / 2 + dy);
                            return Mathf.Min(c.r, c.g, c.b) > .95f;
                        }
                        bool on = (side & edge) != 0;
                        Assert.AreEqual(on, IsWhite(25, 0), $"{edge} arrow when showing {side}");
                        Assert.IsFalse(IsWhite(20, 0));
                        Assert.IsFalse(IsWhite(32, 0));
                        foreach (int dy in new[] { -5, 4 })
                        {
                            Assert.IsFalse(IsWhite(24, dy));
                            Assert.AreEqual(on, IsWhite(29, dy));
                        }
                        Assert.IsFalse(IsWhite(29, 9));
                        Assert.IsFalse(IsWhite(29, -10));
                    }
                    const int bandWidth = width / 4;
                    foreach (int y in new[] { 10, height / 2, height - 10 })
                    {
                        for (int x = bandWidth; x < width - bandWidth; x++)
                            if (pixels.GetPixel(x, y).maxColorComponent > .01f)
                                Assert.Fail($"Light leaked into the center at {x}, {y} ({side}).");
                        foreach (var edge in new[] { Side.Left, Side.Right })
                        {
                            int X(int offset) => edge == Side.Left ? offset : width - 1 - offset;
                            Color outer = pixels.GetPixel(X(1), y);
                            Assert.AreEqual((side & edge) != 0, outer.r > .1f, $"{edge} when showing {side}");
                            if ((side & edge) == 0) continue;
                            Assert.AreEqual(outer.r, outer.g, .01f);
                            Assert.AreEqual(outer.r, outer.b, .01f);
                            float middle = pixels.GetPixel(X(bandWidth / 2), y).r;
                            float inner = pixels.GetPixel(X(bandWidth * 85 / 100), y).r;
                            Assert.That(middle, Is.GreaterThan(inner).And.LessThan(outer.r));
                            Assert.Greater(inner, 0);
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
