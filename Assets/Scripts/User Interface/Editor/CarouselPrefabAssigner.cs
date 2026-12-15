#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class CarouselPrefabAssigner
{
    private const string CapsuleDataFolder = "Assets/Prefabs/Capsules/CapsuleData_Assets";
    private const string CarouselPrefabFolder = "Assets/Prefabs/Capsules";

    static CarouselPrefabAssigner()
    {
        EditorApplication.delayCall += AssignCarouselPrefabsIfNeeded;
    }

    private static void AssignCarouselPrefabsIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        AssignCarouselPrefabs(logIfUnchanged: false);
    }

    [MenuItem("Tools/Catalogo/Assegna Prefab Carousel ai CapsuleData")]
    public static void AssignCarouselPrefabsMenu()
    {
        AssignCarouselPrefabs(logIfUnchanged: true);
    }

    public static void AssignCarouselPrefabs(bool logIfUnchanged = false)
    {
        string[] guids = AssetDatabase.FindAssets("t:CapsuleData", new[] { CapsuleDataFolder });
        int updatedCount = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            CapsuleData data = AssetDatabase.LoadAssetAtPath<CapsuleData>(assetPath);
            if (data == null)
                continue;

            string baseName = Path.GetFileNameWithoutExtension(assetPath);
            string carouselPath = $"{CarouselPrefabFolder}/{baseName}_carousel.prefab";
            GameObject carouselPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carouselPath);

            if (carouselPrefab != null && data.prefab3D != carouselPrefab)
            {
                data.prefab3D = carouselPrefab;
                EditorUtility.SetDirty(data);
                updatedCount++;
            }
        }

        if (updatedCount > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[CarouselPrefabAssigner] Aggiornati {updatedCount} asset CapsuleData con i rispettivi prefab *_carousel.");
        }
        else if (logIfUnchanged)
        {
            Debug.Log("[CarouselPrefabAssigner] Tutti gli asset CapsuleData puntano già ai rispettivi prefab *_carousel.");
        }
    }
}
#endif
