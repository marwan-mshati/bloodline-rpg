using UnityEngine;

namespace C__Classes.Npcs
{
    /// <summary>
    /// Detects if this NPC can see the player using FOV cone + raycast.
    /// Attach to any NPC that should be able to spot stealing attempts.
    /// </summary>
    public class NPCVisionDetection : MonoBehaviour
    {
        [Header("Vision Settings")]
        [SerializeField] private float detectionRange = 5f;
        [SerializeField][Range(0f, 180f)] private float fieldOfView = 150f;
        [SerializeField] private float eyeHeight = 1f;

        [Header("Detection Layers")]
        [SerializeField] private LayerMask playerLayer;
        [SerializeField] private LayerMask obstacleLayers;

        [Header("Debug Visualization")]
        [SerializeField] private bool showDebugGizmos = true;
        [SerializeField] private Color gizmoColor = new Color(1f, 0f, 0f, 0.3f);

        private Transform cachedTransform;

        private void Awake()
        {
            cachedTransform = transform;
        }

        /// <summary>
        /// Checks if this NPC can see the specified player.
        /// Uses: Distance check -> Angle check -> Line of sight check
        /// </summary>
        public bool CanSeePlayer(Transform player)
        {
            if (player == null) return false;
            return CanSeeTaggedPoint(player.position + Vector3.up * 1f, "Player");
        }

        public bool CanSeePoint(Vector3 worldPoint)
        {
            return HasVisionConeToPoint(worldPoint) && !HasObstacleBetween(worldPoint);
        }

        private bool CanSeeTaggedPoint(Vector3 worldPoint, string requiredTag)
        {
            if (!HasVisionConeToPoint(worldPoint))
                return false;

            Vector3 eyePosition = cachedTransform.position + Vector3.up * eyeHeight;
            Vector3 targetPosition = worldPoint;
            Vector3 directionToTarget = (targetPosition - eyePosition).normalized;
            float distanceToTarget = Vector3.Distance(eyePosition, targetPosition);

            if (Physics.Raycast(eyePosition, directionToTarget, out RaycastHit hit, distanceToTarget, obstacleLayers | playerLayer))
                return !string.IsNullOrEmpty(requiredTag) && hit.collider.CompareTag(requiredTag);

            return false;
        }

        private bool HasVisionConeToPoint(Vector3 worldPoint)
        {
            Vector3 eyePosition = cachedTransform.position + Vector3.up * eyeHeight;
            Vector3 targetPosition = worldPoint;
            float distanceToTarget = Vector3.Distance(eyePosition, targetPosition);
            if (distanceToTarget > detectionRange)
                return false;

            Vector3 directionToTarget = (targetPosition - eyePosition).normalized;
            float dotProduct = Vector3.Dot(cachedTransform.forward, directionToTarget);

            float halfFOV = fieldOfView * 0.5f;
            float minDot = Mathf.Cos(halfFOV * Mathf.Deg2Rad);

            if (dotProduct < minDot)
                return false;

            return true;
        }

        private bool HasObstacleBetween(Vector3 worldPoint)
        {
            Vector3 eyePosition = cachedTransform.position + Vector3.up * eyeHeight;
            Vector3 directionToTarget = (worldPoint - eyePosition).normalized;
            float distanceToTarget = Vector3.Distance(eyePosition, worldPoint);
            return Physics.Raycast(eyePosition, directionToTarget, distanceToTarget, obstacleLayers);
        }

        /// <summary>
        /// Simplified check using GameObject instead of Transform
        /// </summary>
        public bool CanSeePlayer(GameObject player)
        {
            return player != null && CanSeePlayer(player.transform);
        }

        #region Gizmos - Vision Cone Visualization

        private void OnDrawGizmos()
        {
            if (!showDebugGizmos) return;

            Vector3 eyePos = transform.position + Vector3.up * eyeHeight;

            // Draw detection range sphere
            Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.1f);
            Gizmos.DrawWireSphere(eyePos, detectionRange);

            // Draw FOV cone
            DrawVisionCone(eyePos);
        }

        private void DrawVisionCone(Vector3 eyePos)
        {
            Gizmos.color = gizmoColor;

            float halfFOV = fieldOfView * 0.5f;
            int segments = 20;

            // Draw cone edges
            for (int i = 0; i <= segments; i++)
            {
                float angle = -halfFOV + (fieldOfView * i / segments);
                Vector3 direction = Quaternion.Euler(0, angle, 0) * transform.forward;
                Vector3 endPoint = eyePos + direction * detectionRange;

                Gizmos.DrawLine(eyePos, endPoint);

                // Connect the arc
                if (i > 0)
                {
                    float prevAngle = -halfFOV + (fieldOfView * (i - 1) / segments);
                    Vector3 prevDirection = Quaternion.Euler(0, prevAngle, 0) * transform.forward;
                    Vector3 prevEndPoint = eyePos + prevDirection * detectionRange;

                    Gizmos.DrawLine(prevEndPoint, endPoint);
                }
            }

            // Draw forward direction line
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(eyePos, eyePos + transform.forward * detectionRange);
        }

        #endregion
    }
}
