using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

/// <summary>Creates modular, editable URP prefabs for the P.E.E.T.A. virtual cell.
/// All geometry is original; floor markings are visual only and never become XR colliders.
/// </summary>
public static class PEETAIndustrialEnvironmentEditor
{
    private const string Menu="Tools/PEETA Industrial Environment/";
    private const string LayoutName="PEETAIndustrialEnvironment_Layout";
    private static string basePath, genPath, materialPath, meshPath, prefabPath;
    private static Shader lit;
    private static Material yellow, steel, steelLight, dark, rubber, stainless, screw, cable, paintWalk, paintWalkCorner, paintWalkConnector, paintOperator, paintClear,
        signRobot, signAuthorized, signElectrical, cabinetLabel, nameplate, epoxy;

    private static bool Locate()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("[PEETA Environment] Exit Play Mode first."); return false; }
        string[] paths=AssetDatabase.FindAssets("PEETAIndustrialEnvironmentEditor").Select(AssetDatabase.GUIDToAssetPath)
            .Where(p=>p.EndsWith("/PEETAIndustrialEnvironmentEditor.cs",StringComparison.Ordinal)).ToArray();
        if(paths.Length!=1)
        { Debug.LogError("[PEETA Environment] Expected one Editor/PEETAIndustrialEnvironmentEditor.cs in Assets. Remove duplicate copies.");return false; }
        basePath=Path.GetDirectoryName(Path.GetDirectoryName(paths[0])).Replace("\\","/");
        genPath=basePath+"/Generated";materialPath=genPath+"/Materials";meshPath=genPath+"/Meshes";prefabPath=genPath+"/Prefabs";
        lit=Shader.Find("Universal Render Pipeline/Lit");
        if(!lit){Debug.LogError("[PEETA Environment] URP Lit shader missing. This kit is for Unity 6 URP.");return false;}
        if(!AssetDatabase.IsValidFolder(basePath+"/Art"))
        {Debug.LogError("[PEETA Environment] Art folder missing beside Editor. Copy the complete package folder.");return false;}
        EnsureFolder(basePath,"Generated");
        EnsureFolder(genPath,"Materials");EnsureFolder(genPath,"Meshes");EnsureFolder(genPath,"Prefabs");
        return true;
    }
    private static void EnsureFolder(string parent,string name)
    { if(!AssetDatabase.IsValidFolder(parent+"/"+name)) AssetDatabase.CreateFolder(parent,name); }

    private static Texture2D Texture(string name,bool repeating=false,bool normal=false,bool cut=false)
    {
        string path=basePath+"/Art/"+name+".png";
        var imp=AssetImporter.GetAtPath(path) as TextureImporter;
        if(!imp) throw new InvalidOperationException("Missing texture: "+path);
        TextureImporterType type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        TextureWrapMode wrap=repeating?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
        int max=name=="Nameplate_PEETA"?2048:1024;
        bool dirty=imp.textureType!=type||imp.wrapMode!=wrap||!imp.mipmapEnabled||
            imp.filterMode!=FilterMode.Trilinear||imp.anisoLevel!=4||imp.npotScale!=TextureImporterNPOTScale.None||
            imp.maxTextureSize!=max||imp.alphaIsTransparency!=cut||imp.mipMapsPreserveCoverage!=cut;
        if(dirty)
        {
            imp.textureType=type;
            imp.wrapMode=wrap;imp.mipmapEnabled=true;imp.mipMapsPreserveCoverage=cut;
            if(cut) imp.alphaTestReferenceValue=.45f;
            imp.filterMode=FilterMode.Trilinear;imp.anisoLevel=4;
            imp.npotScale=TextureImporterNPOTScale.None;imp.maxTextureSize=max;imp.alphaIsTransparency=cut;
            imp.textureCompression=TextureImporterCompression.CompressedHQ;
            if(!normal) imp.sRGBTexture=true;
            imp.SaveAndReimport();
        }
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!t) throw new InvalidOperationException("Could not load texture "+path);
        return t;
    }
    private static Color C(byte r,byte g,byte b) => new Color32(r,g,b,255);
    private static Material Mat(string name,Color color,float metallic,float smoothness,Texture2D tex=null,bool cut=false)
    {
        string path=materialPath+"/"+name+".mat";var existing=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(existing) return existing; // do not overwrite the user's adjustments on repeated generation
        var mat=new Material(lit){name=name};
        mat.SetColor("_BaseColor",color); mat.SetFloat("_Metallic",metallic);mat.SetFloat("_Smoothness",smoothness);
        if(tex)mat.SetTexture("_BaseMap",tex);
        if(cut)
        {
            mat.SetFloat("_AlphaClip",1f);mat.SetFloat("_Cutoff",.45f);mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType","TransparentCutout");mat.renderQueue=(int)RenderQueue.AlphaTest;
        }
        AssetDatabase.CreateAsset(mat,path);return mat;
    }
    private static void Materials()
    {
        var floorCol=Texture("Epoxy_BaseColor",true);
        var floorNormal=Texture("Epoxy_Normal",true,true);
        epoxy=Mat("MAT_EpoxyFloor",Color.white,0f,.26f,floorCol);
        // Texture and normal map are original seamless assets; no change to imported floor mesh.
        if(!epoxy.IsKeywordEnabled("_NORMALMAP") || epoxy.GetTexture("_BumpMap")==null)
        {
            epoxy.SetTexture("_BumpMap",floorNormal);epoxy.SetFloat("_BumpScale",.28f);epoxy.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(epoxy);
        }
        yellow=Mat("MAT_SafetyYellowPaint",C(228,184,30),0f,.22f);
        steel=Mat("MAT_PowderCoatedCabinet",C(167,176,179),.12f,.29f);
        steelLight=Mat("MAT_CabinetDoor",C(195,202,203),.1f,.32f);
        dark=Mat("MAT_Graphite",C(46,57,62),.1f,.25f);
        rubber=Mat("MAT_RubberSeal",C(24,28,30),0f,.18f);
        stainless=Mat("MAT_GalvanizedSteel",C(154,165,170),.72f,.42f);
        screw=Mat("MAT_SteelHardware",C(98,109,115),.82f,.40f);
        cable=Mat("MAT_CableBlack",C(36,41,43),0f,.21f);
        paintWalk=Mat("MAT_PaintWalkway",Color.white,0f,.19f,Texture("Paint_Walkway"));
        paintWalkCorner=Mat("MAT_PaintWalkwayCorner",Color.white,0f,.19f,Texture("Paint_WalkwayCorner"));
        paintWalkConnector=Mat("MAT_PaintWalkwayConnector",Color.white,0f,.19f,Texture("Paint_WalkwayConnector"));
        paintOperator=Mat("MAT_PaintOperator",Color.white,0f,.18f,Texture("Paint_Operator",false,false,true),true);
        paintClear=Mat("MAT_PaintKeepClear",Color.white,0f,.18f,Texture("Paint_KeepClear",false,false,true),true);
        signRobot=Mat("MAT_SignAutomaticRobot",Color.white,.02f,.24f,Texture("Sign_AutomaticRobot"));
        signAuthorized=Mat("MAT_SignAuthorized",Color.white,.02f,.24f,Texture("Sign_Authorized"));
        signElectrical=Mat("MAT_SignElectrical",Color.white,.02f,.24f,Texture("Sign_Electrical"));
        cabinetLabel=Mat("MAT_CabinetLabel",Color.white,0f,.25f,Texture("Cabinet_Label"));
        nameplate=Mat("MAT_NameplatePEETA",Color.white,.16f,.32f,Texture("Nameplate_PEETA"));
    }

    // One mesh per material group. Shared material/mesh assets keep the modular prefabs lightweight in VR.
    private sealed class MeshMaker
    {
        public readonly List<Vector3> v=new List<Vector3>();
        public readonly List<Vector3> normals=new List<Vector3>();
        public readonly List<Vector2> uv=new List<Vector2>();
        public readonly List<int> tri=new List<int>();
        private int Add(Vector3 p,Vector3 n,Vector2 u)
        {int i=v.Count;v.Add(p);normals.Add(n);uv.Add(u);return i;}
        public void Floor(float width,float depth,Vector3 center)
        {
            int o=v.Count;float x=width*.5f,z=depth*.5f;
            Add(center+new Vector3(-x,0,-z),Vector3.up,new Vector2(0,0));
            Add(center+new Vector3(-x,0,z),Vector3.up,new Vector2(0,1));
            Add(center+new Vector3(x,0,z),Vector3.up,new Vector2(1,1));
            Add(center+new Vector3(x,0,-z),Vector3.up,new Vector2(1,0));
            tri.AddRange(new[]{o,o+1,o+2,o,o+2,o+3});
        }
        public void Front(float width,float height,Vector3 center)
        {
            int o=v.Count;float x=width*.5f,y=height*.5f;
            Add(center+new Vector3(-x,-y,0),Vector3.back,new Vector2(0,0));
            Add(center+new Vector3(x,-y,0),Vector3.back,new Vector2(1,0));
            Add(center+new Vector3(x,y,0),Vector3.back,new Vector2(1,1));
            Add(center+new Vector3(-x,y,0),Vector3.back,new Vector2(0,1));
            tri.AddRange(new[]{o,o+2,o+1,o,o+3,o+2});
        }
        // Rounded box surface: rounded projection of a regular cube-face grid.
        // The small chamfers and continuous normals catch light like folded metal edges.
        public void Box(Vector3 center,Vector3 size,float bevel)
        {
            Vector3 h=size*.5f;
            float b=Mathf.Clamp(bevel,.0001f,Mathf.Min(h.x,Mathf.Min(h.y,h.z))*.95f);
            Vector3 inner=h-Vector3.one*b;
            Face(center, h,inner,b,Vector3.right,Vector3.back,Vector3.up);
            Face(center, h,inner,b,Vector3.left,Vector3.forward,Vector3.up);
            Face(center, h,inner,b,Vector3.up,Vector3.right,Vector3.back);
            Face(center, h,inner,b,Vector3.down,Vector3.right,Vector3.forward);
            Face(center, h,inner,b,Vector3.forward,Vector3.right,Vector3.up);
            Face(center, h,inner,b,Vector3.back,Vector3.left,Vector3.up);
        }
        private float Ext(Vector3 h,Vector3 axis)
        {return Vector3.Dot(h,new Vector3(Mathf.Abs(axis.x),Mathf.Abs(axis.y),Mathf.Abs(axis.z)));}
        private float[] Steps(float h,float b)
        {return new[]{-h,-h+b*.5f,-h+b,h-b,h-b*.5f,h};}
        private void Face(Vector3 c,Vector3 h,Vector3 inner,float b,Vector3 n,Vector3 u,Vector3 w)
        {
            float hu=Ext(h,u),hw=Ext(h,w),hn=Ext(h,n);var us=Steps(hu,b);var ws=Steps(hw,b);
            int o=v.Count;
            for(int j=0;j<ws.Length;j++)for(int i=0;i<us.Length;i++)
            {
                Vector3 p=n*hn+u*us[i]+w*ws[j];
                Vector3 q=new Vector3(Mathf.Clamp(p.x,-inner.x,inner.x),Mathf.Clamp(p.y,-inner.y,inner.y),Mathf.Clamp(p.z,-inner.z,inner.z));
                Vector3 nn=(p-q).normalized;
                Add(c+q+nn*b,nn,new Vector2(us[i]/(2f*hu)+.5f,ws[j]/(2f*hw)+.5f));
            }
            int k=us.Length;
            bool reverse=Vector3.Dot(Vector3.Cross(u,w),n)<0f;
            for(int j=0;j<ws.Length-1;j++)for(int i=0;i<k-1;i++)
            {
                int a=o+j*k+i,e=a+1,f=a+k+1,g=a+k;
                if(reverse) tri.AddRange(new[]{a,f,e,a,g,f});else tri.AddRange(new[]{a,e,f,a,f,g});
            }
        }
        public void Cylinder(Vector3 center,Vector3 axis,float radius,float length,int sides=12)
        {
            axis=axis.normalized;Vector3 u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
            Vector3 w=Vector3.Cross(axis,u);
            int o=v.Count;
            for(int i=0;i<=sides;i++)
            {
                float a=i*Mathf.PI*2f/sides;Vector3 radial=u*Mathf.Cos(a)+w*Mathf.Sin(a);
                Add(center+radial*radius-axis*length*.5f,radial,new Vector2((float)i/sides,0));
                Add(center+radial*radius+axis*length*.5f,radial,new Vector2((float)i/sides,1));
            }
            for(int i=0;i<sides;i++)
            {int a=o+2*i;tri.AddRange(new[]{a,a+2,a+3,a,a+3,a+1});}
            foreach(int sign in new[]{-1,1})
            {
                Vector3 nc=axis*sign, cc=center+nc*length*.5f;int mid=Add(cc,nc,new Vector2(.5f,.5f));
                for(int i=0;i<=sides;i++)
                {
                    float a=i*Mathf.PI*2f/sides,cs=Mathf.Cos(a),sn=Mathf.Sin(a);
                    Add(cc+(u*cs+w*sn)*radius,nc,new Vector2(.5f+cs*.5f,.5f+sn*.5f));
                }
                for(int i=0;i<sides;i++)
                {if(sign>0)tri.AddRange(new[]{mid,mid+i+1,mid+i+2});else tri.AddRange(new[]{mid,mid+i+2,mid+i+1});}
            }
        }
        public Mesh ToMesh(string name)
        {
            var m=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(v);m.SetNormals(normals);m.SetUVs(0,uv);m.SetTriangles(tri,0);
            m.RecalculateTangents();m.RecalculateBounds();return m;
        }
    }

    private sealed class Builder
    {
        public readonly GameObject root;
        private readonly Dictionary<Material,MeshMaker> groups=new Dictionary<Material,MeshMaker>();
        private readonly bool flat;
        public Builder(string name,bool flat=false){root=new GameObject(name);this.flat=flat;}
        private MeshMaker Group(Material mat)
        {if(!groups.TryGetValue(mat,out var g)){g=new MeshMaker();groups.Add(mat,g);}return g;}
        public void Box(Material mat,Vector3 pos,Vector3 size,float bevel=.003f) => Group(mat).Box(pos,size,bevel);
        public void Cylinder(Material mat,Vector3 pos,Vector3 axis,float radius,float length,int sides=12)=>Group(mat).Cylinder(pos,axis,radius,length,sides);
        public void Floor(Material mat,float w,float d) => Group(mat).Floor(w,d,Vector3.zero);
        public void Front(Material mat,float w,float h,Vector3 pos) => Group(mat).Front(w,h,pos);
        public void Finish()
        {
            foreach(var pair in groups)
            {
                string name=root.name+"_"+pair.Key.name;
                string path=meshPath+"/"+name+".asset";
                Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh){mesh=pair.Value.ToMesh(name);AssetDatabase.CreateAsset(mesh,path);}
                GameObject child=new GameObject(pair.Key.name,typeof(MeshFilter),typeof(MeshRenderer));
                child.transform.SetParent(root.transform,false);
                child.GetComponent<MeshFilter>().sharedMesh=mesh;
                var rend=child.GetComponent<MeshRenderer>();rend.sharedMaterial=pair.Key;
                if(flat){rend.shadowCastingMode=ShadowCastingMode.Off;rend.receiveShadows=true;}
            }
        }
    }

    private static void Make(string name,Action<Builder> setup,bool flat=false)
    {
        string path=prefabPath+"/"+name+".prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path)) return;
        var b=new Builder(name,flat);
        try
        {
            setup(b);b.Finish();
            PrefabUtility.SaveAsPrefabAsset(b.root,path,out bool success);
            if(!success)throw new InvalidOperationException("Could not save "+path);
        }
        finally { Object.DestroyImmediate(b.root); }
    }

    private static void Plate(Builder b,float w,float h,Material face,Vector3 center)
    {
        // Negative Z is the visible front. Plate body is 9 mm thick with mounted hardware.
        b.Box(stainless,center,new Vector3(w,h,.009f),.0025f);
        b.Front(face,w-.010f,h-.010f,center+Vector3.back*.0060f);
        foreach(float x in new[]{-w*.5f+.014f,w*.5f-.014f})
        foreach(float y in new[]{-h*.5f+.014f,h*.5f-.014f})
        {
            b.Cylinder(screw,center+new Vector3(x,y,-.006f),Vector3.forward,.0044f,.004f,12);
            b.Box(dark,center+new Vector3(x,y,-.0082f),new Vector3(.006f,.0009f,.0008f),.0002f);
        }
        // Small mounting feet on the rear.
        foreach(float x in new[]{-w*.34f,w*.34f})
            b.Box(stainless,center+new Vector3(x,0,.009f),new Vector3(.024f,h*.65f,.012f),.0015f);
    }

    private static void Cabinet(Builder b)
    {
        const float w=.82f,h=1.76f,d=.40f;
        b.Box(dark,new Vector3(0,.05f,0),new Vector3(.78f,.10f,.36f),.008f);
        b.Box(steel,new Vector3(0,.10f+h*.5f,0),new Vector3(w,h,d),.012f);
        b.Box(rubber,new Vector3(0,.98f,-.206f),new Vector3(.777f,1.682f,.018f),.006f);
        b.Box(steelLight,new Vector3(0,.98f,-.224f),new Vector3(.762f,1.667f,.039f),.006f);
        b.Box(dark,new Vector3(0,.197f,-.246f),new Vector3(.69f,.016f,.007f),.002f);
        b.Box(dark,new Vector3(0,1.77f,-.246f),new Vector3(.69f,.011f,.006f),.002f);
        // Robust hinges, lock body and standing handle.
        foreach(float y in new[]{.42f,1.52f})
        {
            b.Box(stainless,new Vector3(-.386f,y,-.235f),new Vector3(.034f,.096f,.038f),.003f);
            b.Cylinder(screw,new Vector3(-.39f,y,-.257f),Vector3.up,.011f,.08f,12);
        }
        b.Box(dark,new Vector3(.307f,1.045f,-.252f),new Vector3(.055f,.205f,.023f),.007f);
        b.Box(stainless,new Vector3(.307f,1.045f,-.281f),new Vector3(.023f,.133f,.043f),.006f);
        foreach(float y in new[]{.994f,1.096f}) b.Box(stainless,new Vector3(.307f,y,-.265f),new Vector3(.025f,.022f,.041f),.004f);
        b.Cylinder(screw,new Vector3(.307f,.916f,-.268f),Vector3.forward,.014f,.012f,16);
        b.Box(dark,new Vector3(.307f,.916f,-.275f),new Vector3(.003f,.013f,.001f),.0003f);
        // Recessed ventilation grille and thin horizontal louvers.
        b.Box(rubber,new Vector3(-.12f,.40f,-.253f),new Vector3(.33f,.23f,.016f),.004f);
        for(int i=0;i<9;i++)
            b.Box(stainless,new Vector3(-.12f,.306f+i*.023f,-.268f),new Vector3(.302f,.008f,.016f),.002f);
        // Reusable labels, inset in front door.
        b.Front(cabinetLabel,.48f,.15f,new Vector3(-.035f,1.595f,-.2465f));
        b.Front(signElectrical,.275f,.20625f,new Vector3(-.035f,1.28f,-.2465f));
        // Bolts on the plinth and connection glands at the side.
        foreach(float x in new[]{-.31f,.31f}) b.Cylinder(screw,new Vector3(x,.052f,-.185f),Vector3.forward,.009f,.009f,12);
        foreach(float z in new[]{-.105f,0f,.105f})
        foreach(float side in new[]{-1f,1f})
        {
            b.Cylinder(stainless,new Vector3(side*.419f,.22f,z),Vector3.right,.028f,.023f,12);
            b.Cylinder(cable,new Vector3(side*.438f,.22f,z),Vector3.right,.017f,.025f,12);
        }
        var box=b.root.AddComponent<BoxCollider>();box.center=new Vector3(0,.93f,0);box.size=new Vector3(.84f,1.86f,.45f);
    }

    private static void Tray(Builder b)
    {
        // One metre open galvanized tray, local Z direction, bottom at Y=0.
        b.Box(stainless,new Vector3(-.105f,.040f,0),new Vector3(.022f,.08f,1f),.002f);
        b.Box(stainless,new Vector3(.105f,.040f,0),new Vector3(.022f,.08f,1f),.002f);
        b.Box(stainless,new Vector3(-.09f,.008f,0),new Vector3(.04f,.016f,1f),.002f);
        b.Box(stainless,new Vector3(.09f,.008f,0),new Vector3(.04f,.016f,1f),.002f);
        for(int i=0;i<14;i++)
            b.Box(stainless,new Vector3(0,.012f,-.47f+i*.072f),new Vector3(.184f,.016f,.018f),.002f);
        foreach(float x in new[]{-.052f,0f,.052f})b.Cylinder(cable,new Vector3(x,.030f,0),Vector3.forward,.013f,1f,10);
        foreach(float z in new[]{-.37f,.37f})
        {
            b.Box(dark,new Vector3(0,-.045f,z),new Vector3(.25f,.028f,.045f),.003f);
            b.Box(stainless,new Vector3(-.092f,-.022f,z),new Vector3(.027f,.045f,.030f),.002f);
            b.Box(stainless,new Vector3(.092f,-.022f,z),new Vector3(.027f,.045f,.030f),.002f);
        }
    }
    private static void Duct(Builder b)
    {
        b.Box(stainless,new Vector3(0,.039f,0),new Vector3(.16f,.078f,1f),.004f);
        b.Box(steelLight,new Vector3(0,.083f,0),new Vector3(.174f,.016f,1f),.003f);
        foreach(float z in new[]{-.47f,.47f})
        {
            b.Box(dark,new Vector3(0,.093f,z),new Vector3(.157f,.003f,.007f),.0007f);
            foreach(float x in new[]{-.063f,.063f})b.Cylinder(screw,new Vector3(x,.095f,z-.015f),Vector3.up,.004f,.003f,10);
        }
    }
    private static void Riser(Builder b)
    {
        b.Box(stainless,new Vector3(0,.30f,0),new Vector3(.16f,.60f,.078f),.005f);
        b.Box(steelLight,new Vector3(0,.30f,-.046f),new Vector3(.174f,.60f,.016f),.003f);
        foreach(float y in new[]{.035f,.565f})b.Box(dark,new Vector3(0,y,-.055f),new Vector3(.16f,.008f,.003f),.0007f);
    }
    private static void Elbow(Builder b)
    {
        // Closed right-angle cable duct joining +Z and +X legs, centred at the elbow.
        b.Box(stainless,new Vector3(0,.039f,.12f),new Vector3(.16f,.078f,.25f),.004f);
        b.Box(stainless,new Vector3(.12f,.039f,0),new Vector3(.25f,.078f,.16f),.004f);
        b.Box(steelLight,new Vector3(.04f,.083f,.04f),new Vector3(.254f,.016f,.254f),.003f);
        b.Box(steelLight,new Vector3(0,.083f,.18f),new Vector3(.174f,.016f,.13f),.003f);
        b.Box(steelLight,new Vector3(.18f,.083f,0),new Vector3(.13f,.016f,.174f),.003f);
    }

    private static bool Generate(bool select)
    {
        if(!Locate())return false;
        try
        {
            Materials();
            Make("FloorLine_Yellow_1m",b=>b.Floor(yellow,.08f,1f),true);
            Make("Walkway_1p10x2m",b=>b.Floor(paintWalk,1.10f,2f),true);
            Make("Walkway_Corner90_1p10m",b=>b.Floor(paintWalkCorner,1.10f,1.10f),true);
            Make("Walkway_Connector_1p10x1m",b=>b.Floor(paintWalkConnector,1.10f,1f),true);
            Make("OperatorZone_1p10x1m",b=>b.Floor(paintOperator,1.10f,1f),true);
            Make("DoorKeepClear_1p20x1p25m",b=>b.Floor(paintClear,1.20f,1.25f),true);
            Make("Sign_AutomaticRobot",b=>Plate(b,.36f,.27f,signRobot,new Vector3(0,0,0)));
            Make("Sign_Authorized",b=>Plate(b,.32f,.24f,signAuthorized,new Vector3(0,0,0)));
            Make("Sign_Electrical",b=>Plate(b,.28f,.21f,signElectrical,new Vector3(0,0,0)));
            Make("Nameplate_PEETA",b=>Plate(b,.90f,.24f,nameplate,new Vector3(0,0,0)));
            Make("ElectricalCabinet_EC01",Cabinet);
            Make("CableTray_Open_1m",Tray);
            Make("CableDuct_Closed_1m",Duct);
            Make("CableRiser_0p6m",Riser);
            Make("CableDuct_Elbow90",Elbow);
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            if(select){Selection.activeObject=AssetDatabase.LoadAssetAtPath<DefaultAsset>(prefabPath);EditorGUIUtility.PingObject(Selection.activeObject);}
            Debug.Log("[PEETA Environment] 15 modular prefabs and URP materials ready under "+genPath+". Existing generated assets not overwritten.");
            return true;
        }
        catch(Exception ex){Debug.LogError("[PEETA Environment] Generation stopped: "+ex);return false;}
    }

    [MenuItem(Menu+"1 - Generate modular prefabs")]
    private static void GenerateMenu(){Generate(true);}

    // Apply the visual surfacing independently of the layout. No collider, mesh, transform,
    // teleportation component or original material asset is edited.
    [MenuItem(Menu+"2 - Apply epoxy to selected floor")]
    private static void ApplyFloor()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var selected=Selection.activeGameObject;
        var renderer=selected?selected.GetComponent<MeshRenderer>():null;
        if(!renderer||EditorUtility.IsPersistent(renderer)||renderer.sharedMaterials.Length!=1)
        {Debug.LogError("[PEETA Environment] Select the floor GameObject with a single MeshRenderer material in the Hierarchy (e.g. Pavimento_Produzione).");return;}
        if(!Locate())return;
        if(!EditorUtility.DisplayDialog("PEETA – Epoxy Floor",
            "Apply the epoxy material to "+selected.name+"? Only the MeshRenderer material is replaced. Geometry, collider and teleportation settings remain unchanged.",
            "Apply","Cancel"))return;
        try
        {
            Materials();
            string clean=string.Concat(selected.name.Select(c=>char.IsLetterOrDigit(c)||c=='_'?c:'_'));
            string path=materialPath+"/Epoxy_"+clean+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(epoxy){name="Epoxy_"+clean};AssetDatabase.CreateAsset(mat,path);}
            Vector2 tile=FloorUVTiling(renderer,2.0f);
            Undo.RecordObject(renderer,"PEETA epoxy floor");
            Undo.RecordObject(mat,"PEETA epoxy texture tiling");
            mat.SetTextureScale("_BaseMap",tile);mat.SetTextureScale("_BumpMap",tile);
            renderer.sharedMaterial=mat;
            EditorUtility.SetDirty(mat);EditorUtility.SetDirty(renderer);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            EditorSceneManager.MarkSceneDirty(selected.scene);AssetDatabase.SaveAssets();
            Debug.Log("[PEETA Environment] Floor material assigned only to "+selected.name+
                ". World bounds "+renderer.bounds.size+" m, texture tiling "+tile+". Ctrl+Z to revert.",renderer);
        }catch(Exception ex){Debug.LogError("[PEETA Environment] Floor material error: "+ex);}
    }
    private static Vector2 FloorUVTiling(MeshRenderer renderer,float metresPerTile)
    {
        Bounds bounds=renderer.bounds;float sizeX=Mathf.Max(.1f,bounds.size.x),sizeZ=Mathf.Max(.1f,bounds.size.z);
        Vector2 result=new Vector2(sizeX/metresPerTile,sizeZ/metresPerTile);
        try
        {
            var mf=renderer.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)return result;
            var mesh=mf.sharedMesh;var uv=mesh.uv;var verts=mesh.vertices;
            if(uv.Length<3||uv.Length!=verts.Length)return result;
            Vector2 mn=uv[0],mx=uv[0],mu=Vector2.zero;Vector3 mw=Vector3.zero;
            for(int i=0;i<uv.Length;i++){mn=Vector2.Min(mn,uv[i]);mx=Vector2.Max(mx,uv[i]);mu+=uv[i];mw+=renderer.transform.TransformPoint(verts[i]);}
            mu/=uv.Length;mw/=uv.Length;float ux=0f,uz=0f;
            for(int i=0;i<uv.Length;i++)
            {
                Vector3 p=renderer.transform.TransformPoint(verts[i])-mw;float u=uv[i].x-mu.x;
                ux+=u*p.x;uz+=u*p.z;
            }
            Vector2 span=mx-mn;if(span.x<.0001f||span.y<.0001f)return result;
            bool uAlongX=Mathf.Abs(ux)>=Mathf.Abs(uz);
            result=new Vector2((uAlongX?sizeX:sizeZ)/(metresPerTile*span.x),(uAlongX?sizeZ:sizeX)/(metresPerTile*span.y));
        }
        catch(Exception){Debug.LogWarning("[PEETA Environment] Floor mesh UV data not readable; used bounds-based texture tiling.",renderer);}
        return new Vector2(Mathf.Clamp(result.x,.01f,300f),Mathf.Clamp(result.y,.01f,300f));
    }

    // Suggested layout: infer the real placed guard extents and actual floor bounds in world metres.
    private static Transform Find(Transform parent,string name)
    {
        if(!parent)return null;
        return parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
    }
    private static Transform FindGuard()
    {
        foreach(var go in Selection.gameObjects)
        {
            if(EditorUtility.IsPersistent(go))continue;
            for(Transform t=go.transform;t;t=t.parent)
                if(t.Find("DOOR_Pivot")&&t.Find("HMI_Station")&&Find(t,"POST_FrontLeft_Hinge"))
                    return t;
        }
        return null;
    }
    private static MeshRenderer FindFloor(Scene scene)
    {
        foreach(var go in Selection.gameObjects)
            if(go.scene==scene&&go.name=="Pavimento_Produzione"&&go.GetComponent<MeshRenderer>())return go.GetComponent<MeshRenderer>();
        var candidates=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
            .Where(r=>r.gameObject.scene==scene&&r.name=="Pavimento_Produzione").ToArray();
        return candidates.Length==1?candidates[0]:null;
    }

    private sealed class Layout
    {
        public Transform root;
        public Scene scene;
        public Bounds floor;
        public int placed,skipped;
        public Vector3 Local(Vector3 world)=>root.InverseTransformPoint(world);
        public bool Fits(float x,float z,float w,float d,float yaw=0)
        {
            Quaternion q=Quaternion.Euler(0,yaw,0);
            foreach(float dx in new[]{-w*.5f,w*.5f})foreach(float dz in new[]{-d*.5f,d*.5f})
            {
                Vector3 p=root.TransformPoint(new Vector3(x,0,z)+q*new Vector3(dx,0,dz));
                if(p.x<floor.min.x+.035f||p.x>floor.max.x-.035f||p.z<floor.min.z+.035f||p.z>floor.max.z-.035f)return false;
            }
            return true;
        }
        public GameObject Place(string prefab,string name,Vector3 localPos,float yaw=0f,Vector3? scale=null)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath+"/"+prefab+".prefab");
            if(!asset){Debug.LogWarning("[PEETA Environment] Missing prefab "+prefab);skipped++;return null;}
            var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,scene);
            Undo.RegisterCreatedObjectUndo(go,"Place "+name);go.name=name;
            go.transform.SetParent(root,false);go.transform.localPosition=localPos;
            go.transform.localRotation=Quaternion.Euler(0,yaw,0);go.transform.localScale=scale??Vector3.one;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);placed++;
            return go;
        }
        public bool FloorPiece(string prefab,string name,float x,float z,float w,float d,float yaw=0,Vector3? scale=null,float height=.004f)
        {
            if(!Fits(x,z,w,d,yaw))
            {Debug.LogWarning("[PEETA Environment] Skipped "+name+" because it would exceed the production floor.");skipped++;return false;}
            return Place(prefab,name,new Vector3(x,height,z),yaw,scale)!=null;
        }
        public void Line(string name,float x,float z,float length,float yaw)
        { if(length>.06f) FloorPiece("FloorLine_Yellow_1m",name,x,z,.08f,length,yaw,new Vector3(1,1,length));}
        public void DuctLine(string name,float x1,float z1,float x2,float z2,float y)
        {
            Vector2 a=new Vector2(x1,z1),b=new Vector2(x2,z2);float len=Vector2.Distance(a,b);
            if(len<.08f)return;
            int modules=Mathf.Max(1,Mathf.CeilToInt(len));float segment=len/modules;
            float yaw=Mathf.Atan2(b.x-a.x,b.y-a.y)*Mathf.Rad2Deg;
            for(int i=0;i<modules;i++)
            {
                Vector2 c=Vector2.Lerp(a,b,(i+.5f)/modules);
                FloorPiece("CableDuct_Closed_1m",name+"_"+(i+1).ToString("00"),c.x,c.y,.174f,segment,yaw,
                    new Vector3(1,1,segment),y);
            }
        }
    }

    [MenuItem(Menu+"3 - Place suggested cell layout")]
    private static void PlaceScene()
    {
        if(!Locate())return;
        Transform guard=FindGuard();
        if(!guard){Debug.LogError("[PEETA Environment] Select your ProtectionMachineGuards instance in the Hierarchy. No changes made.");return;}
        var floor=FindFloor(guard.gameObject.scene);
        if(!floor){Debug.LogError("[PEETA Environment] Could not uniquely find active Pavimento_Produzione MeshRenderer in the same scene. Select the floor and guard together. No changes made.");return;}
        var scene=guard.gameObject.scene;
        Transform existing=guard.parent?guard.parent.Find(LayoutName):scene.GetRootGameObjects().FirstOrDefault(g=>g.name==LayoutName)?.transform;
        if(existing)
        {Selection.activeGameObject=existing.gameObject;Debug.LogWarning("[PEETA Environment] Layout already exists. Preserved your positions; delete only this generated layout if you want to rebuild.",existing);return;}
        var fl=Find(guard,"POST_FrontLeft_Hinge");var fr=Find(guard,"POST_Front_05");
        var bl=Find(guard,"POST_Back_01");var br=Find(guard,"POST_Right_04");
        var latch=Find(guard,"POST_FrontLeft_Latch");var station=Find(guard,"HMI_Station");
        if(!fl||!fr||!bl||!br||!latch||!station)
        {Debug.LogError("[PEETA Environment] Guard's expected named corner posts/HMI anchors missing; no scene changes made.");return;}
        if(!Generate(false))return;
        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("PEETA Environment layout");
        var go=new GameObject(LayoutName);
        SceneManager.MoveGameObjectToScene(go,scene);
        Undo.RegisterCreatedObjectUndo(go,"Create PEETA Environment layout");
        var root=go.transform;
        var forward=Vector3.ProjectOnPlane(guard.forward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
        root.SetPositionAndRotation(new Vector3(guard.position.x,floor.bounds.max.y,guard.position.z),
            Quaternion.LookRotation(forward,Vector3.up));
        if(guard.parent)root.SetParent(guard.parent,true);
        var l=new Layout{root=root,scene=scene,floor=floor.bounds};
        Vector3 FL=l.Local(fl.position),FR=l.Local(fr.position),BL=l.Local(bl.position),BR=l.Local(br.position),
            Latch=l.Local(latch.position),HMI=l.Local(station.position);
        float x0=Mathf.Min(FL.x,BL.x),x1=Mathf.Max(FR.x,BR.x),z0=Mathf.Min(FL.z,FR.z),z1=Mathf.Max(BL.z,BR.z);
        if(x1-x0<1f||z1-z0<1f)
        {Undo.DestroyObjectImmediate(go);Debug.LogError("[PEETA Environment] Could not derive valid fence footprint.");return;}
        float yMark=.004f,offset=.20f;
        // Mark three closed edges and split the front line at the door opening.
        l.Line("Perimeter_Left",x0-offset,(z0+z1)*.5f,z1-z0+offset*2f,0f);
        l.Line("Perimeter_Right",x1+offset,(z0+z1)*.5f,z1-z0+offset*2f,0f);
        l.Line("Perimeter_Back",(x0+x1)*.5f,z1+offset,x1-x0+offset*2f,90f);
        float doorCenter=(FL.x+Latch.x)*.5f;
        float doorNear=Mathf.Min(FL.x,Latch.x)-.18f,doorFar=Mathf.Max(FL.x,Latch.x)+.18f;
        float frontStart=x0-offset,frontEnd=x1+offset;
        l.Line("Perimeter_Front_Left",(frontStart+doorNear)*.5f,z0-offset,doorNear-frontStart,90f);
        l.Line("Perimeter_Front_Right",(doorFar+frontEnd)*.5f,z0-offset,frontEnd-doorFar,90f);
        l.FloorPiece("DoorKeepClear_1p20x1p25m","SafetyDoor_KeepClear",doorCenter,z0-.68f,1.20f,1.25f,0f,null,yMark+.001f);

        // Operator's stance just in front of the existing pedestal, not beneath its base.
        float opZ=HMI.z-.76f;
        float opX=Mathf.Max(HMI.x,doorCenter+.60f+.055f+.55f);
        l.FloorPiece("OperatorZone_1p10x1m","HMI_OperatorZone",opX,opZ,1.10f,1f,0f,null,yMark+.001f);
        // Route from the control-room doorway, around the left side, then to the HMI.
        ReplacePedestrianRoute(l,x0,z0,z1,opX,opZ,false);

        // Static front mesh only: signage is outside the fence, never attached to the rotating door leaf.
        // Height relative to actual front post tops, scaled from the 2 m reference guard.
        var top=Find(guard,"POST_Front_05_Cap");
        float guardHeight=top?Mathf.Max(1.3f,l.Local(top.position).y+.009f):2f;
        float face=z0-.050f;
        l.Place("Sign_Authorized","SafetySign_Authorized",new Vector3(Mathf.Clamp(Latch.x+.33f,x0+.20f,x1-.2f),guardHeight*.84f,face));
        l.Place("Nameplate_PEETA","Identification_PEETA",new Vector3(Mathf.Lerp(x0,x1,.67f),guardHeight*.88f,face));
        l.Place("Sign_AutomaticRobot","SafetySign_AutomaticRobot",new Vector3(x1-.43f,guardHeight*.70f,face));

        // Side service cabinet, outside the right fence. No manual door or HMI route blocked.
        float cabX=x1+.82f,cabZ=z1-.68f;
        // The left side is reserved for pedestrian traffic. Never fall back to it.
        if(l.Fits(cabX,cabZ,.90f,.55f))
        {
            l.Place("ElectricalCabinet_EC01","ElectricalCabinet_EC01",new Vector3(cabX,0,cabZ));
            float side=cabX>x1?x1+.31f:x0-.31f;
            float sign=cabX>x1?1f:-1f;
            // Keep cable run next to the side of the fence, away from the access path.
            float feedX=cabX-sign*.44f;
            l.DuctLine("Service_CabinetFeed",feedX,cabZ,side,cabZ,.004f);
            float runStart=z0+.48f,runEnd=cabZ;
            float span=runEnd-runStart;
            if(span>.25f)
            {
                int segments=Mathf.Max(1,Mathf.CeilToInt(span));
                float sz=span/segments;
                for(int i=0;i<segments;i++)
                {
                    float cz=runStart+(i+.5f)*sz;
                    l.FloorPiece("CableTray_Open_1m","SideCableTray_"+(i+1).ToString("00"),side,cz,.25f,sz,0f,
                        new Vector3(1,1,sz),.059f);
                }
            }
        }
        else Debug.LogWarning("[PEETA Environment] Not enough space on the right of the fence for cabinet. Place the modular cabinet manually away from the pedestrian route.");
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);Selection.activeGameObject=go;
        Debug.Log("[PEETA Environment] Layout created: "+l.placed+" objects, "+l.skipped+" skipped due to floor limits. All markers are visual-only; cabinet is independently movable. Review walkway and cabinet relative to room entrance and save the scene. Ctrl+Z reverts placement.",go);
    }

    // An editable U-shaped painted route, with flush square elbows and no extra colliders.
    // The optional empty PEETA_WalkwayEntry marks the actual control-room doorway.
    private const float WalkWidth=1.10f;
    private const string RouteName="PedestrianRoute";
    private const string EntryName="PEETA_WalkwayEntry";

    private sealed class RoutePiece
    {
        public string prefab,name;
        public float x,z,length,yaw,baseLength;
    }

    private static void AddStraight(List<RoutePiece> pieces,string name,Vector2 from,Vector2 to,float yaw)
    {
        float length=Vector2.Distance(from,to);
        if(length<.015f)return;
        int n=Mathf.Max(1,Mathf.CeilToInt(length/2f));
        float step=length/n;
        bool connector=step<1.20f;
        for(int i=0;i<n;i++)
        {
            Vector2 c=Vector2.Lerp(from,to,(i+.5f)/n);
            pieces.Add(new RoutePiece{prefab=connector?"Walkway_Connector_1p10x1m":"Walkway_1p10x2m",
                name=name+"_"+(i+1).ToString("00"),x=c.x,z=c.y,length=step,yaw=yaw,baseLength=connector?1f:2f});
        }
    }

    private static bool ReplacePedestrianRoute(Layout l,float x0,float z0,float z1,float opX,float opZ,bool update)
    {
        Transform layout=l.root;
        float half=WalkWidth*.5f;
        float sideX=x0-1.40f; // matches the user's marked route, not the inner yellow perimeter
        float finalZ=opZ-.5f;
        float turnZ=Mathf.Min(finalZ-half-.50f,z0-1.305f-half-.15f);
        float startStraight=turnZ+half;
        // Only a unique, explicitly named entry marker can override the inferred rear threshold.
        var entries=l.scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true))
            .Where(t=>t.name==EntryName).ToArray();
        if(entries.Length>1)
        { Debug.LogWarning("[PEETA Environment] Multiple PEETA_WalkwayEntry markers. Keep only one. Route not changed.");return false; }
        float? entryZ=null;
        if(entries.Length==1)
        {
            Vector3 entry=l.Local(entries[0].position);
            if(entry.x+half>x0-.28f || entry.z<z1-.25f)
            {
                Debug.LogWarning("[PEETA Environment] PEETA_WalkwayEntry must be at the control-room doorway to the left/rear of the cell. Route not changed.",entries[0]);
                return false;
            }
            sideX=entry.x;entryZ=entry.z;
        }
        if(opX-sideX<WalkWidth+.15f)
        {Debug.LogWarning("[PEETA Environment] Insufficient horizontal room for the two walkway corners. Route not changed.");return false;}
        if(!l.Fits(sideX,turnZ,WalkWidth,WalkWidth)||!l.Fits(opX,turnZ,WalkWidth,WalkWidth))
        {Debug.LogWarning("[PEETA Environment] Not enough room in front/left of the cell for the requested walkway. Route not changed.");return false;}

        // Determine the furthest rear endpoint that remains on the production-floor bounds.
        // For each proposed length, the entire rectangle is tested, even on a rotated guard.
        float lo=0f,hi=l.floor.size.magnitude+2f;
        for(int i=0;i<24;i++)
        {
            float mid=(lo+hi)*.5f;
            if(l.Fits(sideX,startStraight+mid*.5f,WalkWidth,mid))lo=mid;else hi=mid;
        }
        float rearLimit=startStraight+lo;
        float rearZ=entryZ.HasValue?Mathf.Min(entryZ.Value,rearLimit):rearLimit;
        if(rearZ<z1-.25f||rearZ-startStraight<.65f)
        {Debug.LogWarning("[PEETA Environment] Rear entrance cannot be reached within Pavimento_Produzione bounds. Route not changed.");return false;}
        if(entryZ.HasValue&&entryZ.Value>rearLimit+.15f)
            Debug.LogWarning("[PEETA Environment] Entry is beyond the production-floor bounds. Route clipped at the floor edge.",entries[0]);

        var parts=new List<RoutePiece>();
        // Path direction: -Z, then +X, then +Z. One-way arrows point toward the HMI.
        AddStraight(parts,"From_ControlRoom",new Vector2(sideX,rearZ),new Vector2(sideX,startStraight),180f);
        parts.Add(new RoutePiece{prefab="Walkway_Corner90_1p10m",name="Turn_To_HMI",x=sideX,z=turnZ,length=WalkWidth,yaw=90f,baseLength=WalkWidth});
        AddStraight(parts,"Across_Front",new Vector2(sideX+half,turnZ),new Vector2(opX-half,turnZ),90f);
        parts.Add(new RoutePiece{prefab="Walkway_Corner90_1p10m",name="Turn_To_Operator",x=opX,z=turnZ,length=WalkWidth,yaw=0f,baseLength=WalkWidth});
        AddStraight(parts,"Approach_HMI",new Vector2(opX,turnZ+half),new Vector2(opX,finalZ),0f);

        // Validate the full plan before touching any existing painted route.
        foreach(var part in parts)
            if(!l.Fits(part.x,part.z,WalkWidth,part.length,part.yaw)||
                !AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath+"/"+part.prefab+".prefab"))
            {Debug.LogWarning("[PEETA Environment] Walkway piece does not fit or its prefab is missing: "+part.name+". Route not changed.");return false;}
        var old=new List<GameObject>();
        foreach(Transform child in layout)
            if(child.name==RouteName || child.name.StartsWith("PedestrianRoute_",StringComparison.Ordinal)
                && PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject)!=null
                && PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject).name=="Walkway_1p10x2m")
                old.Add(child.gameObject);

        // Warn about any pre-existing left-side cabinet/cable routing, without moving it.
        Transform cabinet=layout.Find("ElectricalCabinet_EC01");
        if(cabinet&&l.Local(cabinet.position).x<x0)
            Debug.LogWarning("[PEETA Environment] Existing electrical cabinet is on the left. Check the new pedestrian route and relocate cabinet/cable runs to the right if needed.",cabinet);
        var route=new GameObject(RouteName+"_New");
        SceneManager.MoveGameObjectToScene(route,l.scene);
        Undo.RegisterCreatedObjectUndo(route,"Create U-shaped pedestrian route");
        Undo.SetTransformParent(route.transform,layout,"Parent pedestrian route");
        route.transform.localPosition=Vector3.zero;route.transform.localRotation=Quaternion.identity;route.transform.localScale=Vector3.one;
        // The route group's transform is identity in the layout coordinate system.
        var newLayout=new Layout{root=route.transform,scene=l.scene,floor=l.floor};
        try
        {
            foreach(var part in parts)
            {
                var obj=newLayout.Place(part.prefab,part.name,new Vector3(part.x,.004f,part.z),part.yaw,
                    new Vector3(1,1,part.length/part.baseLength));
                if(!obj)throw new InvalidOperationException("Failed to place "+part.name);
            }
        }
        catch(Exception ex)
        {
            Undo.DestroyObjectImmediate(route);
            Debug.LogError("[PEETA Environment] Walkway generation failed; preserved existing route. "+ex);
            return false;
        }
        foreach(var obj in old)Undo.DestroyObjectImmediate(obj);
        route.name=RouteName;l.placed+=newLayout.placed;
        if(update)Selection.activeGameObject=route;
        Debug.Log("[PEETA Environment] Pedestrian route created from "+(entryZ.HasValue?"PEETA_WalkwayEntry":"estimated rear entrance")+
            " to HMI, width 1.10 m. Review doorway alignment in the Scene view.",route);
        return true;
    }

    [MenuItem(Menu+"5 - Update pedestrian route")]
    private static void UpdateRoute()
    {
        if(!Locate())return;
        Transform guard=FindGuard();
        if(!guard){Debug.LogError("[PEETA Environment] Select your ProtectionMachineGuards instance in the Hierarchy.");return;}
        var scene=guard.gameObject.scene;
        Transform layout=guard.parent?guard.parent.Find(LayoutName):scene.GetRootGameObjects().FirstOrDefault(g=>g.name==LayoutName)?.transform;
        if(!layout){Debug.LogWarning("[PEETA Environment] No existing layout. First run 3 - Place suggested cell layout.");return;}
        var floor=FindFloor(scene);
        var fl=Find(guard,"POST_FrontLeft_Hinge"); var bl=Find(guard,"POST_Back_01");
        var fr=Find(guard,"POST_Front_05"); var br=Find(guard,"POST_Right_04");
        var op=layout.Find("HMI_OperatorZone");
        if(!floor||!fl||!bl||!fr||!br||!op)
        {Debug.LogError("[PEETA Environment] Missing floor, guard anchors or HMI_OperatorZone. No route changes.");return;}
        if(!Generate(false))return;
        var l=new Layout{root=layout,scene=scene,floor=floor.bounds};
        Vector3 FL=l.Local(fl.position),BL=l.Local(bl.position),FR=l.Local(fr.position),BR=l.Local(br.position),OP=l.Local(op.position);
        float x0=Mathf.Min(FL.x,BL.x),z0=Mathf.Min(FL.z,FR.z),z1=Mathf.Max(BL.z,BR.z);
        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Update PEETA pedestrian route");
        if(ReplacePedestrianRoute(l,x0,z0,z1,OP.x,OP.z,true))EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
    }

    [MenuItem(Menu+"4 - Open modular prefabs folder")]
    private static void SelectFolder()
    {
        if(!Locate())return;
        Selection.activeObject=AssetDatabase.LoadAssetAtPath<DefaultAsset>(prefabPath);
        if(Selection.activeObject)EditorGUIUtility.PingObject(Selection.activeObject);
    }
}
