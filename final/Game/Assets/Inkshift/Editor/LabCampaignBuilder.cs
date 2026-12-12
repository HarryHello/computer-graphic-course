using System;
using System.Collections.Generic;
using System.Linq;
using Inkshift;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Rebuilds the authored campaign while retaining each scene's player, camera and flow objects.
public static partial class LabCampaignBuilder
{
    const string SceneDir = "Assets/Inkshift/Scenes/";
    const string GuideName = "Route Guide (ordered test anchors)";
    const float ServiceFloor = -4.8f;
    const float TreadThickness = .42f;
    const float TreadOffset = .26f;
    const float PortalHalfWidth = 2.04f;
    const float PortalHeight = 3.38f;
    static readonly Dictionary<string, Material> materials = new();
    static Transform course, markers, guide;
    static GameFlow flow;
    static int guideIndex;
    static Mesh arrow;
    static int platformCount, checkpointCount;
    static readonly List<Vector3> route = new();

    [MenuItem("Inkshift/Rebuild laboratory campaign (all scenes)")]
    public static void RebuildCampaign() => Rebuild(true, Layouts.Keys.ToArray());

    [MenuItem("Inkshift/Rebuild remaining laboratory routes and title")]
    public static void RebuildRemainingRoutes() => Rebuild(true, Layout.Slipstream, Layout.QuarterTurn, Layout.TransferWing);

    [MenuItem("Inkshift/Rebuild route/First Marks")]
    public static void RebuildFirstMarks() => Rebuild(false, Layout.FirstMarks);

    [MenuItem("Inkshift/Rebuild route/Slipstream")]
    public static void RebuildSlipstream() => Rebuild(false, Layout.Slipstream);

    [MenuItem("Inkshift/Rebuild route/Quarter Turn")]
    public static void RebuildQuarterTurn() => Rebuild(false, Layout.QuarterTurn);

    [MenuItem("Inkshift/Rebuild route/Transfer Wing")]
    public static void RebuildTransferWing() => Rebuild(false, Layout.TransferWing);

    [MenuItem("Inkshift/Rebuild laboratory title")]
    public static void RebuildTitle() => Rebuild(true);

