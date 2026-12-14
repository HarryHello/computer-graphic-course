using System.Collections;
using UnityEngine;

namespace RollAndStain
{
    [RequireComponent(typeof(ShapeMotor))]
    public sealed class JellyVisuals : MonoBehaviour
    {
        [SerializeField] Transform elasticPose;
        [SerializeField] Transform airSpin;

        const float SpinDuration = 0.27f;

        ShapeMotor player;
        GelSurface gel;
        MeshFilter melting;
        Mesh originalShape;
        float stretch;
        float stretchVelocity;
        float spinTime = SpinDuration;
        Vector3 spinAxis;

        void Awake()
        {
            player = GetComponent<ShapeMotor>();
            gel = new GelSurface();
        }

        void OnEnable()
        {
            player.Feedback += React;
            player.Relocated += ResetPose;
        }

        void OnDisable()
        {
            player.Feedback -= React;
            player.Relocated -= ResetPose;
            ResetPose();
        }

        void OnDestroy()
        {
            if (gel != null)
                Destroy(gel.Mesh);
        }

        void React(SoundCue cue)
        {
            switch (cue)
            {
                case SoundCue.Flip:
                    stretchVelocity -= 2.8f;
                    break;
                case SoundCue.Shift:
                    stretchVelocity -= 4.2f;
                    break;
                case SoundCue.Jump:
                    stretchVelocity += 5.2f;
                    break;
                case SoundCue.AirJump:
                    stretchVelocity += 7f;
                    spinAxis = Vector3.Cross(Vector3.up, player.MovementDirection);
                    spinTime = 0f;
                    break;
                case SoundCue.Land:
                    float impact = Mathf.InverseLerp(2.6f, 14f, player.LandingSpeed);
                    stretchVelocity -= Mathf.Lerp(6.4f, 10f, impact);
                    break;
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || melting)
                return;

            Vector3 velocity = player.Velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            float running = Mathf.Clamp01(speed / (player.IsBall ? 10f : 5f));
            float target = player.Grounded
                ? -0.105f * running + Mathf.Sin(Time.time * 4.6f) * 0.012f
                : Mathf.Clamp01(Mathf.Abs(velocity.y) / 9f) * 0.12f;

            float springStep = Mathf.Min(dt, 0.033f);
            stretchVelocity = (stretchVelocity + (target - stretch) * 158f * springStep) * Mathf.Exp(-10f * springStep);
            stretch = Mathf.Clamp(stretch + stretchVelocity * springStep, -0.29f, 0.31f);
            float height = 1f + stretch;
            float width = 1f / Mathf.Sqrt(height);
            Vector3 squeeze = player.WallSqueeze;
            elasticPose.localScale = new Vector3(width * (1f - Mathf.Abs(squeeze.x)), height,
                width * (1f - Mathf.Abs(squeeze.z)));
            // Keep the bottom planted while the body squashes against the ground.
            elasticPose.localPosition = Vector3.up * (stretch * (player.Grounded ? 0.46f : 0.10f));

            if (spinTime < SpinDuration)
            {
                spinTime = Mathf.Min(SpinDuration, spinTime + dt);
                float t = spinTime / SpinDuration;
                float angle = 360f * t * t * (3f - 2f * t);
                airSpin.localRotation = Quaternion.AngleAxis(angle, spinAxis);
            }
        }

        public IEnumerator Melt(float floor, Vector3 velocity)
        {
            // Keep the active renderer, so its gel finish and moving shadow both
            // follow the liquid. Work in floor space regardless of the last roll.
            melting = elasticPose.GetComponentInChildren<MeshFilter>();
            originalShape = melting.sharedMesh;
            Vector3 origin = transform.position;
            origin.y = floor;
            Matrix4x4 toLocal = melting.transform.worldToLocalMatrix * Matrix4x4.Translate(origin);
            velocity.y = 0f;
            Vector3 drift = Vector3.ClampMagnitude(velocity * .055f, .45f);
            float phase = Mathf.Repeat(origin.x * .37f + origin.z * .23f, 1f);
            melting.sharedMesh = gel.Mesh;
            for (float time = 0f; time < GelMelt.Duration && melting; time += Time.deltaTime)
            {
                GelMelt.Draw(gel, time, player.IsBall, phase);
                Vector3 slide = drift * Mathf.SmoothStep(0f, 1f, time / .39f);
                gel.Build(toLocal * Matrix4x4.Translate(slide));
                yield return null;
            }
            gel.Mesh.Clear();
        }

        void ResetPose()
        {
            if (melting)
            {
                melting.sharedMesh = originalShape;
                melting = null;
                originalShape = null;
            }
            stretch = stretchVelocity = 0f;
            spinTime = SpinDuration;
            elasticPose.localScale = Vector3.one;
            elasticPose.localPosition = Vector3.zero;
            airSpin.localRotation = Quaternion.identity;
        }
    }
}
