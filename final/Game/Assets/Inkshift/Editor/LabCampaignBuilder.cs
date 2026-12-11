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
using Object = UnityEngine.Object;

// Rebuilds the authored campaign while retaining each scene's player, camera and flow objects.
public static class LabCampaignBuilder
{
    const string SceneDir = "Assets/Inkshift/Scenes/";
    const float ServiceFloor = -4.8f;
    const float TreadThickness = .42f;
    const float TreadOffset = .26f;
    const float PortalHalfWidth = 2.04f;
    const float PortalHeight = 3.38f;
    static readonly string[] Scenes = { "FirstMarks", "Slipstream", "QuarterTurn", "Cloudline" };
    static readonly Vector3[] Exits = { new(3, 0, 65.5f), new(13, 0, 94.3f), new(1.5f, 0, 68.05f), new(-11.5f, 2.1f, 89.5f) };
    static readonly Dictionary<string, Material> materials = new();
    static Transform course, markers, guide;
    static GameFlow flow;
    static int guideIndex;
    static Mesh arrow;
    static int platformCount, checkpointCount;
    static readonly List<Vector3> route = new();

    [MenuItem("Inkshift/Rebuild laboratory campaign (all scenes)")]
    public static void RebuildCampaign() => Rebuild(new[] { 0, 1, 2, 3 }, true, true);

    [MenuItem("Inkshift/Rebuild remaining laboratory routes and title")]
    public static void RebuildRemainingRoutes() => Rebuild(new[] { 1, 2, 3 }, true, true);

    [MenuItem("Inkshift/Rebuild route/First Marks")]
    public static void RebuildFirstMarks() => Rebuild(new[] { 0 }, false, false);

    [MenuItem("Inkshift/Rebuild route/Slipstream")]
    public static void RebuildSlipstream() => Rebuild(new[] { 1 }, false, false);

    [MenuItem("Inkshift/Rebuild route/Quarter Turn")]
    public static void RebuildQuarterTurn() => Rebuild(new[] { 2 }, false, false);

    [MenuItem("Inkshift/Rebuild route/Transfer Wing")]
    public static void RebuildTransferWing() => Rebuild(new[] { 3 }, false, false);

    [MenuItem("Inkshift/Rebuild laboratory title")]
    public static void RebuildTitle() => Rebuild(Array.Empty<int>(), true, false);

    static void Rebuild(int[] stages, bool title, bool campaign)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before rebuilding.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save all open scenes before rebuilding.");

