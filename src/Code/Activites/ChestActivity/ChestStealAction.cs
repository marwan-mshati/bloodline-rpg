using C__Classes.PlayerAttributes;
using UnityEngine;

namespace C__Classes.Activites
{
    [RequireComponent(typeof(ChestStealInventory), typeof(ActivityPoint), typeof(SphereCollider))]
    public class ChestStealAction : ActivityActionBase
    {
        [Header("Chest Steal Settings")]
        [SerializeField] private float stealRange = 2.25f;

        [Header("UI References")]
        [SerializeField] private ChestLockpickUIController lockpickUIReference;

        private ChestStealInventory chestInventory;
        private ChestLockpickUIController lockpickUI;
        private PlayerStealthMode playerStealth;

        private bool policeSpawnRequested;
        private bool promptVisible;
        private string promptTextCache;
        private int blockStartUntilFrame = -1;

        private const string ReasonCancelled = "Cancelled";

        private void Awake()
        {
            isStealthOnly = true;
            interactionType = PromptType.Secondary;
            showPrompt = false;
            chestInventory = GetComponent<ChestStealInventory>();
        }

        private void Start()
        {
            EnsureLockpickUI();
        }

        public override void OnNPCEnter(GameObject npc) { }
        public override void OnNPCExit(GameObject npc) { }

        public override void OnPlayerEnter(GameObject player)
        {
            interactionType = PromptType.Secondary;
            base.OnPlayerEnter(player);
            playerStealth = player.GetComponent<PlayerStealthMode>();
            RefreshPrompt();
        }

        public override void OnPlayerExit(GameObject player)
        {
            if (lockpickUI != null && lockpickUI.IsRunning)
            {
                lockpickUI.ForceFail("player left range");
                SpawnPoliceForMinigameFail("player left range", player);
            }

            base.OnPlayerExit(player);
            playerStealth = null;
            promptVisible = false;
            promptTextCache = null;
        }

        protected override void ExecuteInteraction()
        {
            if (!isAvailable)
                return;

            EnsureLockpickUI();
            if (lockpickUI == null)
            {
                Debug.LogError("[ChestStealAction] Assign a ChestLockpickUIController scene reference.");
                return;
            }

            if (lockpickUI.IsRunning)
                return;

            if (IsPoliceChaseActive())
            {
                RefreshPrompt();
                return;
            }

            if (!CanAttemptSteal(out string reason))
            {
                Debug.Log($"[ChestStealAction] Cannot start chest steal: {reason}");
                if (!string.IsNullOrEmpty(reason) && reason.StartsWith("Requires "))
                    lockpickUI?.ShowSystemToast("Chest Locked", reason, "!");
                RefreshPrompt();
                return;
            }

            policeSpawnRequested = false;
            blockStartUntilFrame = Time.frameCount + 1;

            InteractionPromptUI.Instance?.HidePrompt();
            promptVisible = false;

            UICursorState.MiniGameOpen = true;

            if (chestInventory != null)
                lockpickUI.ConfigureDifficulty(chestInventory.CurrentDifficulty);

            lockpickUI.StartLockpicking(OnLockpickFinished);
        }

        private void Update()
        {
            if (!playerInRange || currentPlayer == null)
            {
                SetPromptVisible(false);
                return;
            }

            EnsureLockpickUI();

            if (lockpickUI != null && lockpickUI.IsRunning)
            {
                if (ShouldAbortActiveSteal(out string reason, out bool spawnPolice))
                {
                    lockpickUI.ForceFail(reason);
                    if (spawnPolice)
                        SpawnPoliceForMinigameFail(reason);
                }

                return;
            }

            RefreshPrompt();
        }

        private bool CanAttemptSteal(out string reason)
        {
            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                reason = "Not in stealth";
                return false;
            }

            if (!IsWithinStealRange())
            {
                reason = "Too far from chest";
                return false;
            }

            if (chestInventory == null || !chestInventory.CanAttemptLoot())
            {
                reason = "Chest has no loot available";
                return false;
            }

            int stealingLevel = StealingProgression.GetStealingLevel();
            if (!StealingProgression.CanOpenChestDifficulty(chestInventory.CurrentDifficulty, stealingLevel))
            {
                reason = $"Requires {StealingProgression.GetLevelRequirementText(chestInventory.RequiredStealingLevel)}";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        private bool ShouldAbortActiveSteal(out string reason, out bool spawnPolice)
        {
            if (!playerInRange || !IsWithinStealRange())
            {
                reason = "player moved away (range)";
                spawnPolice = true;
                return true;
            }

            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                if (playerStealth != null && playerStealth.ExitedManually)
                {
                    reason = ReasonCancelled;
                    spawnPolice = false;
                }
                else
                {
                    reason = "stealth ended during chest steal";
                    spawnPolice = true;
                }

                return true;
            }

            reason = string.Empty;
            spawnPolice = false;
            return false;
        }

