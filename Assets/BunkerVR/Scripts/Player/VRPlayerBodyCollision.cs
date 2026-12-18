using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;

namespace BunkerVR.Player
{
    /// <summary>
    /// VR-friendly body collision & Half-Life: Alyx-style anti-wall-peek system:
    /// 1. Keeps CharacterController centered on the player's HMD for smooth thumbstick sliding.
    /// 2. Zero-overshoot depenetration (CapsuleCast + ComputePenetration) so walking into
    ///    chairs, tables, or walls stops cleanly without jitter or passing through.
    /// 3. Smooth fade-to-black overlay if the player's physical head enters a solid wall/obstacle
    ///    (prevents peeking through walls in roomscale VR without jarring camera shakes).
    /// </summary>
    [DefaultExecutionOrder(-250)]
    [RequireComponent(typeof(XROrigin))]
    [RequireComponent(typeof(CharacterController))]
    public class VRPlayerBodyCollision : MonoBehaviour
    {
        [Header("Body Capsule")]
        [SerializeField] private float minHeight = 1.15f;
        [SerializeField] private float maxHeight = 2.00f;
        [SerializeField] private float headTopMargin = 0.14f;
        [SerializeField] private float stepClearance = 0.16f;
        [SerializeField] private LayerMask obstacleLayers = 1 << 0; // Default layer

        [Header("Head-in-Wall Fade (Half-Life: Alyx Style)")]
        [SerializeField] private float headCheckRadius = 0.09f;
        [SerializeField] private float maxFadeAlpha = 0.92f;
        [SerializeField] private float fadeInSpeed = 14f;
        [SerializeField] private float fadeOutSpeed = 10f;

        private XROrigin _xrOrigin;
        private CharacterController _cc;
        private CapsuleCollider _probeCollider;
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private Vector3 _lastCameraWorldXZ;
        private bool _hasLastPos;

        // Lightweight stereo-safe fade quad in front of camera (disabled when alpha == 0)
        private MeshRenderer _fadeRenderer;
        private Material _fadeMaterial;
        private float _currentFadeAlpha;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            _xrOrigin = GetComponent<XROrigin>();
            _cc = GetComponent<CharacterController>();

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
            Application.onBeforeRender += ResolveBodyAndHands;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ResolveBodyAndHands;
        }

        /// <summary>
        /// Resets previous-frame position tracking after an intentional teleport (e.g. bunker ladder).
        /// </summary>
        public void NotifyTeleported()
        {
            _hasLastPos = false;
        }

        private void OnDestroy()
        {
            if (_fadeMaterial != null)
                Destroy(_fadeMaterial);
        }

        private void Update()
        {
            ResolveBodyAndHands();
        }

        private void ResolveBodyAndHands()
        {
            if (_xrOrigin == null || _xrOrigin.Camera == null || _cc == null || !_cc.enabled)
                return;

            var camTransform = _xrOrigin.Camera.transform;
            EnsureFadeQuad(camTransform);

            Vector3 localCamPos = transform.InverseTransformPoint(camTransform.position);

            // 1. Sync CharacterController height and X/Z center to follow the player's actual head
            float targetHeight = Mathf.Clamp(localCamPos.y + headTopMargin, minHeight, maxHeight);
            _cc.height = targetHeight;
            _cc.center = new Vector3(localCamPos.x, targetHeight * 0.5f + _cc.skinWidth, localCamPos.z);

            float radius = Mathf.Max(0.18f, _cc.radius);
            float baseY = transform.position.y;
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

            // 2. Pre-clamp movement BEFORE hands/interactors/render see the frame (zero jitter!)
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

            // 3. Depenetration safety pass (exact, zero overshoot)
            ResolveOverlaps(camTransform, radius, baseY, bottomSphereY, topSphereY);

            Vector3 resolvedCam = camTransform.position;
            _lastCameraWorldXZ = new Vector3(resolvedCam.x, 0f, resolvedCam.z);

            // 4. Alyx-style soft fade-to-black if physical head is still inside a solid obstacle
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

            int hits = Physics.OverlapSphereNonAlloc(headPos, headCheckRadius, _overlapBuffer, obstacleLayers, QueryTriggerInteraction.Ignore);
            bool headInsideWall = false;
            for (int i = 0; i < hits; i++)
            {
                if (IsSolidStaticObstacle(_overlapBuffer[i], baseY))
                {
                    headInsideWall = true;
                    break;
                }
            }

            float targetAlpha = headInsideWall ? maxFadeAlpha : 0f;
            float speed = headInsideWall ? fadeInSpeed : fadeOutSpeed;
            _currentFadeAlpha = Mathf.MoveTowards(_currentFadeAlpha, targetAlpha, speed * Time.deltaTime);

            if (_currentFadeAlpha <= 0.001f)
            {
                if (_fadeRenderer.enabled)
                    _fadeRenderer.enabled = false;
                return;
            }

            if (!_fadeRenderer.enabled)
                _fadeRenderer.enabled = true;

            var col = new Color(0f, 0f, 0f, _currentFadeAlpha);
            if (_fadeMaterial.HasProperty(BaseColorId))
                _fadeMaterial.SetColor(BaseColorId, col);
            else if (_fadeMaterial.HasProperty(ColorId))
                _fadeMaterial.SetColor(ColorId, col);
        }

        private void EnsureFadeQuad(Transform camTransform)
        {
            if (_fadeRenderer != null)
                return;

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return;

            _fadeMaterial = new Material(shader);
            _fadeMaterial.SetFloat("_Surface", 1f); // Transparent
            _fadeMaterial.SetFloat("_Blend", 0f);   // Alpha
            _fadeMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _fadeMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _fadeMaterial.SetInt("_ZWrite", 0);
            _fadeMaterial.SetInt("_Cull", (int)CullMode.Off);
            _fadeMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _fadeMaterial.renderQueue = (int)RenderQueue.Overlay;
            _fadeMaterial.SetColor(BaseColorId, new Color(0f, 0f, 0f, 0f));

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "_HeadWallFadeOverlay";
            quad.layer = 2; // Ignore Raycast
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(camTransform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.08f);
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(0.5f, 0.5f, 1f);

            _fadeRenderer = quad.GetComponent<MeshRenderer>();
            _fadeRenderer.sharedMaterial = _fadeMaterial;
            _fadeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _fadeRenderer.receiveShadows = false;
            _fadeRenderer.enabled = false;
        }

        private bool IsSolidStaticObstacle(Collider col, float baseY)
        {
            if (col == null || col == _cc || col == _probeCollider)
                return false;
            if (col.attachedRigidbody != null)
                return false;
            if (col.bounds.max.y <= baseY + stepClearance)
                return false;
            return true;
        }
    }
}