    static Campaign LoadCampaign(out Dictionary<string, int> stageIndices)
    {
        const string path = "Assets/Inkshift/Campaign.asset";
        var campaign = AssetDatabase.LoadAssetAtPath<Campaign>(path);
        if (!campaign) throw new InvalidOperationException("Missing campaign at " + path);
        stageIndices = new Dictionary<string, int>();
        var sceneNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RenderingLab.SceneName };
        if (string.IsNullOrWhiteSpace(campaign.MenuScene) || !sceneNames.Add(campaign.MenuScene))
            throw new InvalidOperationException("Campaign needs a distinct title scene.");
        for (int i = 0; i < campaign.Count; i++)
        {
            StageInfo stage = campaign[i];
            if (string.IsNullOrWhiteSpace(stage.Id) || !stageIndices.TryAdd(stage.Id, i))
                throw new InvalidOperationException($"Campaign stage {i} has a missing or duplicate ID '{stage.Id}'.");
            if (string.IsNullOrWhiteSpace(stage.Scene) || !sceneNames.Add(stage.Scene))
                throw new InvalidOperationException($"Campaign route '{stage.Id}' has a missing or duplicate scene '{stage.Scene}'.");
        }
        foreach (var layout in Layouts.Values)
            if (!stageIndices.ContainsKey(layout.Id))
                throw new InvalidOperationException("Campaign is missing the route ID " + layout.Id);
        return campaign;
    }

    static string ScenePath(string sceneName)
    {
        string path = SceneDir + sceneName + ".unity";
        if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
            throw new InvalidOperationException("Missing scene at " + path);
        return path;
    }

    static void Rebuild(bool title, params Layout[] layouts)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before rebuilding.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save all open scenes before rebuilding.");

        Campaign campaign = LoadCampaign(out var stageIndices);
        var stages = new List<(Layout Layout, int Stage, string Path)>();
        foreach (Layout layout in layouts)
        {
            int stage = stageIndices[Layouts[layout].Id];
            stages.Add((layout, stage, ScenePath(campaign[stage].Scene)));
        }
        string titlePath = title ? ScenePath(campaign.MenuScene) : null;

        SoftPlayroomArt.MakeMaterials(materials);
        arrow = SoftPlayroomArt.Arrow();
        foreach (var stage in stages) BuildStage(stage.Layout, stage.Stage, stage.Path);
        if (title) BuildTitle(titlePath);
        AssetDatabase.SaveAssets();
        Debug.Log("Selected laboratory scenes rebuilt and saved. Use Inkshift/Validate build scenes for checks.");
    }

    static void BuildStage(Layout style, int stageIndex, string path)
    {
        var scene = EditorSceneManager.OpenScene(path);
        flow = Object.FindFirstObjectByType<GameFlow>();
        var player = Object.FindFirstObjectByType<ShapeMotor>();
        var camera = Object.FindFirstObjectByType<QuarterCamera>();
        var ink = Object.FindFirstObjectByType<PaintTrail>();
        if (!flow || !player || !camera || !ink)
            throw new InvalidOperationException(scene.name + " is missing its shared gameplay objects.");
        ConfigureLook(player, camera, ink, style);
        var keep = new HashSet<GameObject> { flow.transform.root.gameObject, player.transform.root.gameObject,
            camera.transform.root.gameObject, ink.transform.root.gameObject };
        foreach (var root in scene.GetRootGameObjects())
            if (!keep.Contains(root)) Object.DestroyImmediate(root);

        var lab = Group("Laboratory", null, Vector3.zero);
        course = Group("Course", null, Vector3.zero);
        markers = Group("Route Markers", null, Vector3.zero);
        guide = Group(GuideName, null, Vector3.zero);
        guideIndex = platformCount = checkpointCount = 0;
        route.Clear();
        var layout = Layouts[style];
        var start = Group("Start", markers, style == Layout.Slipstream ? V(-9, 0, 0) : V(0, 0, 0));
        var properties = new SerializedObject(flow);
        properties.FindProperty("stageIndex").intValue = stageIndex;
        properties.FindProperty("startPoint").objectReferenceValue = start;
        properties.FindProperty("startAsBall").boolValue = false;
        properties.FindProperty("deathHeight").floatValue = ServiceFloor - 2f;
        properties.ApplyModifiedPropertiesWithoutUndo();
        BindShutterAudio(flow.GetComponent<FeedbackAudio>());
        BoxCollider divider = null;
        switch (style)
        {
            case Layout.FirstMarks: FirstMarks(); break;
            case Layout.Slipstream: Slipstream(); break;
            case Layout.QuarterTurn: divider = QuarterTurn(); break;
            case Layout.TransferWing: TransferWing(); break;
        }
        Vector3 exit = layout.Exit;
        Exit(exit, arrivesBall: style == Layout.Slipstream);
        BuildRoom(lab, camera.transform, layout.CentreX, layout.HalfWidth, -10f, exit.z - .02f, style, exit, divider, player.transform);
        ValidateAnchors(guide);
        AddJumpMarkers();
        float distance = 0;
        for (int i = 1; i < route.Count; i++) distance += Vector3.Distance(route[i - 1], route[i]);
        Debug.Log($"{scene.name}: {platformCount} traversable surfaces, {checkpointCount} checkpoints, " +
                  $"{distance:F0} m between {guide.childCount} supported route anchors.");
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save " + scene.name + ".");
    }

    static void ConfigureLook(ShapeMotor player, QuarterCamera camera, PaintTrail ink, Layout style)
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
        bool wideView = style is Layout.Slipstream or Layout.TransferWing;
        framing.FindProperty("distance").floatValue = wideView ? 7.5f : 6.9f;
        framing.FindProperty("height").floatValue = wideView ? 6.4f : 5.9f;
        framing.FindProperty("lookAhead").floatValue = style == Layout.FirstMarks ? 2.35f : 2.7f;
        framing.FindProperty("fieldOfView").floatValue = style == Layout.QuarterTurn ? 57.2f : 61.7f;
        framing.ApplyModifiedPropertiesWithoutUndo();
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

    static void BuildTitle(string path)
    {
        var scene = EditorSceneManager.OpenScene(path);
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
        BuildRoom(lab, camera.transform, 0, 12, -11, 19, Layout.FirstMarks, player: exhibit.transform);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save " + scene.name + ".");
    }

    // Marks suggested edge positions, so a test follows the route from edge to edge rather than jumping from pad centres.
    static void AddJumpMarkers()
    {
        for (int i = 1; i < guide.childCount; i++)
        {
            var destination = guide.GetChild(i); var previous = guide.GetChild(i - 1);
            if (!(destination.name.Contains(" | J1 | ") || destination.name.Contains(" | J2 | "))) continue;
            if (!FloorAt(previous, out var startFloor) || !FloorAt(destination, out var endFloor)) continue;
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
