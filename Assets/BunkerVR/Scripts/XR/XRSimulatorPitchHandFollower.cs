#if UNITY_EDITOR || UNITY_STANDALONE_WIN
using System.Reflection;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    /// <summary>
    /// PC-only ergonomics helper for XR Interaction Simulator (never runs on real VR headsets):
    /// - Works seamlessly in BOTH Controller mode AND Simulated Hand Tracking mode (press Tab to toggle!).
    /// - Hands/Controllers follow camera pitch naturally; mouse scroll adjusts reach distance.
    /// - WASD always moves the player; Left Ctrl smoothly crouches.
    /// - Hold LPM = Right Hand grab/release, Hold F = Left Hand grab/release — supports TWO-HANDED
    ///   carrying of heavy items (Radio, Toolbox, Chairs) in both Controller and Hand modes!
    /// </summary>
    // Must run BEFORE XRInteractionManager (-105) so NearFarInteractor hover/grab sphere-casts use the aimed hand pose!
    [DefaultExecutionOrder(-120)]
    public class XRSimulatorPitchHandFollower : MonoBehaviour
    {
        [Header("PC Simulator Hand Reach")]
        [SerializeField] private float reachDistance = 0.55f;
        [SerializeField] private float minReach = 0.28f;
        [SerializeField] private float maxReach = 0.90f;
        [SerializeField] private float scrollSensitivity = 0.08f;
        [SerializeField] private float lateralSpread = 0.11f;
        [SerializeField] private float verticalOffset = -0.08f;

        [Header("PC Simulator Crouch (Left Ctrl)")]
        [SerializeField] private float crouchOffsetY = -0.78f;
        [SerializeField] private float crouchSpeed = 10f;

        private XROrigin _xrOrigin;
        private Transform _cameraOffset;

        // Controller rig nodes
        private Transform _leftController;
        private Transform _rightController;
        private NearFarInteractor _leftCtrlInteractor;
        private NearFarInteractor _rightCtrlInteractor;
        private AlyxVisualHandController _leftVisualHand;
        private AlyxVisualHandController _rightVisualHand;

        // Hand-tracking rig nodes (activated when user presses Tab to switch simulator to Hands)
        private Transform _leftHand;
        private Transform _rightHand;
        private Transform _leftHandWrist;
        private Transform _rightHandWrist;
        private Transform _leftHandPinchPose;
        private Transform _rightHandPinchPose;
        private NearFarInteractor _leftHandInteractor;
        private NearFarInteractor _rightHandInteractor;

        private XRInteractionSimulator _simulator;
        private MethodInfo _switchDeviceModeMethod;

        private float _standingOffsetY;
        private float _currentCrouchY;
        private bool _hasStandingOffset;
        private bool _rightManualActive;
        private bool _leftManualActive;

        private void Awake()
        {
            _simulator = GetComponent<XRInteractionSimulator>();
            if (_simulator != null)
            {
                // Disable built-in mouse-scroll Z movement so scroll ONLY adjusts hand reach distance,
                // disable Q/E vertical camera flying (use Left Ctrl to crouch instead),
                // and disable device-target cycling so WASD ALWAYS moves the player (never hijacked by a hand!).
                _simulator.mouseScrollInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
                _simulator.translateYSpeed = 0f;
                if (_simulator.cycleDevicesInput != null)
                    _simulator.cycleDevicesInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;
                if (_simulator.toggleManipulateLeftInput != null)
                    _simulator.toggleManipulateLeftInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;
                if (_simulator.toggleManipulateRightInput != null)
                    _simulator.toggleManipulateRightInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;

                if (_simulator.deviceLifecycleManager != null)
                {
                    _switchDeviceModeMethod = _simulator.deviceLifecycleManager.GetType()
                        .GetMethod("SwitchDeviceMode", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                }
            }
        }

        private void OnEnable()
        {
            // Must run in onBeforeRender so we override TrackedPoseDriver's onBeforeRender update on PC Simulator!
            Application.onBeforeRender += ApplyHandTransforms;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyHandTransforms;
            EndAllManual();
        }

        private void LateUpdate()
        {
            ApplyHandTransforms();
        }

        private void Update()
        {
            if (_simulator == null || !_simulator.enabled)
                return;

            if (!EnsureReferences())
                return;

            NearFarInteractor activeRight = GetActiveRightInteractor();
            NearFarInteractor activeLeft = GetActiveLeftInteractor();

            // Sync flags if Alyx break-distance slipped an item out of a hand
            if (_rightManualActive && (activeRight == null || !activeRight.hasSelection))
                _rightManualActive = false;
            if (_leftManualActive && (activeLeft == null || !activeLeft.hasSelection))
                _leftManualActive = false;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    reachDistance = Mathf.Clamp(reachDistance + Mathf.Sign(scroll) * scrollSensitivity, minReach, maxReach);
            }

            // Smooth crouch while holding Left Ctrl
            var kb = Keyboard.current;
            if (kb != null && _cameraOffset != null)
            {
                if (!_hasStandingOffset)
                {
                    _standingOffsetY = _cameraOffset.localPosition.y;
                    _hasStandingOffset = true;
                }
                bool wantCrouch = kb.leftCtrlKey.isPressed;
                if (wantCrouch || Mathf.Abs(_currentCrouchY) > 0.0005f)
                {
                    float targetCrouch = wantCrouch ? crouchOffsetY : 0f;
                    _currentCrouchY = Mathf.Lerp(_currentCrouchY, targetCrouch, 1f - Mathf.Exp(-crouchSpeed * Time.deltaTime));
                    if (!wantCrouch && Mathf.Abs(_currentCrouchY) <= 0.0005f)
                        _currentCrouchY = 0f;

                    var lp = _cameraOffset.localPosition;
                    lp.y = _standingOffsetY + _currentCrouchY;
                    _cameraOffset.localPosition = lp;
                }
            }

            ApplyHandTransforms();

            // Tab = cleanly toggle PC Simulator between Controllers and 3D Simulated Hands (without hijacking WASD!)
            if (kb != null && kb.tabKey.wasPressedThisFrame)
                ToggleControllerHandMode();

            // LPM = Right Hand/Controller manual grab (always force-end when released -> NEVER gets stuck!)
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !_rightManualActive)
                    TryStartManual(activeRight, activeLeft, ref _rightManualActive);
                else if (!mouse.leftButton.isPressed)
                {
                    EndManualIfActive(_rightCtrlInteractor);
                    EndManualIfActive(_rightHandInteractor);
                    _rightManualActive = false;
                }
            }

            // F = Left Hand/Controller manual grab (avoids Q/E HMD elevation in XRInteractionSimulator!)
            if (kb != null)
            {
                if (kb.fKey.wasPressedThisFrame && !_leftManualActive)
                    TryStartManual(activeLeft, activeRight, ref _leftManualActive);
                else if (!kb.fKey.isPressed)
                {
                    EndManualIfActive(_leftCtrlInteractor);
                    EndManualIfActive(_leftHandInteractor);
                    _leftManualActive = false;
                }
            }
        }

        private void ToggleControllerHandMode()
        {
            if (_simulator == null || _simulator.deviceLifecycleManager == null)
                return;

            if (_switchDeviceModeMethod == null)
            {
                _switchDeviceModeMethod = _simulator.deviceLifecycleManager.GetType()
                    .GetMethod("SwitchDeviceMode", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }

            if (_switchDeviceModeMethod != null)
            {
                EndAllManual();
                _switchDeviceModeMethod.Invoke(_simulator.deviceLifecycleManager, null);
                // Reset hand root local offsets when switching modes so hands/controllers start clean
                if (_leftHand != null) { _leftHand.localPosition = Vector3.zero; _leftHand.localRotation = Quaternion.identity; }
                if (_rightHand != null) { _rightHand.localPosition = Vector3.zero; _rightHand.localRotation = Quaternion.identity; }
            }
        }

        private NearFarInteractor GetActiveRightInteractor()
        {
            if (_rightHandInteractor != null && _rightHandInteractor.isActiveAndEnabled)
                return _rightHandInteractor;
            return _rightCtrlInteractor;
        }

        private NearFarInteractor GetActiveLeftInteractor()
        {
            if (_leftHandInteractor != null && _leftHandInteractor.isActiveAndEnabled)
                return _leftHandInteractor;
            return _leftCtrlInteractor;
        }

        private void TryStartManual(NearFarInteractor interactor, NearFarInteractor otherHand, ref bool flag)
        {
            if (interactor == null || !interactor.isActiveAndEnabled || interactor.hasSelection)
                return;

            // 1. Standard near-hovered selectable
            var hovered = interactor.interactablesHovered;
            for (int i = 0; i < hovered.Count; i++)
            {
                if (hovered[i] is IXRSelectInteractable selectable)
                {
                    if (selectable.selectMode == InteractableSelectMode.Single &&
                        otherHand != null && otherHand.isPerformingManualInteraction &&
                        ReferenceEquals(otherHand.firstInteractableSelected, selectable))
                    {
                        otherHand.EndManualInteraction();
                    }

                    interactor.StartManualInteraction(selectable);
                    flag = true;
                    return;
                }
            }

            // 2. Two-handed assist on PC Simulator: if the OTHER hand is already holding a two-handed
            //    AlyxGrabInteractable within 0.45m of this hand, grab it with the second hand!
            if (otherHand != null && otherHand.hasSelection)
            {
                var otherSelected = otherHand.firstInteractableSelected as AlyxGrabInteractable;
                if (otherSelected != null && otherSelected.selectMode == InteractableSelectMode.Multiple)
                {
                    float dist = Vector3.Distance(interactor.transform.position, otherSelected.transform.position);
                    if (dist <= 0.45f)
                    {
                        interactor.StartManualInteraction((IXRSelectInteractable)otherSelected);
                        flag = true;
                    }
                }
            }
        }

        private static void EndManualIfActive(NearFarInteractor interactor)
        {
            if (interactor != null && interactor.isPerformingManualInteraction)
                interactor.EndManualInteraction();
        }

        private void EndAllManual()
        {
            EndManualIfActive(_rightCtrlInteractor);
            EndManualIfActive(_leftCtrlInteractor);
            EndManualIfActive(_rightHandInteractor);
            EndManualIfActive(_leftHandInteractor);
            _rightManualActive = false;
            _leftManualActive = false;
        }

        private void ApplyHandTransforms()
        {
            if (_simulator == null || !_simulator.enabled)
                return;

            if (!EnsureReferences())
                return;

            var cam = _xrOrigin.Camera.transform;
            Vector3 basePos = cam.position + cam.forward * reachDistance + cam.up * verticalOffset;
            Quaternion aimRot = cam.rotation;
            Vector3 desiredLeftPos = basePos - cam.right * lateralSpread;
            Vector3 desiredRightPos = basePos + cam.right * lateralSpread;

            // Controller mode
            if (_leftController != null && _leftController.gameObject.activeInHierarchy)
            {
                _leftController.position = desiredLeftPos;
                _leftController.rotation = aimRot;
            }
            if (_rightController != null && _rightController.gameObject.activeInHierarchy)
            {
                _rightController.position = desiredRightPos;
                _rightController.rotation = aimRot;
            }

            // Simulated Hand Tracking mode (Tab in XR Interaction Simulator):
            // Align the actual 3D wrist (XRHandSkeletonDriver.rootTransform), Pinch Grab Pose (which drives
            // SphereInteractionCaster & InteractionAttachController!), AND Near-Far Interactor right in the palm!
            if (_leftHand != null && _leftHand.gameObject.activeInHierarchy)
            {
                PositionSimulatedHandRoot(_leftHand, _leftHandWrist, _leftHandPinchPose, _leftHandInteractor, desiredLeftPos, aimRot);
            }
            if (_rightHand != null && _rightHand.gameObject.activeInHierarchy)
            {
                PositionSimulatedHandRoot(_rightHand, _rightHandWrist, _rightHandPinchPose, _rightHandInteractor, desiredRightPos, aimRot);
            }

            // Deterministically re-apply visual hand coupling AFTER moving controller parents
            if (_leftVisualHand != null) _leftVisualHand.ApplyCoupledPoseOnly();
            if (_rightVisualHand != null) _rightVisualHand.ApplyCoupledPoseOnly();
        }

        private static void PositionSimulatedHandRoot(Transform handRoot, Transform wrist, Transform pinchPose, NearFarInteractor interactor, Vector3 desiredWorldPos, Quaternion desiredWorldRot)
        {
            // Keep handRoot.localRotation = identity! XRInteractionSimulator ALREADY rotates L_Wrist/R_Wrist
            // with camera yaw inside XRHandSubsystem — rotating handRoot too caused 2x double-rotation!
            handRoot.localRotation = Quaternion.identity;
            if (wrist != null)
            {
                Vector3 deltaPos = desiredWorldPos - wrist.position;
                handRoot.position += deltaPos;
            }
            else
            {
                handRoot.position = desiredWorldPos;
            }

            // Place Pinch Grab Pose (used by InteractionAttachController & SphereInteractionCaster) directly inside the 3D palm!
            if (pinchPose != null)
            {
                pinchPose.position = desiredWorldPos;
                pinchPose.rotation = desiredWorldRot;
            }

            if (interactor != null)
            {
                interactor.transform.position = desiredWorldPos;
                interactor.transform.rotation = desiredWorldRot;
            }
        }

        private bool EnsureReferences()
        {
            if (_xrOrigin != null && _xrOrigin.Camera != null)
                return true;

            _xrOrigin = FindAnyObjectByType<XROrigin>();
            if (_xrOrigin == null || _xrOrigin.Camera == null)
                return false;

            _cameraOffset = _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : _xrOrigin.transform;

            _leftController = _cameraOffset.Find("Left Controller");
            _rightController = _cameraOffset.Find("Right Controller");
            _leftCtrlInteractor = _leftController != null ? _leftController.GetComponentInChildren<NearFarInteractor>(true) : null;
            _rightCtrlInteractor = _rightController != null ? _rightController.GetComponentInChildren<NearFarInteractor>(true) : null;
            _leftVisualHand = _leftController != null ? _leftController.GetComponentInChildren<AlyxVisualHandController>(true) : null;
            _rightVisualHand = _rightController != null ? _rightController.GetComponentInChildren<AlyxVisualHandController>(true) : null;

            _leftHand = _cameraOffset.Find("Left Hand");
            _rightHand = _cameraOffset.Find("Right Hand");
            _leftHandPinchPose = _leftHand != null ? _leftHand.Find("Pinch Grab Pose") : null;
            _rightHandPinchPose = _rightHand != null ? _rightHand.Find("Pinch Grab Pose") : null;
            _leftHandInteractor = _leftHand != null ? _leftHand.GetComponentInChildren<NearFarInteractor>(true) : null;
            _rightHandInteractor = _rightHand != null ? _rightHand.GetComponentInChildren<NearFarInteractor>(true) : null;
            _leftHandWrist = FindHandWrist(_leftHand);
            _rightHandWrist = FindHandWrist(_rightHand);
            return true;
        }

        private static Transform FindHandWrist(Transform handRoot)
        {
            if (handRoot == null) return null;
            var drivers = handRoot.GetComponentsInChildren<UnityEngine.XR.Hands.XRHandSkeletonDriver>(true);
            for (int i = 0; i < drivers.Length; i++)
            {
                if (drivers[i] != null && drivers[i].rootTransform != null && drivers[i].gameObject.activeSelf)
                    return drivers[i].rootTransform;
            }
            for (int i = 0; i < drivers.Length; i++)
            {
                if (drivers[i] != null && drivers[i].rootTransform != null)
                    return drivers[i].rootTransform;
            }
            return handRoot.Find("Pinch Grab Pose");
        }
    }
}
#endif
