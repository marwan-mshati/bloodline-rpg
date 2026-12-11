using UnityEngine;
using C__Classes.Npcs;
using C__Classes.PlayerAttributes;

namespace C__Classes.Activites
{
    [RequireComponent(typeof(PlantingActivityAction))]
    [RequireComponent(typeof(ActivityPoint))]
    public class FarmStealAction : ActivityActionBase
    {
        [Header("Farm Steal Settings")]
        [SerializeField] private float holdDuration = 4f;
        [SerializeField] private float stealRange = 2.5f;
        [SerializeField] private NPCVisionDetection farmerVision;
        [SerializeField] private LayerMask npcLayer;

        private PlantingActivityAction plantingAction;
        private PlayerStealthMode playerStealth;

        private bool isHolding;
        private float holdTimer;
        private bool policeSpawnRequested;
        private bool farmPromptVisible;

        private string statusMessage = "";
        private float statusMessageEndTime;
        private const float StatusMessageDuration = 1.5f;

        private void Awake()
        {
            isStealthOnly = true;
            interactionType = PromptType.Secondary;
            plantingAction = GetComponent<PlantingActivityAction>();
            showPrompt = false;
        }

        protected override void ExecuteInteraction()
        {
            if (TryGetRequiredStealingLevel(out int requiredLevel) &&
                StealingProgression.GetStealingLevel() < requiredLevel)
            {
                ShowStatusMessage($"Requires {StealingProgression.GetLevelRequirementText(requiredLevel)}");
            }
        }

        private void Update()
        {
            if (!playerInRange || currentPlayer == null)
            {
                CancelHold();
                UpdateFarmPromptState();
                return;
            }

            UpdateFarmPromptState();

            if (plantingAction == null) return;

            if (IsPoliceChaseActive())
            {
                CancelHold();
                return;
            }

            if (plantingAction.CurrentState != PlantState.Harvestable)
            {
                CancelHold();
                return;
            }

            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                CancelHold();
                return;
            }

            if (TryGetRequiredStealingLevel(out int requiredLevel) &&
                StealingProgression.GetStealingLevel() < requiredLevel)
            {
                if (IsInteractionButtonDown())
                    ShowStatusMessage($"Requires {StealingProgression.GetLevelRequirementText(requiredLevel)}");

                CancelHold();
                return;
            }

            bool isStealHeld = IsInteractionButtonHeld();
            if (!isStealHeld)
            {
                if (isHolding)
                    CancelHold();

                policeSpawnRequested = false;
                return;
            }

            if (!IsWithinStealRange())
            {
                CancelHold();
                return;
            }

            if (!isHolding)
            {
                isHolding = true;
                holdTimer = 0f;
                SetFarmPromptVisible(false, false);
            }

            if (IsSeenByAnyNpc())
            {
                CancelHold();
                SpawnPoliceForCaughtStealing();
                return;
            }

            holdTimer += Time.deltaTime;

            if (holdTimer >= GetActiveHoldDuration())
            {
                CompleteSteal();
            }
        }

        private void UpdateFarmPromptState()
        {
            if (!playerInRange || currentPlayer == null || isHolding)
            {
                SetFarmPromptVisible(false, false);
                return;
            }

            bool isHarvestable = plantingAction != null && plantingAction.CurrentState == PlantState.Harvestable;
            bool inStealth = playerStealth != null && playerStealth.IsStealthActive;
            bool policeChasing = IsPoliceChaseActive();

            if (isHarvestable && inStealth && !policeChasing)
            {
                string promptText = "Steal Crop";
                if (TryGetRequiredStealingLevel(out int requiredLevel) &&
                    StealingProgression.GetStealingLevel() < requiredLevel)
                {
                    promptText = $"Locked: {StealingProgression.GetLevelRequirementText(requiredLevel)}";
                }

                SetFarmPromptVisible(true, false, promptText);
            }
            else
                SetFarmPromptVisible(false, true);
        }

