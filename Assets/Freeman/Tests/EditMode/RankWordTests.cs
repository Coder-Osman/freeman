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
            word.Show("—");
            foreach (var letter in letters) Assert.IsFalse(letter.enabled);
            assets.Dispose();
            Object.Destroy(parent);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
