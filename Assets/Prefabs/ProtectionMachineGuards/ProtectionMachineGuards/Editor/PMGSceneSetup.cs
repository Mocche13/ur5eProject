using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PEETA.ProtectionMachineGuards;

public static class PMGSceneSetup
{
    private static T GetOrAdd<T>(GameObject go) where T:Component
    {
        var c=go.GetComponent<T>();return c?c:Undo.AddComponent<T>(go);
    }
    private static string ScenePath(Component component)
    {
        if (!component) return "(none)";
        string path=component.name;
        for(var t=component.transform.parent;t;t=t.parent) path=t.name+"/"+path;
        return component.gameObject.scene.name+"/"+path+
            (component.gameObject.activeInHierarchy?"":" [inactive]");
    }

    // Existing Inspector links take priority. Fall back to the unique active scene component,
    // or to a unique inactive component if none is active. Never choose between ambiguous candidates.
    private static T Resolve<T>(string role, PEETACellController cell, List<string> errors,
        T explicitChoice, params T[] linked) where T:Component
    {
        if(explicitChoice) return explicitChoice;
        var references=linked.Where(x=>x!=null).Distinct().ToArray();
        if(references.Length==1) return references[0];
        if(references.Length>1)
        {
            errors.Add(role+": conflicting existing Inspector references: "+string.Join(" | ",references.Select(x=>ScenePath(x))));
            return null;
        }
        var all=Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        // Prefer the scene of the selected cell. If absent, permit a unique component in another loaded scene.
        var same=all.Where(x=>x.gameObject.scene==cell.gameObject.scene).ToArray();
        var pool=same.Length>0?same:all;
        var active=pool.Where(x=>x.gameObject.activeInHierarchy).ToArray();
        if(active.Length==1) return active[0];
        if(pool.Length==1) return pool[0];
        errors.Add(role+(pool.Length==0?": not found in loaded scenes.":": ambiguous: "+string.Join(" | ",pool.Select(x=>ScenePath(x)))));
        return null;
    }

