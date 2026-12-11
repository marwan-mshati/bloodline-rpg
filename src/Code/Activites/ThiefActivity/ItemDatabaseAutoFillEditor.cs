#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Sirenix.OdinInspector;
using System.Linq;

public class ItemDatabaseAutoFillEditor : MonoBehaviour
{
    public ItemDatabaseSO database;

    [Button("Fill Database With ALL ItemSO Assets")]
    public void FillDatabase()
    {
        if (database == null)
        {
            Debug.LogWarning("[ItemDatabaseAutoFillEditor] No database assigned.");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:ItemSO");

        database.allItems = guids
            .Select(g => AssetDatabase.LoadAssetAtPath<ItemSO>(
                AssetDatabase.GUIDToAssetPath(g)))
            .Where(item => item != null)
            .Distinct()
            .ToList();

        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();

        Debug.Log($"[ItemDatabaseAutoFillEditor] Database filled with {database.allItems.Count} items.");
    }
}
#endif
