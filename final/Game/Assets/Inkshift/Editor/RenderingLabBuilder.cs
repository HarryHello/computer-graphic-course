using System;
using System.Collections.Generic;
using System.Linq;
using Inkshift;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public static class RenderingLabBuilder
{
    const string Root = "Assets/Inkshift/";
    const string Art = Root + "Art/Rendering Lab/";
    const string ScenePath = Root + "Scenes/" + RenderingLab.SceneName + ".unity";
    const string Trestle = Root + "Art/Rendering Lab/PlatformTrestle.fbx";

    [MenuItem("Inkshift/Rebuild rendering lab")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before rebuilding.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save open scenes before rebuilding.");

        Shader shader = Load<Shader>(Root + "Art/Shaders/Course Surface.shader");
        Texture2D foam = Load<Texture2D>(Root + "Art/Soft Playroom/Surfaces/foam_base.png");
        var panel = Load<PanelSettings>(Root + "UI/Flight Panel.asset");
        var layout = Load<VisualTreeAsset>(Root + "UI/RenderingLab.uxml");
        var campaign = Load<Campaign>(Root + "Campaign.asset");
        GameObject trestle = Load<GameObject>(Trestle);
        if (!AssetDatabase.IsValidFolder(Art.TrimEnd('/')))
            AssetDatabase.CreateFolder(Root + "Art", "Rendering Lab");

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Rendering lab camera", typeof(Camera)).GetComponent<Camera>();
        camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = SoftPlayroomArt.Tint("47385f");
        camera.fieldOfView = 39f;
        camera.farClipPlane = 100f;
        var cameraSettings = camera.GetUniversalAdditionalCameraData();
        cameraSettings.renderShadows = false;
        cameraSettings.renderPostProcessing = false;
        cameraSettings.requiresDepthTexture = false;
        cameraSettings.requiresColorTexture = false;
        Quaternion rotation = Quaternion.Euler(32f, -25f, 0f);
        camera.transform.SetPositionAndRotation(RenderingLab.Target - rotation * Vector3.forward * RenderingLab.InitialDistance, rotation);

        Material butter = Material("Butter foam", shader, foam, "f3c972", .08f, 25f, 3f);
        Material violet = Material("Violet foam", shader, foam, "9372c1", .07f, 26f, 3f);
        Material indigo = Material("Indigo backdrop", shader, foam, "594876", .05f, 28f, 12f);
        Material accent = Material("Rim inserts", shader, foam, "664299", .18f, 30f, 1f);
        Material amber = Material("Amber sample", shader, foam, "f58e38", .8f, 52f, 1f);
        Material mint = Material("Mint sample", shader, foam, "92d7b8", .3f, 40f, 1f);
        Material lilac = Material("Lilac sample", shader, foam, "bd99e5", .34f, 42f, 1.5f);

        Transform stand = new GameObject("Foam display").transform;
        SoftPlayroomArt.Cushion("Studio floor", stand, new Vector3(0, -.76f, 0), new Vector3(76, .24f, 76), indigo, .7f, .08f);
        SoftPlayroomArt.Cushion("Soft display base", stand, new Vector3(0, -.37f, 0), new Vector3(6.5f, .57f, 5.7f), violet, .50f, .14f);
        SoftPlayroomArt.Cushion("Shadow receiver", stand, new Vector3(0, -.104f, 0), new Vector3(6.27f, .208f, 5.47f), butter, .45f, .08f);
        foreach (int side in new[] { -1, 1 })
            SoftPlayroomArt.Cushion("Violet rim insert", stand, new Vector3(side * 2.87f, .006f, -1.77f),
                new Vector3(.118f, .022f, .73f), accent, .057f, .008f);

        var ballRoot = new GameObject("UV sphere");
        SoftPlayroomArt.Visual("Sphere", ballRoot.transform, Vector3.up * 1.20f, Quaternion.identity,
            SaveMesh("Sphere", Sphere()), amber);
        var cubeRoot = new GameObject("Moulded cube");
        SoftPlayroomArt.Visual("Cube", cubeRoot.transform, Vector3.up * 1.05f, Quaternion.Euler(0, 19f, 0),
            SoftPlayroomArt.Box(1.95f, 1.95f, 1.95f, .23f, .19f), mint);
        var supportRoot = (GameObject)PrefabUtility.InstantiatePrefab(trestle);
        FitModel(supportRoot);
        foreach (MeshFilter part in supportRoot.GetComponentsInChildren<MeshFilter>())
            part.GetComponent<MeshRenderer>().sharedMaterials =
                Enumerable.Repeat(lilac, part.sharedMesh.subMeshCount).ToArray();

        var specimens = new[]
        {
            CreateSpecimen(ballRoot, "Procedural UV sphere", "Sphere"),
            CreateSpecimen(cubeRoot, "Moulded cube", "Cube"),
            CreateSpecimen(supportRoot, "Blender import · PlatformTrestle.fbx", "Support")
        };
        cubeRoot.SetActive(false);
        supportRoot.SetActive(false);

        var studio = new GameObject("Rendering lab", typeof(UIDocument), typeof(CourseLighting), typeof(RenderingLab));
        studio.GetComponent<CourseLighting>().Configure(butter, stand.GetComponentsInChildren<MeshFilter>());
        studio.GetComponent<RenderingLab>().Configure(camera, campaign, specimens, panel, layout);

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new InvalidOperationException("Could not save the rendering lab.");
        var build = EditorBuildSettings.scenes.Where(entry => entry.path != ScenePath).ToList();
        build.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = build.ToArray();
        AssetDatabase.SaveAssets();
    }

    static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!asset)
            throw new InvalidOperationException("Missing asset " + path);
        return asset;
    }

    static Material Material(string name, Shader shader, Texture2D foam, string tint, float specular, float exponent, float repeat)
    {
        string path = Art + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetTexture("_BaseMap", foam);
        material.SetTextureScale("_BaseMap", Vector2.one * repeat);
        material.SetColor("_BaseColor", SoftPlayroomArt.Tint(tint));
        material.SetFloat("_Specular", specular);
        material.SetFloat("_Shininess", exponent);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void FitModel(GameObject model)
    {
        MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (MeshRenderer renderer in renderers)
            bounds.Encapsulate(renderer.bounds);
        float scale = Mathf.Min(3.15f / Mathf.Max(bounds.size.x, bounds.size.z), 2.6f / bounds.size.y);
        model.transform.localScale *= scale;
        model.transform.localPosition -= scale * new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    static RenderingLab.Specimen CreateSpecimen(GameObject root, string source, string key)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>();
        var parts = new RenderingLab.MeshView[filters.Length];
        for (int i = 0; i < filters.Length; i++)
        {
            Mesh mesh = filters[i].sharedMesh;
            filters[i].GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            parts[i] = new RenderingLab.MeshView
            {
                filter = filters[i],
                surface = mesh,
                wire = SaveMesh(key + " topology " + i, TriangleMesh(mesh))
            };
        }
        return new RenderingLab.Specimen { root = root, source = source, parts = parts };
    }

    static Mesh Sphere()
    {
        const int rings = 10, slices = 18, stride = slices + 1;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int ring = 0; ring <= rings; ring++)
        for (int slice = 0; slice <= slices; slice++)
        {
            float u = (float)slice / slices, v = (float)ring / rings;
            float latitude = v * Mathf.PI, longitude = u * 2f * Mathf.PI;
            var normal = new Vector3(Mathf.Sin(latitude) * Mathf.Cos(longitude), Mathf.Cos(latitude),
                Mathf.Sin(latitude) * Mathf.Sin(longitude));
            normals.Add(normal);
            vertices.Add(normal * 1.10f);
            uv.Add(new Vector2(u, 1f - v));
            if (ring == rings || slice == slices)
                continue;
            int a = ring * stride + slice;
            if (ring > 0) triangles.AddRange(new[] { a, a + 1, a + stride });
            if (ring < rings - 1) triangles.AddRange(new[] { a + 1, a + stride + 1, a + stride });
        }
        var sphere = new Mesh();
        sphere.SetVertices(vertices);
        sphere.SetNormals(normals);
        sphere.SetUVs(0, uv);
        sphere.SetTriangles(triangles, 0);
        return sphere;
    }

    static Mesh TriangleMesh(Mesh source)
    {
        Vector3[] positions = source.vertices, normals = source.normals;
        Vector2[] uv = source.uv;
        var triangleVertices = new List<Vector3>();
        var triangleNormals = new List<Vector3>();
        var triangleUV = new List<Vector2>();
        var barycentric = new List<Vector3>();
        var groups = new int[source.subMeshCount][];
        Vector3[] corner = { Vector3.right, Vector3.up, Vector3.forward };
        for (int submesh = 0; submesh < source.subMeshCount; submesh++)
        {
            int[] indices = source.GetTriangles(submesh);
            groups[submesh] = new int[indices.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                int vertex = indices[i];
                groups[submesh][i] = triangleVertices.Count;
                triangleVertices.Add(positions[vertex]);
                triangleNormals.Add(normals[vertex]);
                triangleUV.Add(uv[vertex]);
                barycentric.Add(corner[i % 3]);
            }
        }
        var wire = new Mesh
        {
            indexFormat = triangleVertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            subMeshCount = groups.Length
        };
        wire.SetVertices(triangleVertices);
        wire.SetNormals(triangleNormals);
        wire.SetUVs(0, triangleUV);
        wire.SetUVs(2, barycentric);
        for (int i = 0; i < groups.Length; i++)
            wire.SetTriangles(groups[i], i, false);
        wire.bounds = source.bounds;
        return wire;
    }

    static Mesh SaveMesh(string name, Mesh data)
    {
        string path = Art + name + ".asset";
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            data.name = name;
            AssetDatabase.CreateAsset(data, path);
            return data;
        }
        mesh.Clear(false);
        mesh.indexFormat = data.indexFormat;
        mesh.vertices = data.vertices;
        mesh.normals = data.normals;
        mesh.uv = data.uv;
        var corners = new List<Vector3>();
        data.GetUVs(2, corners);
        if (corners.Count > 0)
            mesh.SetUVs(2, corners);
        mesh.subMeshCount = data.subMeshCount;
        for (int i = 0; i < data.subMeshCount; i++)
            mesh.SetTriangles(data.GetTriangles(i), i, false);
        mesh.bounds = data.bounds;
        mesh.UploadMeshData(false);
        EditorUtility.SetDirty(mesh);
        Object.DestroyImmediate(data);
        return mesh;
    }
}
