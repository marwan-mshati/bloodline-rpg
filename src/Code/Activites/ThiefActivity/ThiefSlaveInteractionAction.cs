using C__Classes.Activites;
using Code.Inventory.SO;
using UnityEngine;

public class ThiefSlaveInteractionAction : ActivityActionBase
{
    private ThiefSlaveAI thiefAI;
    private WorkerAI workerAI;
    private FisherSlaveAI fisherAI;

    private void Awake()
    {
        interactionType = PromptType.Secondary;
        isAvailable = true;
        isPlayerOwned = true;
        thiefAI = GetComponent<ThiefSlaveAI>();
        workerAI = GetComponent<WorkerAI>();
        fisherAI = GetComponent<FisherSlaveAI>();
    }

    public override void OnNPCEnter(GameObject npc)
    {
    }

    public override void OnNPCExit(GameObject npc)
    {
    }

    public override void OnPlayerEnter(GameObject player)
    {
        base.OnPlayerEnter(player);
        RefreshPromptState();
    }

    public void RefreshPromptState()
    {
        if (thiefAI == null)
            thiefAI = GetComponent<ThiefSlaveAI>();
        if (workerAI == null)
            workerAI = GetComponent<WorkerAI>();
        if (fisherAI == null)
            fisherAI = GetComponent<FisherSlaveAI>();

        if (!playerInRange || (thiefAI == null && workerAI == null && fisherAI == null))
            return;

        if (!showPrompt || !isAvailable)
        {
            InteractionPromptUI.Instance?.HidePrompt();
            return;
        }

        InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), GetInteractionLabel());
    }

    protected override void ExecuteInteraction()
    {
        if (thiefAI == null)
            thiefAI = GetComponent<ThiefSlaveAI>();
        if (workerAI == null)
            workerAI = GetComponent<WorkerAI>();
        if (fisherAI == null)
            fisherAI = GetComponent<FisherSlaveAI>();

        WorkerUIController workerUI = FindFirstObjectByType<WorkerUIController>(FindObjectsInactive.Include);
        WorkerSO workerData = GetWorkerData();
        if (workerUI == null || workerData == null)
            return;

        workerUI.InitializeForWorker(workerData);
    }

    private WorkerSO GetWorkerData()
    {
        if (thiefAI != null && thiefAI.enabled && thiefAI.WorkerData != null)
            return thiefAI.WorkerData;

        if (fisherAI != null && fisherAI.enabled && fisherAI.WorkerData != null)
            return fisherAI.WorkerData;

        if (workerAI != null && workerAI.enabled && workerAI.WorkerData != null)
            return workerAI.WorkerData;

        return null;
    }

    private string GetInteractionLabel()
    {
        if (thiefAI != null && thiefAI.enabled)
            return thiefAI.GetInteractionLabel();

        if (fisherAI != null && fisherAI.enabled)
            return fisherAI.GetInteractionLabel();

        if (workerAI != null && workerAI.enabled)
        {
            if (workerAI.HasPendingHarvest)
                return "Pay Commission";
        }

        WorkerSO workerData = GetWorkerData();
        if (workerData == null)
            return "Manage Worker";

        return workerData.workerType switch
        {
            WorkerType.Farmer => "Manage Farmer",
            WorkerType.Blacksmith => "Manage Blacksmith",
            WorkerType.Fisher => "Manage Fisher",
            _ => "Manage Worker"
        };
    }
}