        private void SetFarmPromptVisible(bool visible, bool restorePlantPrompt, string promptText = null)
        {
            if (visible)
            {
                InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), promptText);
                farmPromptVisible = true;
                return;
            }

            if (!farmPromptVisible) return;

            InteractionPromptUI.Instance?.HidePrompt();
            farmPromptVisible = false;

            if (restorePlantPrompt)
                RestorePlantPromptIfPossible();
        }

        private void RestorePlantPromptIfPossible()
        {
            if (plantingAction == null || !playerInRange || currentPlayer == null) return;
            plantingAction.OnPlayerEnter(currentPlayer);
        }

        private bool IsWithinStealRange()
        {
            return Vector3.Distance(currentPlayer.transform.position, transform.position) <= stealRange;
        }

        private bool IsSeenByAnyNpc()
        {
            if (farmerVision != null && farmerVision.CanSeePlayer(currentPlayer))
                return true;

            if (npcLayer.value == 0) return false;

            Collider[] nearby = Physics.OverlapSphere(currentPlayer.transform.position, stealRange, npcLayer);
            for (int i = 0; i < nearby.Length; i++)
            {
                NPCVisionDetection witnessVision = nearby[i].GetComponent<NPCVisionDetection>();
                if (witnessVision == null) continue;
                if (farmerVision != null && witnessVision == farmerVision) continue;

                if (witnessVision.CanSeePlayer(currentPlayer))
                    return true;
            }

            return false;
        }

        private void SpawnPoliceForCaughtStealing()
        {
            if (policeSpawnRequested) return;
            policeSpawnRequested = true;

            if (PoliceSpawnManager.Instance != null && currentPlayer != null)
            {
                PoliceSpawnManager.Instance.SpawnPoliceChase(
                    currentPlayer.transform.position,
                    currentPlayer.transform,
                    PoliceSpawnManager.SpawnTrigger.CaughtStealing
                );
            }
        }

        private void CompleteSteal()
        {
            isHolding = false;
            holdTimer = 0f;

            SeedsSO seed = plantingAction.CurrentSeed;
            if (seed != null && seed.produce != null && playerInventory != null)
            {
                playerInventory.AddItemInInventory(seed.produce);
                ChestLockpickUIController.EnsureInstance()?.ShowStealToast(new StealableEntry
                {
                    item = seed.produce
                });
            }

            plantingAction.ResetPot();
            AttributeManager.Instance?.PerformActivity("Stealing");
            UpdateFarmPromptState();
            RestorePlantPromptIfPossible();
        }

        private void CancelHold()
        {
            isHolding = false;
            holdTimer = 0f;
        }

        private float GetActiveHoldDuration()
        {
            return StealingProgression.GetCropStealDuration(holdDuration);
        }

        private bool TryGetRequiredStealingLevel(out int requiredLevel)
        {
            requiredLevel = 1;

            if (plantingAction == null || plantingAction.CurrentState != PlantState.Harvestable)
                return false;

            SeedsSO seed = plantingAction.CurrentSeed;
            if (seed == null)
                return false;

            requiredLevel = StealingProgression.GetRequiredLevelForCrop(seed);
            return requiredLevel > 1;
        }

        private void ShowStatusMessage(string message)
        {
            statusMessage = message;
            statusMessageEndTime = Time.time + StatusMessageDuration;
        }

        private bool IsPoliceChaseActive()
        {
            return PoliceSpawnManager.Instance != null && PoliceSpawnManager.Instance.IsChaseActive;
        }

        public override void OnNPCEnter(GameObject npc) { }
        public override void OnNPCExit(GameObject npc) { }

        public override void OnPlayerEnter(GameObject player)
        {
            interactionType = PromptType.Secondary;
            base.OnPlayerEnter(player);
            playerStealth = player.GetComponent<PlayerStealthMode>();
            UpdateFarmPromptState();
        }

        public override void OnPlayerExit(GameObject player)
        {
            base.OnPlayerExit(player);
            CancelHold();
            policeSpawnRequested = false;
            playerStealth = null;
            SetFarmPromptVisible(false, false);
        }

        private void OnGUI()
        {
            if (isHolding)
            {
                float activeDuration = GetActiveHoldDuration();
                float progress = Mathf.Clamp01(activeDuration <= 0f ? 1f : holdTimer / activeDuration);

                float barWidth = 320f;
                float barHeight = 20f;
                float x = (Screen.width - barWidth) * 0.5f;
                float y = Screen.height - 120f;

                GUI.color = Color.black;
                GUI.Box(new Rect(x - 2f, y - 2f, barWidth + 4f, barHeight + 4f), "");

                GUI.color = Color.green;
                GUI.Box(new Rect(x, y, barWidth * progress, barHeight), "");

                GUI.color = Color.white;
                GUI.Label(new Rect(x, y - 22f, barWidth, 20f), "Stealing crop...");
            }

            if (!string.IsNullOrEmpty(statusMessage) && Time.time < statusMessageEndTime)
            {
                GUIStyle style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 18,
                    fontStyle = FontStyle.Bold
                };
                style.normal.textColor = Color.yellow;

                GUI.Label(new Rect(0, 100, Screen.width, 30), statusMessage, style);
            }
        }
    }
}
