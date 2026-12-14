using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RollAndStain
{
    internal sealed class CourseShadowMap : IDisposable
    {
        static readonly int LightClip = Shader.PropertyToID("_LightClipFromWorld");
        static readonly int LightOrigin = Shader.PropertyToID("_LightOrigin");
        static readonly int ToLight = Shader.PropertyToID("_ToLight");
        static readonly int InverseRange = Shader.PropertyToID("_InverseLightRange");
        readonly MaterialPropertyBlock depthProperties = new();

        public RenderTexture Texture { get; }
        public Matrix4x4 ClipFromWorld { get; private set; }
        public Vector4 OriginAndRange { get; private set; }

        public CourseShadowMap(int size, string name)
        {
            RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)
                ? RenderTextureFormat.RFloat : RenderTextureFormat.ARGBHalf;
            Texture = new RenderTexture(size, size, 24, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Texture.Create();
        }

        public void Frame(Quaternion rotation, Bounds bounds)
        {
            Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, forward = rotation * Vector3.forward;
            Vector3 e = bounds.extents;
            float width = ProjectExtent(e, right) + .5f;
            float height = ProjectExtent(e, up) + .5f;
            float halfDepth = ProjectExtent(e, forward) + 1f;
            Frame(rotation, bounds.center - forward * halfDepth, width, height, halfDepth * 2f);
        }

        static float ProjectExtent(Vector3 extent, Vector3 axis)
            => extent.x * Mathf.Abs(axis.x) + extent.y * Mathf.Abs(axis.y) + extent.z * Mathf.Abs(axis.z);

        public void Frame(Quaternion rotation, Vector3 origin, float width, float height, float range)
        {
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                Matrix4x4.TRS(origin, rotation, Vector3.one).inverse;
            var projection = Matrix4x4.Ortho(-width, width, -height, height, .05f, range);
            ClipFromWorld = GL.GetGPUProjectionMatrix(projection, true) * view;
            OriginAndRange = new Vector4(origin.x, origin.y, origin.z, 1f / range);
            depthProperties.SetMatrix(LightClip, ClipFromWorld);
            depthProperties.SetVector(LightOrigin, origin);
            depthProperties.SetVector(ToLight, rotation * Vector3.back);
            depthProperties.SetFloat(InverseRange, OriginAndRange.w);
        }

        public void Begin(CommandBuffer commands)
        {
            if (!Texture.IsCreated() && !Texture.Create())
                throw new System.InvalidOperationException($"Cannot create shadow map {Texture.name}");
            commands.SetRenderTarget(Texture);
            commands.ClearRenderTarget(true, true, Color.white);
        }

        public void Draw(CommandBuffer commands, Material material, int pass, MeshFilter[] filters, bool onlyVisible = false)
        {
            foreach (MeshFilter filter in filters)
            {
                if (!filter || !filter.sharedMesh || filter.sharedMesh.vertexCount == 0)
                    continue;
                // The lab explicitly supplies its comparison meshes, independent of URP casting flags.
                if (onlyVisible && (!filter.gameObject.activeInHierarchy ||
                    !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled ||
                    renderer.forceRenderingOff || renderer.shadowCastingMode == ShadowCastingMode.Off))
                    continue;
                Mesh mesh = filter.sharedMesh;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    commands.DrawMesh(mesh, filter.transform.localToWorldMatrix, material, submesh, pass, depthProperties);
            }
        }

        public void Dispose()
        {
            Texture.Release();
            UnityEngine.Object.Destroy(Texture);
        }
    }
}
