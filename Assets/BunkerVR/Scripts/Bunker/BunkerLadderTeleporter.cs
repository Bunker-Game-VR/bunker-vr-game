using BunkerVR.Player;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace BunkerVR.Bunker
{
    /// <summary>
    /// Stand inside this zone for holdDuration (default 3s) to teleport between the House and
    /// Underground Bunker (both VR and PC Simulator compatible), with anti-ping-pong protection.
    /// </summary>
    public class BunkerLadderTeleporter : MonoBehaviour
    {
        [Header("Teleport Settings")]
        [Tooltip("World-space destination Transform where the player's feet should land.")]
        public Transform destinationPoint;
        [Tooltip("Seconds the player must stand inside the zone before teleporting.")]
        public float holdDuration = 3.0f;
        [Tooltip("Size of the activation zone centered on this Transform.")]
        public Vector3 zoneSize = new Vector3(1.85f, 2.20f, 1.85f);

        private static float _globalCooldownUntil;

        private XROrigin _xrOrigin;
        private VRPlayerBodyCollision _bodyCollision;
        private float _timer;
        private bool _waitingForExit;

        private void Update()
        {
            if (destinationPoint == null)
                return;

            if (_xrOrigin == null || _xrOrigin.Camera == null)
            {
                _xrOrigin = FindAnyObjectByType<XROrigin>();
                if (_xrOrigin == null || _xrOrigin.Camera == null)
                    return;
                _bodyCollision = _xrOrigin.GetComponent<VRPlayerBodyCollision>();
            }

            Vector3 headPos = _xrOrigin.Camera.transform.position;
            Vector3 feetPos = new Vector3(headPos.x, _xrOrigin.transform.position.y + 0.5f, headPos.z);
            bool inside = IsPointInsideZone(feetPos) || IsPointInsideZone(headPos);

            if (!inside)
            {
                _timer = 0f;
                _waitingForExit = false;
                return;
            }

            if (_waitingForExit || Time.time < _globalCooldownUntil)
            {
                _timer = 0f;
                return;
            }

            _timer += Time.deltaTime;
            if (_timer >= holdDuration)
            {
                TeleportPlayer();
                _timer = 0f;
                _waitingForExit = true;
                _globalCooldownUntil = Time.time + 1.5f;
            }
        }

        private bool IsPointInsideZone(Vector3 worldPos)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            Vector3 half = zoneSize * 0.5f;
            return Mathf.Abs(local.x) <= half.x
                && Mathf.Abs(local.y) <= half.y
                && Mathf.Abs(local.z) <= half.z;
        }

        private void TeleportPlayer()
        {
            var cc = _xrOrigin.GetComponent<CharacterController>();
            bool ccWasEnabled = cc != null && cc.enabled;
            if (ccWasEnabled)
                cc.enabled = false;

            Vector3 camWorld = _xrOrigin.Camera.transform.position;
            Vector3 deltaXZ = new Vector3(
                destinationPoint.position.x - camWorld.x,
                0f,
                destinationPoint.position.z - camWorld.z);

            Vector3 newOriginPos = _xrOrigin.transform.position + deltaXZ;
            newOriginPos.y = destinationPoint.position.y;
            _xrOrigin.transform.position = newOriginPos;

            if (ccWasEnabled)
                cc.enabled = true;

            if (_bodyCollision != null)
                _bodyCollision.NotifyTeleported();

            Debug.Log($"[BunkerVR] Teleportacja drabiną do: {destinationPoint.name} ({destinationPoint.position})");
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, zoneSize);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(Vector3.zero, zoneSize);
        }
    }
}
