using System;
using System.Collections.Generic;
using System.Linq;
using RollAndStain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class LabCampaignBuilder
{
    [MenuItem("Roll & Stain/Validate laboratory routes")]
    public static void ValidateCurrentRoute()
    {
        Scene scene = SceneManager.GetActiveScene();
        Campaign campaign = LoadCampaign(out _);
        for (int i = 0; i < campaign.Count; i++)
        {
            if (scene.name != campaign[i].Scene) continue;
            ValidatePlayroom(scene, campaign, i);
            return;
        }
        throw new InvalidOperationException($"{scene.name} is not a campaign route.");
    }

    static void ValidateRouteGuide(Scene scene)
    {
        var guides = scene.GetRootGameObjects().Where(obj => obj.name == GuideName).ToArray();
        if (guides.Length != 1)
            throw new InvalidOperationException($"{scene.name}: expected one {GuideName}, found {guides.Length}.");
        Transform routeGuide = guides[0].transform;
        if (!routeGuide.CompareTag("EditorOnly"))
            throw new InvalidOperationException($"{scene.name}: {GuideName} must be EditorOnly.");
        ValidateAnchors(routeGuide);
        Debug.Log($"{scene.name}: validated {routeGuide.childCount} route anchors.");
    }

    [MenuItem("Roll & Stain/Validate build scenes")]
    public static void ValidateBuildScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before validating build scenes.");

        Campaign campaign = LoadCampaign(out _);
        ValidatePrefabs();
        string[] enabled = EditorBuildSettings.scenes.Where(entry => entry.enabled).Select(entry => entry.path).ToArray();
        string title = ScenePath(campaign.MenuScene);
        if (enabled.FirstOrDefault() != title)
            throw new InvalidOperationException($"Build settings: {title} must be the first enabled scene.");

        void Inspect(string path, Action<Scene> check)
        {
            if (!enabled.Contains(path))
                throw new InvalidOperationException($"Build settings: {path} must be enabled.");
            Scene existing = SceneManager.GetSceneByPath(path);
            if (existing.isLoaded)
            {
                check(existing);
                return;
            }
            bool listed = existing.IsValid();
            Scene opened = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try { check(opened); }
            finally { EditorSceneManager.CloseScene(opened, removeScene: !listed); }
        }

        Scene active = SceneManager.GetActiveScene();
        try
        {
            Inspect(title, scene => ValidatePlayroom(scene, campaign, -1));
            for (int i = 0; i < campaign.Count; i++)
                Inspect(ScenePath(campaign[i].Scene), scene => ValidatePlayroom(scene, campaign, i));
            Inspect(ScenePath(RenderingLab.SceneName), scene => ValidateLab(scene, campaign));
        }
        finally
        {
            if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
        }
        Debug.Log($"Validated {campaign.Count + 2} build scenes, including all {campaign.Count} routes.");
    }

    static IEnumerable<T> Components<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

    static T RequiredComponent<T>(Scene scene) where T : MonoBehaviour
    {
        var matches = Components<T>(scene).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"{scene.name}: expected one {typeof(T).Name}, found {matches.Length}.");
        if (!matches[0].isActiveAndEnabled)
            throw new InvalidOperationException($"{scene.name}: {typeof(T).Name} is disabled.");
        return matches[0];
    }

    static string Location(SerializedObject owner)
    {
        var target = (Component)owner.targetObject;
        string scene = target.gameObject.scene.name ?? AssetDatabase.GetAssetPath(target);
        return $"{scene}/{target.name} ({target.GetType().Name})";
    }

    static SerializedProperty Field(SerializedObject owner, string path) =>
        owner.FindProperty(path) ?? throw new InvalidOperationException($"{Location(owner)}: unknown field {path}.");

    internal static void CheckReferences(SerializedObject owner, params string[] fields)
    {
        void Check(SerializedProperty property)
        {
            if (property.propertyType != SerializedPropertyType.ObjectReference || !property.objectReferenceValue)
                throw new InvalidOperationException($"{Location(owner)}: missing reference {property.propertyPath}.");
        }

        foreach (string field in fields)
        {
            var property = Field(owner, field);
            if (!property.isArray)
            {
                Check(property);
                continue;
            }
            if (property.arraySize == 0)
                throw new InvalidOperationException($"{Location(owner)}: empty {field}.");
            for (int i = 0; i < property.arraySize; i++)
                Check(property.GetArrayElementAtIndex(i));
        }
    }

    static void Expect(SerializedObject owner, string field, UnityEngine.Object expected)
    {
        if (!expected || Field(owner, field).objectReferenceValue != expected)
            throw new InvalidOperationException($"{Location(owner)}: incorrect {field}, expected {expected}.");
    }

    static void ValidatePrefabs()
    {
        T Prefab<T>(string name) where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/RollAndStain/{name}.prefab");
            if (!prefab || !prefab.TryGetComponent(out T component))
                throw new InvalidOperationException($"{name}.prefab: missing {typeof(T).Name}.");
            return component;
        }

        ValidateAudio(Prefab<FeedbackAudio>("Flight Systems"));
        ValidatePlayer(Prefab<ShapeMotor>("Player"));
    }

    static void ValidateAudio(FeedbackAudio audio)
    {
        var binding = new SerializedObject(audio);
        CheckReferences(binding, "cues");
        var cues = Field(binding, "cues");
        if (!audio.TryGetComponent(out AudioSource source) || !source.enabled ||
            cues.arraySize != Enum.GetValues(typeof(SoundCue)).Length)
            throw new InvalidOperationException($"{Location(binding)}: expected an AudioSource and one clip per SoundCue.");
        foreach (SoundCue cue in Enum.GetValues(typeof(SoundCue)))
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/RollAndStain/Art/Audio/{cue}.wav");
            Expect(binding, $"cues.Array.data[{(int)cue}]", clip);
        }
    }

    static void ValidatePlayer(ShapeMotor player)
    {
        var motor = new SerializedObject(player);
        if (!player.TryGetComponent(out JellyVisuals jelly) || !jelly.enabled ||
            !player.TryGetComponent(out Rigidbody _) || !player.TryGetComponent(out SphereCollider sphere) ||
            !sphere.enabled || sphere.isTrigger || (Field(motor, "surfaces").intValue & 1) == 0)
            throw new InvalidOperationException($"{Location(motor)}: missing player physics or jelly visuals.");
        CheckReferences(new SerializedObject(jelly), "elasticPose", "airSpin");
        CheckReferences(motor, "cube", "sphere");

        void Gel(string field, string finish)
        {
            var shape = (Transform)Field(motor, field).objectReferenceValue;
            var renderer = shape.GetComponentInChildren<MeshRenderer>(true);
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/RollAndStain/Art/Soft Playroom/Materials/{finish}.mat");
            if (!shape.IsChildOf(player.transform) || !renderer || !renderer.enabled ||
                !renderer.TryGetComponent(out MeshFilter mesh) || !mesh.sharedMesh ||
                !material || renderer.sharedMaterial != material)
                throw new InvalidOperationException($"{Location(motor)}: expected {field} mesh with {finish}.");
        }
        Gel("cube", "Tangerine jelly");
        Gel("sphere", "Aquamarine jelly");
    }

    internal static void ValidatePlayroom(Scene scene, Campaign campaign, int stage)
    {
        GameFlow flow = RequiredComponent<GameFlow>(scene);
        var binding = new SerializedObject(flow);
        Expect(binding, "campaign", campaign);
        if (Field(binding, "stageIndex").intValue != stage)
            throw new InvalidOperationException($"{scene.name}: GameFlow must reference stage {stage}.");
        var audio = RequiredComponent<FeedbackAudio>(scene);
        ValidateAudio(audio);
        var hud = RequiredComponent<GameHud>(scene);
        var ui = RequiredComponent<UnityEngine.UIElements.UIDocument>(scene);
        if (audio.gameObject != flow.gameObject || hud.gameObject != flow.gameObject ||
            ui.gameObject != hud.gameObject || !ui.panelSettings || !ui.visualTreeAsset)
            throw new InvalidOperationException($"{scene.name}: incomplete Flight Systems or HUD document.");
        var lighting = new SerializedObject(RequiredComponent<PlayroomLighting>(scene));
        CheckReferences(lighting, "shadowShader", "focus", "lamps", "staticCasters", "movingCasters");
        var walls = new SerializedObject(RequiredComponent<LabWalls>(scene));
        CheckReferences(walls, "viewingCamera", "walls");
        if (stage < 0) return;

        var player = RequiredComponent<ShapeMotor>(scene);
        var camera = RequiredComponent<QuarterCamera>(scene);
        ValidatePlayer(player);
        Expect(binding, "player", player);
        Expect(binding, "view", camera);
        Expect(new SerializedObject(player), "view", camera);
        Expect(lighting, "focus", player.transform);
        Expect(walls, "viewingCamera", camera.transform);
        var view = new SerializedObject(camera);
        Expect(view, "target", player);
        if (!camera.TryGetComponent(out Camera lens) || !lens.enabled)
            throw new InvalidOperationException($"{scene.name}: missing gameplay camera.");
        string id = campaign[stage].Id;
        if (id == Layouts[Layout.FirstMarks].Id)
            RequireWall(view, "framingWall");
        if (id == Layouts[Layout.QuarterTurn].Id)
        {
            RequireWall(walls, "divider");
            Expect(walls, "viewTarget", player.transform);
        }
        var paint = new SerializedObject(RequiredComponent<PaintTrail>(scene));
        Expect(paint, "player", player);
        Expect(paint, "inkMaterial", AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/RollAndStain/Art/Soft Playroom/Materials/Playroom wet pigments.mat"));
        Expect(paint, "flowShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/RollAndStain/Art/Shaders/Paint Flow.shader"));
        CheckReferences(binding, "startPoint");
        ValidateRouteGuide(scene);
        Transform start = (Transform)Field(binding, "startPoint").objectReferenceValue;
        RequireFloor(scene, start.position, "Start");
        ValidateArtwork(scene, "Guide " + id);
        ValidateZones(scene, flow);
    }

    static void RequireWall(SerializedObject owner, string name)
    {
        if (Field(owner, name).objectReferenceValue is not BoxCollider wall ||
            !wall.enabled || wall.isTrigger || !wall.gameObject.activeInHierarchy)
            throw new InvalidOperationException($"{Location(owner)}: invalid {name}.");
    }

    static void ValidateArtwork(Scene scene, string name)
    {
        var panels = Components<MeshRenderer>(scene)
            .Where(r => r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled("_WALL_ART")).ToArray();
        if (panels.Length != 1 || !panels[0].enabled || !panels[0].gameObject.activeInHierarchy)
            throw new InvalidOperationException($"{scene.name}: expected one visible start panel with {name} artwork.");
        Material finish = panels[0].sharedMaterial;
        var rect = finish.GetVector("_WallArtRect");
        if (finish.name != name || finish.GetTexture("_WallArt") is not Texture2D atlas || atlas.mipmapCount != 1 ||
            rect.x >= rect.z || rect.y >= rect.w || rect.x < 0f || rect.y < 0f || rect.z > 1f || rect.w > 1f)
            throw new InvalidOperationException($"{scene.name}: missing or unsafe artwork on {name}.");
    }

    static void ValidateZones(Scene scene, GameFlow flow)
    {
        var zones = Components<StageZone>(scene).ToArray();
        var orders = zones.Where(zone => zone.Kind == ZoneKind.Checkpoint).Select(zone => zone.Order).OrderBy(order => order);
        if (!orders.SequenceEqual(new[] { 1, 2, 3 }) || zones.Length != 5 ||
            zones.Count(zone => zone.Kind == ZoneKind.Finish) != 1 || zones.Count(zone => zone.Kind == ZoneKind.ServiceFloor) != 1)
            throw new InvalidOperationException($"{scene.name}: expected checkpoints 1–3, one exit and one ServiceFloor.");
        foreach (var zone in zones)
        {
            var data = new SerializedObject(zone);
            Expect(data, "flow", flow);
            var box = zone.GetComponent<BoxCollider>();
            if (!zone.isActiveAndEnabled || !box || !box.enabled || box.isTrigger == (zone.Kind == ZoneKind.ServiceFloor))
                throw new InvalidOperationException($"{Location(data)}: inactive or wrong collider for {zone.Kind}.");
            if (zone.Kind == ZoneKind.ServiceFloor)
            {
                if (Mathf.Abs(box.bounds.max.y - ServiceFloor) > FloorTolerance)
                    throw new InvalidOperationException($"{Location(data)}: incorrect service floor height.");
                continue;
            }

            Vector3 feet = box.bounds.center;
            if (zone.Kind == ZoneKind.Checkpoint)
            {
                CheckReferences(data, "spawn", "indicator", "activeMaterial");
                feet.y = zone.Spawn.position.y;
                RequireFloor(scene, zone.Spawn.position, zone.name + "/Spawn");
                if (!box.bounds.Contains(zone.Spawn.position + Vector3.up * .5f))
                    throw new InvalidOperationException($"{Location(data)}: spawn lies outside checkpoint.");
            }
            else
            {
                var door = RequiredComponent<LabExitDoor>(scene);
                Expect(data, "exitDoor", door);
                var exit = new SerializedObject(door);
                CheckReferences(exit, "shutter", "stagingPoint", "interiorPoint");
                if (!door.Shutter.TryGetComponent(out BoxCollider panel) || panel.isTrigger || !panel.enabled ||
                    !panel.gameObject.activeInHierarchy || Field(exit, "liftHeight").floatValue <= 1f ||
                    Vector3.Dot(door.StagingPosition - door.transform.position, door.Forward) >= 0f ||
                    Vector3.Dot(door.InteriorPosition - door.transform.position, door.Forward) <= 0f)
                    throw new InvalidOperationException($"{Location(exit)}: invalid shutter or door path.");
                feet.y = door.transform.position.y;
                RequireFloor(scene, door.StagingPosition, "Exit staging");
                RequireFloor(scene, door.InteriorPosition, "Exit interior");
            }
            if (!box.bounds.Contains(feet + Vector3.up * .5f))
                throw new InvalidOperationException($"{Location(data)}: trigger misses the player.");
            RequireFloor(scene, feet, zone.name);
        }
    }

    internal static void ValidateLab(Scene scene, Campaign campaign)
    {
        var lab = new SerializedObject(RequiredComponent<RenderingLab>(scene));
        CheckReferences(lab, "view", "layout", "panelSettings");
        Expect(lab, "campaign", campaign);
        var specimens = Field(lab, "specimens");
        if (specimens.arraySize != 3)
            throw new InvalidOperationException($"{scene.name}: expected one model per selection button.");
        var roots = new HashSet<GameObject>();
        for (int i = 0; i < specimens.arraySize; i++)
        {
            string model = $"specimens.Array.data[{i}]";
            CheckReferences(lab, model + ".root");
            var root = (GameObject)Field(lab, model + ".root").objectReferenceValue;
            var parts = Field(lab, model + ".parts");
            if (!roots.Add(root) || parts.arraySize == 0 || string.IsNullOrWhiteSpace(Field(lab, model + ".source").stringValue))
                throw new InvalidOperationException($"{scene.name}: incomplete or duplicate model {i}.");
            for (int j = 0; j < parts.arraySize; j++)
            {
                string part = $"{model}.parts.Array.data[{j}]";
                CheckReferences(lab, part + ".filter", part + ".surface", part + ".wire");
                var filter = (MeshFilter)Field(lab, part + ".filter").objectReferenceValue;
                if (!filter.transform.IsChildOf(root.transform) || !filter.TryGetComponent(out MeshRenderer renderer) ||
                    !renderer.sharedMaterial)
                    throw new InvalidOperationException($"{scene.name}: misplaced or unrenderable {part}.");
            }
        }
        CheckReferences(new SerializedObject(RequiredComponent<CourseLighting>(scene)), "depthMaterial", "stageSurfaces");
    }
}
