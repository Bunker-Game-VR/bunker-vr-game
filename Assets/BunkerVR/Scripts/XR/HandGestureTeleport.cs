using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace BunkerVR.XR
{
    /// <summary>
    /// Ergonomic, zero-accidental-trigger Hand Tracking Teleportation for fast scavenging:
    /// - Hold your LEFT hand open with palm facing UP (and not holding an item) -> shows a curved
    ///   parabolic teleport arc & ground reticle on valid TeleportationAreas.
    /// - Pinch (Index + Thumb) while aiming -> teleports immediately via TeleportationProvider.
    /// - Never interferes with grabbing (grabbing uses palm-down/inward + fist) and stays completely
    ///   inactive when using controllers or PC simulator.
    /// </summary>
    public class HandGestureTeleport : MonoBehaviour
    {
        [Header("Hand Gesture Thresholds")]
        [Tooltip("Which hand activates teleport (Left recommended so Right hand stays free for grabbing).")]
        [SerializeField] private bool useLeftHand = true;
        [Tooltip("Minimum dot product of palm-up normal with world up to enter aim mode (0.55 ≈ ~56 deg cone).")]
        [SerializeField] private float palmUpDotThreshold = 0.55f;
        [Tooltip("Distance between IndexTip and ThumbTip to trigger teleport pinch.")]
        [SerializeField] private float pinchTriggerDistance = 0.028f;
        [Tooltip("Distance to release pinch before allowing another teleport.")]
        [SerializeField] private float pinchReleaseDistance = 0.048f;
        [Tooltip("Cooldown between teleports in seconds.")]
        [SerializeField] private float teleportCooldown = 0.45f;

        [Header("Parabolic Arc")]
        [SerializeField] private float arcVelocity = 7.5f;
        [SerializeField] private float arcGravity = 9.81f;
        [SerializeField] private int arcSegments = 24;
        [SerializeField] private float arcTimeStep = 0.055f;
        [SerializeField] private LayerMask raycastLayers = 1 << 0; // Default layer

        private XROrigin _xrOrigin;
        private TeleportationProvider _teleportProvider;
        private NearFarInteractor _handInteractor;
        private XRHandSubsystem _handSubsystem;
        private readonly List<XRHandSubsystem> _subsystems = new List<XRHandSubsystem>();

        private LineRenderer _arcLine;
        private GameObject _reticle;
        private Material _validMat;
        private Material _invalidMat;

        private bool _wasPinching;
        private bool _wasAiming;
        private bool _prevAllowSelect = true;
        private float _cooldownUntil;
        private bool _hasValidHit;
        private Vector3 _validHitPos;

        private void Awake()
        {
            _xrOrigin = GetComponent<XROrigin>();
            _teleportProvider = GetComponentInChildren<TeleportationProvider>(true);

            var offset = _xrOrigin != null && _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : transform;
            var handGo = offset.Find(useLeftHand ? "Left Hand" : "Right Hand");
            if (handGo != null)
                _handInteractor = handGo.GetComponentInChildren<NearFarInteractor>(true);

            BuildVisuals();
        }

        private void OnDisable()
        {
            RestoreHandSelect();
            SetVisualsActive(false);
        }

        private void OnDestroy()
        {
            if (_validMat != null) Destroy(_validMat);
            if (_invalidMat != null) Destroy(_invalidMat);
        }

        private void Update()
        {
            if (_xrOrigin == null || _teleportProvider == null)
                return;

            if (!EnsureHandSubsystem())
            {
                SetVisualsActive(false);
                return;
            }

            XRHand hand = useLeftHand ? _handSubsystem.leftHand : _handSubsystem.rightHand;
            if (!hand.isTracked)
            {
                _wasPinching = false;
                SetVisualsActive(false);
                return;
            }

            // Never trigger teleport while this hand is holding an item
            if (_handInteractor != null && _handInteractor.hasSelection)
            {
                _wasPinching = false;
                SetVisualsActive(false);
                return;
            }

            if (!TryGetJointWorldPose(hand, XRHandJointID.Palm, out Pose palmPose) ||
                !TryGetJointWorldPose(hand, XRHandJointID.ThumbTip, out Pose thumbPose) ||
                !TryGetJointWorldPose(hand, XRHandJointID.IndexTip, out Pose indexPose) ||
                !TryGetJointWorldPose(hand, XRHandJointID.MiddleTip, out Pose middlePose))
            {
                SetVisualsActive(false);
                return;
            }

            // In Unity XR Hands, palm joint's -up points OUT of the inner palm surface.
            Vector3 palmOutNormal = -palmPose.up;
            bool palmFacingUp = Vector3.Dot(palmOutNormal, Vector3.up) >= palmUpDotThreshold;

            // Require middle finger to be reasonably extended (not a closed fist!)
            float middleDist = Vector3.Distance(palmPose.position, middlePose.position);
            bool handOpen = middleDist > 0.065f;

            if (!palmFacingUp || !handOpen)
            {
                _wasPinching = false;
                RestoreHandSelect();
                SetVisualsActive(false);
                return;
            }

            // Suppress NearFarInteractor's pinch-select while in palm-up teleport aim mode so they never conflict!
            if (!_wasAiming && _handInteractor != null)
            {
                _prevAllowSelect = _handInteractor.allowSelect;
                _handInteractor.allowSelect = false;
                _wasAiming = true;
            }

            // Aim direction: forward from palm tilted slightly upward for comfortable arc
            Vector3 aimOrigin = palmPose.position + palmOutNormal * 0.03f;
            Vector3 aimDir = (palmPose.forward + Vector3.up * 0.35f).normalized;

            UpdateParabolicArc(aimOrigin, aimDir);

            // Detect pinch to execute teleport
            float pinchDist = Vector3.Distance(thumbPose.position, indexPose.position);
            if (!_wasPinching && pinchDist <= pinchTriggerDistance)
            {
                _wasPinching = true;
                if (_hasValidHit && Time.time >= _cooldownUntil)
                {
                    var req = new TeleportRequest
                    {
                        destinationPosition = _validHitPos,
                        matchOrientation = MatchOrientation.None
                    };
                    _teleportProvider.QueueTeleportRequest(req);
                    _cooldownUntil = Time.time + teleportCooldown;
                }
            }
            else if (_wasPinching && pinchDist >= pinchReleaseDistance)
            {
                _wasPinching = false;
            }
        }

        private void UpdateParabolicArc(Vector3 origin, Vector3 dir)
        {
            _hasValidHit = false;
            Vector3 vel = dir * arcVelocity;
            Vector3 prev = origin;
            int pointCount = 1;

            _arcLine.positionCount = arcSegments + 1;
            _arcLine.SetPosition(0, origin);

            for (int i = 1; i <= arcSegments; i++)
            {
                float t = i * arcTimeStep;
                Vector3 next = origin + vel * t + 0.5f * Vector3.down * (arcGravity * t * t);
                Vector3 seg = next - prev;
                float segLen = seg.magnitude;

                if (segLen > 0.0001f && Physics.Raycast(prev, seg / segLen, out RaycastHit hit, segLen, raycastLayers, QueryTriggerInteraction.Ignore))
                {
                    _arcLine.SetPosition(i, hit.point);
                    pointCount = i + 1;

                    var area = hit.collider.GetComponentInParent<TeleportationArea>();
                    if (area != null && area.isActiveAndEnabled && hit.normal.y > 0.7f)
                    {
                        _hasValidHit = true;
                        _validHitPos = hit.point;
                    }
                    break;
                }

                _arcLine.SetPosition(i, next);
                pointCount = i + 1;
                prev = next;
            }

            _arcLine.positionCount = pointCount;
            _arcLine.sharedMaterial = _hasValidHit ? _validMat : _invalidMat;
            _arcLine.enabled = true;

            if (_reticle != null)
            {
                _reticle.SetActive(_hasValidHit);
                if (_hasValidHit)
                    _reticle.transform.position = _validHitPos + Vector3.up * 0.02f;
            }
        }

        private bool TryGetJointWorldPose(XRHand hand, XRHandJointID id, out Pose worldPose)
        {
            worldPose = Pose.identity;
            var joint = hand.GetJoint(id);
            if (!joint.TryGetPose(out Pose localPose))
                return false;

            // XRHandSkeletonDriver poses live in CameraFloorOffsetObject space!
            Transform space = _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : (_xrOrigin.Origin != null ? _xrOrigin.Origin.transform : transform);
            worldPose = new Pose(
                space.TransformPoint(localPose.position),
                space.rotation * localPose.rotation);
            return true;
        }

        private void RestoreHandSelect()
        {
            if (_wasAiming && _handInteractor != null)
            {
                _handInteractor.allowSelect = _prevAllowSelect;
                _wasAiming = false;
            }
        }

        private bool EnsureHandSubsystem()
        {
            if (_handSubsystem != null && _handSubsystem.running)
                return true;

            _subsystems.Clear();
            SubsystemManager.GetSubsystems(_subsystems);
            for (int i = 0; i < _subsystems.Count; i++)
            {
                if (_subsystems[i] != null && _subsystems[i].running)
                {
                    _handSubsystem = _subsystems[i];
                    return true;
                }
            }
            return false;
        }

        private void BuildVisuals()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                _validMat = new Material(shader);
                _validMat.SetColor("_BaseColor", new Color(0.25f, 0.90f, 0.55f, 1f));
                _invalidMat = new Material(shader);
                _invalidMat.SetColor("_BaseColor", new Color(0.85f, 0.30f, 0.25f, 1f));
            }

            var lineGo = new GameObject("_HandTeleportArc");
            lineGo.transform.SetParent(transform, false);
            _arcLine = lineGo.AddComponent<LineRenderer>();
            _arcLine.useWorldSpace = true;
            _arcLine.startWidth = 0.018f;
            _arcLine.endWidth = 0.010f;
            _arcLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _arcLine.receiveShadows = false;
            _arcLine.enabled = false;

            _reticle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _reticle.name = "_HandTeleportReticle";
            _reticle.layer = 2; // Ignore Raycast
            Destroy(_reticle.GetComponent<Collider>());
            _reticle.transform.SetParent(transform, false);
            _reticle.transform.localScale = new Vector3(0.45f, 0.008f, 0.45f);
            var mr = _reticle.GetComponent<MeshRenderer>();
            if (mr != null && _validMat != null)
            {
                mr.sharedMaterial = _validMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _reticle.SetActive(false);
        }

        private void SetVisualsActive(bool active)
        {
            if (_arcLine != null && _arcLine.enabled != active)
                _arcLine.enabled = active;
            if (_reticle != null && _reticle.activeSelf != active)
                _reticle.SetActive(active);
        }
    }
}