        foreach (int index in stages)
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneDir + Scenes[index] + ".unity"))
                throw new InvalidOperationException("Missing route scene " + Scenes[index] + ".");
        if (title && !AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneDir + "InkshiftTitle.unity"))
            throw new InvalidOperationException("Missing title scene.");

        SoftPlayroomArt.MakeMaterials(materials);
        arrow = SoftPlayroomArt.Arrow();
        foreach (int index in stages) BuildStage(index);
        if (title) BuildTitle();
        if (campaign) UpdateCampaign();
        AssetDatabase.SaveAssets();
        Debug.Log("Selected laboratory scenes rebuilt and saved. Use Inkshift/Validate laboratory routes for checks.");
    }

    static void BuildStage(int index)
    {
        var scene = EditorSceneManager.OpenScene(SceneDir + Scenes[index] + ".unity");
        flow = Object.FindFirstObjectByType<GameFlow>();
        var player = Object.FindFirstObjectByType<ShapeMotor>();
        var camera = Object.FindFirstObjectByType<QuarterCamera>();
        var ink = Object.FindFirstObjectByType<PaintTrail>();
        if (!flow || !player || !camera || !ink)
            throw new InvalidOperationException(scene.name + " is missing its shared gameplay objects.");
        ConfigureLook(player, camera, ink, index);
        var keep = new HashSet<GameObject> { flow.transform.root.gameObject, player.transform.root.gameObject,
            camera.transform.root.gameObject, ink.transform.root.gameObject };
        foreach (var root in scene.GetRootGameObjects())
            if (!keep.Contains(root)) Object.DestroyImmediate(root);

        var lab = Group("Laboratory", null, Vector3.zero);
        course = Group("Course", null, Vector3.zero);
        markers = Group("Route Markers", null, Vector3.zero);
        guide = Group("Route Guide (ordered test anchors)", null, Vector3.zero);
        guideIndex = platformCount = checkpointCount = 0;
        route.Clear();
        float centreX = new[] { 6.5f, 2f, -1.5f, 1f }[index];
        float halfWidth = new[] { 13f, 18f, 23.5f, 19.5f }[index];
        var start = Group("Start", markers, index == 1 ? V(-9, 0, 0) : V(0, 0, 0));
        var properties = new SerializedObject(flow);
        properties.FindProperty("startPoint").objectReferenceValue = start;
        properties.FindProperty("startAsBall").boolValue = false;
        properties.FindProperty("deathHeight").floatValue = ServiceFloor - 2f;
        properties.ApplyModifiedPropertiesWithoutUndo();
        BindShutterAudio(flow.GetComponent<FeedbackAudio>());
        BoxCollider divider = null;
        switch (index)
        {
            case 0: FirstMarks(); break;
            case 1: Slipstream(); break;
            case 2: divider = QuarterTurn(); break;
            case 3: TransferWing(); break;
        }
        Vector3 exit = Exits[index];
        Exit(exit, arrivesBall: index == 1);
        BuildRoom(lab, camera.transform, centreX, halfWidth, -10f, exit.z - .02f, index, exit, divider, player.transform);
        Physics.SyncTransforms();
        AddJumpMarkers();
        int missed = CheckAnchors(false);
        float distance = 0;
        for (int i = 1; i < route.Count; i++) distance += Vector3.Distance(route[i - 1], route[i]);
        Debug.Log($"{scene.name}: {platformCount} traversable surfaces, {checkpointCount} checkpoints, " +
                  $"{distance:F0} m between ordered anchors, {missed} anchors without a supporting surface.");
        if (missed != 0) throw new InvalidOperationException(scene.name + " has unsupported route anchors.");
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save " + scene.name + ".");
    }

    static void ConfigureLook(ShapeMotor player, QuarterCamera camera, PaintTrail ink, int index)
    {
        var motor = new SerializedObject(player);
        var cube = (Transform)motor.FindProperty("cube").objectReferenceValue;
        var sphere = (Transform)motor.FindProperty("sphere").objectReferenceValue;
        Material amber = materials["Gel cube"], aqua = materials["Gel ball"];
        Material wet = materials["Ink"];
        if (!cube || !sphere || !amber || !aqua || !wet) throw new InvalidOperationException("Missing laboratory player or paint material.");
        foreach (var renderer in cube.GetComponentsInChildren<MeshRenderer>(true))
        {
            renderer.sharedMaterial = amber;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        foreach (var renderer in sphere.GetComponentsInChildren<MeshRenderer>(true))
        {
            renderer.sharedMaterial = aqua;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        var paint = new SerializedObject(ink); paint.FindProperty("inkMaterial").objectReferenceValue = wet;
        paint.ApplyModifiedPropertiesWithoutUndo();
        var framing = new SerializedObject(camera);
        framing.FindProperty("distance").floatValue = index == 1 || index == 3 ? 7.5f : 6.9f;
        framing.FindProperty("height").floatValue = index == 1 || index == 3 ? 6.4f : 5.9f;
        framing.FindProperty("lookAhead").floatValue = index == 0 ? 2.35f : 2.7f;
        framing.FindProperty("fieldOfView").floatValue = index == 2 ? 57.2f : 61.7f;
        framing.ApplyModifiedPropertiesWithoutUndo();
    }

    static void FirstMarks()
    {
        Deck("Arrival", 0, 0, 0, 6.4f, 8);
        Barrier("Arrival paint wall", -3.05f, 0, 0, .25f, 2.5f, 6);
        Way(0, 0, 0, 0, false, 0, "roll forward");
        Deck("Measuring beam", 0, 0, 8, 1.65f, 8); Way(0, 0, 10, 0, false, 0, "one-metre cube steps");
        Deck("Measuring station", 0, 0, 15, 6, 6); Checkpoint(0, 0, 15, 0, 1, "Line up the two jumps ahead.");
        Arrow(0, 0, 16.6f, 0, false); Way(0, 0, 16, 0, false, 0, "align for stepping stones");
        Deck("Stone A", 0, 0, 21, 3.2f, 3); Way(0, 0, 21, 0, false, 1, "jump");
        Deck("Stone B", 2, 0, 25.4f, 3.2f, 3); Way(2, 0, 25.4f, 0, false, 2, "jump and steer right");
        Deck("Brake station", 3, 0, 30, 6, 6); Checkpoint(3, 0, 30, 1, 2, "Turn right for the narrow bridge.");
        Arrow(4.5f, 0, 30, 1, false); Way(4, 0, 30, 1, false, 0, "turn east");
        Deck("East beam", 8.5f, 0, 30, 5, 1.8f); Way(8.5f, 0, 30, 1, false, 0, "cross beam");
        Deck("East turn", 14, 0, 30, 6, 6); Arrow(14, 0, 31.5f, 0, false); Way(14, 0, 31, 0, false, 0, "turn north");
        Deck("North stone A", 14, 0, 35.8f, 3.4f, 3); Way(14, 0, 35.8f, 0, false, 1, "jump");
        Deck("North stone B", 14, 0, 40.5f, 3.4f, 3.2f); Way(14, 0, 40.5f, 0, false, 1, "jump");
        Deck("West turn", 14, 0, 45.5f, 6, 7); Arrow(12.4f, 0, 45.5f, 3, false); Way(13, 0, 45.5f, 3, false, 0, "turn west");
        Deck("West beam", 8.5f, 0, 45.5f, 5, 1.8f); Way(8.5f, 0, 45.5f, 3, false, 0, "brake on beam");
        Deck("Final rest", 3, 0, 45.5f, 6, 6); Checkpoint(3, 0, 45.5f, 0, 3, "The exit is past two more jumps.");
        Arrow(3, 0, 47, 0, false); Way(3, 0, 47, 0, false, 0, "face final stones");
        Deck("Final stone A", 3, 0, 52, 3.4f, 3); Way(3, 0, 52, 0, false, 2, "double jump if needed");
        Deck("Final stone B", 3, 0, 56.6f, 3.4f, 3); Way(3, 0, 56.6f, 0, false, 1, "jump");
        Deck("Exit corridor", 3, 0, 63, 5.2f, 10); Arrow(3, 0, 60.5f, 0, false);
        Way(3, 0, 61, 0, false, 1, "enter corridor");
    }

    static void Slipstream()
    {
        Deck("Acceleration bay", -9, 0, 0, 6, 10);
        Barrier("Acceleration bay paint wall", -11.9f, 0, 0, .25f, 2.5f, 7);
        Way(-9, 0, 0, 0, true, 0, "switch to ball");
        Deck("Runway", -9, 0, 10, 5, 10); Checkpoint(-9, 0, 9, 0, 1, "Switch to the ball and build speed through the dip.");
        Arrow(-9, 0, 12, 0, false); Way(-9, 0, 13, 0, true, 0, "accelerate downhill");
        Ramp("Downhill", V(-9, 0, 15), V(-9, -2, 23), 5);
        Deck("Valley", -9, -2, 24.5f, 5, 3); Way(-9, -2, 24.5f, 0, true, 0, "hold speed in valley");
        Ramp("First launch", V(-9, -2, 26), V(-9, 3.8f, 34), 5, launch: true);
        Deck("Launch landing", -9, 0, 48.5f, 6, 7); Way(-9, 0, 48.5f, 0, true, 0, "ride the ramp to the landing");
        Deck("Brake platform", -9, 0, 55, 6, 6, 1); Checkpoint(-9, 0, 55, 1, 2, "Switch to cube to stop, then turn right.");
        LandingWall("First launch backstop", -9, 58, 6);
        Arrow(-7.5f, 0, 55, 1, false); Way(-8, 0, 55, 1, false, 0, "brake and turn east");
        Deck("Brake beam", -3, 0, 55, 6, 1.8f); Way(-3, 0, 55, 1, false, 0, "cross beam");
        Deck("Brake stone A", 2.8f, 0, 55, 4, 4, 1); Way(2.8f, 0, 55, 1, false, 1, "small jump");
        Deck("Brake stone B", 8, 0, 55, 4, 4, 1); Way(8, 0, 55, 1, false, 1, "small jump");
        Deck("Second launch rest", 13, 0, 55, 6, 6); Checkpoint(13, 0, 55, 0, 3, "Face forward, switch to ball, and use the ramp.");
        Arrow(13, 0, 56.5f, 0, false); Way(13, 0, 56, 0, true, 0, "turn north and accelerate");
        Deck("Second runway", 13, 0, 62, 4.8f, 8); Way(13, 0, 63, 0, true, 0, "keep speed");
        Ramp("Second launch", V(13, 0, 66), V(13, 4.5f, 73), 4.8f, launch: true);
        Deck("Exit corridor", 13, 0, 90.4f, 5.2f, 12.8f); Way(13, 0, 88, 0, true, 0, "land and enter corridor");
    }

    static BoxCollider QuarterTurn()
    {
        Deck("Compass start", 0, 0, 0, 6, 8);
        Barrier("Compass paint wall", -2.9f, 0, 0, .25f, 2.5f, 6);
        Way(0, 0, 0, 0, false, 0, "head north");
        Deck("North beam", 0, 0, 8, 1.8f, 8); Way(0, 0, 10, 0, false, 0, "cross north");
        Deck("East junction", 0, 0, 15, 6, 6, 1); Arrow(1.5f, 0, 15, 1, false); Way(1, 0, 15, 1, false, 0, "turn east");
        Deck("East beam", 5, 0, 15, 4, 1.8f); Way(5, 0, 15, 1, false, 0, "cross east beam");
        Deck("East stone", 10, 0, 15, 3.2f, 3.2f, 1); Way(10, 0, 15, 1, false, 1, "jump east");
        Deck("North junction", 16, 0, 15, 6, 7); Checkpoint(16, 0, 15, 0, 1, "Turn north and cross the stepping stones.");
        Way(16, 0, 15, 1, false, 1, "jump to the north junction");
        Arrow(16, 0, 16.7f, 0, false); Way(16, 0, 17, 0, false, 0, "turn north");
        Deck("North stone A", 16, 0, 21.5f, 3.2f, 3.2f); Way(16, 0, 21.5f, 0, false, 1, "jump");
        Deck("North stone B", 16, 0, 26.35f, 3.2f, 3.2f); Way(16, 0, 26.35f, 0, false, 1, "jump");
        Deck("West junction", 16, 0, 33, 7, 7, 3); Way(16, 0, 33, 0, false, 1, "jump to the west junction");
        Arrow(14.3f, 0, 33, 3, false); Way(15, 0, 33, 3, false, 0, "turn west");
        Deck("West beam", 10.45f, 0, 33, 4.1f, 1.8f); Way(10.45f, 0, 33, 3, false, 0, "cross west beam");
        foreach (float x in new[] { 5.4f, .5f, -4.5f }) { Deck("West stone", x, 0, 33, 3.2f, 3.2f, 3); Way(x, 0, 33, 3, false, 1, "jump west"); }
        Deck("South junction", -11, 0, 33, 7, 7); Checkpoint(-11, 0, 33, 2, 2, "Turn south and follow the inside of the divider.");
        Way(-11, 0, 33, 3, false, 1, "jump to the south junction");
        Arrow(-11, 0, 31.5f, 2, false); Way(-11, 0, 31.5f, 2, false, 0, "turn south");
        Deck("South beam", -11, 0, 26.8f, 1.8f, 5.4f); Way(-11, 0, 26.8f, 2, false, 0, "cross south beam");
        Deck("South stone", -11, 0, 21.1f, 3.2f, 3.2f, 3); Way(-11, 0, 21.1f, 2, false, 1, "jump south");
        Arrow(-11.5f, 0, 21.1f, 3, false); Way(-11.5f, 0, 21.1f, 3, false, 0, "turn west");
        Deck("Return junction", -19.7f, 0, 21.1f, 7, 6); Checkpoint(-19.7f, 0, 21.1f, 0, 3, "Face north for the outer return.");
        Way(-19.7f, 0, 21.1f, 3, false, 2, "double jump around the divider");
        Arrow(-19.7f, 0, 22.15f, 0, false); Way(-19.7f, 0, 22.1f, 0, false, 0, "turn north");
        Deck("Return beam", -19.7f, 0, 28.6f, 1.8f, 9); Way(-19.7f, 0, 29.8f, 0, false, 0, "cross return beam");
        Deck("Return stone A", -19.7f, 0, 36.05f, 3.2f, 3.2f); Way(-19.7f, 0, 36.05f, 0, false, 1, "jump");
        Deck("Return stone B", -19.7f, 0, 40.6f, 3.2f, 3.2f); Way(-19.7f, 0, 40.6f, 0, false, 1, "jump");
        Deck("Final junction", -19.7f, 0, 47.05f, 6, 7, 1); Way(-19.7f, 0, 47.05f, 0, false, 1, "jump past the divider");
        Arrow(-18.2f, 0, 47.05f, 1, false); Way(-18.7f, 0, 47.05f, 1, false, 0, "turn east");
        Deck("Final east beam", -14.35f, 0, 47.05f, 4.7f, 1.8f); Way(-14.35f, 0, 47.05f, 1, false, 0, "cross east");
        Deck("Final stone A", -9, 0, 47.05f, 3.2f, 3.2f, 1); Way(-9, 0, 47.05f, 1, false, 1, "jump");
        Deck("Final stone B", -4.4f, 0, 47.05f, 3.2f, 3.2f, 1); Way(-4.4f, 0, 47.05f, 1, false, 1, "jump");
        Deck("Exit approach", 1.5f, 0, 47.05f, 5, 6); Way(1.5f, 0, 47.05f, 1, false, 1, "jump to the exit approach");
        Arrow(1.5f, 0, 48.55f, 0, false); Way(1.5f, 0, 48.05f, 0, false, 0, "turn north");
        Deck("Exit stone A", 1.5f, 0, 53.05f, 3.4f, 3); Way(1.5f, 0, 53.05f, 0, false, 1, "jump");
        Deck("Exit stone B", 1.5f, 0, 57.55f, 3.4f, 3); Way(1.5f, 0, 57.55f, 0, false, 1, "jump");
        Deck("Exit corridor", 1.5f, 0, 65.55f, 5.2f, 10); Way(1.5f, 0, 63.55f, 0, false, 1, "enter corridor");

        return SwitchbackDivider();
    }

    static void TransferWing()
    {
        Deck("Transfer arrival", 0, 0, 0, 6, 8);
        Barrier("Transfer paint wall", -2.9f, 0, 0, .25f, 2.5f, 6);
        Way(0, 0, 0, 0, false, 0, "head north");
        Deck("Precision beam", 0, 0, 8, 1.65f, 8); Way(0, 0, 10, 0, false, 0, "cross beam");
        Deck("Transfer stone A", 0, 0, 18, 3.2f, 3); Way(0, 0, 18, 0, false, 2, "double jump");
        Deck("Transfer stone B", 1.8f, 0, 22, 3.2f, 3.2f); Way(1.8f, 0, 22, 0, false, 1, "jump and steer");
        Deck("Transfer rest", 2, 0, 25.5f, 6, 3.8f); Checkpoint(2, 0, 25.5f, 1, 1, "Turn right, then prepare to build ball speed.");
        Arrow(3.5f, 0, 25.5f, 1, false); Way(3, 0, 25.5f, 1, false, 0, "turn east");
        Deck("Transfer beam", 8, 0, 25.5f, 6, 1.8f); Way(8, 0, 25.5f, 1, false, 0, "cross beam");
        Deck("Runway turn", 14, 0, 25.5f, 6, 7); Arrow(14, 0, 27.3f, 0, false); Way(14, 0, 27, 0, true, 0, "turn north, switch to ball");
        Deck("Transfer runway", 14, 0, 34, 5, 10); Way(14, 0, 36, 0, true, 0, "accelerate");
        Ramp("Transfer launch", V(14, 0, 39), V(14, 4.6f, 47), 5, launch: true);
        Deck("Transfer landing", 14, 0, 61, 6, 6); Way(14, 0, 61, 0, true, 0, "land from ramp");
        Deck("Switchback rest", 14, 0, 66.5f, 6, 5, 3); Checkpoint(14, 0, 66.5f, 3, 2, "Switch to cube to stop, then turn west.");
        LandingWall("Transfer launch backstop", 14, 69, 6);
        Arrow(12.5f, 0, 66.5f, 3, false); Way(13, 0, 66.5f, 3, false, 0, "brake and turn west");
        foreach (float x in new[] { 9f, 4f, -1f, -6f }) { Deck("Switchback stone", x, 0, 66.5f, 3.4f, 3.4f, 3); Way(x, 0, 66.5f, 3, false, 1, "jump west"); }
        Deck("Climb rest", -11.5f, 0, 66.5f, 7, 7); Checkpoint(-11.5f, 0, 66.5f, 0, 3, "The final platforms rise; use the second jump if needed.");
        Arrow(-11.5f, 0, 68, 0, false); Way(-11.5f, 0, 67.5f, 0, false, 0, "turn north");
        Deck("Climb A", -11.5f, .7f, 72, 3.4f, 3); Way(-11.5f, .7f, 72, 0, false, 1, "jump up");
        Deck("Climb B", -11.5f, 1.4f, 76.2f, 3.4f, 3); Way(-11.5f, 1.4f, 76.2f, 0, false, 1, "jump up");
        Deck("Climb C", -11.5f, 2.1f, 80.4f, 3.4f, 3); Way(-11.5f, 2.1f, 80.4f, 0, false, 1, "jump up");
        Deck("Exit corridor", -11.5f, 2.1f, 87.2f, 5.2f, 9.6f); Way(-11.5f, 2.1f, 86, 0, false, 1, "enter corridor");
    }

    static void Deck(string name, float x, float top, float z, float width, float length, int heading = -1)
    {
        Vector3 centre = V(x, top, z);
        Tread(name, centre, Quaternion.identity, width, length);
        bool eastWest = heading < 0 ? length < 2.5f && width >= 4f : (heading & 1) == 1;
        DeckInlays(centre, eastWest, eastWest ? length : width, eastWest ? width : length);
        if (width >= 4.6f && length >= 3.8f && platformCount % 3 != 0)
            FoamTrestle(centre, width, length);
    }

    static void FoamTrestle(Vector3 centre, float width, float length)
    {
        float floor = course.parent ? -1.04f : ServiceFloor;
        float upper = centre.y - .46f;
        float height = upper - floor;
        if (height < .35f)
            return;

        var trestle = Group("Violet trestle", course, V(centre.x, floor, centre.z + length * .18f));
        float halfSpan = width * .29f;
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 bottom = V(side * halfSpan, .18f, 0);
            Vector3 top = V(side * halfSpan * .90f, height, 0);
            FoamBrace("Rounded leg", trestle, bottom, top, .31f, .34f);
            SoftPlayroomArt.Cushion("Rubber foot", trestle, bottom - Vector3.up * .105f,
                V(.58f, .15f, .61f), materials["Steel"], .082f, .027f);
            if (height > 2.3f)
                FoamBrace("Diagonal brace", trestle, V(side * halfSpan * .94f, .66f, side * .075f),
                    V(-side * halfSpan * .86f, height - .36f, side * .075f), .16f, .19f);
        }
        SoftPlayroomArt.Cushion("Trestle cap", trestle, V(0, height, 0),
            V(width * .70f, .22f, .76f), materials["Frame"], .15f, .047f);
    }

    static void FoamBrace(string name, Transform parent, Vector3 from, Vector3 to, float width, float depth)
    {
        Vector3 delta = to - from;
        SoftPlayroomArt.Cushion(name, parent, (from + to) * .5f, V(width, delta.magnitude, depth),
            materials["Frame"], .065f, .031f, Quaternion.FromToRotation(Vector3.up, delta.normalized));
    }

    static void DeckInlays(Vector3 centre, bool eastWest, float width, float length)
    {
        if (width < 3.6f || length < 3.6f)
            return;

        Vector3 along = eastWest ? Vector3.right : Vector3.forward;
        Vector3 across = eastWest ? Vector3.forward : Vector3.right;
        Quaternion orientation = eastWest ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;
        foreach (int side in new[] { -1, 1 })
        foreach (int end in new[] { -1, 1 })
        {
            Vector3 position = centre + across * (side * (width * .5f - .28f)) +
                along * (end * (length * .5f - .64f)) + Vector3.up * .005f;
            var mark = SoftPlayroomArt.Cushion("Inset lane mark", course, position, V(.153f, .022f, .69f),
                materials["Cyan"], .072f, .008f, orientation);
            mark.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static Transform Tread(string name, Vector3 topCentre, Quaternion rotation, float width, float length)
    {
        platformCount++;
        var tread = Block(name, course, topCentre - rotation * Vector3.up * TreadOffset,
            V(width, TreadThickness, length), materials["Frame"], true);
        tread.transform.localRotation = rotation;
        tread.GetComponent<MeshRenderer>().enabled = false;
        var collider = tread.GetComponent<BoxCollider>();
        collider.center = V(0, (TreadOffset - .24f) / TreadThickness, 0);
        collider.size = V(1, .48f / TreadThickness, 1);
        PlaceDeckPlates(tread.transform, width, length);
        return tread.transform;
    }

    static void Ramp(string name, Vector3 from, Vector3 to, float width, bool launch = false)
    {
        Vector3 along = to - from;
        Quaternion rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
        float length = along.magnitude;
        var ramp = Tread(name, (from + to) * .5f, rotation, width, length);
        if (!launch) return;
        ramp.gameObject.AddComponent<LaunchRamp>();
        var inlays = SoftPlayroomArt.Units(ramp, "Takeoff inlays");
        for (int i = 0; i < 3; i++)
            SoftPlayroomArt.Cushion("Apricot takeoff stripe", inlays,
                V(0, TreadOffset + .006f, length * .5f - (.46f + i * .40f)),
                V(width * .65f, .022f, .17f), materials["Amber"], .083f, .008f);
    }

    static void LandingWall(string name, float x, float z, float width)
    {
        var wall = Wall(name, course, V(x, 1.55f, z), Vector3.back, width, 3.1f, materials["Frame"]);
        PanelWall(wall, materials["Partition lilac"], bothSides: true);
        var surface = SoftPlayroomArt.Units(wall, "Backstop accents");
        SoftPlayroomArt.Visual("Apricot braking strip", surface, V(0, .83f, .184f),
            Quaternion.identity, SoftPlayroomArt.Box(width - .72f, .13f, .032f, .064f, .01f), materials["Amber"]);
    }

    static void Checkpoint(float x, float y, float z, int heading, int order, string message)
    {
        checkpointCount++;
        var ring = SoftPlayroomArt.Visual("Checkpoint ring", markers, V(x, y + .014f, z),
            Quaternion.Euler(-90, 0, 0), SoftPlayroomArt.Ring(), materials["Checkpoint idle"]);
        ring.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        DrawArrow(V(x, y, z), heading, false);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 local = Quaternion.Euler(0, heading * 90, 0) * V(side * 1.42f, 0, 0);
            SoftPlayroomArt.Cushion("Checkpoint post", markers, V(x, y + .19f, z) + local,
                V(.291f, .38f, .291f), materials["Frame"], .074f, .039f);
            SoftPlayroomArt.Cushion("Checkpoint cap", markers, V(x, y + .433f, z) + local,
                V(.395f, .204f, .395f), materials["Post cap"], .091f, .055f);
        }
        var zone = Group("Checkpoint " + order, markers, V(x, y + .55f, z));
        var box = zone.gameObject.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = V(2.7f, 1.5f, 2.7f);
        var spawn = Group("Respawn (faces next section)", zone, V(0, -.55f, 0));
        spawn.rotation = Quaternion.Euler(0, heading * 90, 0);
        var stage = zone.gameObject.AddComponent<StageZone>();
        var s = new SerializedObject(stage);
        s.FindProperty("flow").objectReferenceValue = flow;
        s.FindProperty("kind").enumValueIndex = (int)ZoneKind.Checkpoint;
        s.FindProperty("checkpointOrder").intValue = order;
        s.FindProperty("spawn").objectReferenceValue = spawn;
        s.FindProperty("indicator").objectReferenceValue = ring.GetComponent<MeshRenderer>();
        s.FindProperty("activeMaterial").objectReferenceValue = materials["Checkpoint"];
        s.FindProperty("message").stringValue = message;
        s.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Exit(Vector3 threshold, bool arrivesBall)
    {
        var root = Group("Finish door", markers, threshold);
        var vestibule = Block("Vestibule floor", root, V(0, -.24f, 4f), V(5.2f, .48f, 3f), materials["Deck"], true);
        vestibule.GetComponent<MeshRenderer>().enabled = false;
        SoftPlayroomArt.Cushion("Inner landing pad", root, V(0, -.18f, 4f), V(5.2f, .36f, 3f),
            materials["Deck"], .23f, .07f);
        foreach (int side in new[] { -1, 1 })
        {
            Block("Vestibule side", root, V(side * 2.49f, 1.7f, 2.76f), V(.20f, 3.4f, 5.25f), materials["Partition lilac"], true);
            var post = Block(side < 0 ? "Left jamb" : "Right jamb", root, V(side * 1.86f, 1.7f, -.10f),
                V(.45f, 3.4f, .44f), materials["Steel"], true);
            post.GetComponent<MeshRenderer>().enabled = false;
            SoftPlayroomArt.Visual("Rounded roller guide", root, V(side * 1.91f, 1.70f, -.12f),
                Quaternion.identity, SoftPlayroomArt.Box(.52f, 3.44f, .53f, .22f, .097f), materials["Steel"]);
            SoftPlayroomArt.Visual("Mint door endcap", root, V(side * 1.92f, 2.76f, -.41f), Quaternion.identity,
                SoftPlayroomArt.Box(.145f, .32f, .043f, .069f, .016f), materials["Checkpoint"]);
        }
        Block("Vestibule back", root, V(0, 1.7f, 5.45f), V(5.2f, 3.4f, .18f), materials["Partition mint"], true);
        SoftPlayroomArt.Visual("Violet roller header", root, V(0, 3.49f, -.21f), Quaternion.identity,
            SoftPlayroomArt.Box(4.52f, .66f, .77f, .247f, .121f), materials["Frame"]);
        SoftPlayroomArt.Visual("Door indicator", root, V(0, 3.49f, -.610f), Quaternion.identity,
            SoftPlayroomArt.Box(.94f, .084f, .045f, .041f, .016f), materials["Checkpoint"]);
        var shutter = Group("Moving shutter", root, V(0, 1.65f, 0));
        shutter.gameObject.AddComponent<BoxCollider>().size = V(3.26f, 3.3f, .18f);
        SoftPlayroomArt.Visual("Foam roller backing", shutter, V(0, 0, .044f), Quaternion.identity,
            SoftPlayroomArt.Box(3.245f, 3.277f, .071f, .083f, .023f), materials["Steel"]);
        Mesh roller = SoftPlayroomArt.Box(3.243f, .247f, .165f, .108f, .062f);
        for (int rib = 0; rib < 13; rib++)
            SoftPlayroomArt.Visual("Roller cushion", shutter, V(0, (rib - 6) * .252f, -.018f),
                Quaternion.identity, roller, materials["Shutter"]);
        SoftPlayroomArt.Cushion("Vestibule diffuser", root, V(0, 3.16f, 4.15f),
            V(2.2f, .12f, .28f), materials["Opal"], .13f, .049f);
        Spot(root, V(-1.58f, 3.05f, -1.42f), V(.35f, 1.2f, .03f),
            SoftPlayroomArt.Tint("ffe3b8"), 13f, 8f, 80f);
        Spot(root, V(0, 3.04f, 4.1f), V(0, .05f, 1.4f),
            SoftPlayroomArt.Tint("c2f2db"), 19f, 7f, 78f);
        var staging = Group("Staging point", root, V(0, 0, -1.55f));
        var inside = Group("Interior point", root, V(0, 0, 3.25f));
        var door = root.gameObject.AddComponent<LabExitDoor>(); door.Configure(shutter, staging, inside, 3.5f);
        var trigger = Group("Finish trigger", root, V(0, .65f, -2.05f));
        var box = trigger.gameObject.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = V(5.2f, 1.8f, .65f);
        var stage = trigger.gameObject.AddComponent<StageZone>();
        var s = new SerializedObject(stage);
        s.FindProperty("flow").objectReferenceValue = flow;
        s.FindProperty("kind").enumValueIndex = (int)ZoneKind.Finish;
        s.FindProperty("exitDoor").objectReferenceValue = door;
        s.ApplyModifiedPropertiesWithoutUndo();
        Way(threshold.x, threshold.y, threshold.z - 2.15f, 0, arrivesBall, 0, "finish trigger");
    }

    static void Way(float x, float y, float z, int heading, bool ball, int jumps, string action)
    {
        var item = Group($"{++guideIndex:00} | {(ball ? "BALL" : "CUBE")} | H{heading} | J{jumps} | {action}",
            guide, V(x, y + .08f, z));
        item.rotation = Quaternion.Euler(0, heading * 90, 0);
        route.Add(V(x, y, z));
    }

    static void Arrow(float x, float y, float z, int heading, bool launch)
    {
        Vector3 position = V(x, y, z);
        if (!launch)
            foreach (Transform mark in markers)
                if (mark.TryGetComponent<StageZone>(out var zone) && zone.Kind == ZoneKind.Checkpoint &&
                    (zone.Spawn.position - position).sqrMagnitude < 2.89f &&
                    Vector3.Dot(zone.Spawn.forward, Quaternion.Euler(0, heading * 90, 0) * Vector3.forward) > .98f)
                    return;
        DrawArrow(position, heading, launch);
    }

    static void DrawArrow(Vector3 position, int heading, bool launch)
    {
        Quaternion direction = Quaternion.Euler(0, heading * 90 + 180, 0) * Quaternion.Euler(-90, 0, 0);
        var art = SoftPlayroomArt.Visual(launch ? "Launch arrow" : "Route arrow", markers, position + Vector3.up * .015f,
            direction, arrow, materials[launch ? "Amber" : "Cyan"]);
        art.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static void BindShutterAudio(FeedbackAudio audio)
    {
        if (!audio) throw new InvalidOperationException("FeedbackAudio was not found on the game flow object.");
        var s = new SerializedObject(audio); var cues = s.FindProperty("cues");
        if (cues.arraySize < 9) cues.arraySize = 9;
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Inkshift/Art/Audio/Shutter.wav");
        if (!clip) throw new InvalidOperationException("The shutter audio clip has not been imported.");
        cues.GetArrayElementAtIndex(8).objectReferenceValue = clip;
        s.ApplyModifiedPropertiesWithoutUndo();
    }

    static void BuildRoom(Transform lab, Transform camera, float centreX, float halfWidth, float near, float far, int style,
        Vector3? exit = null, BoxCollider divider = null, Transform player = null)
    {
        bool playable = exit.HasValue;
        bool training = playable && style == 0;
        float mid = (near + far) * .5f, length = far - near;
        float floor = playable ? ServiceFloor : -1.04f;
        float ceiling = style == 2 ? 12.2f : 10.1f;
        float height = ceiling - floor, middleY = (ceiling + floor) * .5f;
        float left = centreX - halfWidth, right = centreX + halfWidth;
        Material panel = materials["Room panel " + style];

        Transform Side(string name, Vector3 position, Vector3 inward, float width, float tall, bool bothSides = false)
        {
            var wall = Wall(name, lab, position, inward, width, tall, materials["Seam"]);
            PanelWall(wall, panel, bothSides);
            foreach (var surface in wall.GetComponentsInChildren<MeshRenderer>())
                surface.shadowCastingMode = ShadowCastingMode.Off;
            return wall;
        }

        var west = Side("West wall", V(left, middleY, mid), Vector3.right, length, height);
        var east = Side("East wall", V(right, middleY, mid), Vector3.left, length, height);
        var entry = Side("Entry wall", V(centreX, middleY, near), Vector3.forward, halfWidth * 2, height);
        var roof = Wall("Ceiling", lab, V(centreX, ceiling, mid), Vector3.down, halfWidth * 2, length, panel);
        roof.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Transform rear;
        if (exit is Vector3 threshold)
        {
            rear = Group("Far wall", lab, V(centreX, middleY, far));
            rear.rotation = Quaternion.Euler(0, 180, 0);
            float leftJamb = threshold.x - PortalHalfWidth, rightJamb = threshold.x + PortalHalfWidth;
            float soffit = threshold.y + PortalHeight;
            Side("Portal west", V((left + leftJamb) * .5f, middleY, far), Vector3.back,
                leftJamb - left, height).SetParent(rear, true);
            Side("Portal east", V((right + rightJamb) * .5f, middleY, far), Vector3.back,
                right - rightJamb, height).SetParent(rear, true);
            Side("Portal above", V(threshold.x, (ceiling + soffit) * .5f, far), Vector3.back,
                PortalHalfWidth * 2, ceiling - soffit).SetParent(rear, true);
            float sill = threshold.y - .52f;
            Side("Portal below", V(threshold.x, (floor + sill) * .5f, far), Vector3.back,
                PortalHalfWidth * 2, sill - floor).SetParent(rear, true);
        }
        else
        {
            rear = Side("Far wall", V(centreX, middleY, far), Vector3.back, halfWidth * 2, height);
        }

        const float partitionEnd = 20f;
        var walls = new List<Transform> { west, east, entry, rear };
        Transform partition = null;
        if (training)
        {
            partition = Side("Training bay wall", V(6.5f, middleY, (near + partitionEnd) * .5f), Vector3.left,
                partitionEnd - near, height, bothSides: true);
        }
        if (camera.TryGetComponent<QuarterCamera>(out var quarterCamera))
        {
            var framing = new SerializedObject(quarterCamera);
            framing.FindProperty("framingWall").objectReferenceValue = partition ? partition.GetComponent<BoxCollider>() : null;
            framing.ApplyModifiedPropertiesWithoutUndo();
        }
        walls.Add(roof);
        var cutaway = new SerializedObject(lab.gameObject.AddComponent<LabWalls>());
        cutaway.FindProperty("viewingCamera").objectReferenceValue = camera;
        cutaway.FindProperty("divider").objectReferenceValue = divider;
        cutaway.FindProperty("viewTarget").objectReferenceValue = player;
        var wallList = cutaway.FindProperty("walls");
        wallList.arraySize = walls.Count;
        for (int i = 0; i < walls.Count; i++)
            wallList.GetArrayElementAtIndex(i).objectReferenceValue = walls[i];
        cutaway.ApplyModifiedPropertiesWithoutUndo();

        var lights = Group("Playroom night-lights", lab, Vector3.zero);
        Color lightColor = SoftPlayroomArt.Tint("ffe2bb");
        for (float z = near + 4.7f; z < far - 1.3f; z += 6.9f)
        {
            var nearEast = partition && z < partitionEnd ? partition : east;
            foreach (var wall in new[] { west, nearEast })
            {
                Vector3 target = playable
                    ? route.OrderBy(p => Mathf.Abs(p.z - z) + .30f * Mathf.Abs(p.x - wall.position.x)).First()
                    : V(3.3f, -.2f, Mathf.Clamp(z, -1.5f, 6f));
                target.z = Mathf.Clamp(target.z, z - 4f, z + 4f);
                float drop = Mathf.Clamp(Mathf.Abs(target.x - wall.position.x) * .53f, 3.5f, 6.5f);
                float lampHeight = Mathf.Clamp(target.y + drop * .75f, 2.92f, ceiling - 1.1f);
                Vector3 point = V(wall.position.x, lampHeight, z) + wall.forward * .29f;
                target.y -= Mathf.Clamp((target.y - floor) * .45f, 0f, 2.2f);
                float squareDistance = (point - target).sqrMagnitude;
                float intensity = Mathf.Clamp(.84f * squareDistance, 20f, 205f);
                AimWallLamp(wall, lights, point, target, lightColor, intensity, Mathf.Max(13f, Mathf.Sqrt(squareDistance) + 8.5f));
            }
        }
        var destination = exit ?? V(3.3f, -.4f, .5f);
        if (playable)
        {
            Vector3 apron = V(destination.x - 2.95f, destination.y + 3.0f, far - .21f);
            AimWallLamp(rear, lights, apron, destination + Vector3.back * 2.1f, lightColor, 24f, 12f);
        }

        ServiceTiles(lab, V(centreX, floor, mid), halfWidth, length * .5f);

        if (playable)
        {
            var basin = Group("Service floor contact", lab, V(centreX, floor - .15f, mid));
            var zone = basin.gameObject.AddComponent<StageZone>();
            basin.GetComponent<BoxCollider>().size = V(halfWidth * 2, .3f, length);
            var properties = new SerializedObject(zone);
            properties.FindProperty("flow").objectReferenceValue = flow;
            properties.FindProperty("kind").enumValueIndex = (int)ZoneKind.ServiceFloor;
            properties.ApplyModifiedPropertiesWithoutUndo();
        }

        for (float z = near + 8; z < far - 3; z += 17.2f)
        {
            float edge = training && z < partitionEnd ? 4.5f : halfWidth * .64f;
            float origin = training && z < partitionEnd ? 0f : centreX;
            foreach (int side in new[] { -1, 1 })
                Drain(lab, V(origin + edge * side, floor + .012f, z));
        }

        RenderSettings.sun = null;
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        camera.GetComponent<Camera>().GetUniversalAdditionalCameraData().renderShadows = false;
        var bounds = new Bounds(V(centreX, middleY, mid + 2.5f), V(halfWidth * 2 + 2f, height + 4f, length + 9f));
        ConfigurePlayroomLighting(lab, bounds, player, Object.FindFirstObjectByType<LabExitDoor>()?.Shutter);

        string scene = SceneManager.GetActiveScene().name;
        if (exit.HasValue)
        {
            float span = length * .5f + 5f;
            Vector3 start = route[0];
            AddRoomProbe(lab, scene + " entry", V(start.x, floor + 3f, near + length * .26f),
                V(halfWidth * 2 + 3, height, span), V(centreX, middleY, near + length * .24f));
            AddRoomProbe(lab, scene + " exit", V(destination.x, destination.y + 1.65f, far - 6.5f),
                V(halfWidth * 2 + 3, height, span), V(centreX, middleY, far - length * .23f));
        }
        else
        {
            AddRoomProbe(lab, scene, V(2, 1.2f, 3), V(halfWidth * 2 + 2, height, length + 2),
                V(centreX, middleY, mid));
        }
        var volume = Group("Playroom grade", lab, Vector3.zero).gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = SoftPlayroomArt.Grade();
    }

    static void ConfigurePlayroomLighting(Transform lab, Bounds bounds, Transform focus, Transform shutter)
    {
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var bulbs = roots.SelectMany(root => root.GetComponentsInChildren<Light>(true)).ToArray();
        foreach (Light bulb in bulbs)
            bulb.enabled = false;

        var room = new List<MeshFilter>();
        var moving = new List<MeshFilter>();
        foreach (MeshFilter filter in roots.SelectMany(root => root.GetComponentsInChildren<MeshFilter>(true)))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (!renderer || !filter.sharedMesh || renderer.shadowCastingMode == ShadowCastingMode.Off)
                continue;
            Transform mesh = filter.transform;
            if ((focus && mesh.IsChildOf(focus) && !mesh.IsChildOf(course)) || (shutter && mesh.IsChildOf(shutter)))
                moving.Add(filter);
            else if (renderer.enabled && filter.gameObject.activeInHierarchy)
                room.Add(filter);
        }
        var shader = Shader.Find("Inkshift/Course Surface");
        lab.gameObject.AddComponent<PlayroomLighting>().Configure(shader, bounds,
            focus ? focus : lab, room.ToArray(), moving.ToArray(), bulbs);
    }

    static void AddRoomProbe(Transform lab, string name, Vector3 capture, Vector3 bounds, Vector3 centre)
    {
        var probe = Group(name, lab, capture).gameObject.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Custom;
        probe.customBakedTexture = SoftPlayroomArt.StudioReflection();
        probe.size = bounds;
        probe.center = centre - capture;
        probe.boxProjection = true;
        probe.intensity = .78f;
        probe.resolution = 128;
        probe.farClipPlane = 56;
        probe.renderDynamicObjects = true;
    }

    static void ServiceTiles(Transform lab, Vector3 centre, float halfWidth, float halfLength)
    {
        const float atlasMetres = 4f;
        var floor = Group("Indigo service mat", lab, centre);
        string meshName = SceneManager.GetActiveScene().name + " service floor";
        string path = "Assets/Inkshift/Art/Soft Playroom/Meshes/" + meshName + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = new Mesh { name = meshName };
            AssetDatabase.CreateAsset(mesh, path);
        }
        mesh.Clear();
        mesh.vertices = new[] { V(-halfWidth, 0, -halfLength), V(-halfWidth, 0, halfLength),
            V(halfWidth, 0, halfLength), V(halfWidth, 0, -halfLength) };
        mesh.uv = mesh.vertices.Select(p => V2((centre.x + p.x) / atlasMetres, (centre.z + p.z) / atlasMetres)).ToArray();
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);
        floor.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = floor.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = materials["Rubber"];
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Transform Wall(string name, Transform parent, Vector3 position, Vector3 inward, float width, float height,
        Material material, float thickness = .34f, bool collider = true)
    {
        var wall = Block(name, parent, position, V(width, height, thickness), material, collider).transform;
        wall.rotation = Quaternion.LookRotation(inward, inward == Vector3.down ? Vector3.forward : Vector3.up);
        return wall;
    }

    static void PanelWall(Transform wall, Material panelFinish, bool bothSides = false)
    {
        // Recess the backing while keeping the collision and paint planes in place.
        const float recess = .10f;
        wall.TryGetComponent<BoxCollider>(out var collider);
        Vector3 originalSize = wall.localScale;
        if (bothSides)
        {
            float backingDepth = originalSize.z - recess * 2f;
            wall.localScale = V(originalSize.x, originalSize.y, backingDepth);
            if (collider)
            {
                float depthScale = originalSize.z / backingDepth;
                collider.center = Vector3.Scale(collider.center, V(1, 1, depthScale));
                collider.size = Vector3.Scale(collider.size, V(1, 1, depthScale));
            }
        }
        else
        {
            wall.position -= wall.forward * recess;
            if (collider)
                collider.center += Vector3.forward * (recess / originalSize.z);
        }

        wall.GetComponent<MeshRenderer>().sharedMaterial = materials["Seam"];
        PlaceWallPanels(wall, panelFinish, 1);
        if (bothSides)
        {
            PlaceWallPanels(wall, materials["Partition lilac"], -1);
            var crown = SoftPlayroomArt.Units(wall, "Padded divider edge");
            SoftPlayroomArt.Cushion("Mint top cushion", crown, V(0, originalSize.y * .5f - .047f, 0),
                V(originalSize.x - .021f, .11f, originalSize.z + .009f), materials["Partition mint"], .15f, .044f);
        }
    }

    static void PlaceWallPanels(Transform wall, Material panelFinish, int side)
    {
        Vector3 size = wall.localScale;
        int columns = Mathf.Max(1, Mathf.RoundToInt(size.x / 4.8f));
        int rows = Mathf.Max(1, Mathf.RoundToInt(size.y / 3.65f));
        float width = size.x / columns, height = size.y / rows;
        var skin = SoftPlayroomArt.Units(wall, side > 0 ? "Front foam panels" : "Reverse foam panels");
        Quaternion rotation = side > 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0);
        SoftPlayroomArt.Visual("Continuous lilac foam joint", skin, V(0, 0, side * (size.z * .5f + .060f)),
            rotation, SoftPlayroomArt.Box(size.x - .03f, size.y - .034f, .062f, .12f, .019f), materials["Seam"]);
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            int edges = (row > 0 ? 1 : 0) | (column < columns - 1 ? 2 : 0) |
                (row < rows - 1 ? 4 : 0) | (column > 0 ? 8 : 0);
            float x = (column + .5f) * width - size.x * .5f;
            float y = (row + .5f) * height - size.y * .5f;
            Vector3 centre = V(side * x, y, side * (size.z * .5f + .044f));
            SoftPlayroomArt.Visual("Interlocking EVA panel", skin, centre, rotation,
                SoftPlayroomArt.Interlock(width, height, .108f, edges), panelFinish);
        }
    }

    static void PlaceDeckPlates(Transform deck, float width, float length)
    {
        const float inset = .032f, seam = .014f, padDepth = .184f;
        var art = SoftPlayroomArt.Units(deck, "Moulded mat");
        SoftPlayroomArt.Cushion("Rounded violet foam sole", art, V(0, TreadOffset - .31f, 0),
            V(width, .426f, length), materials["Frame"], .267f, .098f);

        bool ramp = Vector3.Dot(deck.up, Vector3.up) < .9995f;
        bool tile = !ramp && Mathf.Min(width, length) >= 3.8f;
        if (tile)
            SoftPlayroomArt.Cushion("Butter yellow cushion lining", art, V(0, TreadOffset - .124f, 0),
                V(width - .084f, .144f, length - .084f), materials["Deck"], .184f, .057f);
        int columns = tile ? Mathf.CeilToInt(width / 2.72f) : 1;
        int rows = tile ? Mathf.CeilToInt(length / 2.72f) : 1;
        float padWidth = (width - inset * 2 + seam) / columns - seam;
        float padLength = (length - inset * 2 + seam) / rows - seam;
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            Vector3 centre = V((column + .5f) * (padWidth + seam) - (width + seam) * .5f + inset,
                TreadOffset - padDepth * .5f, (row + .5f) * (padLength + seam) - (length + seam) * .5f + inset);
            SoftPlayroomArt.Cushion("Butter EVA cushion", art, centre,
                V(padWidth, padDepth, padLength), materials["Deck"], tile ? .089f : .238f, tile ? .038f : .069f);
        }
    }

    static void Drain(Transform parent, Vector3 position)
    {
        var drain = Group("Soft mat drain", parent, position);
        SoftPlayroomArt.Cushion("Violet drain surround", drain, Vector3.zero,
            V(1.10f, .042f, .76f), materials["Frame"], .14f, .018f);
        for (int slot = -2; slot <= 2; slot++)
            SoftPlayroomArt.Cushion("Drain slot", drain, V(slot * .16f, .025f, 0),
                V(.089f, .018f, .53f), materials["Rubber"], .043f, .007f);
    }

    static void AimWallLamp(Transform wall, Transform lights, Vector3 mountPoint, Vector3 target,
        Color color, float intensity, float range)
    {
        var mount = SoftPlayroomArt.Units(wall, "Opal night-light mount");
        mount.position = mountPoint;
        var cradle = Group("Downward lamp cradle", mount, Vector3.zero);
        cradle.localRotation = Quaternion.Euler(11, 0, 0);
        var housing = SoftPlayroomArt.Visual("Rounded violet lamp housing", cradle, Vector3.zero, Quaternion.identity,
            SoftPlayroomArt.LampHousing(), materials["Frame"]);
        var diffuser = SoftPlayroomArt.Visual("Warm opal diffuser", cradle, V(0, -.052f, .115f),
            Quaternion.identity, SoftPlayroomArt.Dome(), materials["Opal"]);
        housing.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        diffuser.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Vector3 source = cradle.TransformPoint(V(0, -.1f, .36f));
        Spot(lights, source, target, color, intensity, range, 76f);
        var wash = Group("Opal wall spill", lights, source - Vector3.up * .10f).gameObject.AddComponent<Light>();
        wash.type = LightType.Point;
        wash.color = color;
        wash.range = 2.4f;
        wash.intensity = 1.65f;
    }

    static void Spot(Transform parent, Vector3 at, Vector3 target, Color color, float intensity, float range, float angle)
    {
        var light = Group("Warm angled beam", parent, at).gameObject.AddComponent<Light>();
        light.type = LightType.Spot; light.transform.rotation = Quaternion.LookRotation(target - at);
        light.color = color; light.intensity = intensity; light.range = range;
        light.spotAngle = angle; light.innerSpotAngle = angle * .62f;
        light.shadows = LightShadows.None;
    }

    static BoxCollider SwitchbackDivider()
    {
        const float length = 18.7f, height = 9.65f, thickness = .86f, backing = .56f;
        var divider = Wall("Switchback divider", course, V(-16f, ServiceFloor + height * .5f, 33.65f), Vector3.right,
            length, height, materials["Seam"], thickness);
        divider.localScale = V(length, height, backing);
        var collider = divider.GetComponent<BoxCollider>();
        collider.size = V(1, 1, thickness / backing);
        divider.GetComponent<MeshFilter>().sharedMesh = SoftPlayroomArt.DividerBacking(divider.localScale);

        var model = SoftPlayroomArt.Units(divider, "Double-sided padded divider");
        SoftPlayroomArt.Visual("Rolled mint foam rim", model, Vector3.zero, Quaternion.identity,
            SoftPlayroomArt.DividerRim(length, height, thickness), materials["Partition mint"]);

        const int columns = 4;
        const float padDepth = .153f, endMargin = .265f;
        float padWidth = (length - endMargin * 2) / columns;
        var pad = SoftPlayroomArt.Interlock(padWidth, height - .40f, padDepth, edges: 2 | 8, tallPad: true);
        foreach (int side in new[] { -1, 1 })
        {
            var finish = materials[side < 0 ? "Partition lilac" : "Partition mint"];
            Quaternion rotation = side < 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
            for (int column = 0; column < columns; column++)
            {
                float x = -length * .5f + endMargin + (column + .5f) * padWidth;
                float z = thickness * .5f - padDepth * .5f - .003f;
                SoftPlayroomArt.Visual(side < 0 ? "Lilac vertical cushion" : "Mint vertical cushion", model,
                    V(side * x, 0, side * z), rotation, pad, finish);
            }
        }
        return collider;
    }

    static BoxCollider Barrier(string name, float x, float top, float z, float width, float height, float length)
    {
        var wall = Wall(name, course, V(x, top + height * .5f, z), Vector3.right,
            length, height, materials["Frame"], thickness: width);
        PanelWall(wall, materials["Room panel 0"]);
        return wall.GetComponent<BoxCollider>();
    }

    static GameObject Block(string name, Transform parent, Vector3 at, Vector3 scale, Material material, bool collider)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = name;
        obj.transform.SetParent(parent, false); obj.transform.localPosition = at; obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (!collider) Object.DestroyImmediate(obj.GetComponent<BoxCollider>());
        return obj;
    }

    static Transform Group(string name, Transform parent, Vector3 at)
    {
        var obj = new GameObject(name).transform; obj.SetParent(parent, false); obj.localPosition = at; return obj;
    }

    static Vector3 Divide(Vector3 value, Vector3 divisor) => V(value.x / divisor.x, value.y / divisor.y, value.z / divisor.z);
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    static Vector2 V2(float x, float y) => new Vector2(x, y);

    static void BuildTitle()
    {
        var scene = EditorSceneManager.OpenScene(SceneDir + "InkshiftTitle.unity");
        var exhibit = GameObject.Find("Paint lab exhibit");
        var camera = Camera.main;
        var gameFlow = Object.FindFirstObjectByType<GameFlow>();
        if (!exhibit || !camera || !gameFlow) throw new InvalidOperationException("Title scene is missing its exhibit, camera or flow.");
        var cubeExhibit = exhibit.transform.Find("Cube exhibit");
        var ballExhibit = exhibit.transform.Find("Ball exhibit");
        var titleCube = cubeExhibit ? cubeExhibit.GetComponentInChildren<MeshRenderer>(true) : null;
        var titleBall = ballExhibit ? ballExhibit.GetComponentInChildren<MeshRenderer>(true) : null;
        if (!titleCube || !titleBall) throw new InvalidOperationException("Title scene is missing a shape exhibit.");
        var keep = new HashSet<GameObject> { exhibit.transform.root.gameObject, camera.transform.root.gameObject, gameFlow.transform.root.gameObject };
        foreach (var root in scene.GetRootGameObjects()) if (!keep.Contains(root)) Object.DestroyImmediate(root);
        var discard = new List<GameObject>();
        var oldDisplay = new HashSet<string> { "Far pier", "Display plinth", "Route arrow", "Laboratory display",
            "Exhibit plinth", "Edge light", "Steel underframe", "PlatformTrestle", "Support pier", "Damp patch" };
        foreach (Transform child in exhibit.transform)
            if (oldDisplay.Contains(child.name)) discard.Add(child.gameObject);
        foreach (var item in discard) Object.DestroyImmediate(item);
        titleCube.sharedMaterial = materials["Gel cube"];
        titleBall.sharedMaterial = materials["Gel ball"];
        course = Group("Laboratory display", exhibit.transform, Vector3.zero); platformCount = 0;
        Deck("Exhibit plinth", 3.3f, -.4f, .5f, 6, 8);
        var lab = Group("Laboratory backdrop", null, Vector3.zero);
        BuildRoom(lab, camera.transform, 0, 12, -11, 19, 0, player: exhibit.transform);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save " + scene.name + ".");
    }

    static void UpdateCampaign()
    {
        var campaign = AssetDatabase.LoadAssetAtPath<Campaign>("Assets/Inkshift/Campaign.asset");
        var s = new SerializedObject(campaign); var stages = s.FindProperty("stages");
        string[] titles = { "First Marks", "Slipstream", "Quarter Turn", "Transfer Wing" };
        string[] focus = { "CUBE STEPS   /   DOUBLE JUMP", "BALL SPEED   /   RAMP FLIGHT", "FOUR HEADINGS   /   TURNING", "FULL ROUTE   /   RISING PLATFORMS" };
        string[] briefs = {
            "Flip one cube length at a time. Jump between stones, and use Q / E to turn at the junctions.",
            "Switch to ball and build speed through the dip. Switch back to cube to brake at the next station.",
            "Follow the arrows through all four headings. Q and E turn the camera; W follows its new direction.",
            "Cross the beams, take the ball ramp, then brake and climb. Choose the shape that suits each section."
        };
        for (int i = 0; i < titles.Length; i++)
        {
            var item = stages.GetArrayElementAtIndex(i);
            item.FindPropertyRelative("Title").stringValue = titles[i];
            item.FindPropertyRelative("Focus").stringValue = focus[i];
            item.FindPropertyRelative("Brief").stringValue = briefs[i];
        }
        s.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(campaign);
    }

    [MenuItem("Inkshift/Validate laboratory routes")]
    public static void ValidateCurrentRoute()
    {
        guide = GameObject.Find("Route Guide (ordered test anchors)")?.transform;
        if (!guide) throw new InvalidOperationException("Open a laboratory route first.");
        Physics.SyncTransforms();
        int missed = CheckAnchors(true);
        Debug.Log($"{SceneManager.GetActiveScene().name}: {guide.childCount} ordered anchors; {missed} unsupported.");
    }

    static int CheckAnchors(bool log)
    {
        int missing = 0;
        foreach (Transform waypoint in guide)
        {
            if (!FloorAt(waypoint.position, out _))
            {
                missing++;
                Debug.LogWarning("No route support below " + waypoint.name + " at " + waypoint.position, waypoint);
            }
            else if (log) Debug.Log("Supported: " + waypoint.name, waypoint);
        }
        return missing;
    }

    static bool FloorAt(Vector3 point, out BoxCollider floor)
    {
        if (Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var hit, 3f, 1, QueryTriggerInteraction.Ignore)
            && hit.collider is BoxCollider box && hit.normal.y > .65f)
        { floor = box; return true; }
        floor = null; return false;
    }

    // Marks suggested edge positions, so a test follows the route from edge to edge rather than jumping from pad centres.
    static void AddJumpMarkers()
    {
        for (int i = 1; i < guide.childCount; i++)
        {
            var destination = guide.GetChild(i); var previous = guide.GetChild(i - 1);
            if (!(destination.name.Contains(" | J1 | ") || destination.name.Contains(" | J2 | "))) continue;
            if (!FloorAt(previous.position, out var startFloor) || !FloorAt(destination.position, out var endFloor)) continue;
            if (startFloor == endFloor) continue;
            Vector3 direction = destination.position - previous.position; direction.y = 0;
            if (direction.sqrMagnitude < .01f) continue;
            direction.Normalize();
            Vector3 takeoff = EdgePoint(startFloor.bounds, previous.position, direction, .36f);
            Vector3 landing = EdgePoint(endFloor.bounds, destination.position, -direction, .36f);
            takeoff.y = previous.position.y; landing.y = destination.position.y;
            var takeoffMarker = Group("TAKEOFF (approach edge before jumping)", destination, Vector3.zero); takeoffMarker.position = takeoff;
            var landingMarker = Group("LANDING (aim inside edge)", destination, Vector3.zero); landingMarker.position = landing;
            float gap = Vector2.Distance(V2(takeoff.x, takeoff.z), V2(landing.x, landing.z));
            float rise = landing.y - takeoff.y;
            float suggestedLimit = destination.name.Contains(" | J2 | ") ? 5.7f : 4.0f;
            if (gap > suggestedLimit || rise > 1.3f)
                Debug.LogWarning($"Review {destination.name}: {gap:F2} m between inset markers, rise {rise:F2} m.", destination);
        }
    }

    static Vector3 EdgePoint(Bounds bounds, Vector3 origin, Vector3 direction, float inset)
    {
        float x = direction.x > .001f ? (bounds.max.x - origin.x) / direction.x :
            direction.x < -.001f ? (bounds.min.x - origin.x) / direction.x : float.PositiveInfinity;
        float z = direction.z > .001f ? (bounds.max.z - origin.z) / direction.z :
            direction.z < -.001f ? (bounds.min.z - origin.z) / direction.z : float.PositiveInfinity;
        return origin + direction * Mathf.Max(0, Mathf.Min(x, z) - inset);
    }
}
