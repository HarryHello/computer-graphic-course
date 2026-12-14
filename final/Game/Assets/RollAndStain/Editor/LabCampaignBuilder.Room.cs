using System.Collections.Generic;
using System.Linq;
using RollAndStain;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class LabCampaignBuilder
{
    static void BuildRoom(Transform lab, Transform camera, float centreX, float halfWidth, float near, float far, Layout style,
        Vector3? exit = null, BoxCollider divider = null, Transform player = null)
    {
        bool playable = exit.HasValue;
        bool training = playable && style == Layout.FirstMarks;
        float mid = (near + far) * .5f, length = far - near;
        float floor = playable ? ServiceFloor : -1.04f;
        float ceiling = style switch
        {
            Layout.QuarterTurn => 12.2f,
            // Keep the chase camera inside the room at the peak of the boosted ramp flight.
            Layout.TransferWing => 17.55f,
            _ => 10.1f
        };
        float height = ceiling - floor, middleY = (ceiling + floor) * .5f;
        float left = centreX - halfWidth, right = centreX + halfWidth;
        Material panel = materials["Room panel " + (int)style];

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
            properties.FindProperty("kind").intValue = (int)ZoneKind.ServiceFloor;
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
        var shader = Shader.Find("RollAndStain/Course Surface");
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
        string path = "Assets/RollAndStain/Art/Soft Playroom/Meshes/" + meshName + ".asset";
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
        bool painted = panelFinish.IsKeywordEnabled("_WALL_ART");
        int columns = painted ? 1 : Mathf.Max(1, Mathf.RoundToInt(size.x / 4.8f));
        int rows = painted ? 1 : Mathf.Max(1, Mathf.RoundToInt(size.y / 3.65f));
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
}
