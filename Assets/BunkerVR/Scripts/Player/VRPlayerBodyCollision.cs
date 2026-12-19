using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace BunkerVR.Player
{
    /// <summary>
    /// VR-friendly body collision, constant floor-height lock, and Half-Life: Alyx-style gradual wall fade:
    /// 1. Locks XR Origin Y to the active floor level (prevents climbing onto chairs/furniture and levitating)
    ///    while still allowing physical headset crouching/jumping and intentional teleports (bunker/patio).
    /// 2. Keeps CharacterController centered on HMD with zero-overshoot depenetration.
    /// 3. Smoothly darkens the view to deep pitch black (ZTest Always, stereo-safe) proportionally
    ///    as the player's physical head approaches/enters a solid wall or obstacle.
    /// </summary>
    [DefaultExecutionOrder(-250)]
    [RequireComponent(typeof(XROrigin))]
    [RequireComponent(typeof(CharacterController))]
    public class VRPlayerBodyCollision : MonoBehaviour
    {
        [Header("Body Capsule & Floor Lock")]
        [SerializeField] private float minHeight = 1.15f;
        [SerializeField] private float maxHeight = 2.00f;
        [SerializeField] private float headTopMargin = 0.14f;
        [SerializeField] private float stepClearance = 0.16f;
        [SerializeField] private LayerMask obstacleLayers = 1 << 0; // Default layer

        [Header("Gradual Deep-Black Wall Fade (Half-Life: Alyx Style)")]
        [Tooltip("Distance from a wall surface where darkening begins.")]
        [SerializeField] private float fadeStartDistance = 0.16f;
        [Tooltip("Distance from a wall surface (or inside) where screen reaches full pitch black.")]
        [SerializeField] private float fadeFullDistance = 0.04f;
        [SerializeField] private float fadeSmoothSpeed = 14f;

        private XROrigin _xrOrigin;
        private CharacterController _cc;
        private TeleportationProvider _teleportProvider;
        private CapsuleCollider _probeCollider;
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private Vector3 _lastCameraWorldXZ;
        private bool _hasLastPos;
        private float _lockedFloorY;
        private bool _hasLockedFloorY;

        private MeshRenderer _fadeRenderer;
        private Material _fadeMaterial;
        private float _currentFadeAlpha;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _xrOrigin = GetComponent<XROrigin>();
            _cc = GetComponent<CharacterController>();
            _teleportProvider = GetComponentInChildren<TeleportationProvider>(true);

            var probeGo = new GameObject("_BodyCollisionProbe");
            probeGo.transform.SetParent(transform, false);
            probeGo.layer = 2; // Ignore Raycast
            _probeCollider = probeGo.AddComponent<CapsuleCollider>();
            _probeCollider.isTrigger = true;
            _probeCollider.enabled = false;
        }

        private void OnEnable()
        {
            _hasLastPos = false;
            _lockedFloorY = transform.position.y;
            _hasLockedFloorY = true;
            Application.onBeforeRender += ResolveBodyAndHands;
            if (_teleportProvider != null)
                _teleportProvider.locomotionEnded += OnTeleportationEnded;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ResolveBodyAndHands;
            if (_teleportProvider != null)
                _teleportProvider.locomotionEnded -= OnTeleportationEnded;
        }

        private void OnDestroy()
        {
            if (_fadeMaterial != null)
                Destroy(_fadeMaterial);
        }

        private void OnTeleportationEnded(LocomotionProvider _)
        {
            NotifyTeleported();
        }

        /// <summary>
        /// Resets previous-frame position tracking and accepts the new floor Y after an intentional teleport
        /// (e.g. bunker ladder or VR teleportation to porch/yard).
        /// </summary>
        public void NotifyTeleported()
        {
            _hasLastPos = false;
            _lockedFloorY = transform.position.y;
            _hasLockedFloorY = true;
        }

        private void Update()
        {
            ResolveBodyAndHands();
        }

        private void ResolveBodyAndHands()
        {
            if (_xrOrigin == null || _xrOrigin.Camera == null || _cc == null || !_cc.enabled)
                return;

            // 0. Lock XR Origin Y to the current floor level so walking into chairs/furniture NEVER lifts the player!
            if (_hasLockedFloorY && Mathf.Abs(transform.position.y - _lockedFloorY) > 0.0005f)
            {
                var p = transform.position;
                p.y = _lockedFloorY;
                transform.position = p;
            }

            var camTransform = _xrOrigin.Camera.transform;
            EnsureFadeQuad(camTransform);

            Vector3 localCamPos = transform.InverseTransformPoint(camTransform.position);

            // 1. Sync CharacterController height and X/Z center to follow the player's actual head
            float targetHeight = Mathf.Clamp(localCamPos.y + headTopMargin, minHeight, maxHeight);
            _cc.height = targetHeight;
            _cc.center = new Vector3(localCamPos.x, targetHeight * 0.5f + _cc.skinWidth, localCamPos.z);

            float radius = Mathf.Max(0.18f, _cc.radius);
            float baseY = _lockedFloorY;
            float bottomSphereY = baseY + stepClearance + radius;
            float topSphereY = baseY + Mathf.Max(stepClearance + radius + 0.20f, targetHeight - radius);

            Vector3 currentCamWorld = camTransform.position;
            Vector3 currentCamXZ = new Vector3(currentCamWorld.x, 0f, currentCamWorld.z);

            if (!_hasLastPos)
            {
                _lastCameraWorldXZ = currentCamXZ;
                _hasLastPos = true;
                return;
            }

            // 2. Pre-clamp movement BEFORE hands/interactors/render see the frame
            Vector3 deltaXZ = currentCamXZ - _lastCameraWorldXZ;
            float dist = deltaXZ.magnitude;
            if (dist > 0.0001f && dist < 1.5f)
            {
                const float skin = 0.005f;
                Vector3 pBottom = new Vector3(_lastCameraWorldXZ.x, bottomSphereY, _lastCameraWorldXZ.z);
                Vector3 pTop = new Vector3(_lastCameraWorldXZ.x, topSphereY, _lastCameraWorldXZ.z);

                if (Physics.CapsuleCast(pBottom, pTop, radius, deltaXZ.normalized, out RaycastHit hit, dist + skin, obstacleLayers, QueryTriggerInteraction.Ignore)
                    && IsSolidStaticObstacle(hit.collider, baseY))
                {
                    float allowedDist = Mathf.Max(0f, hit.distance - skin);
                    Vector3 blockedMove = deltaXZ.normalized * Mathf.Max(0f, dist - allowedDist);
                    Vector3 normalXZ = new Vector3(hit.normal.x, 0f, hit.normal.z);
                    if (normalXZ.sqrMagnitude > 0.0001f)
                    {
                        normalXZ.Normalize();
                        float intoWall = Vector3.Dot(blockedMove, -normalXZ);
                        if (intoWall > 0f)
                            transform.position += normalXZ * intoWall;
                    }
                }
            }

            // 3. Depenetration safety pass
            ResolveOverlaps(camTransform, radius, baseY, bottomSphereY, topSphereY);

            // Re-enforce floor Y after any horizontal push
            if (_hasLockedFloorY && Mathf.Abs(transform.position.y - _lockedFloorY) > 0.0005f)
            {
                var p = transform.position;
                p.y = _lockedFloorY;
                transform.position = p;
            }

            Vector3 resolvedCam = camTransform.position;
            _lastCameraWorldXZ = new Vector3(resolvedCam.x, 0f, resolvedCam.z);

            // 4. Gradual deep-black fade proportional to distance from nearest solid obstacle
            UpdateHeadWallFade(resolvedCam, baseY);
        }

        private void ResolveOverlaps(Transform camTransform, float radius, float baseY, float bottomSphereY, float topSphereY)
        {
            if (_probeCollider == null) return;

            float capsuleH = (topSphereY - bottomSphereY) + radius * 2f;
            float centerY = (bottomSphereY + topSphereY) * 0.5f;

            _probeCollider.radius = radius;
            _probeCollider.height = capsuleH;
            _probeCollider.center = Vector3.zero;
            _probeCollider.enabled = true;

            for (int iter = 0; iter < 3; iter++)
            {
                Vector3 camPos = camTransform.position;
                Vector3 pBottom = new Vector3(camPos.x, bottomSphereY, camPos.z);
                Vector3 pTop = new Vector3(camPos.x, topSphereY, camPos.z);
                Vector3 probePos = new Vector3(camPos.x, centerY, camPos.z);
                _probeCollider.transform.position = probePos;
                _probeCollider.transform.rotation = Quaternion.identity;

                int hitCount = Physics.OverlapCapsuleNonAlloc(pBottom, pTop, radius, _overlapBuffer, obstacleLayers, QueryTriggerInteraction.Ignore);
                bool pushed = false;

                for (int i = 0; i < hitCount; i++)
                {
                    var col = _overlapBuffer[i];
                    if (!IsSolidStaticObstacle(col, baseY))
                        continue;

                    if (Physics.ComputePenetration(
                        _probeCollider, probePos, Quaternion.identity,
                        col, col.transform.position, col.transform.rotation,
                        out Vector3 dir, out float penDist))
                    {
                        if (penDist <= 0.0005f)
                            continue;

                        Vector3 pushXZ = new Vector3(dir.x, 0f, dir.z);
                        if (pushXZ.sqrMagnitude > 0.0001f)
                        {
                            transform.position += pushXZ.normalized * penDist;
                            pushed = true;
                        }
                    }
                }

                if (!pushed)
                    break;
            }

            _probeCollider.enabled = false;
        }

        private void UpdateHeadWallFade(Vector3 headPos, float baseY)
        {
            if (_fadeRenderer == null || _fadeMaterial == null)
                return;

            float closestDist = fadeStartDistance;
            int hits = Physics.OverlapSphereNonAlloc(headPos, fadeStartDistance, _overlapBuffer, obstacleLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                var col = _overlapBuffer[i];
                if (!IsSolidStaticObstacle(col, baseY))
                    continue;

                Vector3 closest = col.ClosestPoint(headPos);
                float d = Vector3.Distance(headPos, closest);
                if (d < closestDist)
                    closestDist = d;
            }

            // Smooth, gradual ramp: 0 at fadeStartDistance (16cm) -> 1.0 pitch black at <= fadeFullDistance (4cm / inside wall)
            float t = Mathf.InverseLerp(fadeStartDistance, fadeFullDistance, closestDist);
            float targetAlpha = t * t * (3f - 2f * t); // Smoothstep curve for natural progressive darkening

            _currentFadeAlpha = Mathf.Lerp(_currentFadeAlpha, targetAlpha, 1f - Mathf.Exp(-fadeSmoothSpeed * Time.deltaTime));
            if (Mathf.Abs(_currentFadeAlpha - targetAlpha) < 0.002f)
                _currentFadeAlpha = targetAlpha;

            if (_currentFadeAlpha <= 0.002f)
            {
                if (_fadeRenderer.enabled)
                    _fadeRenderer.enabled = false;
                return;
            }

            if (!_fadeRenderer.enabled)
                _fadeRenderer.enabled = true;

            _fadeMaterial.SetColor(BaseColorId, new Color(0f, 0f, 0f, _currentFadeAlpha));
        }

        private void EnsureFadeQuad(Transform camTransform)
        {
            if (_fadeRenderer != null)
                return;

            var shader = Shader.Find("BunkerVR/WallFadeOverlay");
            if (shader == null)
                return;

            _fadeMaterial = new Material(shader);
            _fadeMaterial.SetColor(BaseColorId, new Color(0f, 0f, 0f, 0f));

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "_HeadWallFadeOverlay";
            quad.layer = 2; // Ignore Raycast
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(camTransform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(1.2f, 1.2f, 1f);

            _fadeRenderer = quad.GetComponent<MeshRenderer>();
            _fadeRenderer.sharedMaterial = _fadeMaterial;
            _fadeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _fadeRenderer.receiveShadows = false;
            _fadeRenderer.enabled = false;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var rb = hit.collider != null ? hit.collider.attachedRigidbody : null;
            if (rb == null || rb.isKinematic)
                return;

            // Only push horizontally (never launch furniture downward into the floor or upward into the air)
            if (hit.moveDirection.y < -0.35f)
                return;

            Vector3 pushDir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
            if (pushDir.sqrMagnitude < 0.001f)
                return;

            // Heavy furniture (>= 10 kg) barely scrapes when bumped — player must grab it to move it cleanly!
            float maxNudgeSpeed = rb.mass >= 10f
                ? Mathf.Clamp(1.8f / rb.mass, 0.04f, 0.16f)
                : Mathf.Clamp(0.75f / Mathf.Max(rb.mass * 0.35f, 1f), 0.12f, 0.45f);
            float pushForce = rb.mass >= 10f ? 10f : 16f;

            float curAlong = Vector3.Dot(new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z), pushDir.normalized);
            if (curAlong < maxNudgeSpeed)
                rb.AddForce(pushDir.normalized * pushForce, ForceMode.Force);
        }

        private bool IsSolidStaticObstacle(Collider col, float baseY)
        {
            if (col == null || col == _cc || col == _probeCollider)
                return false;
            if (col.attachedRigidbody != null)
            {
                // Treat heavy grounded furniture (>= 10 kg, not currently carried in 2 hands) as solid
                // so the player NEVER walks inside or gets tangled in a chair!
                if (col.attachedRigidbody.mass < 10f)
                    return false;
                var alyx = col.attachedRigidbody.GetComponent<BunkerVR.XR.AlyxGrabInteractable>();
                if (alyx != null && alyx.isSelected && alyx.interactorsSelecting.Count >= 2)
                    return false;
            }
            if (col.bounds.max.y <= baseY + stepClearance)
                return false;
            return true;
        }
    }
}
