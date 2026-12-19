#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BunkerVR.XR
{
    /// <summary>
    /// Editor-only Dev Bug Report & Telemetry Recorder (press F9 at any moment in Play Mode!).
    /// Continuously records a lightweight 6-second rolling ring-buffer (30 Hz, zero GC) of:
    /// - XROrigin & Camera pose
    /// - Left/Right controller & visual hand poses, selection/manual state
    /// - Held AlyxGrabInteractable physics state (pos, rot, vel, angVel, weightClass, colliding, useGravity)
    /// - Key PC simulator inputs (LPM, F, LeftCtrl, WASD)
    /// Pressing F9 dumps JSON trace + Game View screenshot into .agent-work/bug-reports/ (git-ignored)
    /// so the AI assistant can inspect exact frame-by-frame physics data and fix bugs precisely!
    /// </summary>
    public class BunkerBugReporter : MonoBehaviour
    {
        private const int MaxFrames = 180; // 6 seconds at 30 Hz
        private const float SampleInterval = 1f / 30f;

        [Serializable]
        private struct FrameSample
        {
            public float t;
            public Vector3 rigPos;
            public float rigYaw;
            public Vector3 camPos;
            public Vector3 camEuler;
            public Vector3 rCtrlPos;
            public Vector3 rVisPos;
            public Vector3 lCtrlPos;
            public Vector3 lVisPos;
            public string rHeld;
            public string lHeld;
            public bool rManual;
            public bool lManual;
            public bool lpm;
            public bool keyF;
            public Vector3 heldPos;
            public Vector3 heldEuler;
            public Vector3 heldVel;
            public Vector3 heldAngVel;
            public bool heldColliding;
            public bool heldGravity;
            public int heldHands;
        }

        [Serializable]
        private class BugReportPayload
        {
            public string timestampUtc;
            public string sceneName;
            public string activeHeldItem;
            public string activeWeightClass;
            public float activeHeldMass;
            public int frameCount;
            public FrameSample[] frames;
            public string[] recentLogs;
        }

        private readonly FrameSample[] _ring = new FrameSample[MaxFrames];
        private readonly Queue<string> _recentLogs = new Queue<string>(32);
        private int _head;
        private int _count;
        private float _nextSampleTime;

        private XROrigin _xrOrigin;
        private Transform _leftCtrl;
        private Transform _rightCtrl;
        private Transform _leftVis;
        private Transform _rightVis;
        private NearFarInteractor _leftInteractor;
        private NearFarInteractor _rightInteractor;
        private NearFarInteractor _leftHandInteractor;
        private NearFarInteractor _rightHandInteractor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindAnyObjectByType<BunkerBugReporter>() != null)
                return;
            var go = new GameObject("_BunkerBugReporter_DevOnly");
            DontDestroyOnLoad(go);
            go.AddComponent<BunkerBugReporter>();
        }

        private void OnEnable()
        {
            Application.logMessageReceived += OnLogReceived;
        }

        private void OnDisable()
        {
            Application.logMessageReceived -= OnLogReceived;
        }

        private void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            if (_recentLogs.Count >= 24)
                _recentLogs.Dequeue();
            _recentLogs.Enqueue($"[{type}] {condition}");
        }

        private void LateUpdate()
        {
            EnsureReferences();

            if (Time.unscaledTime >= _nextSampleTime)
            {
                _nextSampleTime = Time.unscaledTime + SampleInterval;
                RecordSample();
            }

            var kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
                DumpBugReport();
        }

        private void RecordSample()
        {
            var s = new FrameSample { t = Time.time };

            if (_xrOrigin != null)
            {
                s.rigPos = _xrOrigin.transform.position;
                s.rigYaw = _xrOrigin.transform.eulerAngles.y;
                if (_xrOrigin.Camera != null)
                {
                    s.camPos = _xrOrigin.Camera.transform.position;
                    s.camEuler = _xrOrigin.Camera.transform.eulerAngles;
                }
            }

            if (_rightCtrl != null) s.rCtrlPos = _rightCtrl.position;
            if (_rightVis != null) s.rVisPos = _rightVis.position;
            if (_leftCtrl != null) s.lCtrlPos = _leftCtrl.position;
            if (_leftVis != null) s.lVisPos = _leftVis.position;

            var rInt = (_rightHandInteractor != null && _rightHandInteractor.isActiveAndEnabled) ? _rightHandInteractor : _rightInteractor;
            var lInt = (_leftHandInteractor != null && _leftHandInteractor.isActiveAndEnabled) ? _leftHandInteractor : _leftInteractor;

            AlyxGrabInteractable activeItem = null;
            if (rInt != null)
            {
                s.rManual = rInt.isPerformingManualInteraction;
                if (rInt.hasSelection && rInt.firstInteractableSelected != null)
                {
                    s.rHeld = rInt.firstInteractableSelected.transform.name;
                    activeItem = rInt.firstInteractableSelected as AlyxGrabInteractable;
                }
            }
            if (lInt != null)
            {
                s.lManual = lInt.isPerformingManualInteraction;
                if (lInt.hasSelection && lInt.firstInteractableSelected != null)
                {
                    s.lHeld = lInt.firstInteractableSelected.transform.name;
                    if (activeItem == null)
                        activeItem = lInt.firstInteractableSelected as AlyxGrabInteractable;
                }
            }

            var mouse = Mouse.current;
            var kb = Keyboard.current;
            s.lpm = mouse != null && mouse.leftButton.isPressed;
            s.keyF = kb != null && kb.fKey.isPressed;

            if (activeItem != null)
            {
                var rb = activeItem.GetComponent<Rigidbody>();
                s.heldPos = activeItem.transform.position;
                s.heldEuler = activeItem.transform.eulerAngles;
                if (rb != null)
                {
                    s.heldVel = rb.linearVelocity;
                    s.heldAngVel = rb.angularVelocity;
                    s.heldGravity = rb.useGravity;
                }
                s.heldColliding = activeItem.IsCollidingWithWorld;
                s.heldHands = activeItem.interactorsSelecting.Count;
            }

            _ring[_head] = s;
            _head = (_head + 1) % MaxFrames;
            if (_count < MaxFrames) _count++;
        }

        private void DumpBugReport()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(projectRoot, ".agent-work", "bug-reports");
            Directory.CreateDirectory(dir);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string jsonPath = Path.Combine(dir, $"bug_{stamp}.json");
            string pngPath = Path.Combine(dir, $"bug_{stamp}.png");

            var ordered = new FrameSample[_count];
            int start = (_head - _count + MaxFrames) % MaxFrames;
            for (int i = 0; i < _count; i++)
                ordered[i] = _ring[(start + i) % MaxFrames];

            var rInt = (_rightHandInteractor != null && _rightHandInteractor.isActiveAndEnabled) ? _rightHandInteractor : _rightInteractor;
            var lInt = (_leftHandInteractor != null && _leftHandInteractor.isActiveAndEnabled) ? _leftHandInteractor : _leftInteractor;

            AlyxGrabInteractable activeItem = null;
            if (rInt != null && rInt.hasSelection)
                activeItem = rInt.firstInteractableSelected as AlyxGrabInteractable;
            if (activeItem == null && lInt != null && lInt.hasSelection)
                activeItem = lInt.firstInteractableSelected as AlyxGrabInteractable;

            var payload = new BugReportPayload
            {
                timestampUtc = DateTime.UtcNow.ToString("o"),
                sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                activeHeldItem = activeItem != null ? activeItem.name : "none",
                activeWeightClass = activeItem != null ? activeItem.EffectiveWeightClass.ToString() : "none",
                activeHeldMass = activeItem != null && activeItem.GetComponent<Rigidbody>() != null ? activeItem.GetComponent<Rigidbody>().mass : 0f,
                frameCount = _count,
                frames = ordered,
                recentLogs = _recentLogs.ToArray()
            };

            File.WriteAllText(jsonPath, JsonUtility.ToJson(payload, true));
            ScreenCapture.CaptureScreenshot(pngPath);

            Debug.Log($"[BunkerBugReporter] Zapisano zrzut buga (6s telemetrii + screenshot): .agent-work/bug-reports/bug_{stamp}.json");
        }

        private void EnsureReferences()
        {
            if (_xrOrigin != null) return;
            _xrOrigin = FindAnyObjectByType<XROrigin>();
            if (_xrOrigin == null) return;

            Transform offset = _xrOrigin.CameraFloorOffsetObject != null
                ? _xrOrigin.CameraFloorOffsetObject.transform
                : _xrOrigin.transform;

            _leftCtrl = offset.Find("Left Controller");
            _rightCtrl = offset.Find("Right Controller");
            if (_leftCtrl != null)
            {
                _leftInteractor = _leftCtrl.GetComponentInChildren<NearFarInteractor>(true);
                var v = _leftCtrl.GetComponentInChildren<AlyxVisualHandController>(true);
                _leftVis = v != null ? v.transform : null;
            }
            if (_rightCtrl != null)
            {
                _rightInteractor = _rightCtrl.GetComponentInChildren<NearFarInteractor>(true);
                var v = _rightCtrl.GetComponentInChildren<AlyxVisualHandController>(true);
                _rightVis = v != null ? v.transform : null;
            }
            var leftHand = offset.Find("Left Hand");
            var rightHand = offset.Find("Right Hand");
            if (leftHand != null)
                _leftHandInteractor = leftHand.GetComponentInChildren<NearFarInteractor>(true);
            if (rightHand != null)
                _rightHandInteractor = rightHand.GetComponentInChildren<NearFarInteractor>(true);
        }
    }
}
#endif
