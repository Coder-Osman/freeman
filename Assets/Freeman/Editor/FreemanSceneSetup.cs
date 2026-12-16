using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Unity.XR.CoreUtils;

namespace Freeman.Editor
{
    public static class FreemanSceneSetup
    {
        [MenuItem("Freeman/Configure Rhythm Prototype")]
        public static void Configure()
        {
            const string path = "Assets/Freeman/Scenes/RhythmPrototype.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlaying || scene.path != path) throw new InvalidOperationException("Open RhythmPrototype in Edit Mode first.");
            var rig = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            if (rig == null || rig.Camera == null) throw new InvalidOperationException("Existing XR Origin and camera required.");
            var transforms = rig.GetComponentsInChildren<Transform>(true);
            var left = transforms.Single(t => t.name == "Left Controller");
            var right = transforms.Single(t => t.name == "Right Controller");
            var game = UnityEngine.Object.FindFirstObjectByType<RhythmGame>();
            if (game == null)
            {
                var root = new GameObject("Freeman Rhythm Game"); Undo.RegisterCreatedObjectUndo(root, "Create Freeman rhythm game");
                game = Undo.AddComponent<RhythmGame>(root);
            }
            Undo.RecordObject(game, "Configure Freeman rhythm game");
            string content = "Assets/Freeman/Content/UmiyuriKaiteitan/";
            game.songMetadata = AssetDatabase.LoadAssetAtPath<TextAsset>(content + "index.json");
            game.beatmapJson = AssetDatabase.LoadAssetAtPath<TextAsset>(content + "ovo.json");
            game.music = AssetDatabase.LoadAssetAtPath<AudioClip>(content + "UmiyuriKaiteitan.mp3");
            game.tapHitSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Freeman/Content/HitSounds/Tap.wav");
            game.flickHitSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Freeman/Content/HitSounds/Flick.wav");
            game.handDotShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Freeman/Shaders/HandDot.shader");
            game.head = rig.Camera.transform; game.leftController = left; game.rightController = right;
            // Serialized field names are retained for scene compatibility; colours mean action type.
            game.leftMaterial = Material("Tap Blue", new Color(.30f,.66f,1));
            game.rightMaterial = Material("Flick Red", new Color(1,.30f,.43f));
            // Persist the transparent variants so player builds retain these shader paths.
            foreach (var noteMaterial in new[] { game.leftMaterial, game.rightMaterial })
            {
                var transparent = RhythmNoteVisuals.TransparentMaterial(noteMaterial);
                noteMaterial.CopyPropertiesFromMaterial(transparent);
                UnityEngine.Object.DestroyImmediate(transparent);
                EditorUtility.SetDirty(noteMaterial);
            }
            game.neutralMaterial = Material("Guide", new Color(.24f,.36f,.48f));
            game.floorMaterial = Material("Stage", new Color(.025f,.035f,.065f));
            game.hitParticleMaterial = EnsureHitParticleMaterial();
            var gridShader = Shader.Find("Freeman/Ground Grid");
            if (gridShader == null) throw new InvalidOperationException("Freeman ground grid shader missing.");
            game.floorMaterial.shader = gridShader;
            game.floorMaterial.SetColor("_BaseColor",new Color(.22f,.29f,.39f,.28f));
            EditorUtility.SetDirty(game.floorMaterial);
            var audio = game.GetComponent<AudioSource>(); Undo.RecordObject(audio, "Configure song audio");
            audio.playOnAwake = false; audio.clip = game.music; audio.spatialBlend = 0; audio.volume = .65f;
            Undo.RecordObject(rig.Camera, "Configure rhythm background");
            // PICO composites passthrough behind the eye buffer. HDR can select RGB-only R11G11B10.
            rig.Camera.clearFlags = CameraClearFlags.SolidColor;
            rig.Camera.backgroundColor = Color.clear;
            rig.Camera.allowHDR = false;
            if (rig.Camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData))
            {
                Undo.RecordObject(cameraData, "Disable post-processing for passthrough");
                cameraData.renderPostProcessing = false;
                EditorUtility.SetDirty(cameraData);
                PrefabUtility.RecordPrefabInstancePropertyModifications(cameraData);
            }
            EditorUtility.SetDirty(game); EditorUtility.SetDirty(audio); EditorUtility.SetDirty(rig.Camera);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rig.Camera);
            EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed.");
            var otherScenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToArray();
            foreach (var entry in otherScenes)
                if (entry.path == "Assets/Scenes/SampleScene.unity") entry.enabled = false;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) }.Concat(otherScenes).ToArray();
            Selection.activeGameObject = game.gameObject;
            Debug.Log("Freeman configured and saved: " + path);
        }

        public static Material EnsureHitParticleMaterial()
        {
            const string path = "Assets/Freeman/Materials/Hit Geometry.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var circle = EnsureHitCircleTexture();
            if (material != null)
            {
                if (material.GetTexture("_BaseMap") != circle)
                { material.SetTexture("_BaseMap",circle); EditorUtility.SetDirty(material); }
                return material;
            }
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new InvalidOperationException("URP particle unlit shader missing.");
            material = new Material(shader) { name = "Hit Geometry", renderQueue = 3000 };
            material.SetColor("_BaseColor",Color.white);
            material.SetTexture("_BaseMap",circle);
            material.SetFloat("_Surface",1); material.SetFloat("_Blend",0);
            material.SetFloat("_Cull",0); material.SetFloat("_ZWrite",0);
            material.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha",(float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType","Transparent");
            material.SetShaderPassEnabled("DepthOnly",false);
            material.SetShaderPassEnabled("ShadowCaster",false);
            AssetDatabase.CreateAsset(material,path);
            return material;
        }

        static Texture2D EnsureHitCircleTexture()
        {
            const string path = "Assets/Freeman/Materials/Hit Circle.asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null) return texture;
            const int size = 128;
            texture = new Texture2D(size,size,TextureFormat.RGBA32,false)
            { name = "Hit Circle", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size*size];
            for (int y=0;y<size;y++) for (int x=0;x<size;x++)
            {
                float dx=x+.5f-size*.5f, dy=y+.5f-size*.5f;
                // Solid disc with one antialiased edge pixel; no glow, ring or square silhouette.
                byte alpha=(byte)Mathf.RoundToInt(255*Mathf.Clamp01(size*.5f-.5f-Mathf.Sqrt(dx*dx+dy*dy)));
                pixels[y*size+x]=new Color32(255,255,255,alpha);
            }
            texture.SetPixels32(pixels); texture.Apply(false,false);
            AssetDatabase.CreateAsset(texture,path);
            return texture;
        }

        static Material Material(string name, Color color)
        {
            const string folder = "Assets/Freeman/Materials";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Freeman", "Materials");
            string path = folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) throw new InvalidOperationException("URP Unlit shader missing.");
                material = new Material(shader) { name = name }; material.SetColor("_BaseColor", color);
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }
    }
}
