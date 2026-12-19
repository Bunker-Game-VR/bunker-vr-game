using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    /// <summary>
    /// Natural closed-fist ("Power Grip") grabbing for XR Hands (hand tracking):
    /// - Uses StartManualInteraction / EndManualInteraction so XRI never drops the item after 1 frame!
    /// - Transforms XRHandJoint poses via CameraFloorOffsetObject (matches XRHandSkeletonDriver space).
    /// - Strictly filters to XRGrabInteractable within near palm radius (never grabs TeleportationAreas).
    /// - Zero per-frame GC allocations.
    /// </summary>
    public class HandFistGrab : MonoBehaviour
    {
        [Header("Fist Detection Thresholds")]
        [SerializeField] private float curlThreshold = 0.068f;
        [SerializeField] private float releaseThreshold = 0.088f;
        [SerializeField] private int minCurledFingers = 3;
        [SerializeField] private float palmGrabRadius = 0.14f;
        [SerializeField] private float airborneCatchRadius = 0.24f;
        [SerializeField] private LayerMask grabLayers = ~((1 << 2) | (1 << 5));

        private static readonly XRHandJointID[] FingerTips =
        {
            XRHandJointID.IndexTip,
            XRHandJointID.MiddleTip,
            XRHandJointID.RingTip,
            XRHandJointID.LittleTip
        };

        private XROrigin _xrOrigin;
        private NearFarInteractor _leftHandInteractor;
        private NearFarInteractor _rightHandInteractor;
        private XRHandSubsystem _handSubsystem;
        private readonly List<XRHandSubsystem> _subsystems = new List<XRHandSubsystem>();
        private readonly Collider[] _overlapBuffer = new Collider[12];

        private class HandFistState
        {
            public bool IsFist;
            public bool UsingManualGrab;
        }

        private readonly HandFistState _leftState = new HandFistState();
        private readonly HandFistState _rightState = new HandFistState();

        private void Awake()
        {
            _xrOrigin = GetComponent<XROrigin>();
            var offset = _xrOrigin != null && _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : transform;

            var lh = offset.Find("Left Hand");
            var rh = offset.Find("Right Hand");
            if (lh != null) _leftHandInteractor = lh.GetComponentInChildren<NearFarInteractor>(true);
            if (rh != null) _rightHandInteractor = rh.GetComponentInChildren<NearFarInteractor>(true);
        }

        private void OnDisable()
        {
            ReleaseIfHeld(_leftHandInteractor, _leftState);
            ReleaseIfHeld(_rightHandInteractor, _rightState);
        }

        private void Update()
        {
            if (_xrOrigin == null || !EnsureHandSubsystem())
                return;

            ProcessHand(_handSubsystem.leftHand, _leftHandInteractor, _leftState);
            ProcessHand(_handSubsystem.rightHand, _rightHandInteractor, _rightState);
        }

        private void ProcessHand(XRHand hand, NearFarInteractor interactor, HandFistState state)
        {
            if (interactor == null || !interactor.isActiveAndEnabled)
                return;

            if (!hand.isTracked)
            {
                ReleaseIfHeld(interactor, state);
                state.IsFist = false;
                return;
            }

            if (!TryGetJointWorldPos(hand, XRHandJointID.Palm, out Vector3 palmPos))
                return;

            int curledCount = 0;
            int openCount = 0;

            for (int i = 0; i < FingerTips.Length; i++)
            {
                if (TryGetJointWorldPos(hand, FingerTips[i], out Vector3 tipPos))
                {
                    float d = Vector3.Distance(palmPos, tipPos);
                    if (d <= curlThreshold) curledCount++;
                    if (d >= releaseThreshold) openCount++;
                }
            }

            if (!state.IsFist && curledCount >= minCurledFingers)
            {
                state.IsFist = true;
                if (!interactor.hasSelection)
                    TryGrabNearest(palmPos, interactor, state);
            }
            else if (state.IsFist && openCount >= 2)
            {
                state.IsFist = false;
                ReleaseIfHeld(interactor, state);
            }
        }

        private void TryGrabNearest(Vector3 palmPos, NearFarInteractor interactor, HandFistState state)
        {
            // 1. Prefer already-hovered XRGrabInteractable within near palm range (never TeleportationArea!)
            for (int i = 0; i < interactor.interactablesHovered.Count; i++)
            {
                if (interactor.interactablesHovered[i] is XRGrabInteractable hoveredGrab)
                {
                    if ((hoveredGrab.transform.position - palmPos).sqrMagnitude <= (palmGrabRadius + 0.15f) * (palmGrabRadius + 0.15f))
                    {
                        interactor.StartManualInteraction((IXRSelectInteractable)hoveredGrab);
                        state.UsingManualGrab = true;
                        return;
                    }
                }
            }

            // 2. Direct palm overlap sphere (with catch forgiveness for airborne tossed items)
            int hits = Physics.OverlapSphereNonAlloc(palmPos, airborneCatchRadius, _overlapBuffer, grabLayers, QueryTriggerInteraction.Ignore);
            XRGrabInteractable best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < hits; i++)
            {
                var col = _overlapBuffer[i];
                if (col == null) continue;
                var grab = col.GetComponentInParent<XRGrabInteractable>();
                if (grab == null) continue;
                if (grab.isSelected && grab.selectMode == InteractableSelectMode.Single) continue;

                Vector3 closest = (col is MeshCollider mc && !mc.convex) ? col.bounds.ClosestPoint(palmPos) : col.ClosestPoint(palmPos);
                float dSq = (closest - palmPos).sqrMagnitude;
                bool isAirborne = grab is AlyxGrabInteractable alyx && (Time.time - alyx.LastReleasedTime) <= 2.5f;
                float allowedR = isAirborne ? airborneCatchRadius : palmGrabRadius;
                if (dSq > allowedR * allowedR) continue;

                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = grab;
                }
            }

            if (best != null)
            {
                interactor.StartManualInteraction((IXRSelectInteractable)best);
                state.UsingManualGrab = true;
            }
        }

        private void ReleaseIfHeld(NearFarInteractor interactor, HandFistState state)
        {
            if (state.UsingManualGrab && interactor != null && interactor.isPerformingManualInteraction)
                interactor.EndManualInteraction();
            state.UsingManualGrab = false;
        }

        private bool TryGetJointWorldPos(XRHand hand, XRHandJointID id, out Vector3 worldPos)
        {
            worldPos = Vector3.zero;
            var joint = hand.GetJoint(id);
            if (!joint.TryGetPose(out Pose localPose))
                return false;

            // XRHandSkeletonDriver transforms poses in CameraFloorOffsetObject space!
            Transform space = _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : (_xrOrigin.Origin != null ? _xrOrigin.Origin.transform : transform);
            worldPos = space.TransformPoint(localPose.position);
            return true;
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
    }
}
