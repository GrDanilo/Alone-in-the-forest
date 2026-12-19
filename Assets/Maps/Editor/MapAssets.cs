using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Forest.Maps;

public static class MapAssets
{
    const string Folder = "Assets/Maps/Resources/";
    static T Asset<T>(string path) where T : Object =>
        AssetDatabase.LoadAssetAtPath<T>("Assets/" + path) ?? throw new System.Exception(path);

    [MenuItem("Tools/Forest/Подготовить каталог и сцену карт")]
    public static void Generate()
    {
        var sample = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");
        var c = ScriptableObject.CreateInstance<ForestCatalog>();
        try
        {
            var t = sample.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Terrain>()).First();
            c.terrain = t.materialTemplate;
            var d = t.terrainData;
            Debug.Log($"FOREST {d.size} {d.treeInstanceCount} trees " +
                string.Join(", ",d.treePrototypes.Select(p=>p.prefab.name)) + " soils " +
                string.Join(", ",d.terrainLayers.Select(l=>l.diffuseTexture.name)) + " grass " +
                string.Join(", ",d.detailPrototypes.Select(p=>p.prototypeTexture?.name)));
        }
        finally { EditorSceneManager.ClosePreviewScene(sample); }

        if (!AssetDatabase.IsValidFolder("Assets/Maps/Resources"))
            AssetDatabase.CreateFolder("Assets/Maps","Resources");
        c.ground = Asset<TerrainLayer>("NewLayer.terrainlayer");
        c.soils = new[]{"Grass 01","Ground & weeds","Dry ground"}
            .Select(n => Asset<Texture2D>("Ground textures pack/"+n+"/diffuse.tga")).ToArray();
        c.grass = Asset<Texture2D>("GrassFlowers/Textures/GrassFlowers/grass02.tga");
        c.forest = Asset<Texture2D>("_A my/Materials/ForestBoundary.png");
        c.rig = Asset<GameObject>("_A my/Prefabs/XR Origin Hands (XR Rig).prefab");
        c.trees = new[]{"Small","Medium","Tall","Bare"}.Select(n => {
            var source = Asset<GameObject>("Forst/Conifers [BOTD]/Render Pipeline Support/URP/Prefabs/PF Conifer "+n+" BOTD URP.prefab");
            if (source.GetComponentInChildren<Collider>()) return source;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            var trunk = instance.AddComponent<CapsuleCollider>();
            trunk.height = 6;
            trunk.radius = .32f;
            trunk.center = Vector3.up*3;
            var result = PrefabUtility.SaveAsPrefabAsset(instance,Folder+n+".prefab");
            Object.DestroyImmediate(instance);
            return result;
        }).ToArray();
        c.wall = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        c.wall.SetFloat("_Cull",0);
        c.overlay = new Material(c.wall);
        c.overlay.SetFloat("_Surface",1);
        c.overlay.SetFloat("_SrcBlend",5);
        c.overlay.SetFloat("_DstBlend",10);
        c.overlay.SetFloat("_ZWrite",0);
        c.overlay.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        c.overlay.renderQueue = 3000;
        AssetDatabase.CreateAsset(c.wall,Folder+"Backdrop.mat");
        AssetDatabase.CreateAsset(c.overlay,Folder+"Overlay.mat");
        AssetDatabase.CreateAsset(c,Folder+"ForestCatalog.asset");
        AssetDatabase.SaveAssets();
        ForestCatalog.Load();

        const string path = "Assets/Scenes/CustomMap.unity";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
        var sun = new GameObject("Солнце").AddComponent<Light>();
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sun.gameObject,scene);
        sun.transform.rotation = Quaternion.Euler(48,-32,0);
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        sun.intensity = 1.35f;
        EditorSceneManager.SaveScene(scene,path);
        if (!Application.isBatchMode) EditorSceneManager.CloseScene(scene,true);
        if (!EditorBuildSettings.scenes.Any(s=>s.path==path))
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(path,true)).ToArray();
    }
}

