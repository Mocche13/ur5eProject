using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PeetaVisuals : MonoBehaviour {
    public CapsuleCatalogUI catalog;
    public RadialCapsuleCarousel carousel;
    public AudioSource voice;
    public Image capsuleIcon;
    public TMP_Text status;
    public RectTransform waveform;
    public Sprite[] icons;
    public string[] keys;
    public Transform projector;
    public Material hologramMaterial;
    public float radius = .035f, ringWidth = .0008f, beamHeight = .035f;
    public float projectorHeight = .025f;
    public Color glow = new Color(.25f,.9f,1f,1f);
    private Transform fx;
    private Material ringMat, beamMat;
    private Mesh beamMesh;
    private LineRenderer[] rings;
    private readonly float[] samples = new float[64];
    void Start() {
        if (projector != null) projector.gameObject.SetActive(false);
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) { Debug.LogWarning("PEETA: missing transparent shader"); return; }
        ringMat = hologramMaterial != null ? new Material(hologramMaterial) : new Material(shader);
        beamMat = new Material(shader);
        fx = new GameObject("PEETA Projector V2").transform;
        rings = new LineRenderer[2];
        for (int j=0;j<2;j++) {
            var g = new GameObject("Ring "+j); g.transform.SetParent(fx,false);
            var l = g.AddComponent<LineRenderer>(); rings[j]=l;
            l.sharedMaterial=ringMat; l.useWorldSpace=false; l.loop=true; l.positionCount=96;
            l.numCornerVertices=3; l.numCapVertices=3;
        }
        var beam = new GameObject("Light cone"); beam.transform.SetParent(fx,false);
        beamMesh = new Mesh(); beam.AddComponent<MeshFilter>().sharedMesh=beamMesh;
        beam.AddComponent<MeshRenderer>().sharedMaterial=beamMat;
        fx.gameObject.SetActive(false);
        if(catalog != null && catalog.detailsPanel != null) {
            foreach(var t in catalog.detailsPanel.GetComponentsInChildren<TMP_Text>(true)) if(t.text=="✓") t.text="OK";
        }
    }
    void LateUpdate() {
        if(catalog==null || carousel==null) return;
        var slot=carousel.GetSelectedSlotTransform(); bool selected=slot!=null;
        if(capsuleIcon!=null) {
            capsuleIcon.enabled=false;
            var d=catalog.CurrentCapsule;
            if(selected && d!=null && keys!=null && icons!=null) for(int i=0;i<keys.Length && i<icons.Length;i++) if(string.Equals(keys[i],d.yoloClassName,System.StringComparison.OrdinalIgnoreCase)) { capsuleIcon.sprite=icons[i]; capsuleIcon.enabled=icons[i]!=null; break; }
        }
        bool speaking=voice!=null && voice.isPlaying;
        if(status!=null) status.text= catalog.peetaDirector!=null && catalog.peetaDirector.IsLaunching ? "P.E.E.T.A. // Confirmed. Preparing robot." : speaking ? "P.E.E.T.A. // SPEAKING" : catalog.GetSelectedQuantity()>0 ? "P.E.E.T.A. // Confirm quantity or clear input." : "P.E.E.T.A. // How many capsules would you like to move?";
        if(waveform!=null) {
            float level=0; if(speaking){voice.GetOutputData(samples,0);foreach(float s in samples)level+=s*s;level=Mathf.Sqrt(level/samples.Length);}
            for(int i=0;i<waveform.childCount;i++) if(waveform.GetChild(i) is RectTransform r) r.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,6+Mathf.Clamp01(level*12)*28*(.4f+.6f*Mathf.Abs(Mathf.Sin(Time.time*12+i))));
        }
        if(fx==null)return;
        fx.gameObject.SetActive(selected && carousel.leftControllerAnchor!=null);
        if(!fx.gameObject.activeSelf)return;
        fx.position=carousel.leftControllerAnchor.position+Vector3.up*projectorHeight;
        fx.rotation=Quaternion.identity;
        float pulse=.85f+.15f*Mathf.Sin(Time.time*3f);
        for(int j=0;j<2;j++) {
            var l=rings[j]; l.widthMultiplier=ringWidth; l.startColor=l.endColor=new Color(glow.r,glow.g,glow.b,pulse);
            for(int k=0;k<96;k++){float a=k*Mathf.PI*2/96;float r=radius*(j==0?1f:.72f);l.SetPosition(k,new Vector3(Mathf.Cos(a)*r,j*.002f,Mathf.Sin(a)*r));}
        }
        // Follow the selected model's lower edge, with a bounded beam height.
        float bottom=slot.position.y; bool found=false;
        foreach(var r in slot.GetComponentsInChildren<Renderer>()) {bottom=found?Mathf.Min(bottom,r.bounds.min.y):r.bounds.min.y;found=true;}
        float h=Mathf.Clamp(bottom-fx.position.y,.001f,beamHeight);
        BuildBeam(h,slot.position-fx.position);
    }
    void BuildBeam(float h, Vector3 offset) {
        const int n=48; var vertices=new Vector3[(n+1)*2]; var colors=new Color[vertices.Length]; var tris=new int[n*12];
        for(int i=0;i<=n;i++){float a=i*2*Mathf.PI/n;Vector3 dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));vertices[2*i]=dir*radius*.72f;vertices[2*i+1]=dir*radius*1.25f+new Vector3(offset.x,h,offset.z);colors[2*i]=new Color(glow.r,glow.g,glow.b,.16f);colors[2*i+1]=new Color(glow.r,glow.g,glow.b,0);if(i==n)continue;int v=i*2,t=i*12;int[] f={v,v+1,v+2,v+2,v+1,v+3,v+2,v+1,v,v+3,v+1,v+2};for(int k=0;k<12;k++)tris[t+k]=f[k];}
        beamMesh.Clear();beamMesh.vertices=vertices;beamMesh.colors=colors;beamMesh.triangles=tris;beamMesh.RecalculateBounds();
    }
    void OnDestroy(){if(fx!=null)Destroy(fx.gameObject);if(ringMat!=null)Destroy(ringMat);if(beamMat!=null)Destroy(beamMat);if(beamMesh!=null)Destroy(beamMesh);}
}
