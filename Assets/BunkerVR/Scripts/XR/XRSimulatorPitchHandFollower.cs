#if UNITY_EDITOR || UNITY_STANDALONE_WIN
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    /// <summary>
    /// PC-only ergonomics helper for XR Interaction Simulator (never runs on real VR headsets).
    /// Runs at execution order -200 (after TrackedPoseDriver at -30000, BEFORE XRInteractionManager at -105)
    /// so NearFarInteractor / SphereInteractionCaster evaluates hover and grab at the exact visible hand position.
    /// - Hands follow camera pitch naturally (no auto-reaching/snapping to items).
    /// - Mouse scroll wheel adjusts arm reach distance (0.30m .. 0.90m).
    /// - Holding LPM (Left Mouse Button) grabs/releases the currently hovered item with the hovering hand
    ///   (in addition to the simulator's built-in G key).
    /// </summary>
    [DefaultExecutionOrder(-200)]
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
        private XRInteractionManager _interactionManager;
        private XRInteractionSimulator _simulator;

        private float _standingOffsetY;
        private float _currentCrouchY;
        private bool _hasStandingOffset;

        private NearFarInteractor _mouseGrabInteractor;
        private IXRSelectInteractable _mouseGrabInteractable;

        private void Awake()
        {
            _simulator = GetComponent<XRInteractionSimulator>();
        }

        private void OnEnable()
        {
            Application.onBeforeRender += ApplyHandTransforms;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyHandTransforms;
            ReleaseMouseGrab();
        }

        private void Update()
        {
            if (_simulator == null || !_simulator.enabled)
                return;

            if (!EnsureReferences())
                return;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    reachDistance = Mathf.Clamp(reachDistance + Mathf.Sign(scroll) * scrollSensitivity, minReach, maxReach);
            }

            // Smooth crouch while holding Left Ctrl (PC Simulator only)
            var kb = Keyboard.current;
            if (kb != null && _cameraOffset != null)
            {
                if (!_hasStandingOffset)
                {
                    _standingOffsetY = _cameraOffset.localPosition.y;
                    _hasStandingOffset = true;
                }
                float targetCrouch = kb.leftCtrlKey.isPressed ? crouchOffsetY : 0f;
                _currentCrouchY = Mathf.Lerp(_currentCrouchY, targetCrouch, 1f - Mathf.Exp(-crouchSpeed * Time.deltaTime));
                var lp = _cameraOffset.localPosition;
                lp.y = _standingOffsetY + _currentCrouchY;
                _cameraOffset.localPosition = lp;
            }

            // Position hands BEFORE XRInteractionManager (-105) runs hover/grab checks this frame
            ApplyHandTransforms();

            // Allow intuitive LPM (Left Mouse Button) hold-to-grab on whatever item a hand is hovering
            if (mouse != null && _interactionManager != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && _mouseGrabInteractable == null)
                {
                    TryStartMouseGrab(_rightInteractor);
                    if (_mouseGrabInteractable == null)
                        TryStartMouseGrab(_leftInteractor);
                }
                else if (mouse.leftButton.wasReleasedThisFrame && _mouseGrabInteractable != null)
                {
                    ReleaseMouseGrab();
                }
            }
        }

        private void TryStartMouseGrab(NearFarInteractor interactor)
        {
            if (interactor == null || !interactor.isActiveAndEnabled || interactor.hasSelection)
                return;

            var hovered = interactor.interactablesHovered;
            for (int i = 0; i < hovered.Count; i++)
            {
                if (hovered[i] is IXRSelectInteractable selectable && !selectable.isSelected)
                {
                    _interactionManager.SelectEnter((IXRSelectInteractor)interactor, selectable);
                    _mouseGrabInteractor = interactor;
                    _mouseGrabInteractable = selectable;
                    return;
                }
            }
        }

        private void ReleaseMouseGrab()
        {
            if (_interactionManager != null && _mouseGrabInteractor != null && _mouseGrabInteractable != null)
            {
                if (_mouseGrabInteractor.IsSelecting(_mouseGrabInteractable))
                    _interactionManager.SelectExit((IXRSelectInteractor)_mouseGrabInteractor, _mouseGrabInteractable);
            }
            _mouseGrabInteractor = null;
            _mouseGrabInteractable = null;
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
        }

        private bool EnsureReferences()
        {
            if (_xrOrigin != null && _xrOrigin.Camera != null)
                return true;

            _xrOrigin = FindAnyObjectByType<XROrigin>();
            if (_xrOrigin == null || _xrOrigin.Camera == null)
                return false;

            _interactionManager = FindAnyObjectByType<XRInteractionManager>();

            _cameraOffset = _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : _xrOrigin.transform;

            _leftController = _cameraOffset.Find("Left Controller");
            _rightController = _cameraOffset.Find("Right Controller");
            _leftInteractor = _leftController != null ? _leftController.GetComponentInChildren<NearFarInteractor>(true) : null;
            _rightInteractor = _rightController != null ? _rightController.GetComponentInChildren<NearFarInteractor>(true) : null;
            return true;
        }
    }
}
#endif
