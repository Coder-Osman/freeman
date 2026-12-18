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
        [TestCase("SS", 0, .56f)]
        [TestCase("SS", 1, .56f)]
        [TestCase("SSS", 0, .55f)]
        [TestCase("SSS", 1, .655f)]
        [TestCase("SSS", 2, .76f)]
        [TestCase("牛", 0, .70f)]
        public void LandingStaysOnPlaneAndRelaxesOnlyOnce(string grade, int i, float contact)
        {
            var pull = RankImpact.At(grade, i, contact - .18f);
            Assert.Greater(pull.Approach, RankImpact.At(grade, i, contact - .36f).Approach);
            Assert.Greater(RankImpact.At(grade, i, contact - .05f).Approach, .65f);
            var falling = RankImpact.At(grade, i, contact - .1f);
            Assert.Greater(falling.Approach, .65f);
            Assert.Zero(falling.Flash);
            Assert.Zero(falling.Press);
            var land = RankImpact.At(grade, i, contact);
            Assert.AreEqual(0, land.Age, .00001f);
            Assert.AreEqual(0, land.Approach, .00001f);
            Assert.Greater(land.Shadow, falling.Shadow);
            var squash = RankImpact.At(grade, i, contact + .032f);
            Assert.Greater(squash.Press, .7f);
            Assert.Greater(squash.Flash, .6f);
            Assert.AreEqual(squash.Press, RankImpact.At(grade, i, contact + .054f).Press);
            Assert.Zero(squash.Approach);
            float previous = squash.Press;
            for (int ms = 55; ms <= 450; ms += 5)
            {
                var frame = RankImpact.At(grade, i, contact + ms * .001f);
                Assert.Zero(frame.Approach);
                Assert.That(frame.Press, Is.InRange(0f, previous));
                if (ms >= 120)
                {
                    Assert.Zero(frame.Press);
                    Assert.Zero(frame.Flash);
                }
                previous = frame.Press;
            }
            var end = RankImpact.At(grade, i, contact + .45f);
            Assert.Zero(end.Approach);
            Assert.Zero(end.Shadow);
            Assert.IsFalse(end.Active);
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
                var target = grade == "牛" ? Quaternion.Euler(-8, 14, 0) : Quaternion.Euler(-13, 24, 0);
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
            // The centre of the back face must not lift or slide while the
            // front face recovers, even during the staggered SSS landing.
            word.Show("SSS");
            var first = letters[0].transform;
            float depth = first.GetComponent<MeshFilter>().sharedMesh.bounds.extents.z;
            var rest = first.localPosition + Vector3.forward * depth;
            foreach (float dt in new[] { 0f, .032f, .071f, .11f, .153f, .251f, .35f })
            {
                word.Show("SSS", .55f + dt);
                var back = first.localPosition + first.localRotation * Vector3.forward * (depth * first.localScale.z);
                Assert.Less(Vector3.Distance(rest, back), .0001f);
                Assert.AreEqual(Quaternion.identity, first.localRotation);
            }
            word.Show("SSS", .59f);
            var plane = parent.transform.Find("Grade/Impact 0").GetComponent<MeshRenderer>();
            Assert.IsTrue(plane.enabled);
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