        private void OnLockpickFinished(bool success, string reason)
        {
            UICursorState.MiniGameOpen = false;

            blockStartUntilFrame = Time.frameCount + 1;

            if (!success)
            {
                if (!IsCancelReason(reason))
                    SpawnPoliceForMinigameFail(reason);

                RefreshPrompt();
                return;
            }

            if (playerInventory == null)
            {
                Debug.LogWarning("[ChestStealAction] Player inventory missing when chest unlock succeeded.");
                RefreshPrompt();
                return;
            }

            if (chestInventory == null || !chestInventory.TryRollReward(StealingProgression.GetStealingLevel(), out ItemSO rewardItem, out int quantity))
            {
                Debug.LogWarning("[ChestStealAction] Chest unlock succeeded but no reward could be rolled.");
                RefreshPrompt();
                return;
            }

            for (int i = 0; i < quantity; i++)
                playerInventory.AddItemInInventory(rewardItem);

            lockpickUI?.ShowLootToast(rewardItem, quantity);
            SetPromptVisible(false);

            if (AttributeManager.Instance != null)
                AttributeManager.Instance.PerformActivity("Stealing");
        }

        private void RefreshPrompt()
        {
            bool baseConditionsMet =
                playerInRange &&
                currentPlayer != null &&
                Time.frameCount >= blockStartUntilFrame &&
                isAvailable &&
                !IsPoliceChaseActive() &&
                lockpickUI != null &&
                !lockpickUI.IsRunning &&
                playerStealth != null &&
                playerStealth.IsStealthActive &&
                IsWithinStealRange() &&
                chestInventory != null &&
                chestInventory.CanAttemptLoot();

            if (!baseConditionsMet)
            {
                SetPromptVisible(false);
                return;
            }

            int requiredLevel = chestInventory.RequiredStealingLevel;
            int stealingLevel = StealingProgression.GetStealingLevel();
            string promptText = stealingLevel >= requiredLevel
                ? $"{chestInventory.CurrentDifficulty} Chest"
                : $"Locked: {StealingProgression.GetLevelRequirementText(requiredLevel)}";

            SetPromptVisible(true, promptText);
        }

        private void SetPromptVisible(bool visible, string promptText = null)
        {
            if (visible)
            {
                if (!promptVisible || promptTextCache != promptText)
                {
                    InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), promptText);
                    promptVisible = true;
                    promptTextCache = promptText;
                }

                return;
            }

            if (!promptVisible)
                return;

            InteractionPromptUI.Instance?.HidePrompt();
            promptVisible = false;
            promptTextCache = null;
        }

        private void SpawnPoliceForMinigameFail(string reason)
        {
            SpawnPoliceForMinigameFail(reason, currentPlayer);
        }

        private void SpawnPoliceForMinigameFail(string reason, GameObject sourcePlayer)
        {
            if (policeSpawnRequested)
                return;

            policeSpawnRequested = true;

            if (PoliceSpawnManager.Instance != null && sourcePlayer != null)
            {
                PoliceSpawnManager.Instance.SpawnPoliceChase(
                    sourcePlayer.transform.position,
                    sourcePlayer.transform,
                    PoliceSpawnManager.SpawnTrigger.FailedSteal);
            }

            if (playerStealth != null && playerStealth.IsStealthActive)
                playerStealth.ExitStealth("failed chest steal");
        }

        private bool IsCancelReason(string reason)
        {
            if (string.IsNullOrEmpty(reason))
                return false;

            return reason.ToLower().Contains("cancel");
        }

        private bool IsPoliceChaseActive()
        {
            return PoliceSpawnManager.Instance != null && PoliceSpawnManager.Instance.IsChaseActive;
        }

        private bool IsWithinStealRange()
        {
            if (currentPlayer == null)
                return false;

            Vector3 playerPos = currentPlayer.transform.position;
            Vector3 chestPos = transform.position;
            playerPos.y = 0f;
            chestPos.y = 0f;

            return (playerPos - chestPos).sqrMagnitude <= stealRange * stealRange;
        }

        private void EnsureLockpickUI()
        {
            if (lockpickUI != null)
                return;

            lockpickUI = lockpickUIReference != null ? lockpickUIReference : ChestLockpickUIController.EnsureInstance();
        }
    }
}
