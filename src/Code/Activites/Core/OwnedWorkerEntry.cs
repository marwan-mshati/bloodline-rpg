using Code.Inventory.SO;
using UnityEngine;

[System.Serializable]
public class OwnedWorkerEntry
{
    public const int MaxLevel = 3;
    private const int TasksForLevel2 = 3;
    private const int TasksForLevel3 = 8;

    public int slaveId;
    public WorkerType workerType;
    public WorkerSO workerData;
    public GameObject spawnedInstance;
    public int successfulTasks;

    public int Level
    {
        get
        {
            if (successfulTasks >= TasksForLevel3) return 3;
            if (successfulTasks >= TasksForLevel2) return 2;
            return 1;
        }
    }

    public int TasksUntilNextLevel
    {
        get
        {
            int lvl = Level;
            if (lvl == 1) return Mathf.Max(0, TasksForLevel2 - successfulTasks);
            if (lvl == 2) return Mathf.Max(0, TasksForLevel3 - successfulTasks);
            return 0;
        }
    }

    public OwnedWorkerEntry(int slaveId, WorkerType workerType, WorkerSO workerData, GameObject spawnedInstance)
    {
        this.slaveId = slaveId;
        this.workerType = workerType;
        this.workerData = workerData;
        this.spawnedInstance = spawnedInstance;
        this.successfulTasks = 0;
    }

    public string GetDisplayName()
    {
        return $"{workerType} #{slaveId}";
    }

    public void RecordSuccess()
    {
        successfulTasks++;
    }
}
