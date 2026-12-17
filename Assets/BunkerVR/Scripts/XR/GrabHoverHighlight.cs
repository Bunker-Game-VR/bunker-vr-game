using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BunkerVR.XR
{
    /// <summary>
    /// Highlights a grabbable item with a subtle golden rim glow whenever a hand or controller
    /// is within grab range (hovering), using MaterialPropertyBlock (zero extra draw calls/materials).
    /// </summary>
    [RequireComponent(typeof(XRBaseInteractable))]
    public class GrabHoverHighlight : MonoBehaviour
    {
        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");

        private XRBaseInteractable _interactable;
        private Rigidbody _rb;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private float _restLinearDamping;
        private float _restAngularDamping;

        private void Awake()
        {
            _interactable = GetComponent<XRBaseInteractable>();
            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _restLinearDamping = _rb.linearDamping;
                _restAngularDamping = _rb.angularDamping;
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            _mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (_interactable == null) return;
            _interactable.hoverEntered.AddListener(OnStateChanged);
            _interactable.hoverExited.AddListener(OnStateChanged);
            _interactable.selectEntered.AddListener(OnStateChanged);
            _interactable.selectExited.AddListener(OnStateChanged);
            RefreshHighlight();
        }

        private void OnDisable()
        {
            if (_interactable == null) return;
            _interactable.hoverEntered.RemoveListener(OnStateChanged);
            _interactable.hoverExited.RemoveListener(OnStateChanged);
            _interactable.selectEntered.RemoveListener(OnStateChanged);
            _interactable.selectExited.RemoveListener(OnStateChanged);
            SetHighlight(0f);
        }

        private void OnStateChanged(BaseInteractionEventArgs _)
        {
            RefreshHighlight();
        }

        private void RefreshHighlight()
        {
            bool isSelected = _interactable != null && _interactable.isSelected;
            bool show = _interactable != null && _interactable.isHovered && !isSelected;
            SetHighlight(show ? 1f : 0f);

            // While held with VelocityTracking, remove Rigidbody damping so the object tracks the hand
            // crisply without lagging behind while walking; restore natural damping on release.
            if (_rb != null)
            {
                _rb.linearDamping = isSelected ? 0f : _restLinearDamping;
                _rb.angularDamping = isSelected ? 0.05f : _restAngularDamping;
            }
        }

        private void SetHighlight(float value)
        {
            if (_renderers == null || _mpb == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(HighlightId, value);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
