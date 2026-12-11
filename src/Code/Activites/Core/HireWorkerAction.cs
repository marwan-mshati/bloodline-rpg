using UnityEngine;
using System.Collections.Generic;
using C__Classes.Activites;
using Code.Inventory.SO;
using UnityEngine.AI;

public class HireWorkerAction : ActivityActionBase
{
    [Header("Hire Settings")]
    public WorkerSO farmerContractData;
    public int farmerHirePrice = 500;
    public WorkerSO thiefContractData;
    public int thiefHirePrice = 650;
    public WorkerSO blacksmithContractData;
    public int blacksmithHirePrice = 700;
    public WorkerSO fisherContractData;
    public int fisherHirePrice = 550;
    public Transform workerSpawnPoint;
    public RuntimeAnimatorController thiefAnimationController;
    public RuntimeAnimatorController fisherAnimationController;

    [Header("Worker Control Item")]
    [Tooltip("A single item given on the first worker hire. Used to control all workers.")]
    public ItemSO slaveCommandItem;

    private static readonly List<OwnedWorkerEntry> ownedWorkers = new List<OwnedWorkerEntry>();
    private static int nextSlaveId = 1;

    public static bool OwnsWorker(WorkerType type)
    {
        for (int i = 0; i < ownedWorkers.Count; i++)
            if (ownedWorkers[i].workerType == type) return true;
        return false;
    }

    public static int OwnsWorkerCount(WorkerType type)
    {
        int count = 0;
        for (int i = 0; i < ownedWorkers.Count; i++)
            if (ownedWorkers[i].workerType == type) count++;
        return count;
    }

    public static List<OwnedWorkerEntry> GetOwnedWorkers(WorkerType type)
    {
        List<OwnedWorkerEntry> result = new List<OwnedWorkerEntry>();
        for (int i = 0; i < ownedWorkers.Count; i++)
            if (ownedWorkers[i].workerType == type)
                result.Add(ownedWorkers[i]);
        return result;
    }

    public static List<OwnedWorkerEntry> GetAllOwnedWorkers() => new List<OwnedWorkerEntry>(ownedWorkers);

    public static OwnedWorkerEntry FindEntryById(int slaveId)
    {
        for (int i = 0; i < ownedWorkers.Count; i++)
            if (ownedWorkers[i].slaveId == slaveId)
                return ownedWorkers[i];
        return null;
    }

    public static int GetLevel(int slaveId)
    {
        OwnedWorkerEntry entry = FindEntryById(slaveId);
        return entry != null ? entry.Level : 1;
    }

    public static void RecordSuccess(int slaveId)
    {
        OwnedWorkerEntry entry = FindEntryById(slaveId);
        if (entry == null) return;
        int before = entry.Level;
        entry.RecordSuccess();
        int after = entry.Level;
        if (after > before)
        {
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Worker Level Up", $"{entry.workerType} #{entry.slaveId} is now Lv. {after}.", "W");
        }
    }

    public static void RegisterOwned(OwnedWorkerEntry entry) => ownedWorkers.Add(entry);

    public static void RemoveOwned(OwnedWorkerEntry entry) => ownedWorkers.Remove(entry);

    public static void RemoveOwnedById(int slaveId)
    {
        for (int i = ownedWorkers.Count - 1; i >= 0; i--)
        {
            if (ownedWorkers[i].slaveId == slaveId)
            {
                ownedWorkers.RemoveAt(i);
                return;
            }
        }
    }

    public static void DisownWorker(WorkerType type)
    {
        for (int i = ownedWorkers.Count - 1; i >= 0; i--)
        {
            if (ownedWorkers[i].workerType == type)
            {
                ownedWorkers.RemoveAt(i);
                return;
            }
        }
    }

    private void Awake()
    {
        isAvailable = true;
    }

    public bool IsInteractable()
    {
        return isAvailable;
    }

