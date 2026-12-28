using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PEETA.Analytics;
using TMPro;

public static class PeetaDashboardSetup
{
    [MenuItem("Tools/PEETA Dashboard/2 - Generate reusable prefab")]
    static void Prefab()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var paths=AssetDatabase.FindAssets("PeetaDashboardSetup").Select(AssetDatabase.GUIDToAssetPath)
            .Where(x=>x.EndsWith("/PeetaDashboardSetup.cs",StringComparison.Ordinal)).ToArray();
        if(paths.Length!=1){Debug.LogError("[PEETA Dashboard] Expected exactly one setup script.");return;}
        string folder=System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(paths[0])).Replace("\\","/");
        if(!AssetDatabase.IsValidFolder(folder+"/Generated"))AssetDatabase.CreateFolder(folder,"Generated");
        string path=folder+"/Generated/PEETA_ProductionDashboard.prefab";
        var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(existing){Selection.activeObject=existing;EditorGUIUtility.PingObject(existing);return;}
        var temp=new GameObject("PEETA_ProductionDashboard");
        try{
            var d=temp.AddComponent<PeetaProductionData>();var ui=temp.AddComponent<PeetaHolographicDashboard>();ui.data=d;
            var prefab=PrefabUtility.SaveAsPrefabAsset(temp,path);AssetDatabase.SaveAssets();Selection.activeObject=prefab;
            Debug.Log("[PEETA Dashboard] Prefab created: "+path);
        }finally{UnityEngine.Object.DestroyImmediate(temp);}
    }

    [MenuItem("Tools/PEETA Dashboard/1 - Install in current scene")]
    static void Install()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var existing=UnityEngine.Object.FindObjectsByType<PeetaProductionData>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        if(existing.Length>1){Debug.LogError("[PEETA Dashboard] Multiple telemetry objects. Keep only one.");return;}
        GameObject go=existing.Length==1?existing[0].gameObject:null;
        if(!go){go=new GameObject("PEETA_ProductionDashboard");Undo.RegisterCreatedObjectUndo(go,"Install PEETA Dashboard");}
        var d=go.GetComponent<PeetaProductionData>()??Undo.AddComponent<PeetaProductionData>(go);Undo.RecordObject(d,"Resolve data");d.Resolve();
        var ui=go.GetComponent<PeetaHolographicDashboard>()??Undo.AddComponent<PeetaHolographicDashboard>(go);
        Undo.RecordObject(ui,"Dashboard references");ui.data=d;if(!ui.headsetCamera)ui.headsetCamera=Camera.main;if(!ui.font)ui.font=TMP_Settings.defaultFontAsset;
        if(d.capsuleCatalog.Count==0)
            foreach(string guid in AssetDatabase.FindAssets("t:CapsuleData"))
            {
                var asset=AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                var entry=CapsuleInfo.Read(asset);if(entry!=null&&!d.capsuleCatalog.Any(x=>x.name==entry.name))d.capsuleCatalog.Add(entry);
            }
        EditorUtility.SetDirty(d);EditorUtility.SetDirty(ui);EditorSceneManager.MarkSceneDirty(go.scene);Selection.activeGameObject=go;
        Debug.Log("[PEETA Dashboard] Installed. Check references, assign XR camera and unused Toggle Action or enable left secondary button; F8 desktop. Catalog records: "+d.capsuleCatalog.Count,go);
    }
}
