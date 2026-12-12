using UnityEngine;

namespace Inkshift
{
    // Keep the existing scene values. The retired tutorial trigger used zero.
    public enum ZoneKind { Checkpoint = 1, Finish = 2, ServiceFloor = 3 }

    [RequireComponent(typeof(BoxCollider))]
    public sealed class StageZone : MonoBehaviour
    {
        [SerializeField] GameFlow flow;
        [SerializeField] ZoneKind kind;
        [SerializeField] int checkpointOrder;
        [SerializeField, Tooltip("Respawn point. Its forward axis follows the next section of the route.")]
        Transform spawn;
        [SerializeField] LabExitDoor exitDoor;
        [SerializeField] MeshRenderer indicator;
        [SerializeField] Material activeMaterial;

        public ZoneKind Kind => kind;
        public int Order => checkpointOrder;
        public Transform Spawn => spawn;
        public LabExitDoor ExitDoor => exitDoor;

        void OnTriggerEnter(Collider other)
        {
            if (other.TryGetComponent(out ShapeMotor motor))
                flow.EnterZone(this, motor);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (kind == ZoneKind.ServiceFloor && collision.rigidbody &&
                collision.rigidbody.TryGetComponent(out ShapeMotor motor))
                flow.EnterZone(this, motor);
        }

        public void Activate()
        {
            if (indicator)
                indicator.sharedMaterial = activeMaterial;
        }
    }
}
