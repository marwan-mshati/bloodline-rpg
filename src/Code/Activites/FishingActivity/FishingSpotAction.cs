using System.Collections.Generic;
using UnityEngine;

namespace C__Classes.Activites
{
    /// <summary>
    /// A standing position where a fisher worker can be assigned to fish.
    /// Placed in the scene under Fishing Activity > Area 1.
    /// </summary>
    public class FishingSpotAction : ActivityActionBase
    {
        private static readonly List<FishingSpotAction> registered = new List<FishingSpotAction>();
        public static IReadOnlyList<FishingSpotAction> All => registered;

        [Header("Fisher Placement")]
        [Tooltip("Where the fisher stands while fishing.")]
        [SerializeField] private Transform workerStandPoint;

        [Tooltip("Point the fisher faces while fishing (the water).")]
        [SerializeField] private Transform waterFacingTarget;

        [Tooltip("Display name shown in the worker assignment UI.")]
        public string displayName = "Fishing Spot";

        public Transform WorkerStandPoint => workerStandPoint != null ? workerStandPoint : transform;
        public Transform WaterFacingTarget => waterFacingTarget;

        private void Awake()
        {
            isAvailable = true;
            isPlayerOwned = true;
            if (!registered.Contains(this))
                registered.Add(this);
        }

        private void OnEnable()
        {
            if (!registered.Contains(this))
                registered.Add(this);
        }

        private void OnDestroy()
        {
            registered.Remove(this);
        }

        public override void OnNPCEnter(GameObject npc) { }
        public override void OnNPCExit(GameObject npc) { }

        protected override void ExecuteInteraction()
        {
            WorkerUIController workerUI = FindFirstObjectByType<WorkerUIController>(FindObjectsInactive.Include);
            if (workerUI != null)
                workerUI.InitializeForFishingSpot(this);
        }

        public override void OnPlayerEnter(GameObject player)
        {
            base.OnPlayerEnter(player);
            if (showPrompt && isAvailable)
                InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), "Manage Fisher");
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Vector3 standPos = workerStandPoint != null ? workerStandPoint.position : transform.position;
            Gizmos.DrawWireSphere(standPos, 0.35f);
            if (waterFacingTarget != null)
            {
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(standPos, waterFacingTarget.position);
            }
        }
    }
}
