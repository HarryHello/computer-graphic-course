using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Inkshift.Tests
{
    public sealed class PlayroomTests
    {
        float captureDelta;
        float timeScale;

        [SetUp]
        public void Capture()
        {
            captureDelta = Time.captureDeltaTime;
            timeScale = Time.timeScale;
            Time.captureDeltaTime = 1f / 60f;
        }

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = captureDelta;
            Time.timeScale = timeScale;
        }

        [UnityTest]
        public IEnumerator InvisibleOrEmptyMeshesSubmitNoDepthDraw()
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var filter = item.GetComponent<MeshFilter>();
            var material = new Material(Shader.Find("Inkshift/Course Surface"));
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
        public IEnumerator HardLandingAndBothFormsRecoverFromServiceFloor()
        {
            yield return SceneManager.LoadSceneAsync("FirstMarks");
            var flow = Object.FindFirstObjectByType<GameFlow>();
            var player = Object.FindFirstObjectByType<ShapeMotor>();
            var paint = Object.FindFirstObjectByType<PaintTrail>();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (flow.CurrentMode != GameFlow.Mode.Running && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(flow.CurrentMode, Is.EqualTo(GameFlow.Mode.Running));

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
                deadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < deadline)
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
