using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    public enum AlyxWeightClass
    {
        Auto = 0,
        Light = 1,
        Medium = 2,
        /// <summary>Radio, Toolbox: liftable with 1 hand but visibly sags/drags and slips on hard yanks; steady in 2 hands.</summary>
        HeavyDraggable = 3,
        /// <summary>Alyx barrel / crate / chair: 1 hand can only drag/slide/tilt on floor (cannot lift against gravity); 2 hands lift cleanly.</summary>
        TwoHandRequired = 4
    }

    /// <summary>
    /// Half-Life: Alyx-grade physics grab interactable:
    /// - Locomotion-frame carry: walking/running/turning carries the object 1:1 with the player rig
    ///   (no rubber-band arcing behind the player), while arm movement & world collisions feel full weight.
    /// - 4 Alyx weight tiers (Light, Medium, HeavyDraggable, TwoHandRequired) with real gravity sag in 1 hand,
    ///   unliftable 1-hand dragging for TwoHandRequired props, and rock-steady 2-hand carrying with inter-hand tilt.
    /// - Break-distance hand slip: snagging on walls/doorframes or yanking a heavy object too hard cleanly slips the grip (+ haptics).
    /// - Shortest-arc quaternion angular solver (zero 180-degree spin flips).
    /// - Custom 65-75ms peak-weighted throw ring-buffer with wrist-flick tangential velocity and mass scaling.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class AlyxGrabInteractable : XRGrabInteractable
    {
        [Header("Alyx Physical Weight & Two-Handed Feel")]
        [Tooltip("Auto derives tier from isHeavyTwoHanded & singleHandStrength. Set TwoHandRequired for barrels/chairs/tables.")]
        public AlyxWeightClass weightClass = AlyxWeightClass.Auto;

        [Tooltip("Legacy/Auto flag: true for heavy items (Toolbox, Radio) -> HeavyDraggable.")]
        public bool isHeavyTwoHanded = false;

        [Tooltip("1-hand responsiveness (0.45 = heavy, 0.84 = medium, 0.98 = light).")]
        [Range(0.25f, 1.0f)]
        public float singleHandStrength = 0.92f;

        [Tooltip("2-hand responsiveness when carried with both hands.")]
        [Range(0.5f, 1.0f)]
        public float twoHandStrength = 0.96f;

        [Header("Break Distance (Alyx Hand Slip — Only When Snagged or Unliftable)")]
        [Tooltip("Distance between physical hand and object grip point that causes the hand to slip off when snagged.")]
        [SerializeField] private float lightBreakDistance = 0.85f;
        [SerializeField] private float heavyOneHandBreakDistance = 0.58f;
        [SerializeField] private float twoHandBreakDistance = 0.78f;
        [SerializeField] private float breakGraceSeconds = 0.25f;
        [SerializeField] private float breakHoldDuration = 0.20f;

        public float LastReleasedTime { get; private set; } = -100f;
        public bool IsCollidingWithWorld => (Time.time - _lastWorldCollisionTime) < 0.12f;

        private float _lastWorldCollisionTime = -100f;

        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");

        private Rigidbody _rb;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private float _restLinearDamping;
        private float _restAngularDamping;

        // Player locomotion frame reference (so walking/turning carries the item 1:1 like Half-Life: Alyx!)
        private XROrigin _xrOrigin;
        private XRInteractionSimulator _pcSimulator;
        private Vector3 _prevRigPos;
        private Quaternion _prevRigRot = Quaternion.identity;
        private Vector3 _prevCamPos;
        private float _prevCamYaw;
        private bool _hasRigPrev;

        // Scale-independent grab offsets stored in object's orientation space (meters)
        private Vector3 _primaryOffsetMeters;
        private Quaternion _primaryRotOffset = Quaternion.identity;
        private Vector3 _secondaryOffsetMeters;
        private Quaternion _secondaryRotOffset = Quaternion.identity;

        // Two-handed reference state (full 3-DOF orthonormal frame -> zero 180-deg flip singularity!)
        private IXRSelectInteractor _primaryInteractor;
        private Quaternion _initialTwoHandFrame = Quaternion.identity;
        private Quaternion _initialTwoHandObjRot = Quaternion.identity;
        private float _initialTwoHandSpan;

        // Break-distance slip timers & guard
        private float _grabStartTime;
        private float _overStretchTimer;
        private bool _isSlipReleasing;

        // Custom throw velocity ring-buffer (65-75ms window)
        private const int ThrowBufferSize = 8;
        private readonly Vector3[] _velSamples = new Vector3[ThrowBufferSize];
        private readonly Vector3[] _angVelSamples = new Vector3[ThrowBufferSize];
        private readonly float[] _sampleTimes = new float[ThrowBufferSize];
        private int _sampleHead;
        private int _sampleCount;
        private Vector3 _prevSamplePos;
        private Quaternion _prevSampleRot = Quaternion.identity;
        private bool _hasPrevSample;

        public AlyxWeightClass EffectiveWeightClass
        {
            get
            {
                if (weightClass != AlyxWeightClass.Auto)
                    return weightClass;
                if (isHeavyTwoHanded)
                    return AlyxWeightClass.HeavyDraggable;
                return singleHandStrength < 0.90f ? AlyxWeightClass.Medium : AlyxWeightClass.Light;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            _rb = GetComponent<Rigidbody>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _mpb = new MaterialPropertyBlock();

            if (_rb != null)
            {
                _restLinearDamping = _rb.linearDamping;
                _restAngularDamping = _rb.angularDamping;
                _rb.maxAngularVelocity = 22f;
                _rb.interpolation = RigidbodyInterpolation.Interpolate;

                // Bottom-heavy center of mass for heavy furniture (chairs/stools/armchairs) so they stay naturally upright
                if (EffectiveWeightClass == AlyxWeightClass.TwoHandRequired)
                    _rb.centerOfMass = new Vector3(0f, 0.14f, 0f);
            }

            movementType = MovementType.VelocityTracking;
            trackPosition = false;
            trackRotation = false;
            smoothPosition = false;
            smoothRotation = false;
            useDynamicAttach = false;
            throwOnDetach = false;

            var tier = EffectiveWeightClass;
            selectMode = (tier == AlyxWeightClass.HeavyDraggable || tier == AlyxWeightClass.TwoHandRequired)
                ? InteractableSelectMode.Multiple
                : InteractableSelectMode.Single;
        }

        protected override void OnHoverEntered(HoverEnterEventArgs args)
        {
            base.OnHoverEntered(args);
            RefreshHighlight();
        }

        protected override void OnHoverExited(HoverExitEventArgs args)
        {
            base.OnHoverExited(args);
            RefreshHighlight();
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);

            CacheRigReferences();
            CaptureRigSnapshot();
            _grabStartTime = Time.time;
            _overStretchTimer = 0f;

            bool twoHands = interactorsSelecting.Count >= 2;
            var tier = EffectiveWeightClass;

            if (_rb != null)
            {
                _rb.linearDamping = 0f;
                _rb.angularDamping = 0.05f;
                // TwoHandRequired keeps full gravity ON when held with only 1 hand (unliftable like an Alyx barrel!)
                _rb.useGravity = (tier == AlyxWeightClass.TwoHandRequired && !twoHands);
                _rb.maxAngularVelocity = 22f;
            }

            Transform attach = args.interactorObject.GetAttachTransform(this);
            if (attach != null)
            {
                // Preserve the EXACT grab point on the object (no artificial center-snap that flips chairs or yanks items!)
                Vector3 offsetMeters = Quaternion.Inverse(transform.rotation) * (attach.position - transform.position);
                float maxOffset = (tier == AlyxWeightClass.TwoHandRequired) ? 1.10f : 0.35f;
                offsetMeters = Vector3.ClampMagnitude(offsetMeters, maxOffset);
                Quaternion rotOffset = Quaternion.Inverse(transform.rotation) * attach.rotation;

                if (interactorsSelecting.Count <= 1)
                {
                    _primaryInteractor = args.interactorObject;
                    _primaryOffsetMeters = offsetMeters;
                    _primaryRotOffset = rotOffset;
                    ResetThrowBuffer(attach.position, attach.rotation);
                }
                else
                {
                    _secondaryOffsetMeters = offsetMeters;
                    _secondaryRotOffset = rotOffset;
                    CaptureTwoHandReference();
                }
            }

            RefreshHighlight();
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);

            _overStretchTimer = 0f;

            if (interactorsSelecting.Count == 0)
            {
                LastReleasedTime = Time.time;
                _primaryInteractor = null;
                if (_rb != null)
                {
                    _rb.linearDamping = _restLinearDamping;
                    _rb.angularDamping = _restAngularDamping;
                    _rb.useGravity = true;
                    // Do NOT throw when the item slipped out due to snag/over-stretch — let it drop naturally!
                    if (!_isSlipReleasing)
                        ApplyCustomThrow(args.interactorObject.GetAttachTransform(this));
                }
                _hasPrevSample = false;
                _hasRigPrev = false;
            }
            else if (interactorsSelecting.Count == 1)
            {
                _grabStartTime = Time.time;
                var tier = EffectiveWeightClass;
                if (_rb != null)
                    _rb.useGravity = (tier == AlyxWeightClass.TwoHandRequired);

                // Preserve the remaining hand's exact existing anchor offset so AlyxVisualHandController never pops/twists!
                var remaining = interactorsSelecting[0];
                if (remaining != _primaryInteractor)
                {
                    _primaryOffsetMeters = _secondaryOffsetMeters;
                    _primaryRotOffset = _secondaryRotOffset;
                }
                _primaryInteractor = remaining;

                Transform attach = remaining.GetAttachTransform(this);
                if (attach != null)
                    ResetThrowBuffer(attach.position, attach.rotation);
            }

            RefreshHighlight();
        }

        private void Update()
        {
            if (!isSelected || interactorsSelecting.Count == 0)
                return;

            Transform attach = interactorsSelecting[0].GetAttachTransform(this);
            if (attach == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            Vector3 curPos = attach.position;
            Quaternion curRot = attach.rotation;

            if (_hasPrevSample)
            {
                Vector3 v = (curPos - _prevSamplePos) / dt;
                // Ignore teleport spikes (> 20 m/s) so teleporting while holding never corrupts throw buffer
                if (v.sqrMagnitude <= 400f)
                {
                    Quaternion dr = curRot * Quaternion.Inverse(_prevSampleRot);
                    if (dr.w < 0f) dr = new Quaternion(-dr.x, -dr.y, -dr.z, -dr.w);
                    dr.ToAngleAxis(out float deg, out Vector3 axis);
                    if (deg > 180f) deg -= 360f;
                    Vector3 w = (axis.sqrMagnitude > 0.0001f && Mathf.Abs(deg) > 0.01f)
                        ? axis.normalized * (deg * Mathf.Deg2Rad / dt)
                        : Vector3.zero;

                    _velSamples[_sampleHead] = v;
                    _angVelSamples[_sampleHead] = w;
                    _sampleTimes[_sampleHead] = Time.time;
                    _sampleHead = (_sampleHead + 1) % ThrowBufferSize;
                    if (_sampleCount < ThrowBufferSize) _sampleCount++;
                }
            }

            _prevSamplePos = curPos;
            _prevSampleRot = curRot;
            _hasPrevSample = true;
        }

        private void FixedUpdate()
        {
            if (!isSelected || _rb == null || interactorsSelecting.Count == 0)
                return;

            float dt = Time.fixedDeltaTime;
            if (dt <= 0.0001f)
                return;

            bool twoHands = interactorsSelecting.Count >= 2;
            var tier = EffectiveWeightClass;

            // 1. Carry object cleanly with player locomotion (sweep-safe rigid carry -> ZERO figure-8s / centrifugal drift / Update-FixedUpdate aliasing!)
            if (ApplySweepSafeLocomotionCarry())
                return;

            // 2. Compute target world pose from 1 or 2 hands
            Vector3 targetPos;
            Quaternion targetRot;
            float maxHandSeparation;

            if (!twoHands)
            {
                Transform attach = interactorsSelecting[0].GetAttachTransform(this);
                if (attach == null) return;

                targetRot = attach.rotation * Quaternion.Inverse(_primaryRotOffset);

                // For unliftable TwoHandRequired furniture dragged with 1 hand: keep mostly upright with
                // gentle tilt allowed (+/- 18 deg) so you can slide or rock/tip a chair without it instantly flipping on a 5-deg turn!
                if (tier == AlyxWeightClass.TwoHandRequired)
                {
                    Vector3 e = targetRot.eulerAngles;
                    float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x) * 0.35f, -18f, 18f);
                    float roll = Mathf.Clamp(Mathf.DeltaAngle(0f, e.z) * 0.35f, -18f, 18f);
                    targetRot = Quaternion.Euler(pitch, e.y, roll);
                }

                targetPos = attach.position - targetRot * _primaryOffsetMeters;

                // Visible gravity sag & downward droop when carrying HeavyDraggable with 1 hand
                if (tier == AlyxWeightClass.HeavyDraggable)
                {
                    targetPos += Vector3.down * 0.13f;
                    // Subtle downward pitch droop (~12 deg) so it visibly hangs heavy in 1 hand
                    Vector3 droopAxis = Vector3.Cross(Vector3.up, (attach.forward.sqrMagnitude > 0.01f ? attach.forward : Vector3.forward));
                    if (droopAxis.sqrMagnitude > 0.001f)
                        targetRot = Quaternion.AngleAxis(12f, droopAxis.normalized) * targetRot;
                }

                Vector3 objectAnchor = _rb.position + _rb.rotation * _primaryOffsetMeters;
                maxHandSeparation = Vector3.Distance(attach.position, objectAnchor);
            }
            else
            {
                Transform a1 = interactorsSelecting[0].GetAttachTransform(this);
                Transform a2 = interactorsSelecting[1].GetAttachTransform(this);
                if (a1 == null || a2 == null) return;

                // Full 3-DOF orthonormal two-hand frame (eliminates FromToRotation 180-deg flip singularity!)
                Vector3 curDir = a2.position - a1.position;
                if (TryBuildTwoHandFrame(a1, a2, out Quaternion curFrame))
                {
                    targetRot = curFrame * Quaternion.Inverse(_initialTwoHandFrame) * _initialTwoHandObjRot;
                }
                else
                {
                    Quaternion r1 = a1.rotation * Quaternion.Inverse(_primaryRotOffset);
                    Quaternion r2 = a2.rotation * Quaternion.Inverse(_secondaryRotOffset);
                    targetRot = Quaternion.Slerp(r1, r2, 0.5f);
                }

                Vector3 p1 = a1.position - targetRot * _primaryOffsetMeters;
                Vector3 p2 = a2.position - targetRot * _secondaryOffsetMeters;
                targetPos = (p1 + p2) * 0.5f;

                Vector3 objA1 = _rb.position + _rb.rotation * _primaryOffsetMeters;
                Vector3 objA2 = _rb.position + _rb.rotation * _secondaryOffsetMeters;
                float sep1 = Vector3.Distance(a1.position, objA1);
                float sep2 = Vector3.Distance(a2.position, objA2);
                float spanStretch = Mathf.Max(0f, curDir.magnitude - (_initialTwoHandSpan + 0.45f));
                maxHandSeparation = Mathf.Max(Mathf.Max(sep1, sep2), spanStretch);
            }

            // 3. Alyx Break-Distance check:
            //    - Light / Medium / HeavyDraggable NEVER drop in open air from shaking/whipping!
            //      They ONLY slip if physically snagged on world geometry (IsCollidingWithWorld).
            //    - TwoHandRequired in 1 hand ALSO slips if pulled too far away trying to lift an unliftable prop.
            bool canBreakNow = IsCollidingWithWorld || (tier == AlyxWeightClass.TwoHandRequired && !twoHands);
            float breakDist = twoHands
                ? twoHandBreakDistance
                : (tier == AlyxWeightClass.HeavyDraggable || tier == AlyxWeightClass.TwoHandRequired)
                    ? heavyOneHandBreakDistance
                    : lightBreakDistance;

            if (canBreakNow && Time.time - _grabStartTime > breakGraceSeconds)
            {
                if (maxHandSeparation > breakDist)
                {
                    _overStretchTimer += dt;
                    if (_overStretchTimer >= breakHoldDuration)
                    {
                        ForceSlipRelease();
                        return;
                    }
                }
                else
                {
                    _overStretchTimer = Mathf.Max(0f, _overStretchTimer - dt * 2f);
                }
            }
            else
            {
                _overStretchTimer = 0f;
            }

            // 4. Select mass-aware critically-damped PD parameters by weight tier
            float mass = Mathf.Max(_rb.mass, 0.25f);
            float freqHz;
            float maxAccel;
            float maxRelSpeed;
            float maxAngAccel;
            float maxRelAngSpeed;
            bool clampUpwardLift = false;

            if (tier == AlyxWeightClass.TwoHandRequired && !twoHands)
            {
                // Alyx heavy furniture in 1 hand: overcomes floor friction (0.55g) for weighty floor drag & slight rocking, CANNOT lift!
                freqHz = 5.2f;
                maxAccel = 20f;
                maxRelSpeed = 2.4f;
                maxAngAccel = 20f;
                maxRelAngSpeed = 3.5f;
                clampUpwardLift = true;
            }
            else if (tier == AlyxWeightClass.HeavyDraggable && !twoHands)
            {
                // Radio / Toolbox in 1 hand: liftable, but heavy, sluggish, and visibly sags 13 cm!
                freqHz = 5.6f;
                maxAccel = 24f / Mathf.Sqrt(Mathf.Max(mass, 1f));
                maxRelSpeed = 3.2f;
                maxAngAccel = 30f / Mathf.Sqrt(Mathf.Max(mass, 1f));
                maxRelAngSpeed = 5.2f;
            }
            else if (twoHands)
            {
                // Two-handed carry: strong, crisp, zero sag!
                freqHz = tier == AlyxWeightClass.TwoHandRequired ? 12.5f : 15.5f;
                maxAccel = tier == AlyxWeightClass.TwoHandRequired ? 75f : 115f;
                maxRelSpeed = 8.5f;
                maxAngAccel = 95f;
                maxRelAngSpeed = 14f;
            }
            else if (tier == AlyxWeightClass.Medium)
            {
                freqHz = 15.0f;
                maxAccel = 100f;
                maxRelSpeed = 10.5f;
                maxAngAccel = 120f;
                maxRelAngSpeed = 18f;
            }
            else
            {
                // Light 1-hand: ultra-crisp 1:1 with zero overshoot on rapid direction reversals
                freqHz = 22.0f;
                maxAccel = 200f;
                maxRelSpeed = 16.0f;
                maxAngAccel = 190f;
                maxRelAngSpeed = 24f;
            }

            float omega = 2f * Mathf.PI * freqHz;
            float kp = omega * omega;
            float kd = 2.0f * 1.15f * omega; // Overdamped (zeta = 1.15) -> zero overshoot/bounce on rapid direction changes

            // 5. Solve PD in world frame (locomotion carry was already applied sweep-safely above -> zero lag, zero figure-8s!)
            Vector3 posErr = targetPos - _rb.position;
            Vector3 linAccel = kp * posErr - kd * _rb.linearVelocity;

            // Clamp upward lift BEFORE ClampMagnitude so pulling up on a TwoHandRequired prop never starves horizontal drag!
            if (clampUpwardLift)
                linAccel.y = Mathf.Min(linAccel.y, 6.2f);

            linAccel = Vector3.ClampMagnitude(linAccel, maxAccel);
            _rb.linearVelocity = Vector3.ClampMagnitude(_rb.linearVelocity + linAccel * dt, maxRelSpeed);

            // 6. Shortest-arc quaternion PD angular solver
            Quaternion rotDelta = targetRot * Quaternion.Inverse(_rb.rotation);
            if (rotDelta.w < 0f)
                rotDelta = new Quaternion(-rotDelta.x, -rotDelta.y, -rotDelta.z, -rotDelta.w);

            rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
            if (angleDeg > 180f) angleDeg -= 360f;

            Vector3 rotErr = (Mathf.Abs(angleDeg) > 0.05f && axis.sqrMagnitude > 0.0001f)
                ? axis.normalized * (angleDeg * Mathf.Deg2Rad)
                : Vector3.zero;

            Vector3 angAccel = kp * rotErr - kd * _rb.angularVelocity;
            angAccel = Vector3.ClampMagnitude(angAccel, maxAngAccel);
            _rb.angularVelocity = Vector3.ClampMagnitude(_rb.angularVelocity + angAccel * dt, maxRelAngSpeed);
        }

        /// <summary>
        /// Carries the held object rigidly with player locomotion (walk/run/turn/snap-turn/teleport)
        /// using a PhysX SweepTest so it NEVER phases through walls and NEVER suffers from centrifugal figure-8s
        /// or Update/FixedUpdate velocity aliasing!
        /// </summary>
        private bool ApplySweepSafeLocomotionCarry()
        {
            if (_xrOrigin == null)
            {
                CacheRigReferences();
                if (_xrOrigin == null) return false;
            }

            Transform rig = _xrOrigin.transform;
            Vector3 curRigPos = rig.position;
            Quaternion curRigRot = rig.rotation;

            bool pcSimActive = _pcSimulator != null && _pcSimulator.enabled && _xrOrigin.Camera != null;
            Vector3 curCamPos = pcSimActive ? _xrOrigin.Camera.transform.position : Vector3.zero;
            float curCamLocalYaw = pcSimActive
                ? (Quaternion.Inverse(curRigRot) * _xrOrigin.Camera.transform.rotation).eulerAngles.y
                : 0f;

            if (!_hasRigPrev)
            {
                _prevRigPos = curRigPos;
                _prevRigRot = curRigRot;
                _prevCamPos = curCamPos;
                _prevCamYaw = curCamLocalYaw;
                _hasRigPrev = true;
                return false;
            }

            Vector3 rigDeltaPos = curRigPos - _prevRigPos;
            Quaternion rigDeltaRot = curRigRot * Quaternion.Inverse(_prevRigRot);

            // Compute total rigid locomotion transform for this tick (XROrigin + PC Simulator mouse yaw/XZ)
            Vector3 carriedPos = curRigPos + rigDeltaRot * (_rb.position - _prevRigPos);
            Quaternion totalDeltaRot = rigDeltaRot;

            if (pcSimActive)
            {
                float yawDelta = Mathf.DeltaAngle(_prevCamYaw, curCamLocalYaw);
                if (Mathf.Abs(yawDelta) > 0.001f)
                {
                    Quaternion yawRot = Quaternion.AngleAxis(yawDelta, Vector3.up);
                    Vector3 pivot = new Vector3(curCamPos.x, carriedPos.y, curCamPos.z);
                    carriedPos = pivot + yawRot * (carriedPos - pivot);
                    totalDeltaRot = yawRot * totalDeltaRot;
                }

                Vector3 rigCarriedCamPos = curRigPos + rigDeltaRot * (_prevCamPos - _prevRigPos);
                Vector3 camOnlyDeltaXZ = curCamPos - rigCarriedCamPos;
                camOnlyDeltaXZ.y = 0f;
                if (camOnlyDeltaXZ.sqrMagnitude > 0.000001f && camOnlyDeltaXZ.sqrMagnitude < 2.25f)
                    carriedPos += camOnlyDeltaXZ;
            }

            _prevRigPos = curRigPos;
            _prevRigRot = curRigRot;
            _prevCamPos = curCamPos;
            _prevCamYaw = curCamLocalYaw;

            // Do not carry an unliftable 1-handed TwoHandRequired chair/barrel through space when the player walks/turns!
            if (EffectiveWeightClass == AlyxWeightClass.TwoHandRequired && interactorsSelecting.Count < 2)
                return false;

            Vector3 moveDelta = carriedPos - _rb.position;
            float moveDist = moveDelta.magnitude;

            // Teleport or snap-turn: move immediately with player
            if (rigDeltaPos.sqrMagnitude > 2.25f || Quaternion.Angle(Quaternion.identity, totalDeltaRot) > 15f)
            {
                _rb.MovePosition(carriedPos);
                _rb.MoveRotation(totalDeltaRot * _rb.rotation);
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                return true;
            }

            if (moveDist > 0.0001f)
            {
                Vector3 dir = moveDelta / moveDist;
                if (_rb.SweepTest(dir, out RaycastHit hit, moveDist + 0.01f, QueryTriggerInteraction.Ignore))
                {
                    // Blocked by wall/table: stop right before the surface so PhysX handles collision cleanly
                    float safeDist = Mathf.Max(0f, hit.distance - 0.01f);
                    if (safeDist > 0.0001f)
                        _rb.position += dir * safeDist;
                    _lastWorldCollisionTime = Time.time;
                }
                else
                {
                    _rb.position = carriedPos;
                }
            }

            if (Quaternion.Angle(Quaternion.identity, totalDeltaRot) > 0.005f)
            {
                _rb.rotation = totalDeltaRot * _rb.rotation;
                _rb.linearVelocity = totalDeltaRot * _rb.linearVelocity;
                _rb.angularVelocity = totalDeltaRot * _rb.angularVelocity;
            }

            return false;
        }

        private void ForceSlipRelease()
        {
            _overStretchTimer = 0f;
            // Release all interactors safely (copy list first because SelectExit mutates interactorsSelecting)
            int count = interactorsSelecting.Count;
            if (count == 0) return;

            var toRelease = new IXRSelectInteractor[count];
            for (int i = 0; i < count; i++)
                toRelease[i] = interactorsSelecting[i];

            _isSlipReleasing = true;
            try
            {
                for (int i = 0; i < toRelease.Length; i++)
                {
                    var interactor = toRelease[i];
                    if (interactor == null) continue;

                    // Subtle haptic pulse on VR controllers so the player physically feels the grip slip!
                    if (interactor is XRBaseInputInteractor inputInteractor)
                        inputInteractor.SendHapticImpulse(0.45f, 0.09f);

                    if (interactor is XRBaseInteractor baseInteractor && baseInteractor.isPerformingManualInteraction)
                        baseInteractor.EndManualInteraction();
                    else if (interactionManager != null)
                        interactionManager.SelectExit(interactor, this);
                }
            }
            finally
            {
                _isSlipReleasing = false;
            }
        }

        private void CacheRigReferences()
        {
            if (_xrOrigin == null)
                _xrOrigin = FindAnyObjectByType<XROrigin>();
            if (_pcSimulator == null)
                _pcSimulator = FindAnyObjectByType<XRInteractionSimulator>();
        }

        private void CaptureRigSnapshot()
        {
            if (_xrOrigin == null) return;
            _prevRigPos = _xrOrigin.transform.position;
            _prevRigRot = _xrOrigin.transform.rotation;
            if (_xrOrigin.Camera != null)
            {
                _prevCamPos = _xrOrigin.Camera.transform.position;
                _prevCamYaw = (Quaternion.Inverse(_prevRigRot) * _xrOrigin.Camera.transform.rotation).eulerAngles.y;
            }
            _hasRigPrev = true;
        }

        private void CaptureTwoHandReference()
        {
            if (interactorsSelecting.Count < 2) return;
            Transform a1 = interactorsSelecting[0].GetAttachTransform(this);
            Transform a2 = interactorsSelecting[1].GetAttachTransform(this);
            if (a1 == null || a2 == null) return;
            _initialTwoHandSpan = Vector3.Distance(a1.position, a2.position);
            TryBuildTwoHandFrame(a1, a2, out _initialTwoHandFrame);
            _initialTwoHandObjRot = transform.rotation;
        }

        private static bool TryBuildTwoHandFrame(Transform a1, Transform a2, out Quaternion frame)
        {
            Vector3 right = a2.position - a1.position;
            if (right.sqrMagnitude <= 0.0004f)
            {
                frame = Quaternion.identity;
                return false;
            }

            right.Normalize();
            Vector3 avgUp = (a1.up + a2.up) * 0.5f;
            if (avgUp.sqrMagnitude < 0.01f)
                avgUp = Vector3.up;

            // Project avgUp orthogonal to right, then build right-handed orthonormal frame (forward = up x right)
            Vector3 up = (avgUp - Vector3.Dot(avgUp, right) * right);
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.Cross(right, Vector3.forward);
            up.Normalize();

            Vector3 forward = Vector3.Cross(up, right).normalized;
            frame = Quaternion.LookRotation(forward, up);
            return true;
        }

        private void ResetThrowBuffer(Vector3 pos, Quaternion rot)
        {
            _sampleHead = 0;
            _sampleCount = 0;
            _prevSamplePos = pos;
            _prevSampleRot = rot;
            _hasPrevSample = true;
        }

        private void ApplyCustomThrow(Transform releaseAttach)
        {
            if (_rb == null || _sampleCount == 0)
                return;

            float now = Time.time;
            Vector3 weightedVel = Vector3.zero;
            Vector3 weightedAng = Vector3.zero;
            Vector3 peakVel = Vector3.zero;
            float totalWeight = 0f;

            for (int i = 0; i < _sampleCount; i++)
            {
                float age = now - _sampleTimes[i];
                if (age > 0.075f) continue;

                float w = Mathf.Clamp01(1f - age / 0.08f);
                weightedVel += _velSamples[i] * w;
                weightedAng += _angVelSamples[i] * w;
                totalWeight += w;

                if (_velSamples[i].sqrMagnitude > peakVel.sqrMagnitude)
                    peakVel = _velSamples[i];
            }

            if (totalWeight <= 0.001f)
                return;

            Vector3 avgVel = weightedVel / totalWeight;
            Vector3 avgAng = weightedAng / totalWeight;
            Vector3 throwVel = Vector3.Lerp(avgVel, peakVel, 0.35f);

            if (releaseAttach != null)
                throwVel += Vector3.Cross(avgAng, _rb.worldCenterOfMass - releaseAttach.position);

            float massScale = Mathf.Clamp(1.12f / Mathf.Sqrt(Mathf.Max(_rb.mass, 0.45f)), 0.42f, 1.18f);
            _rb.linearVelocity = Vector3.ClampMagnitude(throwVel * massScale, 12f);
            _rb.angularVelocity = Vector3.ClampMagnitude(avgAng * 0.55f, 10f);
        }

        public bool TryGetAttachAnchorWorldPose(IXRSelectInteractor interactor, out Vector3 worldPos, out Quaternion worldRot)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            if (!isSelected || interactor == null)
                return false;

            int idx = interactorsSelecting.IndexOf(interactor);
            if (idx < 0)
                return false;

            Vector3 offsetMeters = idx == 0 ? _primaryOffsetMeters : _secondaryOffsetMeters;
            Quaternion rotOffset = idx == 0 ? _primaryRotOffset : _secondaryRotOffset;
            worldPos = transform.position + transform.rotation * offsetMeters;
            worldRot = transform.rotation * rotOffset;
            return true;
        }

        private void OnCollisionEnter(Collision collision) => RecordWorldCollision(collision);
        private void OnCollisionStay(Collision collision) => RecordWorldCollision(collision);

        private void RecordWorldCollision(Collision collision)
        {
            if (collision == null || collision.collider == null) return;
            // Ignore collisions with the player's own XR rig / CharacterController
            if (_xrOrigin != null && collision.collider.transform.IsChildOf(_xrOrigin.transform))
                return;
            _lastWorldCollisionTime = Time.time;
        }

        private void RefreshHighlight()
        {
            bool show = isHovered && !isSelected;
            SetHighlight(show ? 1f : 0f);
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
