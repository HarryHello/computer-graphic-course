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
    const string Art = "Assets/Inkshift/Art/Lab";
    const string FirstMarksArt = Art + "/First Marks";
    const string Finishes = Art + "/Finishes";
    const string SceneDir = "Assets/Inkshift/Scenes/";
    const float ServiceFloor = -4.8f;
    const float TreadThickness = .42f;
    const float TreadOffset = .26f;
    const float PortalHalfWidth = 2.04f;
    const float PortalHeight = 3.38f;
    static readonly string[] Scenes = { "FirstMarks", "Slipstream", "QuarterTurn", "Cloudline" };
    static readonly Vector3[] Exits = { new(3, 0, 65.5f), new(13, 0, 94.3f), new(1.5f, 0, 68.05f), new(-11.5f, 2.1f, 89.5f) };
    static readonly Dictionary<string, Material> materials = new();
    static readonly Dictionary<string, Mesh> deckMeshes = new();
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

        MakeMaterials();
        arrow = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Inkshift/Art/Route arrow.asset");
        if (!arrow) throw new InvalidOperationException("The route arrow mesh has not been imported.");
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
        var amber = Existing("Lab gel amber"); var aqua = Existing("Lab gel aqua");
        var wet = Existing("Lab wet paint");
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
        framing.FindProperty("lookAhead").floatValue = index == 1 || index == 3 ? 2.7f : 2.35f;
        framing.FindProperty("fieldOfView").floatValue = 61.7f;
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

        return Barrier("Switchback divider", -16f, ServiceFloor, 33.65f, .34f, 9.65f, 18.7f, bothSides: true);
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
        Tread(name, V(x, top, z), Quaternion.identity, width, length);
        bool eastWest = heading < 0 ? length < 2.5f && width >= 4f : (heading & 1) == 1;
        DeckLights(V(x, top, z), eastWest, eastWest ? length : width, eastWest ? width : length);
        if (width > 2.4f && length > 3.5f)
        {
            Block("Steel underframe", course, V(x, top - .57f, z), V(width * .91f, .18f, length * .93f), materials["Frame"], false);
            if (platformCount % 3 == 1)
                Module("PlatformTrestle", course, V(x, top - 1.15f, z), Quaternion.identity,
                    V(width * .82f / 2.8f, 1.04f, 1));
            if (platformCount % 2 == 0)
            {
                float pierHeight = top - .68f - ServiceFloor;
                if (pierHeight > 1)
                    Block("Support pier", course, V(x, ServiceFloor + pierHeight * .5f, z),
                        V(.35f, pierHeight, .42f), materials["Frame"], false);
            }
        }
    }

    static void DeckLights(Vector3 centre, bool eastWest, float width, float length)
    {
        Vector3 along = eastWest ? Vector3.right : Vector3.forward;
        Vector3 across = eastWest ? Vector3.forward : Vector3.right;
        bool beam = width < 2.5f && length >= 4f;
        if (!beam && (width < 2.5f || length < 3f)) return;

        float lineWidth = beam ? .04f : .07f;
        float lineLength = beam ? length - .4f : .55f;
        float inset = beam ? .09f : .18f;
        float near = Mathf.Min(length * .26f, 1.5f);
        Vector3 scale = across * lineWidth + along * lineLength + Vector3.up * .012f;
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 edge = centre + across * (side * (width * .5f - inset)) + Vector3.up * .012f;
            if (beam) Block("Beam edge light", course, edge, scale, materials["Cyan"], false);
            else
                foreach (int end in new[] { -1, 1 })
                    Block("Edge light", course, edge + along * (end * near), scale, materials["Cyan"], false);
        }
    }

    static Transform Tread(string name, Vector3 topCentre, Quaternion rotation, float width, float length)
    {
        platformCount++;
        var tread = Block(name, course, topCentre - rotation * Vector3.up * TreadOffset,
            V(width, TreadThickness, length), materials["Frame"], true);
        tread.transform.localRotation = rotation;
        tread.GetComponent<MeshFilter>().sharedMesh = BeveledDeck(width, length);
        tread.GetComponent<MeshRenderer>().sharedMaterials = new[] { materials["Frame"], materials["Steel"] };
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
        for (int i = 0; i < 3; i++)
            Block("Launch stripe", ramp, V(0, (TreadOffset + .014f) / TreadThickness, .5f - (.45f + i * .38f) / length),
                V(.72f, .012f / TreadThickness, .12f / length), materials["Amber"], false);
    }

    static void LandingWall(string name, float x, float z, float width)
    {
        var wall = Wall(name, course, V(x, 1.55f, z), Vector3.back, width, 3.1f, materials["Frame"]);
        PanelWall(wall, materials["Room panel 0"]);
        WallBlock(wall, "Backstop light", V(0, 1.22f, .29f), V(width - .6f, .045f, .035f), materials["Amber"]);
    }

    static void Checkpoint(float x, float y, float z, int heading, int order, string message)
    {
        checkpointCount++;
        var ring = Cylinder("Checkpoint ring", markers, V(x, y + .022f, z), V(1.8f, .022f, 1.8f), materials["Amber"]);
        Cylinder("Checkpoint centre", markers, V(x, y + .05f, z), V(1.42f, .014f, 1.42f), materials["Rubber"]);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 local = Quaternion.Euler(0, heading * 90, 0) * V(side * 1.25f, 0, 0);
            Block("Checkpoint post", markers, V(x, y + .24f, z) + local, V(.14f, .48f, .14f), materials["Frame"], false);
            Block("Checkpoint lamp", markers, V(x, y + .51f, z) + local, V(.17f, .12f, .17f), materials["Amber"], false);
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
        Spot(markers, V(x, y + 1.75f, z - 1.45f), V(x, y, z + .3f), new Color(1, .65f, .28f), 2.2f, 4.6f, 76);
    }

    static void Exit(Vector3 threshold, bool arrivesBall)
    {
        var root = Group("Finish door", markers, threshold);
        Block("Vestibule floor", root, V(0, -.24f, 4f), V(5.2f, .48f, 3f), materials["Deck"], true);
        foreach (int side in new[] { -1, 1 })
            Block("Vestibule side", root, V(side * 2.49f, 1.7f, 2.76f), V(.20f, 3.4f, 5.25f), materials["Frame"], true);
        Block("Vestibule back", root, V(0, 1.7f, 5.45f), V(5.2f, 3.4f, .18f), materials["Frame"], true);
        Block("Left jamb", root, V(-1.86f, 1.7f, -.10f), V(.45f, 3.4f, .44f), materials["Steel"], true);
        Block("Right jamb", root, V(1.86f, 1.7f, -.10f), V(.45f, 3.4f, .44f), materials["Steel"], true);
        Block("Lintel", root, V(0, 3.43f, -.17f), V(4.19f, .26f, .34f), materials["Steel"], false);
        Block("Door indicator", root, V(0, 3.62f, -.228f), V(1.65f, .11f, .05f), materials["Amber"], false);
        foreach (int side in new[] { -1, 1 })
            for (int j = 0; j < 4; j++)
                Block("Caution mark", root, V(side * 1.87f, .52f + j * .72f, -.29f),
                    V(.29f, .08f, .07f), materials["Amber"], false);
        var shutter = Group("Moving shutter", root, V(0, 1.65f, 0));
        shutter.gameObject.AddComponent<BoxCollider>().size = V(3.26f, 3.3f, .18f);
        Block("Shutter backing", shutter, V(0, 0, .045f), V(3.20f, 3.23f, .08f), materials["Frame"], false);
        var slats = FirstMarksModule("Shutter Slats", shutter, V(0, 0, -.10f), V(3.26f, 3.3f, 1));
        slats.localRotation = Quaternion.Euler(0, 180, 0);
        Block("Vestibule strip", root, V(0, 3.15f, 4.15f), V(2.3f, .09f, .16f), materials["Cyan"], false);
        Spot(root, V(-1.7f, 3.1f, -1.18f), V(.35f, 1.2f, .03f), new Color(1, .74f, .48f), 10f, 8f, 82f);
        Spot(root, V(0, 3.04f, 4.1f), V(0, 0, 1.4f), new Color(.45f, .82f, 1), 12f, 7f, 82f);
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
        var obj = Group(launch ? "Launch arrow" : "Route arrow", markers, V(x, y + .018f, z));
        obj.rotation = Quaternion.Euler(0, heading * 90, 0);
        obj.localScale = V(.8f, 1, .8f);
        obj.gameObject.AddComponent<MeshFilter>().sharedMesh = arrow;
        var renderer = obj.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = materials[launch ? "Amber" : "Cyan"];
        renderer.shadowCastingMode = ShadowCastingMode.Off;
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

        Transform Side(string name, Vector3 position, Vector3 inward, float width, float tall)
        {
            var wall = Wall(name, lab, position, inward, width, tall, materials["Frame"]);
            PanelWall(wall, panel);
            return wall;
        }

        var west = Side("West wall", V(left, middleY, mid), Vector3.right, length, height);
        var east = Side("East wall", V(right, middleY, mid), Vector3.left, length, height);
        var entry = Side("Entry wall", V(centreX, middleY, near), Vector3.forward, halfWidth * 2, height);
        var roof = Wall("Ceiling", lab, V(centreX, ceiling, mid), Vector3.down, halfWidth * 2, length, materials["Frame"]);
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
                partitionEnd - near, height);
            walls.Add(partition);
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

        foreach (var wall in new[] { west, east, partition })
        {
            if (!wall) continue;
            WallBlock(wall, "Wall stiffener", V(0, 2.70f - middleY, .32f),
                V(wall.localScale.x, .13f, .20f), materials["Steel"]);
        }

        // The lamps stay lit when a nearby wall has to be hidden for the camera.
        var lights = Group("Wall lighting", lab, Vector3.zero);
        Color lightColor = style switch
        {
            1 => new Color(.72f, .9f, 1f),
            2 => new Color(.93f, .91f, .88f),
            3 => new Color(.78f, .85f, 1f),
            _ => new Color(.82f, .91f, 1f)
        };
        int index = 0;
        for (float z = near + 7.2f; z < far - 1.3f; z += 7.6f, index++)
        {
            var nearEast = partition && z < partitionEnd ? partition : east;
            foreach (var wall in new[] { west, nearEast })
            {
                Vector3 target = playable
                    ? route.OrderBy(p => Mathf.Abs(p.z - z) + .30f * Mathf.Abs(p.x - wall.position.x)).First()
                    : V(3.3f, -.2f, Mathf.Clamp(z, -1.5f, 6f));
                target.z = Mathf.Clamp(target.z, z - 4f, z + 4f);
                float drop = Mathf.Clamp(Mathf.Abs(target.x - wall.position.x) * .53f, 3.5f, 6.5f);
                float lampHeight = Mathf.Clamp(target.y + drop, 3.35f, ceiling - 1.1f);
                Vector3 point = V(wall.position.x, lampHeight, z) + wall.forward * .29f;
                float distance = Vector3.Distance(point, target);
                float intensity = Mathf.Clamp(32f * distance * distance / 56.25f, 18f, 127f);
                bool shadow = index % 2 == 0 && wall == (index % 4 == 0 ? west : nearEast);
                AimWallLamp(wall, lights, point, target, lightColor, intensity, Mathf.Max(12f, distance + 7.5f), shadow);
            }
        }
        var destination = exit ?? V(3.3f, -.4f, .5f);
        if (playable)
        {
            Vector3 apron = V(destination.x - 2.95f, destination.y + 3.0f, far - .21f);
            AimWallLamp(rear, lights, apron, destination + Vector3.back * 2.1f, lightColor, 16f, 12f, true);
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
                Module("DrainGrille", lab, V(origin + edge * side, floor + .035f, z), Quaternion.identity, Vector3.one);
        }

        RenderSettings.sun = null;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.17f, .20f, .24f);
        RenderSettings.ambientEquatorColor = new Color(.13f, .15f, .19f);
        RenderSettings.ambientGroundColor = new Color(.058f, .067f, .083f);
        RenderSettings.fog = false;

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
        var volume = Group("Lab grade", lab, Vector3.zero).gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Art + "/Lab grade.asset");
    }

    static void AddRoomProbe(Transform lab, string name, Vector3 capture, Vector3 bounds, Vector3 centre)
    {
        var probe = Group(name, lab, capture).gameObject.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Custom;
        probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(Finishes + "/Reflections/" + name + ".exr");
        if (!probe.customBakedTexture)
            probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(Art + "/Room reflection.exr");
        probe.size = bounds;
        probe.center = centre - capture;
        probe.boxProjection = true;
        probe.intensity = .92f;
        probe.resolution = 128;
        probe.farClipPlane = 56;
        probe.renderDynamicObjects = true;
    }

    static void ServiceTiles(Transform lab, Vector3 centre, float halfWidth, float halfLength)
    {
        const float atlasMetres = 19.2f;
        var floor = Group("Wet service tiles", lab, centre);
        string meshName = SceneManager.GetActiveScene().name + " service floor";
        string path = Art + "/Meshes/" + meshName + ".asset";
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
        floor.gameObject.AddComponent<MeshRenderer>().sharedMaterial = materials["Floor"];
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

        PlaceWallPanels(wall, panelFinish, 1);
        if (bothSides)
            PlaceWallPanels(wall, panelFinish, -1);
    }

    static void PlaceWallPanels(Transform wall, Material panelFinish, int side)
    {
        Vector3 size = wall.localScale;
        int columns = Mathf.CeilToInt(size.x / 5.2f), rows = Mathf.CeilToInt(size.y / 4);
        float bayWidth = size.x / columns, bayHeight = size.y / rows;
        Vector3 scale = Divide(V(bayWidth / 5.2f, bayHeight / 4, 1), size);
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            Vector3 centre = V((column + .5f) * bayWidth - size.x * .5f, row * bayHeight - size.y * .5f,
                side * (size.z * .5f + .003f));
            var bay = FirstMarksModule("Panel Bay", wall, Divide(centre, size), scale);
            if (side < 0)
                bay.localRotation = Quaternion.Euler(0, 180, 0);
            if (panelFinish != materials["Room panel 0"])
            {
                var renderer = bay.GetComponentInChildren<MeshRenderer>();
                Material[] slots = renderer.sharedMaterials;
                int panel = Array.IndexOf(slots, materials["Room panel 0"]);
                if (panel < 0) throw new InvalidOperationException("Panel Bay is missing its face material.");
                slots[panel] = panelFinish;
                renderer.sharedMaterials = slots;
            }
        }
    }

    static void PlaceDeckPlates(Transform deck, float width, float length)
    {
        const float seam = .038f;
        int columns = Mathf.CeilToInt(width / 2.6f), rows = Mathf.CeilToInt(length / 2.6f);
        float plateWidth = width / columns, plateLength = length / rows;
        Vector3 scale = Divide(V(plateWidth - seam, 1, plateLength - seam), deck.localScale);
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            Vector3 centre = V((column + .5f) * plateWidth - width * .5f, TreadOffset,
                (row + .5f) * plateLength - length * .5f);
            FirstMarksModule("Deck Plate", deck, Divide(centre, deck.localScale), scale);
        }
    }

    static void WallBlock(Transform wall, string name, Vector3 position, Vector3 size, Material material)
    {
        var obj = Block(name, wall, Vector3.zero, Vector3.one, material, false);
        Vector3 parentScale = wall.localScale;
        obj.transform.localPosition = Divide(position, parentScale);
        obj.transform.localScale = Divide(size, parentScale);
    }

    static void AimWallLamp(Transform wall, Transform lights, Vector3 mountPoint, Vector3 target,
        Color color, float intensity, float range, bool shadows)
    {
        var mount = Group("Lamp mount", wall, wall.InverseTransformPoint(mountPoint));
        mount.localScale = Divide(Vector3.one, wall.lossyScale);
        var fixture = FirstMarksModule("Wall Lamp", mount, Vector3.zero, V(1.15f, 1.06f, 1));
        fixture.rotation = Quaternion.LookRotation(target - mountPoint, Vector3.up);
        Vector3 source = fixture.TransformPoint(V(0, -.065f, .34f));
        Spot(lights, source, source + fixture.forward, color, intensity, range, 87f, shadows);
    }

    static void Spot(Transform parent, Vector3 at, Vector3 target, Color color, float intensity, float range, float angle, bool shadows = false)
    {
        var light = Group("Cool wall wash", parent, at).gameObject.AddComponent<Light>();
        light.type = LightType.Spot; light.transform.rotation = Quaternion.LookRotation(target - at);
        light.color = color; light.intensity = intensity; light.range = range;
        light.spotAngle = angle; light.innerSpotAngle = angle * .62f;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None; light.shadowStrength = .8f;
        light.shadowBias = .08f; light.shadowNormalBias = .25f;
    }

    static BoxCollider Barrier(string name, float x, float top, float z, float width, float height, float length, bool bothSides = false)
    {
        var wall = Wall(name, course, V(x, top + height * .5f, z), Vector3.right,
            length, height, materials["Frame"], thickness: width);
        PanelWall(wall, materials["Room panel 0"], bothSides);
        return wall.GetComponent<BoxCollider>();
    }

    static void MakeMaterials()
    {
        const string folder = FirstMarksArt + "/Materials";
        materials.Clear();
        materials["Frame"] = Existing("LabFrame");
        materials["Steel"] = Existing("LabSteel");
        materials["Rubber"] = Existing("LabRubber");
        materials["Cyan"] = Existing("Route cyan");
        materials["Amber"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/Inkshift/Art/Launch amber.mat");
        materials["Checkpoint"] = Existing("Checkpoint confirmed");
        foreach (var pair in materials)
            if (!pair.Value) throw new InvalidOperationException("Missing material " + pair.Key);

        string wallMaps = FirstMarksArt + "/Textures/wall";
        var wallTints = new[]
        {
            new Color(1.20f, 1.23f, 1.29f), new Color(1.10f, 1.27f, 1.26f),
            new Color(1.25f, 1.22f, 1.19f), new Color(1.17f, 1.15f, 1.34f)
        };
        for (int i = 0; i < wallTints.Length; i++)
        {
            string name = i == 0 ? "Blue-grey wall plates" : Scenes[i] + " wall plates";
            materials["Room panel " + i] = FinishSurface(name, wallMaps, wallTints[i], Vector2.one, .59f, .87f);
        }
        materials["Deck"] = FinishSurface("Brushed deck plates", Finishes + "/plate", new Color(.68f, .70f, .74f), Vector2.one, .72f, .85f);
        materials["Floor"] = FinishSurface("Wet service tiles", Finishes + "/tile", Color.white, Vector2.one, .35f, 1f, clearCoat: true);
        var shutter = FinishSurface("Shutter steel", Finishes + "/shutter", Color.white, Vector2.one, .56f, 1);
        var lamp = Lit("Frosted wall lamp", new Color(.64f, .8f, .91f), .31f, 0, null, Vector2.one, false, folder);
        SetEmission(lamp, new Color(.79f, .9f, 1f), 3.35f);
        SetEmission(materials["Cyan"], new Color(.035f, .74f, 1f), 2.55f);
        SetEmission(materials["Amber"], new Color(1f, .28f, .045f), 1.95f);
        SetEmission(materials["Checkpoint"], new Color(.27f, 1f, .76f), 1.8f);
        var steel = materials["Steel"];
        steel.SetFloat("_Metallic", .72f);
        steel.SetFloat("_Smoothness", .49f);
        EditorUtility.SetDirty(steel);

        RemapFirstMarksModel("Panel Bay", ("NavyWall", materials["Room panel 0"]), ("Steel", steel), ("DarkSteel", materials["Frame"]));
        RemapFirstMarksModel("Deck Plate", ("WornDeck", materials["Deck"]), ("Steel", steel));
        RemapFirstMarksModel("Wall Lamp", ("DarkSteel", materials["Frame"]), ("ColdLamp", lamp));
        RemapFirstMarksModel("Shutter Slats", ("Shutter", shutter));
    }

    static void SetEmission(Material material, Color color, float strength)
    {
        material.SetColor("_EmissionColor", color * strength);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        EditorUtility.SetDirty(material);
    }

    static Material FinishSurface(string name, string maps, Color tint, Vector2 tiling, float normalStrength, float smoothness,
        bool clearCoat = false)
    {
        Texture2D ReadMap(string suffix, TextureImporterType type, bool srgb)
        {
            string path = maps + "_" + suffix + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException("Missing texture " + path);
            if (importer.textureType != type || importer.sRGBTexture != srgb ||
                importer.wrapMode != TextureWrapMode.Repeat || !importer.mipmapEnabled ||
                importer.filterMode != FilterMode.Trilinear || importer.anisoLevel != 8 ||
                importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        var baseMap = ReadMap("base", TextureImporterType.Default, true);
        var normal = ReadMap("normal", TextureImporterType.NormalMap, false);
        var packed = ReadMap("metallic_smoothness", TextureImporterType.Default, false);
        var surface = Lit(name, tint, smoothness, 1f, baseMap, tiling, false, FirstMarksArt + "/Materials");
        if (clearCoat)
        {
            var shader = Shader.Find("Universal Render Pipeline/Complex Lit");
            if (!shader) throw new InvalidOperationException("The clear-coat shader is unavailable.");
            surface.shader = shader;
            surface.SetFloat("_ClearCoat", 1f);
            surface.SetFloat("_ClearCoatMask", 1f);
            surface.SetFloat("_ClearCoatSmoothness", 1f);
            surface.SetTexture("_ClearCoatMap", ReadMap("coat", TextureImporterType.Default, false));
            surface.EnableKeyword("_CLEARCOATMAP");
        }
        surface.SetColor("_BaseColor", tint);
        surface.SetTexture("_BaseMap", baseMap);
        surface.SetTextureScale("_BaseMap", tiling);
        surface.SetTexture("_BumpMap", normal);
        surface.SetFloat("_BumpScale", normalStrength);
        surface.SetTexture("_MetallicGlossMap", packed);
        surface.SetFloat("_Metallic", 1f);
        surface.SetFloat("_Smoothness", smoothness);
        surface.SetFloat("_SmoothnessTextureChannel", 0);
        surface.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        surface.EnableKeyword("_NORMALMAP");
        surface.EnableKeyword("_METALLICSPECGLOSSMAP");
        EditorUtility.SetDirty(surface);
        return surface;
    }

    static void RemapFirstMarksModel(string name, params (string Slot, Material Finish)[] materials)
    {
        string path = FirstMarksArt + "/Models/" + name + ".fbx";
        if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
            throw new InvalidOperationException("Missing model " + path);
        var current = importer.GetExternalObjectMap();
        bool changed = false;
        foreach (var (slot, finish) in materials)
        {
            var source = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
            if (current.TryGetValue(source, out var material) && material == finish) continue;
            importer.AddRemap(source, finish);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
    }

    static Material Lit(string name, Color color, float smoothness, float metallic, Texture texture, Vector2 tiling,
        bool alphaSmoothness, string folder = Art + "/Materials")
    {
        string path = folder + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) throw new InvalidOperationException("Universal Render Pipeline/Lit shader is unavailable.");
        material = new Material(shader) { name = name };
        AssetDatabase.CreateAsset(material, path);
        material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", metallic);
        material.SetTexture("_BaseMap", texture); material.SetTextureScale("_BaseMap", tiling);
        material.SetFloat("_SmoothnessTextureChannel", alphaSmoothness ? 1 : 0);
        if (alphaSmoothness) material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        else material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material Existing(string name) => AssetDatabase.LoadAssetAtPath<Material>(Art + "/Materials/" + name + ".mat");

    static Mesh BeveledDeck(float width, float length)
    {
        string key = Mathf.RoundToInt(width * 100) + "x" + Mathf.RoundToInt(length * 100);
        if (deckMeshes.TryGetValue(key, out var cached)) return cached;
        string path = Art + "/Meshes/Deck " + key + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh) { deckMeshes[key] = mesh; return mesh; }
        const int points = 16;
        const float radius = .05f, corner = .10f, thickness = .48f;
        float[] y = { thickness * .5f, thickness * .5f - .293f * radius, thickness * .5f - radius,
            -thickness * .5f + radius, -thickness * .5f + .293f * radius, -thickness * .5f };
        float[] inset = { radius, .293f * radius, 0, 0, .293f * radius, radius };
        float[] angles = { 0, Mathf.PI * .25f, Mathf.PI * .5f, Mathf.PI * .5f, Mathf.PI * .75f, Mathf.PI };
        var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>();
        var top = new List<int>(); var sides = new List<int>();
        float u = Mathf.Max(2, Mathf.RoundToInt(width / 2.65f)) * .5f;
        float v = Mathf.Max(2, Mathf.RoundToInt(length / 2.65f)) * .5f;
        for (int ring = 0; ring < y.Length; ring++)
        for (int c = 0; c < 4; c++)
        {
            float middle = (c + .5f) * Mathf.PI * .5f;
            float cx = Mathf.Sign(Mathf.Cos(middle)) * (width * .5f - corner);
            float cz = Mathf.Sign(Mathf.Sin(middle)) * (length * .5f - corner);
            for (int point = 0; point < 4; point++)
            {
                float a = (c + point / 3f) * Mathf.PI * .5f;
                float nx = Mathf.Cos(a), nz = Mathf.Sin(a);
                float x = cx + nx * (corner - inset[ring]), z = cz + nz * (corner - inset[ring]);
                vertices.Add(V(x / width, y[ring] / thickness, z / length));
                float outward = Mathf.Sin(angles[ring]);
                normals.Add(V(nx * outward * width, Mathf.Cos(angles[ring]) * thickness,
                    nz * outward * length).normalized);
                uv.Add(V2((x / width + .5f) * u, (z / length + .5f) * v));
            }
        }
        int topCenter = vertices.Count; vertices.Add(V(0, .5f, 0)); normals.Add(Vector3.up); uv.Add(V2(u * .5f, v * .5f));
        int bottomCenter = vertices.Count; vertices.Add(V(0, -.5f, 0)); normals.Add(Vector3.down); uv.Add(V2(u * .5f, v * .5f));
        int last = (y.Length - 1) * points;
        for (int i = 0; i < points; i++)
        {
            int next = (i + 1) % points;
            top.AddRange(new[] { topCenter, next, i });
            for (int ring = 0; ring < y.Length - 1; ring++)
            {
                int a = ring * points + i, b = ring * points + next;
                sides.AddRange(new[] { a, b, a + points, b, b + points, a + points });
            }
            sides.AddRange(new[] { bottomCenter, last + i, last + next });
        }
        mesh = new Mesh { name = "Beveled deck " + key };
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.subMeshCount = 2;
        mesh.SetTriangles(top, 0); mesh.SetTriangles(sides, 1); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path); deckMeshes[key] = mesh;
        return mesh;
    }

    static GameObject Block(string name, Transform parent, Vector3 at, Vector3 scale, Material material, bool collider)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = name;
        obj.transform.SetParent(parent, false); obj.transform.localPosition = at; obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (!collider) Object.DestroyImmediate(obj.GetComponent<BoxCollider>());
        return obj;
    }

    static GameObject Cylinder(string name, Transform parent, Vector3 at, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder); obj.name = name;
        obj.transform.SetParent(parent, false); obj.transform.localPosition = at; obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        Object.DestroyImmediate(obj.GetComponent<Collider>());
        return obj;
    }

    static GameObject Module(string name, Transform parent, Vector3 at, Quaternion rotation, Vector3 scale)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "/Prefabs/" + name + ".prefab");
        if (!prefab) throw new InvalidOperationException("Missing lab prefab " + name);
        var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        obj.transform.localPosition = at; obj.transform.localRotation = rotation; obj.transform.localScale = scale;
        return obj;
    }

    static Transform FirstMarksModule(string name, Transform parent, Vector3 position, Vector3 scale)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FirstMarksArt + "/Models/" + name + ".fbx");
        if (!model) throw new InvalidOperationException("Missing First Marks module " + name);
        var obj = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        obj.transform.localPosition = position;
        obj.transform.localScale = scale;
        return obj.transform;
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
        titleCube.sharedMaterial = Existing("Lab gel amber");
        titleBall.sharedMaterial = Existing("Lab gel aqua");
        course = Group("Laboratory display", exhibit.transform, Vector3.zero); platformCount = 0;
        Deck("Exhibit plinth", 3.3f, -.4f, .5f, 6, 8);
        var lab = Group("Laboratory backdrop", null, Vector3.zero);
        BuildRoom(lab, camera.transform, 0, 12, -11, 19, 0);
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
