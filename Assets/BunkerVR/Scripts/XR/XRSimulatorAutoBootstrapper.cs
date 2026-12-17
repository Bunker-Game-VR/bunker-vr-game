#if UNITY_EDITOR || UNITY_STANDALONE_WIN
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace BunkerVR.XR
{
    /// <summary>
    /// Automatically switches between a real VR headset (e.g. Meta Quest 3 via Meta Quest Link / OpenXR)
    /// and the desktop XR Interaction Simulator at startup:
    /// - If a real XR headset is active -> leaves OpenXR in control and ensures no simulator interferes.
    /// - If no XR headset is detected -> instantiates the XR Interaction Simulator for keyboard/mouse testing.
    /// </summary>
    public static class XRSimulatorAutoBootstrapper
    {
        private const string ConfigResourcePath = "XRSimulatorConfig";
        private const string DefaultSimulatorPrefabPath =
            "Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/XR Interaction Simulator.prefab";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (IsRealXRHeadsetActive(out var activeDeviceInfo))
            {
                DisableAnyExistingSimulators();
                Debug.Log($"[BunkerVR] Wykryto aktywny headset VR ({activeDeviceInfo}). Symulator XR został pominięty.");
                return;
            }

            if (Object.FindAnyObjectByType<XRInteractionSimulator>() != null)
            {
                Debug.Log("[BunkerVR] Brak headsetu VR — używam istniejącego XR Interaction Simulator ze sceny.");
                return;
            }

            var config = Resources.Load<XRSimulatorConfig>(ConfigResourcePath);
#if !UNITY_EDITOR
            if (config == null || !config.enableInStandaloneBuild)
                return;
#endif
            GameObject prefab = config != null ? config.simulatorPrefab : null;

#if UNITY_EDITOR
            if (prefab == null)
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultSimulatorPrefabPath);
#endif

            if (prefab == null)
            {
                Debug.LogWarning("[BunkerVR] Brak headsetu VR, ale nie znaleziono prefabu XR Interaction Simulator (sprawdź Assets/BunkerVR/Data/Resources/XRSimulatorConfig.asset).");
                return;
            }

            var instance = Object.Instantiate(prefab);
            instance.name = prefab.name;
            if (instance.GetComponent<XRSimulatorPitchHandFollower>() == null)
                instance.AddComponent<XRSimulatorPitchHandFollower>();
            Object.DontDestroyOnLoad(instance);
            Debug.Log("[BunkerVR] Brak podłączonego headsetu VR — uruchomiono XR Interaction Simulator do testów na PC.");
        }

        private static bool IsRealXRHeadsetActive(out string deviceInfo)
        {
            var generalSettings = XRGeneralSettings.Instance;
            if (generalSettings != null && generalSettings.Manager != null && generalSettings.Manager.activeLoader != null)
            {
                var displays = new List<XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(displays);
                for (int i = 0; i < displays.Count; i++)
                {
                    if (displays[i].running)
                    {
                        deviceInfo = $"{generalSettings.Manager.activeLoader.name} / {displays[i].subsystemDescriptor.id}";
                        return true;
                    }
                }
            }

            if (XRSettings.isDeviceActive && !string.IsNullOrEmpty(XRSettings.loadedDeviceName))
            {
                deviceInfo = XRSettings.loadedDeviceName;
                return true;
            }

            foreach (var device in InputSystem.devices)
            {
                if (device is XRHMD && !(device is XRSimulatedHMD))
                {
                    deviceInfo = device.displayName ?? device.name;
                    return true;
                }
            }

            deviceInfo = string.Empty;
            return false;
        }

        private static void DisableAnyExistingSimulators()
        {
            var simulators = Object.FindObjectsByType<XRInteractionSimulator>(FindObjectsInactive.Include);
            for (int i = 0; i < simulators.Length; i++)
            {
                if (simulators[i] != null)
                    Object.Destroy(simulators[i].gameObject);
            }
        }
    }
}
#endif
