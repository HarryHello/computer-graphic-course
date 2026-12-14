using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RollAndStain.Tests
{
    public sealed class SceneValidationTests
    {
        const string Root = "Assets/RollAndStain/";
        Scene scene;
        string copy;
        Campaign campaign;

        void Open(string name = "FirstMarks")
        {
            campaign = AssetDatabase.LoadAssetAtPath<Campaign>(Root + "Campaign.asset");
            string path = Root + "Scenes/" + name + ".unity";
            // Never change an open scene, including one with unsaved edits.
            if (SceneManager.GetSceneByPath(path).IsValid())
            {
                copy = AssetDatabase.GenerateUniqueAssetPath("Assets/RouteValidation.unity");
                Assert.That(AssetDatabase.CopyAsset(path, copy));
                path = copy;
            }
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        [TearDown]
        public void Close()
        {
            if (scene.IsValid()) EditorSceneManager.CloseScene(scene, true);
            if (copy != null) AssetDatabase.DeleteAsset(copy);
            copy = null;
        }

        T Find<T>(Func<T, bool> match = null) where T : Component =>
            scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true))
                .Single(item => match == null || match(item));

        static void Reject(TestDelegate test, string description) =>
            StringAssert.Contains(description, Assert.Throws<InvalidOperationException>(test).Message);

        static void Disconnect(Component component, string path)
        {
            var data = new SerializedObject(component);
            data.FindProperty(path).objectReferenceValue = null;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        void ValidateFirst() => LabCampaignBuilder.ValidatePlayroom(scene, campaign, 0);

        [Test]
        public void ShippedScenesAndPrefabsAreValid() => LabCampaignBuilder.ValidateBuildScenes();

        [Test]
        public void MissingFieldReportsItsName()
        {
            Open();
            var motor = new SerializedObject(Find<ShapeMotor>());
            Reject(() => LabCampaignBuilder.CheckReferences(motor, "badField"), "badField");
        }

        [TestCase(.9f)]
        [TestCase(-1.9f)]
        public void InvalidStartFailsEvenWithAnIntactGuide(float offset)
        {
            Open();
            Find<Transform>(t => t.name == "Start").position += Vector3.up * offset;
            Reject(ValidateFirst, "Start");
        }

        [Test]
        public void UpperPlatformCannotPassForTheRequestedFloor()
        {
            Open();
            var block = new GameObject("Overhead obstacle");
            SceneManager.MoveGameObjectToScene(block, scene);
            block.transform.position = Vector3.up;
            block.AddComponent<BoxCollider>().size = new Vector3(3f, .2f, 3f);
            Physics.SyncTransforms();
            Reject(() => LabCampaignBuilder.RequireFloor(scene, Vector3.zero, "probe"), block.name);
        }

        [Test]
        public void FloatingSpawnFailsWithAnIntactCheckpoint()
        {
            Open();
            Find<StageZone>(z => z.Order == 2).Spawn.position += Vector3.up * .35f;
            Reject(ValidateFirst, "Spawn");
        }

        [Test]
        public void UnsupportedFinishFailsEvenIfTheDoorStillWorks()
        {
            Open();
            Find<StageZone>(z => z.Kind == ZoneKind.Finish).transform.position += Vector3.right * 10f;
            Reject(ValidateFirst, "Finish trigger");
        }

        [Test]
        public void ServiceFloorMustCollide()
        {
            Open();
            Find<StageZone>(z => z.Kind == ZoneKind.ServiceFloor).GetComponent<BoxCollider>().isTrigger = true;
            Reject(ValidateFirst, "ServiceFloor");
        }

        [TestCase(typeof(ShapeMotor), "view")]
        [TestCase(typeof(JellyVisuals), "airSpin")]
        [TestCase(typeof(QuarterCamera), "target")]
        [TestCase(typeof(FeedbackAudio), "cues.Array.data[8]")]
        [TestCase(typeof(PaintTrail), "flowShader")]
        [TestCase(typeof(LabExitDoor), "interiorPoint")]
        public void BrokenRuntimeLinkFails(Type type, string field)
        {
            Open();
            Disconnect(Find<MonoBehaviour>(component => component.GetType() == type), field);
            Reject(ValidateFirst, field);
        }

        [Test]
        public void DividerCannotLoseItsTarget()
        {
            Open("QuarterTurn");
            Disconnect(Find<LabWalls>(), "viewTarget");
            Reject(() => LabCampaignBuilder.ValidatePlayroom(scene, campaign, 2), "viewTarget");
        }

        [TestCase("root")]
        [TestCase("parts.Array.data[0].filter")]
        [TestCase("parts.Array.data[0].wire")]
        [TestCase("parts.Array.data[0].surface")]
        public void MissingSpecimenPartsFail(string field)
        {
            Open(RenderingLab.SceneName);
            Disconnect(Find<RenderingLab>(), "specimens.Array.data[1]." + field);
            Reject(() => LabCampaignBuilder.ValidateLab(scene, campaign), field);
        }

        [Test]
        public void MissingLaunchFailsEvenWhenBothEndpointsHaveFloors()
        {
            Open("Slipstream");
            Find<LaunchRamp>(r => r.name == "First launch").enabled = false;
            Reject(() => LabCampaignBuilder.ValidatePlayroom(scene, campaign, 1), "invalid launch");
        }

        [Test]
        public void MissingJ0SupportFailsEvenWhenEndpointsRemainOnTheBeamAndDeck()
        {
            Open();
            var beam = Find<BoxCollider>(box => box.name == "Measuring beam");
            beam.size = Vector3.Scale(beam.size, new Vector3(1f, 1f, .65f));
            Reject(ValidateFirst, "unsupported J0 path");
        }

        [Test]
        public void TruncatedCueArrayFails()
        {
            Open();
            var audio = new SerializedObject(Find<FeedbackAudio>());
            audio.FindProperty("cues").arraySize--;
            audio.ApplyModifiedPropertiesWithoutUndo();
            Reject(ValidateFirst, "one clip per SoundCue");
        }

        [Test]
        public void JumpBudgetUsesTheActualMotor()
        {
            Open();
            var motor = new SerializedObject(Find<ShapeMotor>());
            motor.FindProperty("jumpSpeed").floatValue = 1f;
            motor.ApplyModifiedPropertiesWithoutUndo();
            Reject(ValidateFirst, "invalid jump");
        }

        [Test]
        public void TransferGapUsesTheBallSpeed()
        {
            Open("TransferWing");
            var motor = new SerializedObject(Find<ShapeMotor>());
            motor.FindProperty("ballSpeed").floatValue = 9f;
            motor.ApplyModifiedPropertiesWithoutUndo();
            Reject(() => LabCampaignBuilder.ValidatePlayroom(scene, campaign, 3), "invalid jump");
        }

        [Test]
        public void TransferLandingMustBeBeyondUnassistedFlight()
        {
            Open("TransferWing");
            var landing = Find<BoxCollider>(box => box.name == "Transfer landing");
            landing.size = Vector3.Scale(landing.size, new Vector3(1f, 1f, 3f));
            Reject(() => LabCampaignBuilder.ValidatePlayroom(scene, campaign, 3), "ramp flight alone");
        }
    }
}
