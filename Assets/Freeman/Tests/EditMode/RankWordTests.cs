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
        static readonly string[] Grades = { "D", "C", "B", "BB", "BBB", "A", "AA", "AAA", "S", "SS", "SSS", "牛" };

        [Test]
        public void EachEntranceHasItsOwnMotionAndSettlesAtTheWallPose()
        {
            var samples = new HashSet<RankPose>();
            foreach (string grade in Grades)
            {
                Assert.IsTrue(samples.Add(RankPose.At(grade, 0, .18f)), grade);
                for (int i = 0; i < grade.Length; i++)
                {
                    Assert.Zero(RankPose.At(grade, i, 0).Opacity);
                    var end = RankPose.At(grade, i, 1.15f);
                    Assert.That(end.Offset.magnitude, Is.LessThan(.001f));
                    Assert.That(end.Rotation.magnitude, Is.LessThan(.001f));
                    Assert.That(end.Scale, Is.EqualTo(1).Within(.001f));
                    Assert.AreEqual(1, end.Opacity);
                }
            }
            Assert.Zero(RankPose.At("BBB", 0, .1f).Opacity);
            Assert.Positive(RankPose.At("BBB", 1, .1f).Opacity);
            Assert.Positive(RankPose.At("SSS", 1, .2f).Opacity);
            Assert.Zero(RankPose.At("SSS", 2, .2f).Opacity);
        }

        [UnityTest]
        public IEnumerator AllTwelveRanksShareOneMaterialAndReplayWithoutStaleLetters()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var parent = new GameObject("Board", typeof(Canvas));
            var assets = new RankAssets();
            var word = new RankWord(assets, parent.transform, "Grade", Vector2.zero, 245, 145);
            var props = new MaterialPropertyBlock();
            var letters = parent.GetComponentsInChildren<MeshRenderer>();
            Assert.AreEqual(3, letters.Length);
            float chroma = 0;
            for (int j = 0; j < Grades.Length; j++)
            {
                string grade = Grades[j];
                word.Show(grade);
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
                foreach (var letter in letters) Assert.IsFalse(letter.enabled);
                word.Show(grade, 1.2f);
                Assert.IsTrue(letters[0].enabled);
            }
            word.Show("—");
            foreach (var letter in letters) Assert.IsFalse(letter.enabled);
            assets.Dispose();
            Object.Destroy(parent);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
