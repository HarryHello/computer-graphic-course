using UnityEngine;

namespace RollAndStain
{
    public sealed class LabExitDoor : MonoBehaviour
    {
        [SerializeField] Transform shutter;
        [SerializeField] Transform stagingPoint;
        [SerializeField] Transform interiorPoint;
        [SerializeField, Min(0f)] float liftHeight = 3.5f;

        Vector3 closedPosition;

        public Vector3 StagingPosition => stagingPoint.position;
        public Vector3 InteriorPosition => interiorPoint.position;
        public Vector3 Forward => transform.forward;
        public Transform Shutter => shutter;

        void Awake()
        {
            closedPosition = shutter.localPosition;
        }

        public void Configure(Transform shutterPanel, Transform staging, Transform interior, float lift)
        {
            shutter = shutterPanel;
            stagingPoint = staging;
            interiorPoint = interior;
            liftHeight = lift;
            closedPosition = shutter.localPosition;
        }

        public void SetOpenAmount(float open)
        {
            Vector3 lift = shutter.parent.InverseTransformVector(transform.up * liftHeight);
            shutter.localPosition = closedPosition + lift * Mathf.Clamp01(open);
        }
    }
}
