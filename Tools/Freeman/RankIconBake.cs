// Optional offline step after bake-rank-letters.cjs. Temporarily copy this
// file to Assets/Freeman/Tests/EditMode in a disposable project copy, then run
// only RankIconBake.RenderSheet. The 512-square sheet is used by small UI labels.
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Freeman.Tests
{
    public class RankIconBake
    {
        [UnityTest]
        public IEnumerator RenderSheet()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            bool asyncCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            var camera = new GameObject("Rank icons").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = Vector3.back * 500;
            camera.orthographic = true;
            camera.orthographicSize = 256;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var canvas = new GameObject("Icons", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var ranks = new RankAssets();
            ranks.SetTime(.72);
            var labels = new[] {"D","C","B","A","AA","AAA","S","SS","SSS","牛"};
            for (int i = 0; i < labels.Length; i++)
            {
                var xy = new Vector2((i % 2) * 256 - 128, 208 - (i / 2) * 96);
                new RankWord(ranks,canvas.transform,labels[i],xy,238,80,orthographic:true).Show(labels[i]);
            }
            var temp = RenderTexture.GetTemporary(512, 512, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            camera.targetTexture = temp;
            camera.Render();
            var sheet = new Texture2D(512, 512, TextureFormat.RGBA32, false);
            RenderTexture.active = temp;
            sheet.ReadPixels(new Rect(0,0,512,512),0,0);
            sheet.Apply();
            File.WriteAllBytes("Assets/Freeman/Resources/Freeman/RankIcons.png",sheet.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(temp);
            UnityEditor.ShaderUtil.allowAsyncCompilation = asyncCompilation;
            Object.Destroy(sheet);
            Object.Destroy(camera.gameObject);
            Object.Destroy(canvas.gameObject);
            ranks.Dispose();
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
