using System;
using System.Linq;
using RollAndStain;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class LabCampaignBuilder
{
    const float GuideHeight = .08f;
    const float FloorTolerance = .045f;
    const float EdgeInset = .36f;

    static RaycastHit SurfaceBelow(Scene scene, Vector3 origin, float distance)
    {
        // Physics is shared by additively loaded rooms. Only the nearest hit in this room counts.
        return Physics.RaycastAll(origin, Vector3.down, distance, 1, QueryTriggerInteraction.Ignore)
            .Where(hit => hit.collider.gameObject.scene == scene)
            .OrderBy(hit => hit.distance).FirstOrDefault();
    }

    static bool Walkable(RaycastHit hit) =>
        hit.collider is BoxCollider && hit.normal.y >= .65f && !hit.collider.TryGetComponent<StageZone>(out _);

    internal static BoxCollider RequireFloor(Scene scene, Vector3 feet, string label)
    {
        var hit = SurfaceBelow(scene, feet + Vector3.up * 2f, 2f + FloorTolerance);
        if (!Walkable(hit) || Mathf.Abs(hit.point.y - feet.y) > FloorTolerance)
            throw new InvalidOperationException($"{scene.name}/{label}: expected support at {feet}, " +
                (hit.collider ? $"hit {hit.collider.name} at {hit.point}." : "no floor."));
        return (BoxCollider)hit.collider;
    }

    static void ValidateAnchors(Transform path, bool createMarkers = false)
    {
        Scene scene = path.gameObject.scene;
        if (path.childCount < 2)
            throw new InvalidOperationException($"{scene.name}: incomplete route guide.");
        Physics.SyncTransforms();
        var motor = new SerializedObject(RequiredComponent<ShapeMotor>(scene));
        float jump = Field(motor, "jumpSpeed").floatValue;
        float ballSpeed = Field(motor, "ballSpeed").floatValue;
        BoxCollider previous = null;
        foreach (Transform point in path)
        {
            var floor = RequireFloor(scene, point.position - Vector3.up * GuideHeight, point.name);
            if (previous)
            {
                var start = path.GetChild(point.GetSiblingIndex() - 1);
                bool ball = point.name.Contains(" | BALL | ");
                bool once = point.name.Contains(" | J1 | ");
                // A BALL J1 segment rolls up a ramp and spends its only input in the air.
                if (point.name.Contains(" | J0 | ") || (ball && once))
                    CheckGroundPath(start, point, floor, once ? jump * ShapeMotor.AirJumpScale : 0f);
                else if (once || point.name.Contains(" | J2 | "))
                    CheckJump(start, point, previous, floor, jump, ball ? ballSpeed : ShapeMotor.CubeAirSpeed, createMarkers);
                else
                    throw new InvalidOperationException($"{scene.name}/{point.name}: unknown jump count.");
            }
            previous = floor;
        }
    }

    static void CheckGroundPath(Transform start, Transform end, BoxCollider landing, float airJump)
    {
        Scene scene = start.gameObject.scene;
        Vector3 from = start.position - Vector3.up * GuideHeight;
        Vector3 travel = Vector3.ProjectOnPlane(end.position - start.position, Vector3.up);
        int steps = Mathf.Max(1, Mathf.CeilToInt(travel.magnitude / .1f));
        float height = from.y;
        float seam = 0f;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 sample = from + travel * ((float)i / steps);
            sample.y = height + .5f;
            RaycastHit hit = SurfaceBelow(scene, sample, 1f);
            if (!Walkable(hit))
            {
                // A short seam between mats fits under the motor's ground probe.
                seam += travel.magnitude / steps;
                if (seam <= ShapeMotor.ProbeRadius) continue;
                throw new InvalidOperationException($"{scene.name}/{end.name}: unsupported J0 path at {sample}.");
            }
            if (Mathf.Abs(hit.point.y - height) > .14f)
                throw new InvalidOperationException($"{scene.name}/{end.name}: abrupt step at {hit.point}.");
            height = hit.point.y;
            seam = 0f;
            if (hit.collider.TryGetComponent(out LaunchRamp ramp))
            {
                CheckLaunch(ramp, (BoxCollider)hit.collider, end, landing, travel.normalized, airJump);
                return;
            }
        }
        if (airJump > 0f)
            throw new InvalidOperationException($"{scene.name}/{end.name}: missing launch ramp.");
    }

    static void CheckLaunch(LaunchRamp ramp, BoxCollider slope, Transform end, BoxCollider landing, Vector3 heading,
        float airJump)
    {
        Transform frame = ramp.transform;
        Vector3 velocity = frame.forward * LaunchRamp.BallSpeed;
        Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
        Vector3 lip = frame.TransformPoint(slope.center + Vector3.Scale(slope.size, new Vector3(0, .5f, .5f)));
        Vector3 target = end.position - Vector3.up * GuideHeight;
        Vector3 edge = EdgePoint(landing.bounds, target, -heading);
        float gap = Vector3.Dot(edge - lip, heading);
        float reach = horizontal.magnitude * FlightTime(velocity.y, target.y - lip.y);
        if (airJump > 0f)
        {
            if (gap - EdgeInset <= reach)
                throw new InvalidOperationException($"{end.name}: ramp flight alone could reach the landing.");
            // Require a comfortable landing when jumping at the apex, not only at maximum range.
            float ascent = velocity.y / ShapeMotor.RiseGravity;
            float peak = lip.y + .5f * velocity.y * ascent;
            reach = horizontal.magnitude * (ascent + FlightTime(airJump, target.y - peak));
        }
        Vector3 approach = lip + horizontal.normalized * gap;
        approach.y = target.y;
        if (!ramp.isActiveAndEnabled || !end.name.Contains(" | BALL | ") || velocity.y <= 0f ||
            Vector3.Dot(heading, horizontal.normalized) < .99f || gap <= 0f || gap > reach ||
            !landing.bounds.Contains(approach - Vector3.up * .01f))
            throw new InvalidOperationException($"{end.gameObject.scene.name}/{ramp.name}: invalid launch to {end.name}, " +
                $"gap {gap:F2} m, maximum reach {reach:F2} m.");
    }

    static float FlightTime(float vertical, float rise, float airJump = 0f)
    {
        // A second jump resets vertical speed. Equal drops before and after it maximize airtime.
        float height = (vertical * vertical + airJump * airJump) / (2f * ShapeMotor.RiseGravity);
        float drops = airJump > 0f ? 2f : 1f;
        return rise > height ? 0f : (vertical + airJump) / ShapeMotor.RiseGravity +
            Mathf.Sqrt(2f * drops * (height - rise) / ShapeMotor.FallGravity);
    }

    static void CheckJump(Transform start, Transform end, BoxCollider first, BoxCollider second,
        float jump, float speed, bool createMarkers)
    {
        Vector3 direction = Vector3.ProjectOnPlane(end.position - start.position, Vector3.up).normalized;
        Vector3 takeoff = EdgePoint(first.bounds, start.position, direction);
        Vector3 landing = EdgePoint(second.bounds, end.position, -direction);
        float gap = Vector3.ProjectOnPlane(landing - takeoff, Vector3.up).magnitude;
        float rise = landing.y - takeoff.y;
        bool twice = end.name.Contains(" | J2 | ");
        float limit = speed * FlightTime(jump, rise, twice ? jump * ShapeMotor.AirJumpScale : 0f);
        if (!end.name.Contains(" | BALL | "))
            limit = Mathf.Min(twice ? 5.7f : 4f, limit);
        if (first == second || direction == Vector3.zero || gap <= 0f || gap > limit)
            throw new InvalidOperationException($"{end.gameObject.scene.name}/{end.name}: invalid jump " +
                $"of {gap:F2} m (limit {limit:F2} m), rise {rise:F2} m.");

        void Marker(string name, Vector3 expected)
        {
            if (createMarkers)
                Group(name, end, Vector3.zero).position = expected;
            else
            {
                Transform marker = end.Find(name);
                if (!marker || Vector3.Distance(marker.position, expected) > FloorTolerance)
                    throw new InvalidOperationException($"{end.gameObject.scene.name}/{end.name}: missing or stale {name}.");
            }
            RequireFloor(end.gameObject.scene, expected - Vector3.up * GuideHeight, name);
        }
        Marker("TAKEOFF (approach edge before jumping)", takeoff);
        Marker("LANDING (aim inside edge)", landing);
    }

    static Vector3 EdgePoint(Bounds bounds, Vector3 origin, Vector3 direction)
    {
        float x = direction.x > .001f ? (bounds.max.x - origin.x) / direction.x :
            direction.x < -.001f ? (bounds.min.x - origin.x) / direction.x : float.PositiveInfinity;
        float z = direction.z > .001f ? (bounds.max.z - origin.z) / direction.z :
            direction.z < -.001f ? (bounds.min.z - origin.z) / direction.z : float.PositiveInfinity;
        return origin + direction * Mathf.Max(0f, Mathf.Min(x, z) - EdgeInset);
    }
}
