using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace RollAndStain
{
    [RequireComponent(typeof(UIDocument), typeof(CourseLighting))]
    public sealed class RenderingLab : MonoBehaviour
    {
        public const string SceneName = "RenderingLab";

        [Serializable]
        public struct MeshView
        {
            public MeshFilter filter;
            public Mesh surface;
            public Mesh wire;
        }

        [Serializable]
        public sealed class Specimen
        {
            public GameObject root;
            public string source;
            public MeshView[] parts;
        }

        [SerializeField] Camera view;
        [SerializeField] Campaign campaign;
        [SerializeField] Specimen[] specimens;
        [SerializeField] PanelSettings panelSettings;
        [SerializeField] VisualTreeAsset layout;

        const float InitialYaw = -25f;
        const float InitialPitch = 32f;
        public const float InitialDistance = 11.15f;
        public static readonly Vector3 Target = new Vector3(0, .43f, 0);

        CourseLighting lighting;
        VisualElement screen, panel, orbit;
        Button[] modelButtons;
        Button phongButton, gouraudButton;
        Toggle shadowToggle, wireToggle, uvToggle;
        Label sourceLabel, meshStats, modeDescription, lightAngle;
        int selected, dragPointer = -1;
        float yaw = InitialYaw, pitch = InitialPitch, distance = InitialDistance;
        bool atVertices, leaving;

        public void Configure(Camera cameraView, Campaign gameCampaign, Specimen[] models, PanelSettings panelAsset, VisualTreeAsset tree)
        {
            view = cameraView;
            campaign = gameCampaign;
            specimens = models;
            panelSettings = panelAsset;
            layout = tree;
        }

        void Start()
        {
            lighting = GetComponent<CourseLighting>();
            var document = GetComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = layout;
            VisualElement root = document.rootVisualElement;
            root.StretchToParentSize();
            screen = root.Q("lab");
            panel = screen.Q("labPanel");
            orbit = screen.Q("orbitArea");
            sourceLabel = screen.Q<Label>("source");
            meshStats = screen.Q<Label>("meshStats");
            modeDescription = screen.Q<Label>("shadingDescription");
            lightAngle = screen.Q<Label>("lightAngle");

            modelButtons = new[] { screen.Q<Button>("sphere"), screen.Q<Button>("cube"), screen.Q<Button>("support") };
            for (int i = 0; i < modelButtons.Length; i++)
            {
                int index = i;
                modelButtons[i].clicked += () => SelectSpecimen(index);
            }
            phongButton = screen.Q<Button>("phong");
            gouraudButton = screen.Q<Button>("gouraud");
            phongButton.clicked += () => SetShading(false);
            gouraudButton.clicked += () => SetShading(true);
            shadowToggle = screen.Q<Toggle>("shadows");
            wireToggle = screen.Q<Toggle>("wire");
            uvToggle = screen.Q<Toggle>("uv");
            shadowToggle.RegisterValueChangedCallback(_ => SetDisplay());
            wireToggle.RegisterValueChangedCallback(_ => SetDisplay());
            uvToggle.RegisterValueChangedCallback(_ => SetDisplay());
            Slider light = screen.Q<Slider>("light");
            light.RegisterValueChangedCallback(change => SetLightAngle(change.newValue));
            screen.Q<Button>("resetView").clicked += ResetView;
            screen.Q<Button>("return").clicked += ReturnToTitle;

            orbit.RegisterCallback<PointerDownEvent>(BeginOrbit);
            orbit.RegisterCallback<PointerMoveEvent>(DragOrbit);
            orbit.RegisterCallback<PointerUpEvent>(EndOrbit);
            orbit.RegisterCallback<PointerCaptureOutEvent>(_ => dragPointer = -1);
            orbit.RegisterCallback<WheelEvent>(Zoom);
            screen.RegisterCallback<GeometryChangedEvent>(_ => FrameView());
            panel.RegisterCallback<GeometryChangedEvent>(_ => FrameView());

            SelectSpecimen(0);
            SetShading(false);
            SetLightAngle(light.value);
            FrameView();
        }

        void SelectSpecimen(int index)
        {
            selected = index;
            for (int i = 0; i < specimens.Length; i++)
            {
                specimens[i].root.SetActive(i == selected);
                modelButtons[i].EnableInClassList("selected", i == selected);
            }
            Specimen specimen = specimens[selected];
            var filters = new MeshFilter[specimen.parts.Length];
            int vertices = 0, triangles = 0;
            for (int i = 0; i < specimen.parts.Length; i++)
            {
                MeshView part = specimen.parts[i];
                filters[i] = part.filter;
                vertices += part.surface.vertexCount;
                for (int submesh = 0; submesh < part.surface.subMeshCount; submesh++)
                    triangles += (int)part.surface.GetIndexCount(submesh) / 3;
            }
            sourceLabel.text = specimen.source;
            meshStats.text = $"{vertices:N0} vertices  ·  {triangles:N0} triangles";
            lighting.SetSpecimen(filters);
            SetDisplay();
        }

        void SetShading(bool gouraud)
        {
            atVertices = gouraud;
            phongButton.EnableInClassList("selected", !gouraud);
            gouraudButton.EnableInClassList("selected", gouraud);
            modeDescription.text = gouraud ? "Lighting evaluated at the vertices" : "Lighting evaluated per pixel";
            SetDisplay();
        }

        void SetDisplay()
        {
            foreach (MeshView part in specimens[selected].parts)
                part.filter.sharedMesh = wireToggle.value ? part.wire : part.surface;
            lighting.SetOptions(shadowToggle.value, atVertices, wireToggle.value, uvToggle.value);
        }

        void SetLightAngle(float degrees)
        {
            lightAngle.text = $"{Mathf.RoundToInt(degrees)}°";
            lighting.SetAngle(degrees);
        }

        void BeginOrbit(PointerDownEvent evt)
        {
            if (evt.button != 0 || dragPointer >= 0)
                return;
            dragPointer = evt.pointerId;
            orbit.CapturePointer(dragPointer);
        }

        void DragOrbit(PointerMoveEvent evt)
        {
            if (evt.pointerId != dragPointer)
                return;
            yaw += evt.deltaPosition.x * .34f;
            pitch = Mathf.Clamp(pitch + evt.deltaPosition.y * .28f, 13f, 68f);
            FrameView();
        }

        void EndOrbit(PointerUpEvent evt)
        {
            if (evt.pointerId == dragPointer)
                orbit.ReleasePointer(dragPointer);
        }

        void Zoom(WheelEvent evt)
        {
            distance = Mathf.Clamp(distance * Mathf.Exp(evt.delta.y * .025f), 5.8f, 13f);
            FrameView();
        }

        void ResetView()
        {
            yaw = InitialYaw;
            pitch = InitialPitch;
            distance = InitialDistance;
            FrameView();
        }

        void FrameView()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            view.transform.SetPositionAndRotation(Target - rotation * Vector3.forward * distance, rotation);
            view.ResetProjectionMatrix();
            Matrix4x4 projection = view.projectionMatrix;
            float screenWidth = screen.resolvedStyle.width;
            if (screenWidth > 0f)
                projection.m02 -= Mathf.Clamp((panel.worldBound.xMax + 16f) / screenWidth, .21f, .53f);
            view.projectionMatrix = projection;
        }

        void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                ReturnToTitle();
        }

        void ReturnToTitle()
        {
            if (leaving)
                return;
            leaving = true;
            SceneManager.LoadSceneAsync(campaign.MenuScene);
        }
    }
}
