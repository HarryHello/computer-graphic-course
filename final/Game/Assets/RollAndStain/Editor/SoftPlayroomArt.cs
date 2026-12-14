using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

static class SoftPlayroomArt
{
    const string Root = "Assets/RollAndStain/Art/Soft Playroom";
    const string Shapes = Root + "/Meshes/";
    const string Finishes = Root + "/Materials/";
    const float FoamRepeat = .8f;
    static readonly Quaternion FaceUp = Quaternion.Euler(-90, 0, 0);
    static readonly Dictionary<string, Mesh> Cached = new();

    internal static Color Tint(string hex)
    {
        if (!ColorUtility.TryParseHtmlString("#" + hex, out Color color))
            throw new ArgumentException("Invalid playroom colour " + hex);
        return color;
    }

    internal static void MakeMaterials(Dictionary<string, Material> materials)
    {
        Folder(Root);
        Folder(Root + "/Meshes");
        Folder(Root + "/Materials");
        materials.Clear();
        Cached.Clear();

        string[] mint = { "ace0c2", "a6d9bf", "ace0c0", "b2dcc2" };
        for (int index = 0; index < mint.Length; index++)
            materials["Room panel " + index] = Foam("Mint wall " + (index + 1), mint[index]);
        materials["Partition mint"] = Foam("Partition mint", "a7d9ba");
        materials["Partition lilac"] = Foam("Lilac wall cushion", "c29ce5");
        materials["Seam"] = Foam("Lilac interlock backing", "b28bd8");
        materials["Frame"] = Foam("Violet moulded core", "623da8");
        materials["Steel"] = Foam("Lavender fittings", "9670cd");
        materials["Rubber"] = Foam("Indigo rubber", "39336a", "floor");
        materials["Deck"] = Foam("Butter yellow EVA", "ffbe62");
        materials["Cyan"] = Foam("Violet inlaid route markings", "592b9a");
        materials["Amber"] = Foam("Apricot takeoff markings", "f99136");
        materials["Checkpoint idle"] = Emissive("Mint checkpoint", "7de7d3", .14f);
        materials["Checkpoint"] = Emissive("Cyan checkpoint active", "81ffe1", .47f);
        materials["Opal"] = Emissive("Warm opal diffuser", "fff0c3", 1.8f);
        materials["Post cap"] = Foam("Lemon checkpoint cap", "f8c34b");
        materials["Shutter"] = Foam("Lilac roller pads", "a27bcf");
        var gel = Shader.Find("RollAndStain/Slime Gel");
        var stripe = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RollAndStain/Art/Textures/BallStripe.png");
        if (!stripe)
            throw new InvalidOperationException("Missing gel stripe texture.");
        materials["Gel cube"] = MaterialAsset("Tangerine jelly", gel);
        materials["Gel cube"].SetFloat("_PatternWeight", 0f);
        materials["Gel cube"].SetColor("_Tint", Tint("ff5810") * 1.22f);
        materials["Gel cube"].SetFloat("_PigmentDensity", .96f);
        materials["Gel cube"].SetFloat("_Refraction", .035f);
        materials["Gel cube"].SetFloat("_RoomReflection", .79f);
        materials["Gel cube"].SetFloat("_ClearShell", .91f);
        materials["Gel ball"] = MaterialAsset("Aquamarine jelly", gel);
        materials["Gel ball"].SetTexture("_Pattern", stripe);
        materials["Gel ball"].SetFloat("_PatternWeight", .37f);
        materials["Gel ball"].SetFloat("_PigmentDensity", .37f);
        materials["Gel ball"].SetFloat("_Refraction", .025f);
        materials["Gel ball"].SetColor("_Tint", Tint("22e8cc"));
        materials["Gel ball"].SetFloat("_RoomReflection", .73f);
        materials["Gel ball"].SetFloat("_ClearShell", .52f);
        materials["Ink"] = MaterialAsset("Playroom wet pigments", Shader.Find("RollAndStain/Liquid Ink"));
        materials["Ink"].SetColor("_Orange", Tint("f64e0b"));
        materials["Ink"].SetColor("_Aqua", Tint("1adebc"));
        materials["Ink"].SetFloat("_RoomReflection", .61f);
        foreach (Material material in materials.Values)
            EditorUtility.SetDirty(material);
    }

