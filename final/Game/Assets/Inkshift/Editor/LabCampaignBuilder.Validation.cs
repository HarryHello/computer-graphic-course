using System;
using System.Collections.Generic;
using System.Linq;
using Inkshift;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class LabCampaignBuilder
{
    [MenuItem("Inkshift/Validate laboratory routes")]
    public static void ValidateCurrentRoute() => ValidateRouteGuide(SceneManager.GetActiveScene());

    static void ValidateRouteGuide(Scene scene)
    {
        var guides = scene.GetRootGameObjects().Where(obj => obj.name == GuideName).ToArray();
        if (guides.Length != 1)
            throw new InvalidOperationException($"{scene.name}: expected one {GuideName}, found {guides.Length}.");
        Transform routeGuide = guides[0].transform;
        ValidateAnchors(routeGuide);
        Debug.Log($"{scene.name}: validated {routeGuide.childCount} route anchors.");
    }

    static void ValidateAnchors(Transform routeGuide)
    {
        string sceneName = routeGuide.gameObject.scene.name;
        if (routeGuide.childCount == 0)
            throw new InvalidOperationException($"{sceneName}: the route guide is empty.");
        Physics.SyncTransforms();
        foreach (Transform waypoint in routeGuide)
            if (!FloorAt(waypoint, out _))
                throw new InvalidOperationException($"{sceneName}/{waypoint.name}: no supporting surface at {waypoint.position}.");
    }

    static bool FloorAt(Transform waypoint, out BoxCollider floor)
    {
        var hits = Physics.RaycastAll(waypoint.position + Vector3.up * 2, Vector3.down, 3f, 1, QueryTriggerInteraction.Ignore);
        // An additively loaded room may have a platform directly under this room's missing floor.
        var nearest = hits.Where(hit => hit.collider.gameObject.scene == waypoint.gameObject.scene)
                          .OrderBy(hit => hit.distance).FirstOrDefault();
        floor = nearest.collider as BoxCollider;
        return floor && nearest.normal.y > .65f;
    }

    [MenuItem("Inkshift/Validate build scenes")]
    public static void ValidateBuildScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before validating build scenes.");

        Campaign campaign = LoadCampaign(out _);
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

    static void CheckReferences(SerializedObject component, params string[] fields)
    {
        var target = (Component)component.targetObject;
        string path = $"{target.gameObject.scene.name}/{target.name}";
        foreach (string field in fields)
        {
            var property = component.FindProperty(field);
            if (property.isArray)
            {
                if (property.arraySize == 0)
                    throw new InvalidOperationException($"{path}: empty {field}.");
                for (int i = 0; i < property.arraySize; i++)
                    if (!property.GetArrayElementAtIndex(i).objectReferenceValue)
                        throw new InvalidOperationException($"{path}: missing {field}[{i}] reference.");
            }
            else if (!property.objectReferenceValue)
                throw new InvalidOperationException($"{path}: missing {field} reference.");
        }
    }

    static void ValidatePlayroom(Scene scene, Campaign campaign, int stage)
    {
        GameFlow flow = RequiredComponent<GameFlow>(scene);
        var binding = new SerializedObject(flow);
        if (binding.FindProperty("campaign").objectReferenceValue != campaign || binding.FindProperty("stageIndex").intValue != stage)
            throw new InvalidOperationException($"{scene.name}: GameFlow must reference {campaign.name}, stage {stage}.");
        var lighting = new SerializedObject(RequiredComponent<PlayroomLighting>(scene));
        CheckReferences(lighting, "shadowShader", "focus", "lamps", "staticCasters", "movingCasters");
        CheckReferences(new SerializedObject(RequiredComponent<LabWalls>(scene)), "viewingCamera", "walls");
        if (stage < 0) return;

        CheckReferences(binding, "player", "view", "startPoint");
        ValidateRouteGuide(scene);
        string guideName = "Guide " + campaign[stage].Id;
        var panels = Components<MeshRenderer>(scene)
            .Where(r => r.sharedMaterial && r.sharedMaterial.name == guideName).ToArray();
        if (panels.Length != 1 || !panels[0].enabled || !panels[0].gameObject.activeInHierarchy ||
            !panels[0].sharedMaterial.IsKeywordEnabled("_WALL_ART") || !panels[0].sharedMaterial.GetTexture("_WallArt"))
            throw new InvalidOperationException($"{scene.name}: expected one visible start panel with {guideName} artwork.");
        var zones = Components<StageZone>(scene).ToArray();
        var orders = zones.Where(zone => zone.Kind == ZoneKind.Checkpoint).Select(zone => zone.Order).OrderBy(order => order);
        if (!orders.SequenceEqual(new[] { 1, 2, 3 }) || zones.Count(zone => zone.Kind == ZoneKind.Finish) != 1)
            throw new InvalidOperationException($"{scene.name}: expected checkpoints 1–3 and one exit.");
        foreach (StageZone zone in zones)
        {
            var collider = zone.GetComponent<BoxCollider>();
            if (!zone.isActiveAndEnabled || !collider || !collider.enabled || new SerializedObject(zone).FindProperty("flow").objectReferenceValue != flow)
                throw new InvalidOperationException($"{scene.name}/{zone.name}: inactive zone, missing collider or incorrect GameFlow.");
            if (zone.Kind == ZoneKind.Checkpoint && (!collider.isTrigger || !zone.Spawn))
                throw new InvalidOperationException($"{scene.name}/{zone.name}: missing checkpoint trigger or spawn.");
            if (zone.Kind == ZoneKind.Finish && (!collider.isTrigger || !zone.ExitDoor || !zone.ExitDoor.Shutter))
                throw new InvalidOperationException($"{scene.name}/{zone.name}: missing exit trigger or shutter.");
        }
    }

    static void ValidateLab(Scene scene, Campaign campaign)
    {
        var lab = new SerializedObject(RequiredComponent<RenderingLab>(scene));
        CheckReferences(lab, "view", "layout", "panelSettings");
        if (lab.FindProperty("campaign").objectReferenceValue != campaign || lab.FindProperty("specimens").arraySize != 3)
            throw new InvalidOperationException($"{scene.name}: expected the campaign and one model per selection button.");
        CheckReferences(new SerializedObject(RequiredComponent<CourseLighting>(scene)), "depthMaterial", "stageSurfaces");
    }
}
