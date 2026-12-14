using UnityEngine;

namespace RollAndStain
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

        const float PullBackDuration = .52f;
        Camera lens;
        bool framingStart;
        float startWeight;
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
        float activeTurnDuration;
        public int Heading { get; private set; }
        public Quaternion ControlRotation => Quaternion.Euler(0f, 90f * Heading, 0f);

        void Awake()
        {
            lens = GetComponent<Camera>();
            activeTurnDuration = turnDuration;
        }

        public void Snap(int heading, Vector3 position)
        {
            framingStart = false;
            startWeight = 0f;
            framingExit = false;
            Heading = (heading + 4) % 4;
            yaw = turnStart = turnTarget = Heading * 90f;
            activeTurnDuration = turnDuration;
            turnElapsed = turnDuration;
            focus = position;
            focusVelocity = Vector3.zero;
            lens.fieldOfView = fieldOfView;
            PositionCamera();
        }

        public void FrameStartWall()
        {
            // Show both the illustration and the first crossing without changing the controls.
            framingStart = true;
            startWeight = 1f;
            yaw = turnStart = turnTarget = Heading * 90f - 36f;
            PositionCamera();
        }

        public void LeaveStartWall()
        {
            if (framingStart)
                Turn(0);
        }

        public void Turn(int steps)
        {
            activeTurnDuration = framingStart ? PullBackDuration : turnDuration;
            framingStart = false;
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

            turnElapsed = Mathf.Min(turnElapsed + dt, activeTurnDuration);
            yaw = Mathf.SmoothStep(turnStart, turnTarget, turnElapsed / activeTurnDuration);
            if (!framingStart)
                startWeight = Mathf.MoveTowards(startWeight, 0f, dt / PullBackDuration);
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
            if (startWeight > 0f)
            {
                float blend = Mathf.SmoothStep(0f, 1f, startWeight);
                float pullBack = Mathf.Clamp(1.65f / lens.aspect, 1f, 1.4f);
                position = Vector3.Lerp(position, focus + orbit * new Vector3(0f, 3.3f, -5.7f * pullBack), blend);
                look = Vector3.Lerp(look, focus + orbit * new Vector3(0f, .5f, 1.15f), blend);
            }
            if (framingWall && framingWall.enabled && framingWall.gameObject.activeInHierarchy)
                position = ClearWall(framingWall, target.transform.position, position);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position, Vector3.up));
        }

        internal static Vector3 ClearWall(BoxCollider wall, Vector3 anchor, Vector3 position)
        {
            // Measure in metres along the wall axes, including rotated/scaled partitions.
            Transform frame = wall.transform;
            Vector3 centre = frame.TransformPoint(wall.center);
            Vector3 half = Vector3.Scale(wall.size, frame.lossyScale) * .5f;
            Vector3 normal = Mathf.Abs(half.x) < Mathf.Abs(half.z) ? frame.right : frame.forward;
            float thickness = Mathf.Min(Mathf.Abs(half.x), Mathf.Abs(half.z));
            float width = Mathf.Max(Mathf.Abs(half.x), Mathf.Abs(half.z));
            float side = Vector3.Dot(anchor - centre, normal);
            if (Mathf.Abs(side) <= thickness)
                return position;

            normal *= Mathf.Sign(side);
            float start = Mathf.Abs(side);
            float end = Vector3.Dot(position - centre, normal);
            float clearance = thickness + .3f;
            if (end >= clearance || end >= start)
                return position;

            // Fade out near the ends and above the wall. Starting in the safety
            // margin alone must never push a camera looking away from the wall.
            float t = Mathf.InverseLerp(start, end, thickness);
            Vector3 crossing = Vector3.Lerp(anchor, position, t) - centre;
            float along = Mathf.Abs(Vector3.Dot(crossing, Vector3.Cross(frame.up, normal)));
            float above = Mathf.Abs(Vector3.Dot(crossing, frame.up));
            float outside = Mathf.Max(along - width, above - Mathf.Abs(half.y));
            float weight = Mathf.SmoothStep(1f, 0f, outside / .6f) *
                Mathf.SmoothStep(0f, 1f, (start - thickness) / .3f);
            return position + normal * ((Mathf.Min(start, clearance) - end) * weight);
        }
    }
}
