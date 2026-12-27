using System.Collections.Generic;
using UnityEngine;

namespace PEETA.ProtectionMachineGuards
{
    [DisallowMultipleComponent]
    public sealed class PMGExactPauseResumeAdapter : PMGPauseResumeAdapter
    {
        public PMGRobotBridge bridge;
        private bool held, interrupted, aborted;
        private readonly HashSet<Clamping> heldGrippers=new HashSet<Clamping>();
        public override bool HasInterruptedCycle => held && interrupted && !aborted;
        private void Add(Clamping[] grippers)
        {
            if (grippers==null) return;
            foreach(var g in grippers) if(g) heldGrippers.Add(g);
        }
        public override bool TryPauseForDoor()
        {
            if (held) return true;
            if (!bridge) bridge=GetComponent<PMGRobotBridge>();
            if (!bridge || !bridge.IsConfigured) return false;
            interrupted=bridge.AnyOperationActive;
            aborted=bridge.robotMotion.IsEmergencyStopped;
            heldGrippers.Clear();
            Add(bridge.robotProgram.grippers);
            Add(bridge.oldEmergencyButton.grippers);
            Add(bridge.robotModel.GetComponentsInChildren<Clamping>(true));
            if (!bridge.robotMotion.BeginGuardPause()) return false;
            foreach(var g in heldGrippers) if(g) g.SetGuardPause(true);
            held=true; return true;
        }
        private bool ReleaseHold()
        {
            if (!held || !bridge || !bridge.robotMotion) return false;
            foreach(var g in heldGrippers) if(g) g.SetGuardPause(false);
            bridge.robotMotion.EndGuardPause();
            heldGrippers.Clear();held=false;interrupted=false;aborted=false;return true;
        }
        public override bool TryResumeAfterDoor()
        {
            if (!held || aborted || !bridge || bridge.robotMotion.IsEmergencyStopped) return false;
            return ReleaseHold();
        }
        public override void AbortPreservedCycle() { interrupted=false; if(held) aborted=true; }
        public override bool TryDiscardDoorHoldAfterAbort()
        {
            if (!held || !bridge || (!aborted && !bridge.robotMotion.IsEmergencyStopped)) return false;
            return ReleaseHold();
        }
    }
}
