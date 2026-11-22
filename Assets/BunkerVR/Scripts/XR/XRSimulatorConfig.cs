using UnityEngine;

namespace BunkerVR.XR
{
    /// <summary>
    /// Holds the reference to the XR Interaction Simulator prefab used as a desktop fallback
    /// when no physical VR headset is detected at startup.
    /// Place an instance at Assets/BunkerVR/Data/Resources/XRSimulatorConfig.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "XRSimulatorConfig", menuName = "BunkerVR/XR/Simulator Config")]
    public class XRSimulatorConfig : ScriptableObject
    {
        [Tooltip("Prefab instantiated automatically when no real XR headset is active.")]
        public GameObject simulatorPrefab;

        [Tooltip("If true, also spawns the desktop simulator in Windows standalone builds when no VR headset is connected.")]
        public bool enableInStandaloneBuild = true;
    }
}