    private static void Changed(Object obj)
    {
        EditorUtility.SetDirty(obj);
        if(obj is Component c) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
    }
    [MenuItem("Tools/ProtectionMachineGuards/4 - Connect scene controls")]
    private static void Connect()
    {
        var selected=Selection.activeGameObject;
        var cell=selected?selected.GetComponentInParent<PEETACellController>():null;
        if(!cell || EditorUtility.IsPersistent(cell) || !cell.gameObject.scene.IsValid() || EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("[PMG] Select the cell INSTANCE in the Hierarchy (Edit Mode), not the prefab asset.");return; }
        var existing=cell.GetComponent<PMGRobotBridge>();
        var errors=new List<string>();
        var oldE=Resolve("Old Emergency Button",cell,errors,existing?existing.oldEmergencyButton:null);
        var oldR=Resolve("Old Reset Button",cell,errors,existing?existing.oldResetButton:null);
        var catalog=Resolve("Catalog UI",cell,errors,existing?existing.catalogUI:null,
            oldE?oldE.catalogUI:null,oldR?oldR.catalogUI:null);
        var batch=Resolve("Batch Pick And Place",cell,errors,existing?existing.batchPickAndPlace:null,
            oldE?oldE.batchPickAndPlace:null,oldR?oldR.batchPickAndPlace:null,catalog?catalog.batchPickAndPlace:null);
        var program=Resolve("Robot Program",cell,errors,existing?existing.robotProgram:null,
            oldE?oldE.robotProgram:null,oldR?oldR.robotProgram:null,batch?batch.robotProgram:null);
        var motionFromProgram=program?(program.motion?program.motion:program.GetComponent<RobotMotionController>()):null;
        var motion=Resolve("Robot Motion",cell,errors,existing?existing.robotMotion:null,
            oldE?oldE.robotMotion:null,oldR?oldR.robotMotion:null,motionFromProgram);
        var modelFromMotion=motion?(motion.robot?motion.robot:motion.GetComponent<UR5eRobotModel>()):null;
        var model=Resolve("Robot Model",cell,errors,existing?existing.robotModel:null,
            oldE?oldE.robotModel:null,oldR?oldR.robotModel:null,modelFromMotion);
        var beacon=Resolve("Beacon",cell,errors,existing?existing.beacon:null,
            program?program.beacon:null,motion?motion.beacon:null,oldE?oldE.beacon:null,oldR?oldR.beacon:null);

        // These links can legitimately be empty in Edit Mode and filled in Awake by the original scripts.
        // Fill only empty links; do not overwrite a different robot's already configured chain.
        if(program && program.motion && motion && program.motion!=motion)
            errors.Add("RobotProgram.motion points to a different RobotMotionController.");
        if(motion && motion.robot && model && motion.robot!=model)
            errors.Add("RobotMotionController.robot points to a different UR5eRobotModel.");
        if(batch && batch.robotProgram && program && batch.robotProgram!=program)
            errors.Add("BatchPickAndPlace.robotProgram points to a different RobotProgram.");
        if(catalog && catalog.batchPickAndPlace && batch && catalog.batchPickAndPlace!=batch)
            errors.Add("CapsuleCatalogUI.batchPickAndPlace points to a different batch.");
        if(!cell.redLens) errors.Add("Cell Red Lens missing.");
        if(!cell.amberLens) errors.Add("Cell Amber Lens missing.");
        if(!cell.greenLens) errors.Add("Cell Green Lens missing.");
        if(!cell.doorPivot) errors.Add("Cell Door Pivot missing.");
        if(errors.Count>0)
        {
            Debug.LogError("[PMG] Cannot connect automatically. No scene changes made.\n"+
                string.Join("\n",errors)+
                "\nAssign ambiguous fields on PMGRobotBridge, then rerun 4.",cell);
            return;
        }
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Connect PMG scene controls");
        Undo.RecordObjects(new Object[]{cell,program,motion,oldE,oldR,beacon,batch,catalog},"Connect PMG scene");
        var bridge=GetOrAdd<PMGRobotBridge>(cell.gameObject);
        var adapter=GetOrAdd<PMGExactPauseResumeAdapter>(cell.gameObject);
        var display=GetOrAdd<IndustrialHMIDisplay>(cell.gameObject);
        Undo.RecordObjects(new Object[]{bridge,adapter,display},"Bind components");
        bridge.robotProgram=program;bridge.robotMotion=motion;bridge.robotModel=model;bridge.batchPickAndPlace=batch;
        bridge.catalogUI=catalog;bridge.oldEmergencyButton=oldE;bridge.oldResetButton=oldR;bridge.beacon=beacon;
        bridge.doorPauseAdapter=adapter;adapter.bridge=bridge;cell.robotBridge=bridge;
        if(!program.motion) program.motion=motion;
        if(!motion.robot) motion.robot=model;
        if(!batch.robotProgram) batch.robotProgram=program;
        if(!catalog.batchPickAndPlace) catalog.batchPickAndPlace=batch;
        program.beacon=motion.beacon=oldE.beacon=oldR.beacon=beacon;
        oldE.robotProgram=oldR.robotProgram=program;oldE.robotMotion=oldR.robotMotion=motion;
        oldE.robotModel=oldR.robotModel=model;oldE.batchPickAndPlace=oldR.batchPickAndPlace=batch;
        oldE.catalogUI=oldR.catalogUI=catalog;
        display.controller=cell;
        foreach(var c in cell.GetComponentsInChildren<Canvas>(true)) if(c.name=="HMI_WorldCanvas") display.worldCanvas=c;
        foreach(var t in cell.GetComponentsInChildren<Transform>(true)) if(t.name=="HMI_Preview_DisableForLiveUI") display.staticPreview=t.gameObject;
        // Keep the existing logical controller (and any other scene references to it); only its lamp targets change.
        beacon.redLensRenderer=cell.redLens;beacon.yellowLensRenderer=cell.amberLens;beacon.greenLensRenderer=cell.greenLens;
        beacon.redOffMaterial=beacon.redOnMaterial=beacon.yellowOffMaterial=beacon.yellowOnMaterial=beacon.greenOffMaterial=beacon.greenOnMaterial=null;
        foreach(var light in new[]{beacon.redLight,beacon.yellowLight,beacon.greenLight})
            if(light){Undo.RecordObject(light,"Disable old tower light");light.enabled=false;Changed(light);}
        beacon.redLight=beacon.yellowLight=beacon.greenLight=null;
        // Reuse a dedicated audio child instead of changing any existing PEETA voice AudioSource.
        Transform sound=cell.transform.Find("PMG_Buzzer");
        if(!sound)
        {
            var go=new GameObject("PMG_Buzzer");Undo.RegisterCreatedObjectUndo(go,"Create startup buzzer");
            go.transform.SetParent(cell.transform,false);go.transform.position=cell.amberLens.bounds.center;sound=go.transform;
        }
        GetOrAdd<AudioSource>(sound.gameObject);
        var buzzer=GetOrAdd<PMGStartupBuzzer>(sound.gameObject);
        Undo.RecordObject(buzzer,"Assign startup buzzer");cell.startupBuzzer=buzzer;
        var clips=AssetDatabase.FindAssets("PMG_StartupBuzzer t:AudioClip");
        if(clips.Length==1)buzzer.startupBuzzer=AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(clips[0]));
        foreach(var obj in new Object[]{cell,bridge,adapter,display,buzzer,program,motion,oldE,oldR,beacon,batch,catalog})Changed(obj);
        EditorSceneManager.MarkSceneDirty(cell.gameObject.scene);
        Undo.CollapseUndoOperations(group);
        foreach(var c in new Component[]{program,motion,model,batch,catalog,oldE,oldR,beacon})
            if(!c.gameObject.activeInHierarchy)
                Debug.LogWarning("[PMG] Bound inactive object: "+ScenePath(c)+
                    ". For runtime operation, keep robot/catalog/batch and beacon logic active. Do not reactivate old guard meshes just to activate the beacon.",c);
        if(!beacon.enabled) Debug.LogWarning("[PMG] RobotBeaconController is disabled; enable its component (not the old mesh hierarchy).",beacon);
        Debug.Log("[PMG] Connected. Keep the existing RobotBeaconController ACTIVE; disable only its old meshes and RailingBeaconLock. Check wiring in the Inspector and save the scene.",cell);
    }
}
