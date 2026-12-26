using UnityEngine;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Events;
using UnityEngine.Rendering;
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;

namespace PEETA.ProtectionMachineGuards.Editor
{
    public static class PEETACellEditor
    {
        private const string BasePath = "Assets/Prefabs/ProtectionMachineGuards/ProtectionMachineGuards";
        private const string PrefabPath = BasePath + "/Generated/ProtectionMachineGuards.prefab";
        [Serializable] private class CellData { public Node[] nodes; public Mat[] materials; }
        [Serializable] private class Node { public string name, parent; public float[] position, rotation, scale; public Geometry mesh; }
        [Serializable] private class Geometry { public string vertices, indices; public int vertexCount; public int[] subCounts; public string[] materials; }
        [Serializable] private class Mat { public string name; public float[] color; public float metallic, smoothness, emission; }
        private static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        private static Quaternion Q(float[] a) => new Quaternion(a[0], a[1], a[2], a[3]);
        private static Color C(float[] a) => new Color(a[0], a[1], a[2], a[3]);
        private static bool IsLamp(string s) => s == "PEETA_TowerRed" || s == "PEETA_TowerAmber" || s == "PEETA_TowerGreen";

        [MenuItem("Tools/ProtectionMachineGuards/2 - Check Prefab")]
        public static void Check()
        {
            GameObject root = SelectedPrefab();
            if (!root) { Debug.LogError("PEETA: prefab not found. Use Tools > ProtectionMachineGuards > 1 - Generate Prefab."); return; }
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            var missing = filters.Where(f => !f.sharedMesh || f.sharedMesh.vertexCount == 0).ToArray();
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            var badMaterials = renderers.Where(r => r.sharedMaterials.Any(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader")).ToArray();
            int colliders = root.GetComponentsInChildren<BoxCollider>(true).Length;
            var controller = root.GetComponent<PEETACellController>();
            var inputs = root.GetComponentsInChildren<PEETACellInput>(true);
            if (filters.Length != 145 || missing.Length != 0 || badMaterials.Length != 0 || colliders != 38 || !controller || !controller.doorPivot || inputs.Length != 5)
                Debug.LogError($"PEETA check: meshes={filters.Length}, missing={missing.Length}, material errors={badMaterials.Length}, colliders={colliders}, inputs={inputs.Length}. Check URP installation; rebuild if needed.", root);
            else Debug.Log($"PEETA check passed: {filters.Length} meshes, {colliders} box colliders, {inputs.Length} input commands. Verify gameplay in your scene.",root);
            Selection.activeObject = root; EditorGUIUtility.PingObject(root);
        }
        private static GameObject SelectedPrefab()
        {
            GameObject selected=Selection.activeObject as GameObject;
            if (selected && EditorUtility.IsPersistent(selected) && AssetDatabase.GetAssetPath(selected).EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && selected.GetComponent<PEETACellController>()) return selected;
            var first = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (first) return first;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[]{BasePath}))
            {
                var candidate=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate && candidate.GetComponent<PEETACellController>()) return candidate;
            }
            return null;
        }
        [MenuItem("Tools/ProtectionMachineGuards/3 - Enable XR Interaction")]
        public static void EnableXR()
        {
            GameObject asset = SelectedPrefab();
            if (!asset) { Debug.LogError("PEETA: select the Safety Cell prefab first."); return; }
            Type xr = FindXR();
            if (xr == null) { Debug.LogWarning("PEETA: XR Interaction Toolkit not found. Install/enable your project's XRI package, then run this command again. No dependencies were modified."); return; }
            string path=AssetDatabase.GetAssetPath(asset);
            GameObject root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                int count=BindXR(root,xr);
                PrefabUtility.SaveAsPrefabAsset(root,path,out bool success);
                if (!success) throw new InvalidOperationException("Could not save XR bindings.");
                Debug.Log($"PEETA: XR interaction wired for {count} commands. Use an existing XR Interaction Manager and ray/direct interactors in your scene.",asset);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static Type FindXR()
        {
            foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t=a.GetType("UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable",false) ?? a.GetType("UnityEngine.XR.Interaction.Toolkit.XRSimpleInteractable",false);
                if(t!=null) return t;
            }
            return null;
        }
        private static int BindXR(GameObject root, Type xr)
        {
            int count=0;
            foreach(var input in root.GetComponentsInChildren<PEETACellInput>(true))
            {
                Component component=input.GetComponent(xr) ?? input.gameObject.AddComponent(xr);
                if(!(xr.GetProperty("selectEntered")?.GetValue(component) is UnityEventBase e)) throw new InvalidOperationException("XRI selectEntered unavailable in this version.");
                if(xr.GetProperty("colliders")?.GetValue(component) is IList colliders)
                { colliders.Clear(); colliders.Add(input.GetComponent<BoxCollider>()); }
                bool wired=false;
                for(int i=0;i<e.GetPersistentEventCount();i++) if(e.GetPersistentTarget(i)==input && e.GetPersistentMethodName(i)==nameof(PEETACellInput.Interact)) wired=true;
                if(!wired) UnityEventTools.AddVoidPersistentListener(e,input.Interact);
                input.enableDesktopClick=false;
                EditorUtility.SetDirty(component); EditorUtility.SetDirty(input); count++;
            }
            return count;
        }
        [MenuItem("Tools/ProtectionMachineGuards/1 - Generate Prefab")]
        public static void Rebuild()
        {
            var source=AssetDatabase.LoadAssetAtPath<TextAsset>(BasePath+"/Source/CellData.json");
            if(!source) { Debug.LogError("PEETA: source JSON missing. Import all files in the package."); return; }
            Shader shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader) { Debug.LogError("PEETA: URP Lit shader missing. This asset targets Unity 6 URP."); return; }
            CellData data=JsonUtility.FromJson<CellData>(source.text);
            if (data == null || data.nodes == null || data.materials == null || data.nodes.Length != 251) { Debug.LogError("ProtectionMachineGuards: source JSON invalid or incomplete."); return; }
            string folder=AssetDatabase.GenerateUniqueAssetPath(BasePath+"/Generated");
            AssetDatabase.CreateFolder(BasePath,Path.GetFileName(folder));
            AssetDatabase.CreateFolder(folder,"Meshes"); AssetDatabase.CreateFolder(folder,"Materials");
            var mats=new Dictionary<string,Material>(); var objects=new Dictionary<string,GameObject>();
            GameObject root=null;
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach(var m in data.materials)
                {
                    var material=new Material(shader) {name=m.name}; Color color=C(m.color);
                    material.SetColor("_BaseColor",color); material.SetFloat("_Metallic",m.metallic); material.SetFloat("_Smoothness",m.smoothness);
                    if(IsLamp(m.name) || m.emission>0f) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",IsLamp(m.name)?Color.black:color*m.emission); material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive; }
                    AssetDatabase.CreateAsset(material,$"{folder}/Materials/{m.name}.mat"); mats.Add(m.name,material);
                }
                foreach(var node in data.nodes)
                {
                    var go=new GameObject(node.name);
                    SceneManager.MoveGameObjectToScene(go, previewScene);
                    objects.Add(node.name,go);
                }
                foreach(var node in data.nodes)
                {
                    GameObject go=objects[node.name];
                    if(!string.IsNullOrEmpty(node.parent)) go.transform.SetParent(objects[node.parent].transform,false); else root=go;
                    go.transform.localPosition=V(node.position); go.transform.localRotation=Q(node.rotation); go.transform.localScale=V(node.scale);
                    if(node.name.StartsWith("COL_",StringComparison.Ordinal)) { var collider=go.AddComponent<BoxCollider>(); collider.center=Vector3.zero; collider.size=Vector3.one; }
                    if(node.mesh!=null && node.mesh.vertexCount>0)
                    {
                        Mesh mesh=MakeMesh(node.name,node.mesh); AssetDatabase.CreateAsset(mesh,$"{folder}/Meshes/{node.name}.asset");
                        go.AddComponent<MeshFilter>().sharedMesh=mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterials=node.mesh.materials.Select(n=>mats[n]).ToArray();
                    }
                }
                Setup(root,objects);
                root.name="ProtectionMachineGuards";
                string path=folder+"/ProtectionMachineGuards.prefab";
                GameObject prefab=PrefabUtility.SaveAsPrefabAsset(root,path,out bool success);
                if(!success || !prefab) throw new InvalidOperationException("Prefab save failed.");
                AssetDatabase.SaveAssets(); Selection.activeObject=prefab; EditorGUIUtility.PingObject(prefab);
                Debug.Log("ProtectionMachineGuards generated using Unity native APIs: "+path,prefab);
            }
            catch(Exception e) { Debug.LogException(e); }
            finally
            {
                if(root) UnityEngine.Object.DestroyImmediate(root);
                foreach(var go in objects.Values) if(go) UnityEngine.Object.DestroyImmediate(go);
                if(previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }
        private static Mesh MakeMesh(string name, Geometry data)
        {
            byte[] v=Convert.FromBase64String(data.vertices), i=Convert.FromBase64String(data.indices);
            Vector3[] positions=new Vector3[data.vertexCount], normals=new Vector3[data.vertexCount]; Vector2[] uv=new Vector2[data.vertexCount];
            for(int j=0;j<data.vertexCount;j++) { int k=j*32; positions[j]=new Vector3(BitConverter.ToSingle(v,k),BitConverter.ToSingle(v,k+4),BitConverter.ToSingle(v,k+8)); normals[j]=new Vector3(BitConverter.ToSingle(v,k+12),BitConverter.ToSingle(v,k+16),BitConverter.ToSingle(v,k+20)); uv[j]=new Vector2(BitConverter.ToSingle(v,k+24),BitConverter.ToSingle(v,k+28)); }
            Mesh mesh=new Mesh {name=name,indexFormat=IndexFormat.UInt16,vertices=positions,normals=normals,uv=uv,subMeshCount=data.subCounts.Length};
            int offset=0;
            for(int s=0;s<data.subCounts.Length;s++) { int[] indexes=new int[data.subCounts[s]]; for(int j=0;j<indexes.Length;j++) indexes[j]=BitConverter.ToUInt16(i,(offset+j)*2); mesh.SetTriangles(indexes,s,false); offset+=indexes.Length; }
            mesh.RecalculateBounds(); return mesh;
        }
        private static void Setup(GameObject root, Dictionary<string,GameObject> o)
        {
            Transform T(string n)=>o[n].transform;
            var c=root.AddComponent<PEETACellController>(); c.doorPivot=T("DOOR_Pivot");
            c.redLens=o["LIGHT_Red"].GetComponent<Renderer>(); c.amberLens=o["LIGHT_Amber"].GetComponent<Renderer>(); c.greenLens=o["LIGHT_Green"].GetComponent<Renderer>();
            c.screenAnchor=T("ANCHOR_HMI_Canvas"); c.screenAnchor.localRotation=Quaternion.identity;
            c.previewStatus=o["PREVIEW_Status"]; c.previewStatusPosition=T("PREVIEW_Status");
            var canvasGo=new GameObject("HMI_WorldCanvas",typeof(RectTransform),typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasGo,root.scene);
            var rect=canvasGo.GetComponent<RectTransform>(); rect.SetParent(c.screenAnchor,false); rect.localPosition=Vector3.zero; rect.localRotation=Quaternion.identity; rect.localScale=Vector3.one*.0004443f; rect.sizeDelta=new Vector2(1024,565);
            canvasGo.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var door=o["COL_DoorHandle"].AddComponent<PEETACellInput>(); door.controller=c; door.command=PEETACellInput.Command.Door;
            foreach(string k in new[]{"Start","Stop","Reset","EStop"})
            {
                var input=o["COL_BTN_"+k].AddComponent<PEETACellInput>(); input.controller=c;
                input.command=k=="EStop"?PEETACellInput.Command.Emergency:(PEETACellInput.Command)Enum.Parse(typeof(PEETACellInput.Command),k);
                input.movingPart=T("BTN_"+k+"_Moving"); input.releasedAnchor=T("ANCHOR_BTN_"+k); input.pressedAnchor=T("ANCHOR_BTN_"+k+"_Pressed");
                if(k=="EStop") c.emergencyInput=input;
            }
        }
    }
}
