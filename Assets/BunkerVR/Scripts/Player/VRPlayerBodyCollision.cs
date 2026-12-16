using Unity.XR.CoreUtils;
using UnityEngine;

namespace BunkerVR.Player
{
    /// <summary>
    /// Keeps the CharacterController centered on the player's actual HMD/camera position
    /// and prevents walking through walls or furniture in both VR roomscale and PC XR Simulator.
    /// </summary>
    [RequireComponent(typeof(XROrigin))]
    [RequireComponent(typeof(CharacterController))]
    public class VRPlayerBodyCollision : MonoBehaviour
    {
        [Tooltip("Minimum and maximum CharacterController height matching the player's posture.")]
        [SerializeField] private float minHeight = 1.15f;
        [SerializeField] private float maxHeight = 2.00f;
        [Tooltip("Extra head clearance above eye level.")]
        [SerializeField] private float headTopMargin = 0.14f;
        [Tooltip("Physics layers considered solid obstacles for body collision.")]
        [SerializeField] private LayerMask obstacleLayers = 1 << 0; // Default layer

        private XROrigin _xrOrigin;
        private CharacterController _cc;
        private Vector3 _lastCameraWorldXZ;
        private bool _hasLastPos;

        private void Awake()
        {
            _xrOrigin = GetComponent<XROrigin>();
            _cc = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
            _hasLastPos = false;
        }

        private void LateUpdate()
        {
            if (_xrOrigin == null || _xrOrigin.Camera == null || _cc == null || !_cc.enabled)
                return;

            var camTransform = _xrOrigin.Camera.transform;
            Vector3 localCamPos = transform.InverseTransformPoint(camTransform.position);

            // 1. Sync CharacterController height and X/Z center to follow the player's actual head
            float targetHeight = Mathf.Clamp(localCamPos.y + headTopMargin, minHeight, maxHeight);
            _cc.height = targetHeight;
            _cc.center = new Vector3(localCamPos.x, targetHeight * 0.5f + _cc.skinWidth, localCamPos.z);

            // 2. Prevent local HMD movement (roomscale step or Simulator WASD) from clipping into walls/furniture
            Vector3 currentCamWorld = camTransform.position;
            Vector3 currentCamXZ = new Vector3(currentCamWorld.x, 0f, currentCamWorld.z);

            if (!_hasLastPos)
            {
                _lastCameraWorldXZ = currentCamXZ;
                _hasLastPos = true;
                return;
            }

            Vector3 deltaXZ = currentCamXZ - _lastCameraWorldXZ;
            float dist = deltaXZ.magnitude;

            if (dist > 0.0005f && dist < 1.5f)
            {
                // Capsule endpoints at the PREVIOUS valid position
                float radius = Mathf.Max(0.12f, _cc.radius - 0.02f);
                float baseY = transform.position.y;
                Vector3 prevCenterXZ = new Vector3(_lastCameraWorldXZ.x, baseY, _lastCameraWorldXZ.z);
                Vector3 pBottom = prevCenterXZ + Vector3.up * (radius + 0.12f);
                Vector3 pTop = prevCenterXZ + Vector3.up * Mathf.Max(radius + 0.25f, targetHeight - radius);

                if (Physics.CapsuleCast(pBottom, pTop, radius, deltaXZ.normalized, out RaycastHit hit, dist + 0.01f, obstacleLayers, QueryTriggerInteraction.Ignore)
                    && hit.rigidbody == null)
                {
                    // Push XR Origin back along the blocked normal so the player slides smoothly along walls
                    float allowedDist = Mathf.Max(0f, hit.distance - 0.01f);
                    Vector3 blockedMove = deltaXZ.normalized * (dist - allowedDist);
                    Vector3 normalXZ = new Vector3(hit.normal.x, 0f, hit.normal.z);
                    if (normalXZ.sqrMagnitude > 0.0001f)
                    {
                        normalXZ.Normalize();
                        float intoWall = Vector3.Dot(blockedMove, -normalXZ);
                        if (intoWall > 0f)
                        {
                            transform.position += normalXZ * (intoWall + 0.005f);
                        }
                    }
                }
            }

            Vector3 resolvedCam = camTransform.position;
            _lastCameraWorldXZ = new Vector3(resolvedCam.x, 0f, resolvedCam.z);
        }
    }
}
