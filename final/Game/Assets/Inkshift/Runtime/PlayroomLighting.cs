using UnityEngine;
using UnityEngine.Rendering;

namespace Inkshift
{
    [DefaultExecutionOrder(200)]
    public sealed class PlayroomLighting : MonoBehaviour
    {
        const int RoomMapSize = 2048, MovingMapSize = 1024;
        const float LightCellSize = 6f;
        static readonly Quaternion KeyRotation = Quaternion.Euler(66f, -33f, 0f);
        static readonly int MovingClip = Shader.PropertyToID("_PlayroomMovingClip");
        static readonly int MovingOrigin = Shader.PropertyToID("_PlayroomMovingOrigin");
        static readonly int Shadows = Shader.PropertyToID("_PlayroomShadows");
        static bool shadeAtVertices;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetShading() => shadeAtVertices = false;

        [SerializeField] Shader shadowShader;
        [SerializeField] Bounds roomBounds;
        [SerializeField] Transform focus;
        [SerializeField] MeshFilter[] staticCasters, movingCasters;
        [SerializeField] Light[] lamps;

        CommandBuffer commands;
        Material depthMaterial;
        CourseShadowMap roomMap, movingMap;
        Texture2D lampTable;
        bool roomDirty = true;
        int depthPass;
        public bool Gouraud => shadeAtVertices;

        public void Configure(Shader depth, Bounds bounds, Transform anchor, MeshFilter[] fixedGeometry,
            MeshFilter[] movingGeometry, Light[] roomLamps)
        {
            shadowShader = depth;
            roomBounds = bounds;
            focus = anchor;
            staticCasters = fixedGeometry;
            movingCasters = movingGeometry;
            lamps = roomLamps;
        }

        void Awake()
        {
            depthMaterial = new Material(shadowShader) { hideFlags = HideFlags.HideAndDontSave };
            depthPass = depthMaterial.FindPass("CourseDepth");
            commands = new CommandBuffer { name = "Playroom light-space depth" };
            roomMap = new CourseShadowMap(RoomMapSize, "Playroom static shadows");
            movingMap = new CourseShadowMap(MovingMapSize, "Playroom moving shadows");
            roomMap.Frame(KeyRotation, roomBounds);
            Shader.SetGlobalTexture("_PlayroomMovingDepth", movingMap.Texture);

            Shader.SetGlobalVector("_PlayroomKey", KeyRotation * Vector3.back);
            Shader.SetGlobalVector("_PlayroomKeyColour", new Vector4(.89f, .81f, .70f));
            Shader.SetGlobalVector("_PlayroomFill", Quaternion.Euler(40f, 152f, 0f) * Vector3.back);
            Shader.SetGlobalVector("_PlayroomFillColour", new Vector4(.21f, .19f, .27f));
            Shader.SetGlobalMatrix("_PlayroomRoomClip", roomMap.ClipFromWorld);
            Shader.SetGlobalVector("_PlayroomRoomOrigin", roomMap.OriginAndRange);
            Shader.SetGlobalVector("_PlayroomShadowTexels", new Vector4(1f / RoomMapSize, 1f / MovingMapSize));
            Shader.SetGlobalFloat(Shadows, 0f);
            SetGouraud(shadeAtVertices);
            UploadLamps();
        }

        void UploadLamps()
        {
            // Three rows describe the lamps. Each remaining row indexes one Z slice.
            float first = roomBounds.min.z;
            int cells = Mathf.Max(1, Mathf.CeilToInt(roomBounds.size.z / LightCellSize));
            int width = lamps.Length + 1;
            var data = new Vector4[width * (3 + cells)];
            for (int i = 0; i < lamps.Length; i++)
            {
                Light lamp = lamps[i];
                Vector3 position = lamp.transform.position, direction = lamp.transform.forward;
                float outer = Mathf.Cos(lamp.spotAngle * Mathf.Deg2Rad * .5f);
                float inner = Mathf.Cos(lamp.innerSpotAngle * Mathf.Deg2Rad * .5f);
                float coneScale = lamp.type == LightType.Spot ? 1f / Mathf.Max(inner - outer, .001f) : 0f;
                Color radiance = lamp.color.linear * lamp.intensity;
                data[i] = new Vector4(position.x, position.y, position.z, 1f / (lamp.range * lamp.range));
                data[width + i] = new Vector4(radiance.r, radiance.g, radiance.b, coneScale);
                data[2 * width + i] = new Vector4(direction.x, direction.y, direction.z, coneScale > 0 ? -outer * coneScale : 1f);
            }

            for (int cell = 0; cell < cells; cell++)
            {
                float min = first + cell * LightCellSize;
                int row = (3 + cell) * width;
                int count = 0;
                for (int i = 0; i < lamps.Length; i++)
                {
                    float z = lamps[i].transform.position.z, range = lamps[i].range;
                    if (z + range >= min && z - range <= min + LightCellSize)
                    {
                        count++;
                        data[row + count].x = i;
                    }
                }
                data[row].x = count;
            }
            lampTable = new Texture2D(width, 3 + cells, TextureFormat.RGBAFloat, false, true)
            {
                name = "Playroom lamp parameters",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            lampTable.SetPixelData(data, 0);
            lampTable.Apply(false, true);
            Shader.SetGlobalTexture("_PlayroomLightTable", lampTable);
            Shader.SetGlobalVector("_PlayroomLightGrid", new Vector4(first, 1f / LightCellSize, cells));
        }

        public void SetGouraud(bool enabled)
        {
            shadeAtVertices = enabled;
            Shader.SetGlobalFloat("_PlayroomGouraud", enabled ? 1f : 0f);
        }

        void LateUpdate()
        {
            commands.Clear();
            if (roomDirty || !roomMap.Texture.IsCreated())
            {
                roomMap.Begin(commands);
                roomMap.Draw(commands, depthMaterial, depthPass, staticCasters, onlyVisible: true);
                Shader.SetGlobalTexture("_PlayroomRoomDepth", roomMap.Texture);
                roomDirty = false;
            }

            Vector3 centre = focus.position + Vector3.down * 1.2f;
            movingMap.Frame(KeyRotation, new Bounds(centre, new Vector3(21f, 17f, 24f)));
            bool restoreMoving = !movingMap.Texture.IsCreated();
            movingMap.Begin(commands);
            if (restoreMoving)
                Shader.SetGlobalTexture("_PlayroomMovingDepth", movingMap.Texture);
            movingMap.Draw(commands, depthMaterial, depthPass, movingCasters, onlyVisible: true);
            Graphics.ExecuteCommandBuffer(commands);

            Shader.SetGlobalMatrix(MovingClip, movingMap.ClipFromWorld);
            Shader.SetGlobalVector(MovingOrigin, movingMap.OriginAndRange);
            Shader.SetGlobalFloat(Shadows, 1f);
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector("_PlayroomLightGrid", Vector4.zero);
            Shader.SetGlobalFloat(Shadows, 0f);
            Shader.SetGlobalTexture("_PlayroomRoomDepth", Texture2D.whiteTexture);
            Shader.SetGlobalTexture("_PlayroomMovingDepth", Texture2D.whiteTexture);
            Shader.SetGlobalTexture("_PlayroomLightTable", Texture2D.blackTexture);
            commands?.Release();
            roomMap?.Dispose();
            movingMap?.Dispose();
            if (lampTable)
                Destroy(lampTable);
            if (depthMaterial)
                Destroy(depthMaterial);
        }
    }
}
