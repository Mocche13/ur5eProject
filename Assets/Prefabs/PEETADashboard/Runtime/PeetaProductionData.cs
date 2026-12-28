using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PEETA.Analytics
{
    // Explicit, read-only accessor for the known scene API. No method invocation, setter or detector calls.
    public static class PeetaRead
    {
        public static object Get(object obj,string name)
        {
            if(obj==null || (obj is UnityEngine.Object u&&!u))return null;
            try {
                var t=obj.GetType();var p=t.GetProperty(name,BindingFlags.Instance|BindingFlags.Public);
                if(p!=null&&p.CanRead&&p.GetIndexParameters().Length==0)return p.GetValue(obj);
                var f=t.GetField(name,BindingFlags.Instance|BindingFlags.Public);return f?.GetValue(obj);
            } catch {return null;}
        }
        public static T Value<T>(object obj,string name,T otherwise=default(T))
        {var v=Get(obj,name);return v is T t?t:otherwise;}
        public static string Str(object obj,string name,string otherwise="--")
        {var v=Get(obj,name);return v==null||string.IsNullOrEmpty(v.ToString())?otherwise:v.ToString();}
        public static MonoBehaviour Unique(string type)
        {
            var a=UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
                .Where(x=>x&&x.GetType().Name==type).ToArray();
            return a.Length==1?a[0]:null;
        }
    }

    [Serializable] public class CapsuleInfo
    {
        public string name,visionClass,manufacturer,compatibleManufacturers,material,compatibleMachines,productType;
        public static CapsuleInfo Read(object o)
        {
            if(o==null)return null;
            var n=PeetaRead.Str(o,"capsuleName","");
            if(string.IsNullOrWhiteSpace(n))return null;
            return new CapsuleInfo{name=n,visionClass=PeetaRead.Str(o,"yoloClassName",""),manufacturer=PeetaRead.Str(o,"originalManufacturer",""),
                compatibleManufacturers=PeetaRead.Str(o,"compatibleManufacturer",""),material=PeetaRead.Str(o,"material",""),
                compatibleMachines=PeetaRead.Str(o,"compatibleMachines",""),productType=PeetaRead.Str(o,"productType","")};
        }
    }
    [Serializable] public class PeetaEvent
    {
        public float seconds; public string timestamp,category,message;
    }
    [Serializable] public class BatchRecord
    {
        public int number,requested,planned,completed,passed,failed,delivered,wrong,unavailable;
        public bool qualityAvailable;public string capsule,outcome,qualityState,qualityMessage,started,ended;
        public float activeSeconds,heldSeconds;
        public BatchRecord Copy()=>(BatchRecord)MemberwiseClone();
    }
    [Serializable] public class CapsuleSummary
    {
        public string name;public int requested,mechanicalCompleted,cameraCorrect,observedBatches,totalBatches;
    }
    [Serializable] public class ProductionSnapshot
    {
        public string capturedAt,systemStatus,robotStep,operatorMessage,door,emergency,cellState,batchStage,qualityState,qualityMessage;
        public bool connected,cycleRunning,qualityAvailable,batchRunning;
        public int selectedQuantity=-1;
        public CapsuleInfo selectedCapsule;
        public int batchesStarted,batchesCompleted,batchesAborted,requested,planned,mechanicallyCompleted,verifiedPassed,verifiedFailed,deliveredReported,qualityUnavailableScans,qualityBatchesObserved,deliveryBatchesObserved;
        public int deliveredCurrent=-1,wrongCurrent=-1,missingCurrent=-1;
        public float elapsedSeconds,activeSeconds,holdSeconds,idleSeconds,unobservedSeconds,meanCycleSeconds=-1;
        public BatchRecord current;
        public BatchRecord[] recentBatches;
        public float[] recentCycleSeconds;
        public PeetaEvent[] recentEvents;
        public CapsuleInfo[] catalog;public CapsuleSummary[] byCapsule;
        public string definitions="Session-only observer. Mechanically completed is not quality passed. Delivered reported sums per-batch camera-confirmed correct counts where enhanced quality data is available. Missing is requested minus observed correct, not reject count. Times include QC/waits in active batch time and exclude holds. Mean is duration of observed items through mechanical completion and inspection, excluding holds. No commands. -- or -1 means unknown.";
    }
    [DisallowMultipleComponent] public sealed class PeetaProductionData:MonoBehaviour
    {
        [Header("Existing components — read only; unique active instances auto-resolved")]
        public MonoBehaviour cell, batch, catalog, quality, robotProgram;
        [Header("Optional catalog data (editor imports CapsuleData assets if available)")]
        public List<CapsuleInfo> capsuleCatalog=new List<CapsuleInfo>();
        [Min(.05f)] public float refreshSeconds=.1f;
        private readonly List<BatchRecord> records=new List<BatchRecord>();
        private readonly List<PeetaEvent> events=new List<PeetaEvent>();
        private readonly List<float> cycles=new List<float>();
        private BatchRecord active,lastCompleted;
        private bool previousRunning, observed,qualityStarted,qualityCountReady;
        private int lastItem,lastCompletedCount, itemExpectedCount;
        private float itemTime,elapsed,runTime,holdTime,idleTime,unobservedTime,nextPoll,nextResolve;
        private double cycleSum; private int cycleCount; private string lastStatus,lastStep,lastQuality,lastMessage,lastDoor,lastEmergency;
        public ProductionSnapshot Snapshot {get;private set;}
        public event Action<ProductionSnapshot> Changed;
        public void Resolve()
        {
            if(!cell)cell=PeetaRead.Unique("PEETACellController");
            object bridge=PeetaRead.Get(cell,"robotBridge");
            if(!batch)batch=PeetaRead.Get(bridge,"batchPickAndPlace") as MonoBehaviour;
            if(!batch)batch=PeetaRead.Unique("BatchPickAndPlace");
            if(!catalog)catalog=PeetaRead.Get(bridge,"catalogUI") as MonoBehaviour;
            if(!catalog)catalog=PeetaRead.Unique("CapsuleCatalogUI");
            if(!quality)quality=PeetaRead.Get(batch,"dropZoneInspector") as MonoBehaviour;
            if(!robotProgram)robotProgram=PeetaRead.Get(batch,"robotProgram") as MonoBehaviour;
        }
        void OnEnable(){nextPoll=nextResolve=0;}
        void Update()
        {
            float now=Time.unscaledTime;
            if(now>=nextResolve){Resolve();nextResolve=now+2f;}
            if(now<nextPoll)return;
            float dt=observed?Mathf.Max(0,now-nextPoll+Mathf.Max(.05f,refreshSeconds)):0;
            // Do not count unobserved gaps in calendar/scene time as robot production.
            if(dt>1f){unobservedTime+=dt;elapsed+=dt;dt=0;}
            nextPoll=now+Mathf.Max(.05f,refreshSeconds);
            Observe(dt);
        }
        void AddEvent(string category,string message)
        {
            if(string.IsNullOrWhiteSpace(message)||message=="--")return;
            events.Add(new PeetaEvent{seconds=elapsed,timestamp=DateTime.Now.ToString("HH:mm:ss"),category=category,message=message});
            if(events.Count>500)events.RemoveAt(0);
        }
        static bool HasQuality(MonoBehaviour q)=>q&&PeetaRead.Get(q,"PassedAttempts") is int && PeetaRead.Get(q,"FailedAttempts") is int;
        void Observe(float dt)
        {
            bool conn=cell&&cell.isActiveAndEnabled&&batch&&batch.isActiveAndEnabled&&PeetaRead.Get(batch,"IsBatchRunning") is bool;
            bool r=conn&&PeetaRead.Value(batch,"IsBatchRunning",false);
            string state=PeetaRead.Str(cell,"State","NOT CONNECTED"),status=PeetaRead.Str(cell,"DisplayStatus","NOT CONNECTED");
            string stage=PeetaRead.Str(batch,"BatchStage","--"),step=PeetaRead.Str(robotProgram,"CurrentStep","--");
            bool held=conn&&(PeetaRead.Value(cell,"DoorHold",false)||PeetaRead.Value(cell,"ManualEmergencyActive",false)||
                state=="DoorOpen"||state=="Emergency"||state=="ResetRequired"||state=="Stopped");
            elapsed+=dt;
            if(conn){if(held)holdTime+=dt;else if(r||PeetaRead.Value(cell,"Running",false))runTime+=dt;else idleTime+=dt;}
            else unobservedTime+=dt;
            var selected=CapsuleInfo.Read(PeetaRead.Get(catalog,"CurrentCapsule"));
            if(r&&!previousRunning)
            {
                active=new BatchRecord{number=records.Count+1,requested=PeetaRead.Value(batch,"RequestedCount",0),
                    planned=PeetaRead.Value(batch,"PlannedCount",0),capsule=selected?.name??"UNKNOWN",started=DateTime.Now.ToString("o"),
                    outcome="RUNNING",qualityState="--",delivered=-1,wrong=-1};
                qualityStarted=qualityCountReady=false;lastItem=lastCompletedCount=itemExpectedCount=0;itemTime=0;
                if(!observed||PeetaRead.Value(batch,"CurrentItemNumber",0)>0)
                {active.outcome="OBSERVED MID-BATCH";AddEvent("BATCH","Observation joined an existing batch");}
                AddEvent("BATCH","Batch "+active.number+" started / requested "+active.requested);
            }
            if(active!=null&&conn)
            {
                if(r&&previousRunning){if(held)active.heldSeconds+=dt;else active.activeSeconds+=dt;}
                int item=PeetaRead.Value(batch,"CurrentItemNumber",0);
                int done=PeetaRead.Value(batch,"CompletedCount",0);
                // Quality data belongs to this batch only once its own session can have started.
                if(r&&stage!="START WARNING"&&stage!="IDLE"&&item>0)qualityStarted=true;
                if(qualityStarted&&HasQuality(quality)&&quality.isActiveAndEnabled)
                {
                    string qs=PeetaRead.Str(quality,"LastQualityState","--");
                    if(qs!="Idle"&&qs!="--")qualityCountReady=true;
                    if(qualityCountReady)
                    {
                        active.qualityAvailable=true;active.qualityState=qs;active.qualityMessage=PeetaRead.Str(quality,"lastStatusMessage","");
                        active.passed=PeetaRead.Value(quality,"PassedAttempts",0);
                        active.failed=PeetaRead.Value(quality,"FailedAttempts",0);
                        active.unavailable=PeetaRead.Value(quality,"UnavailableScans",0);
                        // Only report camera counts after a usable scan or final scan.
                        // A failed baseline or first scan leaves zeros that are not observations.
                        if((active.passed+active.failed>0)||qs=="Complete"||qs=="Partial"||qs=="Failed")
                        {
                            active.delivered=PeetaRead.Value(quality,"deliveredCorrectSoFar",-1);
                            active.wrong=PeetaRead.Value(quality,"WrongCapsulesOnTable",-1);
                        }
                        if(qs=="Unavailable"){active.delivered=-1;active.wrong=-1;}
                    }
                }
                // Attribute the elapsed interval to the previously observed item, including completion edge.
                if(itemExpectedCount>0&&previousRunning&&!held)itemTime+=dt;
                if(done>lastCompletedCount)
                {
                    if(done==lastCompletedCount+1&&itemExpectedCount==done&&itemTime>0&&itemTime<3600)
                    {
                        cycleSum+=itemTime;cycleCount++;cycles.Add(itemTime);if(cycles.Count>100)cycles.RemoveAt(0);
                    }
                    AddEvent("BATCH","Mechanical completion "+done+" / "+active.planned);
                    itemExpectedCount=0;itemTime=0;
                }
                if(item>lastItem){itemExpectedCount=previousRunning?item:0;itemTime=0;}
                lastItem=item;lastCompletedCount=done;active.completed=done;
                if(!r&&previousRunning)
                {
                    active.ended=DateTime.Now.ToString("o");active.outcome=stage=="COMPLETE"?"COMPLETE":stage=="FAULT"?"FAULT":"STOPPED";
                    records.Add(active.Copy());lastCompleted=active.Copy();AddEvent("BATCH","Batch "+active.number+" "+active.outcome+" / QC "+active.qualityState);
                    active=null;
                }
            }
            if(!conn&&previousRunning&&active!=null)
            {
                active.outcome="OBSERVATION LOST";active.ended=DateTime.Now.ToString("o");
                records.Add(active.Copy());lastCompleted=active.Copy();active=null;AddEvent("WARNING","Batch source disconnected; outcome unknown");
            }
            if(lastStatus!=status){AddEvent("CELL",status);lastStatus=status;}
            if(lastStep!=step&&r){AddEvent("ROBOT",step);lastStep=step;}
            string door=conn?(PeetaRead.Value(cell,"DoorClosed",false)?"CLOSED":"OPEN"):"--";
            string emergency=conn?(PeetaRead.Value(cell,"ManualEmergencyActive",false)?"ACTIVE / RESET REQUIRED":"INACTIVE"):"--";
            if(lastDoor!=door){AddEvent("SAFETY","Door "+door);lastDoor=door;}
            if(lastEmergency!=emergency){AddEvent("SAFETY","Emergency "+emergency);lastEmergency=emergency;}
            string qstate=active!=null&&active.qualityAvailable?active.qualityState:lastCompleted?.qualityState??"--";
            if(active!=null&&!active.qualityAvailable)qstate="--";
            string qmessage=active!=null&&active.qualityAvailable?active.qualityMessage:active==null?lastCompleted?.qualityMessage??"--":"--";
            if(qstate!=lastQuality||qmessage!=lastMessage){if(qstate!="--")AddEvent("QUALITY",qstate+" / "+qmessage);lastQuality=qstate;lastMessage=qmessage;}
            var all=new List<BatchRecord>(records);if(active!=null)all.Add(active);
            BatchRecord current=active??lastCompleted;
            var s=new ProductionSnapshot{capturedAt=DateTime.Now.ToString("o"),systemStatus=status,robotStep=step,
                operatorMessage=PeetaRead.Str(cell,"OperatorMessage",""),door=door,emergency=emergency,cellState=state,batchStage=stage,
                qualityState=qstate,qualityMessage=qmessage,connected=conn,cycleRunning=conn&&PeetaRead.Value(cell,"Running",false),batchRunning=r,
                selectedCapsule=selected, current=current?.Copy(), qualityAvailable=current!=null&&current.qualityAvailable,
                batchesStarted=all.Count,batchesCompleted=records.Count(x=>x.outcome=="COMPLETE"),batchesAborted=records.Count(x=>x.outcome!="COMPLETE"),
                requested=all.Sum(x=>x.requested),planned=all.Sum(x=>x.planned),mechanicallyCompleted=all.Sum(x=>x.completed),
                verifiedPassed=all.Sum(x=>x.passed),verifiedFailed=all.Sum(x=>x.failed),
                deliveredReported=all.Where(x=>x.delivered>=0).Sum(x=>x.delivered),
                qualityUnavailableScans=all.Sum(x=>x.unavailable),qualityBatchesObserved=all.Count(x=>x.qualityAvailable),deliveryBatchesObserved=all.Count(x=>x.delivered>=0),
                deliveredCurrent=current?.delivered??-1,wrongCurrent=current?.wrong??-1,
                missingCurrent=current!=null&&current.delivered>=0?Mathf.Max(0,current.requested-current.delivered):-1,
                elapsedSeconds=elapsed,activeSeconds=runTime,holdSeconds=holdTime,idleSeconds=idleTime,unobservedSeconds=unobservedTime,
                meanCycleSeconds=cycleCount>0?(float)(cycleSum/cycleCount):-1,
                recentBatches=records.Skip(Mathf.Max(0,records.Count-20)).Select(x=>x.Copy()).ToArray(),
                recentEvents=events.Skip(Mathf.Max(0,events.Count-25)).ToArray(),recentCycleSeconds=cycles.ToArray(),
                catalog=capsuleCatalog.Where(x=>x!=null&&!string.IsNullOrEmpty(x.name)).Take(50).ToArray(),
                byCapsule=all.GroupBy(x=>x.capsule??"UNKNOWN").Select(g=>new CapsuleSummary{name=g.Key,requested=g.Sum(x=>x.requested),
                    mechanicalCompleted=g.Sum(x=>x.completed),cameraCorrect=g.Where(x=>x.delivered>=0).Sum(x=>x.delivered),
                    observedBatches=g.Count(x=>x.delivered>=0),totalBatches=g.Count()}).OrderByDescending(x=>x.requested).ToArray()};
            var qty=PeetaRead.Get(catalog,"quantityDisplayText") as TMPro.TMP_Text;
            if(qty&&int.TryParse(qty.text,out int num))s.selectedQuantity=num;
            Snapshot=s;observed=true;previousRunning=r;Changed?.Invoke(s);
        }
        public string SnapshotJson()=>Snapshot==null?"{\"connected\":false}":JsonUtility.ToJson(Snapshot);
        public string ExportCsv()
        {
            string folder=Path.Combine(Application.persistentDataPath,"PEETA_Exports");Directory.CreateDirectory(folder);
            string stamp=DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");string file=Path.Combine(folder,"PEETA_Batches_"+stamp+".csv");
            var b=new StringBuilder("batch,started,ended,capsule,requested,planned,mechanical_completed,quality_passed_attempts,quality_failed_attempts,camera_correct,wrong_on_table,unavailable_scans,active_seconds,held_seconds,outcome,quality_state\n");
            var all=new List<BatchRecord>(records);if(active!=null)all.Add(active);
            foreach(var x in all)
                b.AppendLine(string.Join(",",new[]{x.number.ToString(),Csv(x.started),Csv(x.ended),Csv(x.capsule),x.requested.ToString(),x.planned.ToString(),x.completed.ToString(),
                    x.qualityAvailable?x.passed.ToString():"",x.qualityAvailable?x.failed.ToString():"",x.delivered>=0?x.delivered.ToString():"",
                    x.wrong>=0?x.wrong.ToString():"",x.qualityAvailable?x.unavailable.ToString():"",x.activeSeconds.ToString("F2",CultureInfo.InvariantCulture),
                    x.heldSeconds.ToString("F2",CultureInfo.InvariantCulture),Csv(x.outcome),Csv(x.qualityState)}));
            File.WriteAllText(file,b.ToString(),new UTF8Encoding(true));
            var e=new StringBuilder("session_seconds,time,category,message\n");foreach(var x in events)
                e.AppendLine(x.seconds.ToString("F2",CultureInfo.InvariantCulture)+","+Csv(x.timestamp)+","+Csv(x.category)+","+Csv(x.message));
            File.WriteAllText(Path.Combine(folder,"PEETA_Events_"+stamp+".csv"),e.ToString(),new UTF8Encoding(true));
            return file;
        }
        static string Csv(string v)
        {v=v??"";if(v.Length>0&&"=+-@\t\r".IndexOf(v[0])>=0)v="'"+v;return "\""+v.Replace("\"","\"\"")+"\"";}
    }
}