    static void Folder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            int separator = path.LastIndexOf('/');
            AssetDatabase.CreateFolder(path.Substring(0, separator), path.Substring(separator + 1));
        }
    }

    static Material MaterialAsset(string name, Shader shader)
    {
        if (!shader)
            throw new InvalidOperationException("Missing shader for " + name);
        string path = Finishes + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        return material;
    }

    static Texture2D Map(string file, TextureImporterType type, bool srgb)
    {
        string path = Root + "/Surfaces/" + file + ".png";
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            throw new InvalidOperationException("Missing playroom texture at " + path);
        if (importer.textureType != type || importer.sRGBTexture != srgb || importer.anisoLevel != 8 ||
            importer.wrapMode != TextureWrapMode.Repeat || !importer.mipmapEnabled ||
            importer.filterMode != FilterMode.Trilinear || importer.maxTextureSize != 1024 ||
            importer.alphaSource != TextureImporterAlphaSource.FromInput)
        {
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.anisoLevel = 8;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 1024;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    internal static Material PaintedPanel(string id, Material foam, Rect pixels, float width, float height)
    {
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Route doodles.png");
        if (!atlas)
            throw new InvalidOperationException("Missing route doodles atlas.");

        // The source uses top-left pixel coordinates. Viewed from +Z, panel +X points left.
        // Use the source resolution even if the active build target downsamples the texture.
        var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(atlas));
        if (importer.mipmapEnabled)
        {
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
        Vector2 texel = new(1f / sourceWidth, 1f / sourceHeight);
        Vector2 centre = Vector2.Scale(pixels.center, texel);
        Vector2 size = Vector2.Scale(pixels.size, texel);
        var material = MaterialAsset("Guide " + id, foam.shader);
        material.CopyPropertiesFromMaterial(foam);
        material.SetTexture("_WallArt", atlas);
        material.SetTextureScale("_WallArt", new Vector2(-size.x / width, size.y / height));
        material.SetTextureOffset("_WallArt", new Vector2(centre.x, 1f - centre.y));
        material.SetVector("_WallArtRect", new Vector4(
            (pixels.xMin + .5f) * texel.x, 1f - (pixels.yMax - .5f) * texel.y,
            (pixels.xMax - .5f) * texel.x, 1f - (pixels.yMin + .5f) * texel.y));
        material.SetFloat("_UseWallArt", 1f);
        material.EnableKeyword("_WALL_ART");
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    static Material Foam(string name, string color, string set = "foam")
    {
        var material = MaterialAsset(name, Shader.Find("RollAndStain/Playroom Phong"));
        var surface = Map(set + "_surface", TextureImporterType.Default, false);
        bool wetFloor = set == "floor";
        material.SetColor("_BaseColor", Tint(color));
        material.SetTexture("_BaseMap", Map(set + "_base", TextureImporterType.Default, true));
        material.SetTexture("_BumpMap", Map(set + "_normal", TextureImporterType.NormalMap, false));
        material.SetTexture("_MetallicGlossMap", surface);
        material.SetFloat("_BumpScale", wetFloor ? .56f : .69f);
        material.SetFloat("_OcclusionStrength", .34f);
        material.SetFloat("_Shininess", wetFloor ? 50f : 32f);
        material.SetFloat("_Specular", wetFloor ? .48f : .145f);
        material.SetFloat("_RoomReflection", wetFloor ? .55f : .09f);
        material.SetColor("_EmissionColor", Color.black);
        material.shaderKeywords = Array.Empty<string>();
        return material;
    }

    static Material Emissive(string name, string color, float strength)
    {
        var material = MaterialAsset(name, Shader.Find("RollAndStain/Playroom Phong"));
        Color tint = Tint(color);
        material.SetColor("_BaseColor", tint);
        material.SetFloat("_Specular", .08f);
        material.SetColor("_EmissionColor", tint * strength);
        material.shaderKeywords = Array.Empty<string>();
        return material;
    }

    internal static Transform Units(Transform parent, string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        Vector3 size = parent.localScale;
        child.localScale = new Vector3(1 / size.x, 1 / size.y, 1 / size.z);
        return child;
    }

    internal static GameObject Visual(string name, Transform parent, Vector3 position, Quaternion rotation, Mesh mesh, Material finish)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.transform.SetLocalPositionAndRotation(position, rotation);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        child.AddComponent<MeshRenderer>().sharedMaterial = finish;
        return child;
    }

    internal static GameObject Cushion(string name, Transform parent, Vector3 centre, Vector3 size, Material finish,
        float corner, float bevel, Quaternion? rotation = null)
    {
        var mesh = Box(size.x, size.z, size.y, corner, bevel);
        return Visual(name, parent, centre, (rotation ?? Quaternion.identity) * FaceUp, mesh, finish);
    }

    internal static Mesh Box(float width, float height, float thick, float corner, float bevel)
    {
        string key = $"Rounded {MM(width)}-{MM(height)}-{MM(thick)}-{MM(corner)}-{MM(bevel)}";
        return Asset(key, () =>
        {
            float radius = Mathf.Min(corner, Mathf.Min(width, height) * .49f);
            return Extrude(RoundedRectangle(width, height, radius), thick, Mathf.Min(bevel, radius * .68f), convex: true);
        });
    }

    static List<Vector2> RoundedRectangle(float width, float height, float radius)
    {
        var outline = new List<Vector2>(24);
        for (int corner = 0; corner < 4; corner++)
        {
            float x = (corner is 0 or 3 ? 1 : -1) * (width * .5f - radius);
            float y = (corner < 2 ? 1 : -1) * (height * .5f - radius);
            for (int point = 0; point <= 5; point++)
            {
                float angle = (corner + point / 5f) * Mathf.PI * .5f;
                outline.Add(new Vector2(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle)));
            }
        }
        return outline;
    }

    internal static Mesh Interlock(float width, float height, float depth, int edges, bool tallPad = false)
    {
        string key = (tallPad ? "Divider pad " : "Jigsaw ") + $"{MM(width)}-{MM(height)}-{MM(depth)}-{edges}";
        return Asset(key, () =>
        {
            float x = width * .5f, y = height * .5f;
            Vector2[] corners = { new(-x, -y), new(x, -y), new(x, y), new(-x, y) };
            var outline = new List<Vector2>();
            for (int edge = 0; edge < 4; edge++)
            {
                Vector2 a = corners[edge], b = corners[(edge + 1) % 4];
                outline.Add(a);
                if ((edges & (1 << edge)) == 0)
                    continue;

                float length = (b - a).magnitude;
                float margin = Mathf.Min(tallPad ? .37f : .31f, length * .18f) / length;
                float toothed = 1 - 2 * margin;
                float pitch = tallPad ? .86f : .61f;
                int count = Mathf.Clamp(Mathf.RoundToInt(length * toothed / pitch), 1, 15);
                Vector2 raised = edge % 2 == 0 ? Vector2.up : (tallPad ? Vector2.left : Vector2.right);
                float crest = tallPad ? .245f : .199f;
                float step = toothed / count;
                for (int i = 0; i < count; i++)
                {
                    float start = margin + i * step;
                    Vector2 At(float along, float push) => Vector2.Lerp(a, b, start + along * step) + raised * (push * crest);
                    outline.Add(At(.28f, 0));
                    outline.Add(At(.28f, .49f));
                    outline.Add(At(.21f, .52f));
                    outline.Add(At(.21f, 1));
                    outline.Add(At(.79f, 1));
                    outline.Add(At(.79f, .52f));
                    outline.Add(At(.72f, .49f));
                    outline.Add(At(.72f, 0));
                }
            }
            // Both tiles follow the same nominal puzzle line. Inset each from that
            // line so the lilac joint stays the same width at a tooth and a valley.
            var spaced = new List<Vector2>(outline.Count);
            for (int i = 0; i < outline.Count; i++)
                spaced.Add(outline[i] - Outward(outline, i, out float alignment) * ((tallPad ? .021f : .024f) / alignment));
            return Extrude(RoundCorners(spaced, tallPad ? .07f : .044f, 2), depth, tallPad ? .028f : .012f,
                closedBack: false);
        });
    }

    internal static Mesh DividerRim(float width, float height, float depth)
    {
        return Asset($"Rolled mint divider edge {MM(width)}-{MM(height)}-{MM(depth)}", () =>
        {
            const float radius = .55f, band = .40f;
            const int cornerPoints = 8, points = 4 * cornerPoints, sections = 20;
            var vertices = new Vector3[points * sections];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[vertices.Length * 6];
            for (int section = 0; section < sections; section++)
            {
                float angle = Mathf.PI * 2 * section / sections;
                float round = Mathf.Cos(angle), lift = Mathf.Sin(angle);
                float inset = band * (1 - round) * .5f;
                for (int i = 0; i < points; i++)
                {
                    int corner = i / cornerPoints;
                    float curve = (corner + (i % cornerPoints) / (cornerPoints - 1f)) * Mathf.PI * .5f;
                    Vector2 outward = new(Mathf.Cos(curve), Mathf.Sin(curve));
                    float x = (corner is 0 or 3 ? 1 : -1) * (width * .5f - radius);
                    float y = (corner < 2 ? 1 : -1) * (height * .5f - radius);
                    Vector2 point = new Vector2(x, y) + outward * (radius - inset);
                    float z = lift * depth * .5f;
                    int index = section * points + i;
                    vertices[index] = new Vector3(point.x, point.y, z);
                    normals[index] = new Vector3(outward.x * round / band, outward.y * round / band, lift / depth).normalized;
                    uv[index] = new Vector2(point.x + z * .43f, point.y + z * .27f) / FoamRepeat;
                    int next = section * points + (i + 1) % points;
                    int continuing = ((section + 1) % sections) * points;
                    int c = continuing + i, d = continuing + (i + 1) % points;
                    int f = index * 6;
                    triangles[f] = index;
                    triangles[f + 1] = next;
                    triangles[f + 2] = c;
                    triangles[f + 3] = next;
                    triangles[f + 4] = d;
                    triangles[f + 5] = c;
                }
            }
            var mesh = new Mesh { vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.RecalculateTangents();
            return mesh;
        });
    }

    internal static Mesh DividerBacking(Vector3 scale)
    {
        return Asset($"Inset divider lining {MM(scale.x)}-{MM(scale.y)}-{MM(scale.z)}", () =>
        {
            Mesh mesh = Extrude(RoundedRectangle(scale.x - .43f, scale.y - .43f, .39f),
                scale.z, .095f, convex: true);
            Vector3[] positions = mesh.vertices, normals = mesh.normals;
            Vector3 reciprocal = new(1 / scale.x, 1 / scale.y, 1 / scale.z);
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = Vector3.Scale(positions[i], reciprocal);
                normals[i] = Vector3.Scale(normals[i], scale).normalized;
            }
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        });
    }

    internal static Mesh Arrow()
    {
        return Asset("Soft direction inlay", () => Extrude(RoundCorners(new Vector2[] {
            new(-.15f, -.54f), new(.15f, -.54f), new(.15f, .13f), new(.42f, .13f),
            new(0, .55f), new(-.42f, .13f), new(-.15f, .13f)
        }, .049f), .024f, .009f));
    }

    internal static Mesh Ring()
    {
        return Asset("Checkpoint inlay", () =>
        {
            const int points = 96;
            var vertices = new Vector3[points * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[points * 6];
            for (int i = 0; i < points; i++)
            {
                float angle = i * Mathf.PI * 2 / points;
                var basis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                vertices[i * 2] = basis * 1.14f;
                vertices[i * 2 + 1] = basis * .966f;
                uv[i * 2] = (Vector2)vertices[i * 2];
                uv[i * 2 + 1] = (Vector2)vertices[i * 2 + 1];
                int a = i * 2, b = (i + 1) % points * 2;
                triangles[i * 6] = a;
                triangles[i * 6 + 1] = b;
                triangles[i * 6 + 2] = a + 1;
                triangles[i * 6 + 3] = a + 1;
                triangles[i * 6 + 4] = b;
                triangles[i * 6 + 5] = b + 1;
            }
            var mesh = new Mesh { vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        });
    }

    static Vector2 LampOutline(float angle)
    {
        float y = Mathf.Sin(angle);
        return new Vector2((.485f - .128f * y) * Mathf.Cos(angle), .399f * y + .082f * y * y);
    }

    internal static Mesh LampHousing()
    {
        return Asset("Moulded night-light housing", () =>
        {
            var outline = new List<Vector2>(48);
            for (int point = 0; point < 48; point++)
                outline.Add(LampOutline(Mathf.PI * 2 * point / 48) * 1.12f);
            return Extrude(outline, .255f, .078f, convex: true);
        });
    }

    internal static Mesh Dome()
    {
        return Asset("Opal night-light dome", () =>
        {
            const int bands = 12, segments = 36;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int band = 0; band <= bands; band++)
            {
                float phi = Mathf.PI * .5f * band / (bands + .01f);
                float radius = Mathf.Cos(phi);
                for (int i = 0; i <= segments; i++)
                {
                    float angle = Mathf.PI * 2 * i / segments;
                    Vector2 outline = LampOutline(angle) * radius;
                    vertices.Add(new Vector3(outline.x, outline.y - .041f * Mathf.Sin(phi), .28f * Mathf.Sin(phi)));
                    uv.Add(new Vector2(i / (float)segments, band / (float)bands));
                    if (band == bands || i == segments)
                        continue;
                    int a = band * (segments + 1) + i, b = a + segments + 1;
                    triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        });
    }

    // Only retire dimension-keyed meshes from this generator. Other scenes, prefabs,
    // editor assets and preloaded resources can all own references to them.
    internal static void PruneMeshes()
    {
        var pattern = new System.Text.RegularExpressions.Regex(
            @"^(Rounded|Jigsaw|Divider pad|Rolled mint divider edge|Inset divider lining) \d+(-\d+){2,4}\.asset$");
        var candidates = AssetDatabase.FindAssets("t:Mesh", new[] { Shapes.TrimEnd('/') })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => path.StartsWith(Shapes, StringComparison.Ordinal) &&
                pattern.IsMatch(path.Substring(Shapes.Length))).ToHashSet();
        var roots = AssetDatabase.GetAllAssetPaths()
            .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                !AssetDatabase.IsValidFolder(path) && !candidates.Contains(path))
            .Concat(PlayerSettings.GetPreloadedAssets().Where(asset => asset).Select(asset => AssetDatabase.GetAssetPath(asset)))
            .ToArray();
        candidates.ExceptWith(AssetDatabase.GetDependencies(roots, true));
        foreach (string path in candidates)
        {
            if (!AssetDatabase.MoveAssetToTrash(path))
                throw new InvalidOperationException("Could not retire generated mesh " + path);
        }
        Cached.Clear();
        Debug.Log($"Retired {candidates.Count} unreferenced playroom meshes.");
    }

    static int MM(float value) => Mathf.RoundToInt(value * 1000);

    static Mesh Asset(string key, Func<Mesh> generate)
    {
        if (Cached.TryGetValue(key, out Mesh mesh))
            return mesh;
        string path = Shapes + key + ".asset";
        Mesh authored = generate();
        authored.name = key;
        mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh)
        {
            // Updating the mesh streams also invalidates the old GPU index buffer.
            mesh.Clear(false);
            mesh.indexFormat = authored.indexFormat;
            mesh.vertices = authored.vertices;
            mesh.normals = authored.normals;
            mesh.tangents = authored.tangents;
            mesh.uv = authored.uv;
            mesh.triangles = authored.triangles;
            mesh.bounds = authored.bounds;
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
            UnityEngine.Object.DestroyImmediate(authored);
        }
        else
        {
            mesh = authored;
            AssetDatabase.CreateAsset(mesh, path);
        }
        Cached.Add(key, mesh);
        return mesh;
    }

    static List<Vector2> RoundCorners(IReadOnlyList<Vector2> polygon, float round, int segments = 3)
    {
        var outline = new List<Vector2>();
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector2 point = polygon[i];
            Vector2 before = polygon[(i + polygon.Count - 1) % polygon.Count] - point;
            Vector2 after = polygon[(i + 1) % polygon.Count] - point;
            float trim = Mathf.Min(round, .38f * Mathf.Min(before.magnitude, after.magnitude));
            for (int segment = 0; segment <= segments; segment++)
            {
                float t = segment / (float)segments;
                outline.Add(point + trim * ((1 - t) * (1 - t) * before.normalized + t * t * after.normalized));
            }
        }
        return outline;
    }

    static Mesh Extrude(IReadOnlyList<Vector2> outline, float thickness, float bevel, bool convex = false, bool closedBack = true)
    {
        int rearRings = closedBack ? 4 : 1;
        int ringCount = rearRings + 4;
        int count = outline.Count;
        float inset = Mathf.Min(bevel, thickness * .46f);
        var vertices = new Vector3[ringCount * count];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var faces = new List<int>();
        var cap = new Vector2[count];

        for (int ring = 0; ring < ringCount; ring++)
        {
            bool rear = ring < rearRings;
            float angle = (rear ? ring - rearRings + 1 : ring - rearRings) * Mathf.PI / 6;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            float z = (rear ? -1 : 1) * (thickness * .5f - inset) + sin * inset;
            if (rear && !closedBack)
                z = -thickness * .5f;
            for (int i = 0; i < count; i++)
            {
                Vector2 outside = Outward(outline, i, out float alignment);
                Vector2 point = outline[i] - outside * (inset * (1 - cos) / alignment);
                int index = ring * count + i;
                vertices[index] = new Vector3(point.x, point.y, z);
                normals[index] = new Vector3(outside.x * cos, outside.y * cos, sin);
                uv[index] = new Vector2(point.x + z * .41f, point.y + z * .24f) / FoamRepeat;
                if (ring == ringCount - 1)
                    cap[i] = point;
                else
                {
                    int next = ring * count + (i + 1) % count;
                    faces.AddRange(new[] { index, next, index + count, next, next + count, index + count });
                }
            }
        }

        int last = (ringCount - 1) * count;
        List<int> ears = convex ? ConvexCap(count) : Triangulate(cap);
        for (int i = 0; i < ears.Count; i += 3)
        {
            faces.AddRange(new[] { ears[i] + last, ears[i + 1] + last, ears[i + 2] + last });
            if (closedBack)
                faces.AddRange(new[] { ears[i + 2], ears[i + 1], ears[i] });
        }
        var mesh = new Mesh { vertices = vertices, normals = normals, uv = uv, triangles = faces.ToArray() };
        mesh.RecalculateTangents();
        return mesh;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    static Vector2 Outward(IReadOnlyList<Vector2> outline, int index, out float alignment)
    {
        int count = outline.Count;
        Vector2 before = (outline[index] - outline[(index + count - 1) % count]).normalized;
        Vector2 after = (outline[(index + 1) % count] - outline[index]).normalized;
        Vector2 beforeNormal = new(before.y, -before.x), afterNormal = new(after.y, -after.x);
        Vector2 outside = (beforeNormal + afterNormal).normalized;
        alignment = Mathf.Max(.58f, Vector2.Dot(outside, afterNormal));
        return outside;
    }

    static List<int> ConvexCap(int count)
    {
        var triangles = new List<int>((count - 2) * 3);
        for (int i = 1; i < count - 1; i++)
            triangles.AddRange(new[] { 0, i, i + 1 });
        return triangles;
    }

    static List<int> Triangulate(Vector2[] points)
    {
        var triangles = new List<int>();
        var remaining = Enumerable.Range(0, points.Length).ToList();
        while (remaining.Count > 3)
        {
            bool clipped = false;
            for (int i = 0; i < remaining.Count; i++)
            {
                int a = remaining[(i + remaining.Count - 1) % remaining.Count], b = remaining[i];
                int c = remaining[(i + 1) % remaining.Count];
                Vector2 pa = points[a], pb = points[b], pc = points[c];
                if (Cross(pb - pa, pc - pb) <= 1e-8f)
                    continue;
                bool occupied = remaining.Any(index => index != a && index != b && index != c &&
                    Cross(pb - pa, points[index] - pa) >= -1e-8f &&
                    Cross(pc - pb, points[index] - pb) >= -1e-8f &&
                    Cross(pa - pc, points[index] - pc) >= -1e-8f);
                if (occupied)
                    continue;
                triangles.AddRange(new[] { a, b, c });
                remaining.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
            {
                int flat = remaining.FindIndex(index =>
                {
                    int i = remaining.IndexOf(index);
                    var previous = points[remaining[(i + remaining.Count - 1) % remaining.Count]];
                    var next = points[remaining[(i + 1) % remaining.Count]];
                    return Mathf.Abs(Cross(points[index] - previous, next - points[index])) <= 1e-8f;
                });
                if (flat < 0)
                    throw new InvalidOperationException("The bevel could not be triangulated.");
                remaining.RemoveAt(flat);
            }
        }
        triangles.AddRange(remaining);
        return triangles;
    }

    internal static VolumeProfile Grade()
    {
        string path = Root + "/Playroom grade.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (!profile)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        Add<Tonemapping>(profile).mode.Override(TonemappingMode.Neutral);
        var bloom = Add<Bloom>(profile);
        bloom.threshold.Override(1.38f);
        bloom.intensity.Override(.22f);
        bloom.scatter.Override(.63f);
        var color = Add<ColorAdjustments>(profile);
        color.postExposure.Override(.20f);
        color.contrast.Override(3f);
        color.saturation.Override(6f);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static T Add<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet<T>(out var value))
            return value;
        value = profile.Add<T>(false);
        AssetDatabase.AddObjectToAsset(value, profile);
        return value;
    }

    internal static Cubemap StudioReflection()
    {
        string path = Root + "/Playroom softbox.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        if (existing)
            return existing;

        const int size = 64;
        var cube = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "Playroom softbox" };
        for (int face = 0; face < 6; face++)
        {
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size * 2 - 1;
                float v = (y + .5f) / size * 2 - 1;
                Vector3 direction = ((CubemapFace)face switch {
                    CubemapFace.PositiveX => new Vector3(1, -v, -u),
                    CubemapFace.NegativeX => new Vector3(-1, -v, u),
                    CubemapFace.PositiveY => new Vector3(u, 1, v),
                    CubemapFace.NegativeY => new Vector3(u, -1, -v),
                    CubemapFace.PositiveZ => new Vector3(u, -v, 1),
                    _ => new Vector3(-u, -v, -1)
                }).normalized;
                Color room = Color.Lerp(Tint("605087").linear, Tint("bbc5be").linear, (direction.y + 1) * .5f);
                float lamp = Mathf.Pow(Mathf.Max(0, Vector3.Dot(direction, new Vector3(-.48f, .83f, -.28f).normalized)), 75);
                float fill = Mathf.Pow(Mathf.Max(0, Vector3.Dot(direction, new Vector3(.61f, .74f, .24f).normalized)), 28);
                Color pixel = room * .68f + Tint("fff1cd").linear * (lamp * 3.8f + fill * .93f);
                pixel.a = 1;
                pixels[y * size + x] = pixel;
            }
            cube.SetPixels(pixels, (CubemapFace)face);
        }
        cube.Apply();
        AssetDatabase.CreateAsset(cube, path);
        return cube;
    }
}
