using UnityEngine;

namespace RollAndStain
{
    [DefaultExecutionOrder(100)]
    public sealed class LabWalls : MonoBehaviour
    {
        [SerializeField] Transform viewingCamera;
        [SerializeField] Transform[] walls;
        [SerializeField] BoxCollider divider;
        [SerializeField] Transform viewTarget;
        [SerializeField, Min(0f)] float cutawayMargin = 0.65f;

        WallVisibility[] wallVisibility;
        WallVisibility dividerVisibility;

        sealed class WallVisibility
        {
            readonly Renderer[] renderers;
            bool visible = true;

            public WallVisibility(Renderer[] renderers)
            {
                this.renderers = System.Array.FindAll(renderers, renderer => renderer.enabled);
            }

            public void SetVisible(bool value)
            {
                if (visible == value)
                    return;
                visible = value;
                foreach (Renderer renderer in renderers)
                    renderer.enabled = visible;
            }
        }

        void Awake()
        {
            if (divider)
                dividerVisibility = new WallVisibility(divider.GetComponentsInChildren<Renderer>(true));
            wallVisibility = new WallVisibility[walls.Length];
            for (int i = 0; i < walls.Length; i++)
                wallVisibility[i] = new WallVisibility(walls[i].GetComponentsInChildren<Renderer>(true));
        }

        void LateUpdate()
        {
            Vector3 cameraPosition = viewingCamera.position;
            for (int i = 0; i < walls.Length; i++)
            {
                Transform wall = walls[i];
                float distanceInside = Vector3.Dot(cameraPosition - wall.position, wall.forward);
                wallVisibility[i].SetVisible(distanceInside > cutawayMargin);
            }
            if (divider && viewTarget)
            {
                Vector3 toTarget = viewTarget.position - cameraPosition;
                bool occluded = divider.bounds.Contains(cameraPosition) ||
                    divider.Raycast(new Ray(cameraPosition, toTarget.normalized), out _, toTarget.magnitude);
                dividerVisibility.SetVisible(!occluded);
            }
        }
    }
}
