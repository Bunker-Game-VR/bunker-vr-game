#if UNITY_EDITOR && UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BunkerVR.XR.Editor
{
    /// <summary>
    /// On Windows machines where Meta Quest Link (Oculus OpenXR runtime) is installed,
    /// automatically prefers the Oculus Play Mode OpenXR runtime over System Default / SteamVR
    /// so pressing Play in Unity uses Meta Quest Link instead of launching SteamVR.
    /// On PCs without Meta Quest Link installed, this is a silent no-op.
    /// </summary>
    [InitializeOnLoad]
    public static class OpenXRMetaRuntimeAutoSelector
    {
        private const string SessionCheckedKey = "BunkerVR.OpenXRMetaRuntimeAutoSelector.Checked";

        static OpenXRMetaRuntimeAutoSelector()
        {
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool(SessionCheckedKey, false))
                    return;

                SessionState.SetBool(SessionCheckedKey, true);
                TrySelectOculusRuntime();
            };
        }

        private static void TrySelectOculusRuntime()
        {
            try
            {
                var selectorType = Type.GetType("UnityEditor.XR.OpenXR.OpenXRRuntimeSelector, Unity.XR.OpenXR.Editor");
                if (selectorType == null)
                    return;

                var refreshMethod = selectorType.GetMethod("RefreshRuntimeDetectorList", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                refreshMethod?.Invoke(null, null);

                var detectorsProp = selectorType.GetProperty("RuntimeDetectors", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var detectors = detectorsProp?.GetValue(null) as IList;
                if (detectors == null || detectors.Count == 0)
                    return;

                string oculusPath = null;
                foreach (var detector in detectors)
                {
                    if (detector == null) continue;
                    var type = detector.GetType();
                    if (type.Name == "OculusDetector")
                    {
                        var detected = (bool)(type.GetProperty("detected")?.GetValue(detector) ?? false);
                        var jsonPath = type.GetProperty("jsonPath")?.GetValue(detector) as string;
                        if (detected && !string.IsNullOrEmpty(jsonPath))
                            oculusPath = jsonPath;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(oculusPath))
                    return;

                var getActiveMethod = selectorType.GetMethod("GetActiveRuntimeIndex", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                int activeIndex = getActiveMethod != null ? (int)getActiveMethod.Invoke(null, new object[] { detectors }) : 0;

                string activeDetectorTypeName = (activeIndex >= 0 && activeIndex < detectors.Count && detectors[activeIndex] != null)
                    ? detectors[activeIndex].GetType().Name
                    : string.Empty;

                if (activeDetectorTypeName != "SystemDefault" && activeDetectorTypeName != "SteamVRDetector")
                    return;

                var setMethod = selectorType.GetMethod("SetSelectedRuntime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (setMethod != null)
                {
                    setMethod.Invoke(null, new object[] { oculusPath });
                    Debug.Log($"[BunkerVR] Automatycznie ustawiono Play Mode OpenXR Runtime na Meta Quest Link (Oculus): {oculusPath}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BunkerVR] Nie udało się sprawdzić/ustawić OpenXR Play Mode Runtime: {ex.Message}");
            }
        }
    }
}
#endif
