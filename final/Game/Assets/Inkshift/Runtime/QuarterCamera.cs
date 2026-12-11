using UnityEngine;

namespace Inkshift
{
    [RequireComponent(typeof(Camera))]
    public sealed class QuarterCamera : MonoBehaviour
    {
        [SerializeField] ShapeMotor target;
        [SerializeField] float distance = 8f;
        [SerializeField] float height = 8.8f;
        [SerializeField] float lookAhead = 1.4f;
        [SerializeField, Range(20f, 90f)] float fieldOfView = 51f;
        [SerializeField] float turnDuration = 0.34f;
        [SerializeField] BoxCollider framingWall;

        Camera lens;
        bool framingExit;
        Vector3 exitStart;
        Quaternion exitRotation;
        float exitFieldOfView;
        Vector3 focus;
        Vector3 focusVelocity;
        float yaw;
        float turnStart;
        float turnTarget;
        float turnElapsed;
        public int Heading { get; private set; }
        public Quaternion ControlRotation => Quaternion.Euler(0f, 90f * Heading, 0f);

        void Awake() => lens = GetComponent<Camera>();

        public void Snap(int heading, Vector3 position)
        {
            framingExit = false;
            Heading = (heading + 4) % 4;
            yaw = turnStart = turnTarget = Heading * 90f;
            turnElapsed = turnDuration;
            focus = position;
            focusVelocity = Vector3.zero;
            lens.fieldOfView = fieldOfView;
            PositionCamera();
        }

        public void Turn(int steps)
        {
            Heading = (Heading + steps + 4) % 4;
            turnStart = yaw;
            turnTarget = yaw + Mathf.DeltaAngle(yaw, Heading * 90f);
            turnElapsed = 0f;
        }

        public void BeginExitFrame()
        {
            framingExit = true;
            exitStart = transform.position;
            exitRotation = transform.rotation;
            exitFieldOfView = lens.fieldOfView;
        }

        public void FrameExit(Vector3 threshold, Vector3 forward, float blend, float entry = 0f)
        {
            Vector3 position = threshold - forward * (7f - 0.75f * entry) + Vector3.up * 4.05f;
            Vector3 aim = threshold + forward * (1.25f * entry) + Vector3.up * 1.5f;
            Quaternion facing = Quaternion.LookRotation(aim - position);
            transform.SetPositionAndRotation(Vector3.Lerp(exitStart, position, blend), Quaternion.Slerp(exitRotation, facing, blend));
            lens.fieldOfView = Mathf.Lerp(exitFieldOfView, Mathf.Min(fieldOfView, 52f), blend);
        }

        void LateUpdate()
        {
            if (framingExit)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            turnElapsed = Mathf.Min(turnElapsed + dt, turnDuration);
            yaw = Mathf.SmoothStep(turnStart, turnTarget, turnElapsed / turnDuration);
            Vector3 lead = target.Velocity;
            lead.y = 0f;
            float speed = lead.magnitude;
            Vector3 desiredFocus = target.transform.position + Vector3.ClampMagnitude(lead * 0.12f, 1.45f);
            // Stop following tiny rigidbody contact corrections after settling on a platform.
            if (target.Grounded && speed < .023f && (desiredFocus - focus).sqrMagnitude < .000025f)
                focusVelocity = Vector3.zero;
            else
                focus = Vector3.SmoothDamp(focus, desiredFocus, ref focusVelocity, 0.13f, Mathf.Infinity, dt);
            float desiredFov = fieldOfView + Mathf.Clamp01(speed / 12f) * 5f;
            lens.fieldOfView = Mathf.Abs(lens.fieldOfView - desiredFov) < .015f
                ? desiredFov
                : Mathf.Lerp(lens.fieldOfView, desiredFov, 1f - Mathf.Exp(-5f * dt));
            PositionCamera();
        }

        void PositionCamera()
        {
            Quaternion orbit = Quaternion.Euler(0f, yaw, 0f);
            Vector3 look = focus + orbit * new Vector3(0f, 0.1f, lookAhead);
            Vector3 position = focus + orbit * new Vector3(0f, height, -distance);
            if (framingWall)
            {
                Bounds clearance = framingWall.bounds;
                clearance.Expand(.6f);
                Vector3 anchor = target.transform.position;
                Vector3 offset = position - anchor;
                if (clearance.IntersectRay(new Ray(anchor, offset), out float hit) && hit < offset.magnitude)
                    position.x = anchor.x < clearance.center.x ? clearance.min.x : clearance.max.x;
            }
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position, Vector3.up));
        }
    }
}
