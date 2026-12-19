#if UNITY_EDITOR || UNITY_STANDALONE_WIN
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
    /// - Hands follow camera pitch naturally; mouse scroll adjusts reach distance.
    /// - Left Ctrl smoothly crouches (only touches CameraOffset.y while crouching/returning).
    /// - Hold LPM = Right Hand grab/release, Hold F = Left Hand grab/release (F avoids Q/E HMD vertical
    ///   elevation in Unity's XRInteractionSimulator!) — supports TWO-HANDED carrying of heavy items on PC!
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
        private Transform _leftController;
        private Transform _rightController;
        private NearFarInteractor _leftInteractor;
        private NearFarInteractor _rightInteractor;
        private AlyxVisualHandController _leftVisualHand;
        private AlyxVisualHandController _rightVisualHand;
        private XRInteractionSimulator _simulator;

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
                // and disable Q/E vertical camera flying (use Left Ctrl to crouch instead).
                _simulator.mouseScrollInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
                _simulator.translateYSpeed = 0f;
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
            EndManual(_rightInteractor, ref _rightManualActive);
            EndManual(_leftInteractor, ref _leftManualActive);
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

            // Sync flags if Alyx break-distance slipped an item out of a hand
            if (_rightManualActive && (_rightInteractor == null || !_rightInteractor.hasSelection))
                _rightManualActive = false;
            if (_leftManualActive && (_leftInteractor == null || !_leftInteractor.hasSelection))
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

            // LPM = Right Hand manual grab (always force-end manual interaction when button is up -> NEVER gets stuck!)
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !_rightManualActive)
                    TryStartManual(_rightInteractor, _leftInteractor, ref _rightManualActive);
                else if (!mouse.leftButton.isPressed)
                {
                    if (_rightInteractor != null && _rightInteractor.isPerformingManualInteraction)
                        _rightInteractor.EndManualInteraction();
                    _rightManualActive = false;
                }
            }

            // F = Left Hand manual grab (always force-end manual interaction when F is up -> NEVER gets stuck!)
            if (kb != null)
            {
                if (kb.fKey.wasPressedThisFrame && !_leftManualActive)
                    TryStartManual(_leftInteractor, _rightInteractor, ref _leftManualActive);
                else if (!kb.fKey.isPressed)
                {
                    if (_leftInteractor != null && _leftInteractor.isPerformingManualInteraction)
                        _leftInteractor.EndManualInteraction();
                    _leftManualActive = false;
                }
            }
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
                    // If stealing a Single-select item from the other hand, cleanly end the other hand's manual interaction first!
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
            //    AlyxGrabInteractable within 0.40m of this hand, grab it with the second hand!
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

        private static void EndManual(NearFarInteractor interactor, ref bool flag)
        {
            if (flag && interactor != null && interactor.isPerformingManualInteraction)
                interactor.EndManualInteraction();
            flag = false;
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

            if (_leftController != null && _leftController.gameObject.activeInHierarchy)
            {
                _leftController.position = basePos - cam.right * lateralSpread;
                _leftController.rotation = aimRot;
            }

            if (_rightController != null && _rightController.gameObject.activeInHierarchy)
            {
                _rightController.position = basePos + cam.right * lateralSpread;
                _rightController.rotation = aimRot;
            }

            // Deterministically re-apply visual hand coupling AFTER moving controller parents so visuals NEVER pull off grabbed objects!
            if (_leftVisualHand != null) _leftVisualHand.ApplyCoupledPoseOnly();
            if (_rightVisualHand != null) _rightVisualHand.ApplyCoupledPoseOnly();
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
            _leftInteractor = _leftController != null ? _leftController.GetComponentInChildren<NearFarInteractor>(true) : null;
            _rightInteractor = _rightController != null ? _rightController.GetComponentInChildren<NearFarInteractor>(true) : null;
            _leftVisualHand = _leftController != null ? _leftController.GetComponentInChildren<AlyxVisualHandController>(true) : null;
            _rightVisualHand = _rightController != null ? _rightController.GetComponentInChildren<AlyxVisualHandController>(true) : null;
            return true;
        }
    }
}
#endif
