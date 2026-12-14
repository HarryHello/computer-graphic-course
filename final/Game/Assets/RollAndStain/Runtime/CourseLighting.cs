using UnityEngine;
using UnityEngine.Rendering;

namespace RollAndStain
{
    public sealed class CourseLighting : MonoBehaviour
    {
        const int MapSize = 1024;
        const float ShadowHalfWidth = 5.25f;
        const float ShadowRange = 22f;
        static readonly int LightClip = Shader.PropertyToID("_LightClipFromWorld");
        static readonly int LightOrigin = Shader.PropertyToID("_LightOrigin");
        static readonly int ToLight = Shader.PropertyToID("_ToLight");
        static readonly int InverseRange = Shader.PropertyToID("_InverseLightRange");
        static readonly int ShadowTexelSize = Shader.PropertyToID("_ShadowTexelSize");
        static readonly int Shadow = Shader.PropertyToID("_CourseShadow");
        static readonly int UseShadows = Shader.PropertyToID("_UseShadows");
        static readonly int Gouraud = Shader.PropertyToID("_Gouraud");
        static readonly int Wireframe = Shader.PropertyToID("_Wireframe");
        static readonly int UVGrid = Shader.PropertyToID("_UVGrid");

        [SerializeField] Material depthMaterial;
        [SerializeField] MeshFilter[] stageSurfaces;

        MeshFilter[] specimen;
        MaterialPropertyBlock properties;
        CommandBuffer commands;
        CourseShadowMap shadowMap;
        int depthPass;
        float azimuth;
        bool shadows, gouraud, wireframe, uvGrid;
        bool refresh, shadowDirty = true;

        public void Configure(Material material, MeshFilter[] surfaces)
        {
            depthMaterial = material;
            stageSurfaces = surfaces;
        }

        void Awake()
        {
            properties = new MaterialPropertyBlock();
            commands = new CommandBuffer { name = "Roll & Stain course shadow map" };
            depthPass = depthMaterial.FindPass("CourseDepth");
            shadowMap = new CourseShadowMap(MapSize, "Rendering lab linear depth");
        }

        public void SetSpecimen(MeshFilter[] filters)
        {
            specimen = filters;
            shadowDirty = refresh = true;
        }

        public void SetAngle(float degrees)
        {
            azimuth = degrees;
            shadowDirty = refresh = true;
        }

        public void SetOptions(bool castShadow, bool shadeAtVertices, bool showWire, bool showUVs)
        {
            shadows = castShadow;
            gouraud = shadeAtVertices;
            wireframe = showWire;
            uvGrid = showUVs;
            refresh = true;
        }

        void LateUpdate()
        {
            if (shadows && !shadowMap.Texture.IsCreated())
                shadowDirty = refresh = true;
            if (!refresh || specimen == null)
                return;
            refresh = false;

            Quaternion rotation = Quaternion.Euler(48f, azimuth, 0f);
            Vector3 forward = rotation * Vector3.forward;
            Vector3 origin = Vector3.up * .7f - forward * 9f;
            shadowMap.Frame(rotation, origin, ShadowHalfWidth, ShadowHalfWidth, ShadowRange);

            properties.SetMatrix(LightClip, shadowMap.ClipFromWorld);
            properties.SetVector(LightOrigin, origin);
            properties.SetVector(ToLight, -forward);
            properties.SetFloat(InverseRange, 1f / ShadowRange);
            properties.SetFloat(ShadowTexelSize, 1f / MapSize);
            properties.SetTexture(Shadow, shadowMap.Texture);
            properties.SetFloat(UseShadows, shadows ? 1f : 0f);

            if (shadows && shadowDirty)
                RenderShadowMap();

            ApplyOptions(stageSurfaces, false);
            ApplyOptions(specimen, true);
        }

        void RenderShadowMap()
        {
            commands.Clear();
            shadowMap.Begin(commands);
            shadowMap.Draw(commands, depthMaterial, depthPass, stageSurfaces);
            shadowMap.Draw(commands, depthMaterial, depthPass, specimen);
            Graphics.ExecuteCommandBuffer(commands);
            shadowDirty = false;
        }

        void ApplyOptions(MeshFilter[] filters, bool selected)
        {
            properties.SetFloat(Gouraud, selected && gouraud ? 1f : 0f);
            properties.SetFloat(Wireframe, selected && wireframe ? 1f : 0f);
            properties.SetFloat(UVGrid, selected && uvGrid ? 1f : 0f);
            foreach (MeshFilter filter in filters)
                filter.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
        }

        void OnDestroy()
        {
            commands?.Release();
            shadowMap?.Dispose();
        }
    }
}
