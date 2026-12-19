using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    /// <summary>
    /// Half-Life: Alyx-style visual hand coupling + airborne catch forgiveness:
    /// - Captures the visual controller's OWN local pose relative to the grabbed object on grab start
    ///   (so the controller mesh NEVER flips backwards/upside-down regardless of Attach orientation!).
    /// - Applies coupling in both LateUpdate AND Application.onBeforeRender so TrackedPoseDriver
    ///   and XRSimulatorPitchHandFollower never drag the visual off the object on rendered frames.
    /// - Smoothly glides both position AND rotation back on release.
    /// - Provides gentle mid-air catch assist (0.24m) strictly for freshly tossed/airborne items.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class AlyxVisualHandController : MonoBehaviour
    {
        [SerializeField] private NearFarInteractor interactor;
        [SerializeField] private float returnLerpSpeed = 28f;
        [SerializeField] private float airborneCatchRadius = 0.24f;
        [SerializeField] private float airborneCatchWindow = 2.5f;
        [SerializeField] private LayerMask catchLayers = ~((1 << 2) | (1 << 5)); // Everything except IgnoreRaycast & UI

        private XRInteractionManager _interactionManager;
        private Vector3 _defaultLocalPos;
        private Quaternion _defaultLocalRot;

        private AlyxGrabInteractable _coupledItem;
        private Vector3 _visualOffsetFromAnchorMeters;
        private Quaternion _visualRotFromAnchor = Quaternion.identity;
        private bool _wasCoupled;
        private bool _wasSelectPressed;
        private readonly Collider[] _catchBuffer = new Collider[12];

        private void Awake()
        {
            _defaultLocalPos = transform.localPosition;
            _defaultLocalRot = transform.localRotation;

            if (interactor == null && transform.parent != null)
                interactor = transform.parent.GetComponentInChildren<NearFarInteractor>(true);

            _interactionManager = FindAnyObjectByType<XRInteractionManager>();
        }

        private void OnEnable()
        {
            Application.onBeforeRender += ApplyCoupledPoseOnly;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyCoupledPoseOnly;
            _coupledItem = null;
        }

        private void LateUpdate()
        {
            if (interactor == null)
                return;

            HandleAirborneCatchAssist();
            UpdateCouplingState();
            ApplyCoupledPose();
        }

        private void UpdateCouplingState()
        {
            AlyxGrabInteractable held = null;
            if (interactor.hasSelection && interactor.interactablesSelected.Count > 0)
                held = interactor.interactablesSelected[0] as AlyxGrabInteractable;

            if (held != null && held != _coupledItem)
            {
                // First frame of holding this item: compute visual's exact default pose relative to anchor
                // so the controller visual NEVER flips or twists unnaturally!
                Transform parentT = transform.parent;
                Vector3 rawVisPos = parentT != null ? parentT.TransformPoint(_defaultLocalPos) : transform.position;
                Quaternion rawVisRot = parentT != null ? parentT.rotation * _defaultLocalRot : transform.rotation;

                if (held.TryGetAttachAnchorWorldPose(interactor, out Vector3 anchorPos, out Quaternion anchorRot))
                {
                    _visualOffsetFromAnchorMeters = Quaternion.Inverse(anchorRot) * (rawVisPos - anchorPos);
                    _visualOffsetFromAnchorMeters = Vector3.ClampMagnitude(_visualOffsetFromAnchorMeters, 0.12f);
                    _visualRotFromAnchor = Quaternion.Inverse(anchorRot) * rawVisRot;
                    _coupledItem = held;
                    _wasCoupled = true;
                }
            }
            else if (held == null)
            {
                _coupledItem = null;
            }
        }

        public void ApplyCoupledPoseOnly()
        {
            if (interactor == null || _coupledItem == null || !_coupledItem.isSelected)
                return;

            if (_coupledItem.TryGetAttachAnchorWorldPose(interactor, out Vector3 anchorPos, out Quaternion anchorRot))
            {
                var tier = _coupledItem.EffectiveWeightClass;
                bool coupleRotation = (tier == AlyxWeightClass.HeavyDraggable ||
                                       tier == AlyxWeightClass.TwoHandRequired ||
                                       _coupledItem.IsCollidingWithWorld);

                transform.position = anchorPos + anchorRot * _visualOffsetFromAnchorMeters;
                if (coupleRotation)
                    transform.rotation = anchorRot * _visualRotFromAnchor;
                else
                    transform.localRotation = _defaultLocalRot;
            }
        }

        private void ApplyCoupledPose()
        {
            if (interactor == null)
                return;

            if (_coupledItem != null && _coupledItem.isSelected &&
                _coupledItem.TryGetAttachAnchorWorldPose(interactor, out Vector3 anchorPos, out Quaternion anchorRot))
            {
                var tier = _coupledItem.EffectiveWeightClass;
                bool coupleRotation = (tier == AlyxWeightClass.HeavyDraggable ||
                                       tier == AlyxWeightClass.TwoHandRequired ||
                                       _coupledItem.IsCollidingWithWorld);

                transform.position = anchorPos + anchorRot * _visualOffsetFromAnchorMeters;
                if (coupleRotation)
                    transform.rotation = anchorRot * _visualRotFromAnchor;
                else
                    transform.localRotation = _defaultLocalRot;
                return;
            }

            if (_wasCoupled)
            {
                float t = 1f - Mathf.Exp(-returnLerpSpeed * Time.deltaTime);
                transform.localPosition = Vector3.Lerp(transform.localPosition, _defaultLocalPos, t);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, _defaultLocalRot, t);

                if (Vector3.SqrMagnitude(transform.localPosition - _defaultLocalPos) < 0.00001f &&
                    Quaternion.Angle(transform.localRotation, _defaultLocalRot) < 0.5f)
                {
                    transform.localPosition = _defaultLocalPos;
                    transform.localRotation = _defaultLocalRot;
                    _wasCoupled = false;
                }
            }
        }

        private void HandleAirborneCatchAssist()
        {
            if (_interactionManager == null || interactor.hasSelection || !interactor.isActiveAndEnabled)
            {
                _wasSelectPressed = false;
                return;
            }

            bool selectPressed = interactor.selectInput.ReadIsPerformed();
            bool justPressed = selectPressed && !_wasSelectPressed;
            _wasSelectPressed = selectPressed;

            if (!justPressed)
                return;

            Vector3 palmPos = interactor.transform.position;
            int count = Physics.OverlapSphereNonAlloc(palmPos, airborneCatchRadius, _catchBuffer, catchLayers, QueryTriggerInteraction.Ignore);

            AlyxGrabInteractable best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                var col = _catchBuffer[i];
                if (col == null) continue;
                var item = col.GetComponentInParent<AlyxGrabInteractable>();
                if (item == null || item.isSelected) continue;

                var rb = item.GetComponent<Rigidbody>();
                bool recentlyThrown = (Time.time - item.LastReleasedTime) <= airborneCatchWindow;
                bool movingFast = rb != null && rb.linearVelocity.sqrMagnitude > 0.25f;
                if (!recentlyThrown && !movingFast)
                    continue;

                Vector3 closest = (col is MeshCollider mc && !mc.convex) ? col.bounds.ClosestPoint(palmPos) : col.ClosestPoint(palmPos);
                float dSq = (closest - palmPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = item;
                }
            }

            if (best != null)
            {
                var rb = best.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                _interactionManager.SelectEnter((IXRSelectInteractor)interactor, best);
            }
        }
    }
}
