using NUnit.Framework;
using UnityEngine;

namespace RollAndStain.Tests
{
    public sealed class SurfaceTests
    {
        BoxCollider wall;

        [SetUp]
        public void CreateWall()
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<BoxCollider>();
            wall.transform.localScale = new Vector3(12f, 8f, .2f);
        }

        [TearDown]
        public void DestroyWall() => Object.DestroyImmediate(wall.gameObject);

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(37f)]
        public void CameraClearanceFollowsWallRotation(float yaw)
        {
            wall.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 n = wall.transform.forward;
            Vector3 desired = wall.transform.right + Vector3.up - 3f * n;
            Vector3 actual = QuarterCamera.ClearWall(wall, 2f * n, desired);
            Assert.That(Vector3.Dot(actual, n), Is.EqualTo(.4f).Within(.001f));
            Assert.That(Vector3.Dot(actual, wall.transform.right), Is.EqualTo(1f).Within(.001f));
            Assert.That(actual.y, Is.EqualTo(1f));
        }

        [Test]
        public void CameraMovingAwayFromClearanceMarginIsUnchanged()
        {
            Vector3 desired = new(2f, 1f, 5f);
            Assert.That(QuarterCamera.ClearWall(wall, Vector3.forward * .2f, desired), Is.EqualTo(desired));
            Assert.That(QuarterCamera.ClearWall(wall, Vector3.zero, desired), Is.EqualTo(desired));
        }

        [Test]
        public void InvisibleCollisionShellsCannotCollectSidePaint()
        {
            var renderer = wall.GetComponent<Renderer>();
            Assert.That(PaintTrail.PaintableSide(wall));
            renderer.enabled = false;
            Assert.That(PaintTrail.PaintableSide(wall), Is.False);
            renderer.enabled = true;
            renderer.forceRenderingOff = true;
            Assert.That(PaintTrail.PaintableSide(wall), Is.False);
        }
    }
}