    public override void OnPlayerEnter(GameObject player)
    {
        base.OnPlayerEnter(player);
        if (showPrompt && IsInteractable())
            InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), "Hire Worker");
    }

    protected override void ExecuteInteraction()
    {
        WorkerPurchaseUIController purchaseUI = FindFirstObjectByType<WorkerPurchaseUIController>(FindObjectsInactive.Include);
        if (purchaseUI == null)
        {
            ShowWorkerToast("Worker Market Error", "The worker UI is missing from GameUI.", "!");
            return;
        }
        purchaseUI.Initialize(this);
    }

    public WorkerPurchaseOffer[] GetPurchaseOffers()
    {
        bool fisherComingSoon = fisherContractData == null;
        return new[]
        {
            new WorkerPurchaseOffer(WorkerType.Farmer, "Farmer", farmerContractData, farmerHirePrice),
            new WorkerPurchaseOffer(WorkerType.Thief, "Thief", thiefContractData, thiefHirePrice),
            new WorkerPurchaseOffer(WorkerType.Blacksmith, "Blacksmith", blacksmithContractData, blacksmithHirePrice),
            new WorkerPurchaseOffer(WorkerType.Fisher, "Fisher", fisherContractData, fisherHirePrice, fisherComingSoon)
        };
    }

    public bool TryHire(WorkerType workerType, out string feedback)
    {
        feedback = string.Empty;

        PlayerInventory ownerInventory = ResolveOwnerInventory();
        Transform ownerTransform = ResolveOwnerTransform();
        if (ownerInventory == null || ownerTransform == null)
        {
            feedback = "No active player inventory was found.";
            ShowWorkerToast("Worker Hire Failed", feedback, "!");
            return false;
        }

        WorkerPurchaseOffer offer = GetOffer(workerType);

        if (offer.comingSoon)
        {
            feedback = $"{offer.displayName} is coming soon.";
            return false;
        }

        if (offer.workerData == null)
        {
            feedback = $"No worker data is configured for {offer.displayName}.";
            return false;
        }

        int price = offer.hirePrice;

        if (ownerInventory.coins < price)
        {
            feedback = $"Not enough coins to hire {offer.displayName} ({price} coins needed).";
            return false;
        }

        ownerInventory.coins -= price;

        int slaveId = nextSlaveId++;
        GameObject spawnedObj = SpawnWorkerInstance(offer.workerData, ownerTransform, ownerInventory);

        OwnedWorkerEntry entry = new OwnedWorkerEntry(slaveId, offer.workerType, offer.workerData, spawnedObj);
        RegisterOwned(entry);

        if (spawnedObj != null)
        {
            ThiefSlaveAI thiefAI = spawnedObj.GetComponent<ThiefSlaveAI>();
            if (thiefAI != null) thiefAI.SlaveId = slaveId;

            WorkerAI workerAI = spawnedObj.GetComponent<WorkerAI>();
            if (workerAI != null) workerAI.SlaveId = slaveId;

            FisherSlaveAI fisherAI = spawnedObj.GetComponent<FisherSlaveAI>();
            if (fisherAI != null) fisherAI.SlaveId = slaveId;
        }

        ownerInventory.NotifyUpdates();

        feedback = spawnedObj != null
            ? $"Hired: {offer.displayName} #{slaveId} for {price} coins."
            : $"Hired: {offer.displayName} #{slaveId} for {price} coins, but could not place nearby.";

        if (slaveCommandItem != null && ownerInventory.CountItem(slaveCommandItem) <= 0)
            ownerInventory.AddItemInInventory(slaveCommandItem);

        ShowWorkerToast(
            spawnedObj != null ? "Worker Ready" : "Worker Hire Warning",
            feedback,
            spawnedObj != null ? "W" : "!");
        return true;
    }

    public override void OnNPCEnter(GameObject npc) { }
    public override void OnNPCExit(GameObject npc) { }

    private WorkerPurchaseOffer GetOffer(WorkerType type)
    {
        WorkerPurchaseOffer[] offers = GetPurchaseOffers();
        for (int i = 0; i < offers.Length; i++)
        {
            if (offers[i].workerType == type)
                return offers[i];
        }
        return default;
    }

    private GameObject SpawnWorkerInstance(WorkerSO workerData, Transform ownerTransform, PlayerInventory ownerInventory)
    {
        if (workerData == null || workerData.workerPrefab == null || ownerTransform == null || ownerInventory == null)
            return null;

        Vector3 spawnPosition = GetSpawnPositionNearPlayer(ownerTransform);
        Quaternion spawnRotation = Quaternion.LookRotation(ownerTransform.forward, Vector3.up);
        GameObject workerObject = Instantiate(workerData.workerPrefab, spawnPosition, spawnRotation);
        workerObject.name = $"{workerData.workerType}_Worker_{nextSlaveId - 1}";
        workerObject.SetActive(true);

        CleanupNpcOnlyComponents(workerObject);

        if (workerData.workerType == WorkerType.Thief)
        {
            SetupThiefWorker(workerObject, workerData, ownerTransform, ownerInventory);
            return workerObject;
        }

        if (workerData.workerType == WorkerType.Fisher)
        {
            SetupFisherWorker(workerObject, workerData, ownerTransform, ownerInventory);
            return workerObject;
        }

        SetupFarmerWorker(workerObject, workerData, ownerTransform, ownerInventory);
        return workerObject;
    }

    private Vector3 GetSpawnPositionNearPlayer(Transform playerTransform)
    {
        if (playerTransform == null)
            return workerSpawnPoint != null ? workerSpawnPoint.position : transform.position + transform.right * 1.5f;

        Vector3 playerPosition = playerTransform.position;
        Vector3 forward = Vector3.ProjectOnPlane(playerTransform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(playerTransform.right, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        if (right.sqrMagnitude < 0.01f)
            right = Vector3.right;

        Vector3[] spawnCandidates =
        {
            playerPosition - forward * 4.8f,
            playerPosition + (-forward + right * 0.35f).normalized * 4.9f,
            playerPosition + (-forward - right * 0.35f).normalized * 4.9f,
            playerPosition + (-forward + right * 0.7f).normalized * 4.7f,
            playerPosition + (-forward - right * 0.7f).normalized * 4.7f,
            playerPosition - forward * 3.9f
        };

        for (int i = 0; i < spawnCandidates.Length; i++)
        {
            if (TryGetVisibleSpawnCandidate(playerPosition, spawnCandidates[i], out Vector3 resolvedPosition))
                return resolvedPosition;
        }

        for (int i = 0; i < 10; i++)
        {
            float angle = -45f + (i * 10f);
            Vector3 radialDirection = Quaternion.Euler(0f, angle, 0f) * -forward;
            Vector3 radialCandidate = playerPosition + radialDirection * 4.6f;
            if (TryGetVisibleSpawnCandidate(playerPosition, radialCandidate, out Vector3 resolvedPosition))
                return resolvedPosition;
        }

        if (workerSpawnPoint != null && NavMesh.SamplePosition(workerSpawnPoint.position, out NavMeshHit fallbackHit, 1.5f, NavMesh.AllAreas))
        {
            Vector3 fallbackPosition = fallbackHit.position;
            if (Vector3.Distance(new Vector3(fallbackPosition.x, 0f, fallbackPosition.z), new Vector3(playerPosition.x, 0f, playerPosition.z)) >= 3.5f)
                return fallbackPosition;
        }

        return playerPosition - forward * 4.2f;
    }

    private bool TryGetVisibleSpawnCandidate(Vector3 playerPosition, Vector3 desiredPosition, out Vector3 resolvedPosition)
    {
        resolvedPosition = default;
        if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, 0.9f, NavMesh.AllAreas))
            return false;
        Vector3 planarPlayerPosition = new Vector3(playerPosition.x, 0f, playerPosition.z);
        Vector3 planarHitPosition = new Vector3(hit.position.x, 0f, hit.position.z);
        float distanceFromPlayer = Vector3.Distance(planarPlayerPosition, planarHitPosition);
        if (distanceFromPlayer < 3.35f)
            return false;
        resolvedPosition = hit.position;
        return true;
    }

    private void SetupFarmerWorker(GameObject workerObject, WorkerSO workerData, Transform ownerTransform, PlayerInventory ownerInventory)
    {
        WorkerAI workerAI = workerObject.GetComponent<WorkerAI>();
        if (workerAI == null)
            workerAI = workerObject.AddComponent<WorkerAI>();

        workerAI.enabled = true;
        workerAI.InitializeOwnedWorker(workerData, ownerTransform, ownerInventory);
        ThiefSlaveInteractionAction interactionAction = workerObject.GetComponent<ThiefSlaveInteractionAction>();
        if (interactionAction == null)
            interactionAction = workerObject.AddComponent<ThiefSlaveInteractionAction>();

        interactionAction.enabled = true;
        workerAI.StartFollowing(ownerTransform);
    }

    private void SetupFisherWorker(GameObject workerObject, WorkerSO workerData, Transform ownerTransform, PlayerInventory ownerInventory)
    {
        WorkerAI farmerAI = workerObject.GetComponent<WorkerAI>();
        if (farmerAI != null)
            farmerAI.enabled = false;

        ThiefSlaveAI thiefAI = workerObject.GetComponent<ThiefSlaveAI>();
        if (thiefAI != null)
            thiefAI.enabled = false;

        WorkerWateringVisuals wateringVisuals = workerObject.GetComponent<WorkerWateringVisuals>();
        if (wateringVisuals != null)
            wateringVisuals.enabled = false;

        FisherSlaveAI fisherAI = workerObject.GetComponent<FisherSlaveAI>();
        if (fisherAI == null)
            fisherAI = workerObject.AddComponent<FisherSlaveAI>();

        ThiefSlaveInteractionAction interactionAction = workerObject.GetComponent<ThiefSlaveInteractionAction>();
        if (interactionAction == null)
            interactionAction = workerObject.AddComponent<ThiefSlaveInteractionAction>();

        interactionAction.enabled = true;
        fisherAI.InitializeOwnedWorker(workerData, ownerTransform, ownerInventory, fisherAnimationController);
    }

    private void SetupThiefWorker(GameObject workerObject, WorkerSO workerData, Transform ownerTransform, PlayerInventory ownerInventory)
    {
        WorkerAI farmerAI = workerObject.GetComponent<WorkerAI>();
        if (farmerAI != null)
            farmerAI.enabled = false;

        WorkerWateringVisuals wateringVisuals = workerObject.GetComponent<WorkerWateringVisuals>();
        if (wateringVisuals != null)
            wateringVisuals.enabled = false;

        ThiefSlaveAI thiefAI = workerObject.GetComponent<ThiefSlaveAI>();
        if (thiefAI == null)
            thiefAI = workerObject.AddComponent<ThiefSlaveAI>();

        ThiefSlaveInteractionAction interactionAction = workerObject.GetComponent<ThiefSlaveInteractionAction>();
        if (interactionAction == null)
            interactionAction = workerObject.AddComponent<ThiefSlaveInteractionAction>();

        interactionAction.enabled = true;
        thiefAI.InitializeOwnedWorker(workerData, ownerTransform, ownerInventory, thiefAnimationController);
    }

    private PlayerInventory ResolveOwnerInventory()
    {
        if (playerInventory != null)
            return playerInventory;
        if (currentPlayer != null)
            playerInventory = currentPlayer.GetComponent<PlayerInventory>();
        if (playerInventory == null)
            playerInventory = FindFirstObjectByType<PlayerInventory>(FindObjectsInactive.Include);
        return playerInventory;
    }

    private Transform ResolveOwnerTransform()
    {
        if (currentPlayer != null)
            return currentPlayer.transform;
        PlayerInventory ownerInventory = ResolveOwnerInventory();
        if (ownerInventory != null)
            return ownerInventory.transform;
        return null;
    }

    private void CleanupNpcOnlyComponents(GameObject workerObject)
    {
        NPCController npcController = workerObject.GetComponent<NPCController>();
        if (npcController != null)
            npcController.enabled = false;

        BaseStealAction[] stealActions = workerObject.GetComponents<BaseStealAction>();
        for (int i = 0; i < stealActions.Length; i++)
        {
            if (stealActions[i] != null)
                stealActions[i].enabled = false;
        }

        NpcPickpocketInventory pickpocketInventory = workerObject.GetComponent<NpcPickpocketInventory>();
        if (pickpocketInventory != null)
            pickpocketInventory.enabled = false;

        C__Classes.Npcs.NPCVisionDetection npcVision = workerObject.GetComponent<C__Classes.Npcs.NPCVisionDetection>();
        if (npcVision != null)
            npcVision.enabled = false;

        WitnessNPCVoice witnessVoice = workerObject.GetComponent<WitnessNPCVoice>();
        if (witnessVoice != null)
            witnessVoice.enabled = false;

        ActivityPoint activityPoint = workerObject.GetComponent<ActivityPoint>();
        if (activityPoint != null)
        {
            SphereCollider trigger = activityPoint.GetComponent<SphereCollider>();
            if (trigger != null)
            {
                trigger.isTrigger = true;
                trigger.radius = 1.35f;
            }
        }
    }

    private void ShowWorkerToast(string title, string detail, string fallbackGlyph = "W")
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(detail))
            return;
        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(title, detail, fallbackGlyph);
    }

    public bool EnsureOwnedWorkerSpawned(WorkerSO workerData, out string feedback)
    {
        feedback = string.Empty;

        if (workerData == null || workerData.workerPrefab == null)
        {
            feedback = "This worker does not have a valid prefab.";
            return false;
        }

        PlayerInventory ownerInventory = ResolveOwnerInventory();
        Transform ownerTransform = ResolveOwnerTransform();
        if (ownerInventory == null || ownerTransform == null)
        {
            feedback = "Could not find the player to place the worker near.";
            return false;
        }

        if (workerData.workerType == WorkerType.Thief)
        {
            if (FindExistingThief(workerData) != null)
            {
                feedback = "Your thief is already nearby.";
                return true;
            }
        }
        else if (workerData.workerType == WorkerType.Fisher)
        {
            if (FindExistingFisher(workerData) != null)
            {
                feedback = "Your fisher is already nearby.";
                return true;
            }
        }
        else
        {
            if (FindExistingWorker(workerData) != null)
            {
                feedback = $"{workerData.itemName} is already nearby.";
                return true;
            }
        }

        GameObject spawnedWorker = SpawnWorkerInstance(workerData, ownerTransform, ownerInventory);
        if (spawnedWorker == null)
        {
            feedback = "The worker could not be spawned.";
            return false;
        }

        feedback = $"{workerData.itemName} spawned near the player.";
        return true;
    }

    private WorkerAI FindExistingWorker(WorkerSO workerData)
    {
        WorkerAI[] workers = Object.FindObjectsByType<WorkerAI>(FindObjectsSortMode.None);
        for (int i = 0; i < workers.Length; i++)
        {
            WorkerAI worker = workers[i];
            if (worker != null && worker.enabled && worker.WorkerData == workerData)
                return worker;
        }
        return null;
    }

    private ThiefSlaveAI FindExistingThief(WorkerSO workerData)
    {
        ThiefSlaveAI[] thieves = Object.FindObjectsByType<ThiefSlaveAI>(FindObjectsSortMode.None);
        for (int i = 0; i < thieves.Length; i++)
        {
            ThiefSlaveAI thief = thieves[i];
            if (thief != null && thief.WorkerData == workerData)
                return thief;
        }
        return null;
    }

    private FisherSlaveAI FindExistingFisher(WorkerSO workerData)
    {
        FisherSlaveAI[] fishers = Object.FindObjectsByType<FisherSlaveAI>(FindObjectsSortMode.None);
        for (int i = 0; i < fishers.Length; i++)
        {
            FisherSlaveAI fisher = fishers[i];
            if (fisher != null && fisher.enabled && fisher.WorkerData == workerData)
                return fisher;
        }
        return null;
    }
}
