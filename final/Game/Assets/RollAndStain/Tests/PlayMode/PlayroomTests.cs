using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace RollAndStain.Tests
{
    public sealed class PlayroomTests
    {
        float captureDelta;
        float timeScale;
        bool runInBackground;
        Keyboard keyboard;
        InputSettings.BackgroundBehavior background;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode editorInput;
#endif

        [SetUp]
        public void Capture()
        {
            captureDelta = Time.captureDeltaTime;
            timeScale = Time.timeScale;
            runInBackground = Application.runInBackground;
            var settings = InputSystem.settings;
            background = settings.backgroundBehavior;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            editorInput = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            Application.runInBackground = true;
            Time.captureDeltaTime = 1f / 60f;
            keyboard = InputSystem.AddDevice<Keyboard>();
        }

        [TearDown]
        public void Restore()
        {
            var lighting = Object.FindFirstObjectByType<PlayroomLighting>();
            if (lighting)
                lighting.SetGouraud(false);
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
#endif
            Application.runInBackground = runInBackground;
            Time.captureDeltaTime = captureDelta;
            Time.timeScale = timeScale;
        }

        static IEnumerator Until(Func<bool> condition, string message)
        {
            float deadline = Time.unscaledTime + 5f;
            while (!condition() && Time.unscaledTime < deadline)
                yield return null;
            Assert.That(condition(), Is.True, message);
        }

        IEnumerator Press(Key key)
        {
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        static void Submit(Button button)
        {
            Assert.That(button, Is.Not.Null);
            Assert.That(button.enabledInHierarchy, Is.True);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator InvisibleOrEmptyMeshesSubmitNoDepthDraw()
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var filter = item.GetComponent<MeshFilter>();
            var material = new Material(Shader.Find("RollAndStain/Course Surface"));
            var empty = new Mesh();
            using var map = new CourseShadowMap(32, "Shadow regression");
            using var commands = new CommandBuffer();
            try
            {
                var filters = new[] { filter };
                int pass = material.FindPass("CourseDepth");
                Assert.That(pass, Is.GreaterThanOrEqualTo(0));
                void Draw() => map.Draw(commands, material, pass, filters, onlyVisible: true);
                Draw();
                Assert.That(commands.sizeInBytes, Is.GreaterThan(0));
                commands.Clear();

                var renderer = item.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                Draw();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.enabled = false;
                Draw();
                Assert.That(commands.sizeInBytes, Is.Zero);
                map.Draw(commands, material, pass, filters);
                Assert.That(commands.sizeInBytes, Is.GreaterThan(0));
                commands.Clear();
                renderer.enabled = true;
                filter.sharedMesh = empty;
                Draw();
                Assert.That(commands.sizeInBytes, Is.Zero);
            }
            finally
            {
                Object.Destroy(empty);
                Object.Destroy(material);
                Object.Destroy(item);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReleasedShadowMapsAreRestored()
        {
            yield return SceneManager.LoadSceneAsync("FirstMarks");
            yield return null;
            var room = (RenderTexture)Shader.GetGlobalTexture("_PlayroomRoomDepth");
            var moving = (RenderTexture)Shader.GetGlobalTexture("_PlayroomMovingDepth");
            Assert.That(room.IsCreated() && moving.IsCreated());
            room.Release();
            moving.Release();
            yield return null;
            yield return null;
            Assert.That(room.IsCreated() && moving.IsCreated());
            Assert.That(Shader.GetGlobalFloat("_PlayroomShadows"), Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator RestoredRoomShadowIncludesHiddenDivider()
        {
            yield return SceneManager.LoadSceneAsync("QuarterTurn");
            yield return null;
            var map = (RenderTexture)Shader.GetGlobalTexture("_PlayroomRoomDepth");
            var divider = GameObject.Find("Switchback divider");
            Bounds bounds = divider.GetComponent<BoxCollider>().bounds;
            Vector3 top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            Vector3 clip = Shader.GetGlobalMatrix("_PlayroomRoomClip").MultiplyPoint(top);
            Vector2 uv = new Vector2(clip.x, clip.y) * .5f + Vector2.one * .5f;
            if (SystemInfo.graphicsUVStartsAtTop)
                uv.y = 1f - uv.y;
            int x = Mathf.FloorToInt(uv.x * map.width);
            int y = Mathf.FloorToInt(uv.y * map.height);
            Vector4 origin = Shader.GetGlobalVector("_PlayroomRoomOrigin");
            Vector3 toLight = Shader.GetGlobalVector("_PlayroomKey");
            float dividerDepth = Vector3.Dot((Vector3)origin - top, toLight) * origin.w;

            float before = ReadDepth(map, x, y);
            Assert.That(before, Is.EqualTo(dividerDepth).Within(.004f), "The probe must sample the divider's top.");

            Object.FindFirstObjectByType<LabWalls>().enabled = false;
            var renderers = divider.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers)
                renderer.enabled = false;
            map.Release();
            yield return null;
            yield return null;

            Assert.That(map.IsCreated(), Is.True);
            Assert.That(Shader.GetGlobalTexture("_PlayroomRoomDepth"), Is.SameAs(map));
            Assert.That(ReadDepth(map, x, y), Is.EqualTo(before).Within(.0001f),
                "A cutaway divider must still cast a shadow after the room map is restored.");
        }

        static float ReadDepth(RenderTexture map, int x, int y)
        {
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1, 1,
                map.format == RenderTextureFormat.RFloat ? TextureFormat.RFloat : TextureFormat.RGBAHalf, false, true);
            var sample = RenderTexture.GetTemporary(1, 1, 0, map.format, RenderTextureReadWrite.Linear);
            try
            {
                // Sample in shader UV space so ReadPixels only has to read the lone output pixel.
                var texelCenter = new Vector2((x + .5f) / map.width, (y + .5f) / map.height);
                Graphics.Blit(map, sample, Vector2.zero, texelCenter);
                RenderTexture.active = sample;
                pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                return pixel.GetPixel(0, 0).r;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(sample);
                Object.Destroy(pixel);
            }
        }

        [UnityTest]
        public IEnumerator PaintReachesStartWallButSkipsClosedShutter()
        {
            yield return SceneManager.LoadSceneAsync("FirstMarks");
            var flow = Object.FindFirstObjectByType<GameFlow>();
            var player = Object.FindFirstObjectByType<ShapeMotor>();
            var paint = Object.FindFirstObjectByType<PaintTrail>();
            var door = Object.FindFirstObjectByType<LabExitDoor>();
            var shutter = door.Shutter.GetComponent<BoxCollider>();
            var startWall = GameObject.Find("Arrival paint wall").GetComponent<BoxCollider>();
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running, "Route did not start.");

            IEnumerator PlaceBeside(BoxCollider box, Vector3 outward)
            {
                const float reach = .54f;
                Vector3 centre = box.bounds.center;
                Vector3 side = box.ClosestPoint(centre + outward * 2f);
                player.Place(side + outward * .51f, 0, true);
                yield return new WaitForFixedUpdate();
                Vector3 position = player.GetComponent<Rigidbody>().position;
                Vector3 offset = position - box.ClosestPoint(position);
                Assert.That(offset.magnitude, Is.InRange(.001f, reach), "Player must be within side-paint reach.");
                Assert.That(Vector3.Dot(offset.normalized, outward), Is.GreaterThan(.99f));
            }

            Vector3 closed = door.Shutter.position;
            yield return PlaceBeside(shutter, -door.Forward);
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Running));
            Assert.That(door.Shutter.position, Is.EqualTo(closed));
            Assert.That(paint.HasPaint(shutter), Is.False);

            yield return PlaceBeside(startWall, startWall.transform.forward);
            Assert.That(paint.HasPaint(startWall), Is.True);
            Assert.That(paint.HasFootprints(startWall), Is.False);
        }

        [UnityTest]
        public IEnumerator PauseShadingResumeAndManualRetry()
        {
            yield return SceneManager.LoadSceneAsync("FirstMarks");
            var flow = Object.FindFirstObjectByType<GameFlow>();
            var player = Object.FindFirstObjectByType<ShapeMotor>();
            var lighting = Object.FindFirstObjectByType<PlayroomLighting>();
            var root = flow.GetComponent<UIDocument>().rootVisualElement;
            lighting.SetGouraud(false);
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running, "Route did not start.");

            yield return Press(Key.Escape);
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Paused));
            Assert.That(Time.timeScale, Is.Zero);
            var dialog = root.Q("dialog");
            Assert.That(dialog.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            var shading = dialog.Q<Button>("playroomShading");
            Assert.That(shading.text, Is.EqualTo("PHONG SHADING"));
            Assert.That(Shader.GetGlobalFloat("_PlayroomGouraud"), Is.Zero);
            Submit(shading);
            Assert.That(shading.text, Is.EqualTo("GOURAUD SHADING"));
            Assert.That(Shader.GetGlobalFloat("_PlayroomGouraud"), Is.EqualTo(1f));
            Submit(shading);
            Assert.That(shading.text, Is.EqualTo("PHONG SHADING"));
            Assert.That(Shader.GetGlobalFloat("_PlayroomGouraud"), Is.Zero);

            var resume = dialog.Q<Button>(className: "primary");
            Assert.That(resume.text, Is.EqualTo("RESUME"));
            Submit(resume);
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Running));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(dialog.style.display.value, Is.EqualTo(DisplayStyle.None));

            Vector3 start = GameObject.Find("Start").transform.position;
            player.Place(start + Vector3.forward * 2f, 0, true);
            int retries = flow.Retries;
            yield return Press(Key.R);
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Respawning));
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running, "Manual retry did not complete.");
            Assert.That(flow.Retries, Is.EqualTo(retries + 1));
            Assert.That(player.IsBall, Is.True);
            Assert.That(player.transform.position.z, Is.EqualTo(start.z).Within(.1f));
        }

        [UnityTest]
        public IEnumerator RenderingLabSwitchesOptionsAndRestoresShadow()
        {
            yield return SceneManager.LoadSceneAsync(RenderingLab.SceneName);
            yield return null;
            var lab = Object.FindFirstObjectByType<RenderingLab>();
            var root = lab.GetComponent<UIDocument>().rootVisualElement;
            var sphere = GameObject.Find("UV sphere");
            Assert.That(sphere, Is.Not.Null);
            Assert.That(root.Q<Button>("sphere").ClassListContains("selected"), Is.True);
            Submit(root.Q<Button>("support"));
            Assert.That(root.Q<Label>("source").text, Does.Contain("Blender import"));
            Submit(root.Q<Button>("cube"));
            Assert.That(sphere.activeSelf, Is.False);
            var cube = GameObject.Find("Moulded cube").GetComponentInChildren<MeshRenderer>();
            var properties = new MaterialPropertyBlock();
            Submit(root.Q<Button>("gouraud"));
            yield return null;
            cube.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_Gouraud"), Is.EqualTo(1f));

            Submit(root.Q<Button>("phong"));
            var shadows = root.Q<Toggle>("shadows");
            shadows.value = false;
            yield return null;
            cube.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_Gouraud"), Is.Zero);
            Assert.That(properties.GetFloat("_UseShadows"), Is.Zero);
            shadows.value = true;
            yield return null;
            cube.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_UseShadows"), Is.EqualTo(1f));

            var map = (RenderTexture)properties.GetTexture("_CourseShadow");
            Assert.That(map.IsCreated(), Is.True);
            map.Release();
            yield return null;
            yield return null;
            Assert.That(map.IsCreated(), Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator TitleOpensFourRouteRows()
        {
            yield return SceneManager.LoadSceneAsync("RollAndStainTitle");
            var flow = Object.FindFirstObjectByType<GameFlow>();
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Title, "Title did not become active.");
            var root = flow.GetComponent<UIDocument>().rootVisualElement;
            Assert.That(root.Q("titleScreen").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            var selectRoute = root.Q<Button>("stagesButton");
            Assert.That(selectRoute.text, Is.EqualTo("SELECT ROUTE"));
            Submit(selectRoute);
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.StageSelect));
            var stages = root.Q("stageScreen");
            Assert.That(stages.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(stages.Query<Button>(className: "stage-row").ToList().Count, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator HardLandingAndBothFormsRecoverFromServiceFloor()
        {
            yield return SceneManager.LoadSceneAsync("FirstMarks");
            var flow = Object.FindFirstObjectByType<GameFlow>();
            var player = Object.FindFirstObjectByType<ShapeMotor>();
            var paint = Object.FindFirstObjectByType<PaintTrail>();
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running, "Route did not start.");

            int landings = 0;
            float speed = 0f;
            player.Feedback += cue =>
            {
                if (cue != SoundCue.Land) return;
                landings++;
                speed = player.LandingSpeed;
            };
            player.Place(Vector3.up * 3f, 0, false);
            for (int i = 0; i < 90 && landings == 0; i++)
                yield return null;
            Assert.That(landings, Is.EqualTo(1));
            Assert.That(speed, Is.GreaterThan(8f));

            foreach (bool ball in new[] { false, true })
            {
                int retries = flow.Retries;
                player.Place(new Vector3(2.4f, 0f, 9f), 0, ball);
                var filter = player.GetComponentInChildren<MeshFilter>();
                Mesh original = filter.sharedMesh;
                bool sawLiquid = false, sawEmpty = false;
                float deadline = Time.unscaledTime + 5f;
                while (Time.unscaledTime < deadline)
                {
                    yield return null;
                    if (flow.CurrentMode == GameFlow.Mode.Respawning && filter.sharedMesh != original)
                    {
                        sawLiquid |= filter.sharedMesh.vertexCount > 0;
                        sawEmpty |= filter.sharedMesh.vertexCount == 0;
                    }
                    if (flow.CurrentMode == GameFlow.Mode.Running && flow.Retries > retries) break;
                }
                Assert.That(sawLiquid && sawEmpty, "Dissolve must empty the dynamic mesh before respawn.");
                Assert.That(flow.Retries, Is.EqualTo(retries + 1));
                Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Running));
                Assert.That(filter.sharedMesh, Is.EqualTo(original));
                Assert.That(player.IsBall, Is.EqualTo(ball));
                Assert.That(player.transform.position.x, Is.EqualTo(0f).Within(.1f));
                Assert.That(paint.HasFootprints(GameObject.Find("Service floor contact").GetComponent<BoxCollider>()), Is.False);
            }
        }
    }
}
