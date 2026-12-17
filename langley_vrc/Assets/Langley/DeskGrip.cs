using UdonSharp;
using UnityEngine;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class DeskGrip : UdonSharpBehaviour
    {
        public Workstation desk;
        public int device;
        public override void OnPickup() { desk.Lift(device); }
        public override void OnDrop() { desk.Release(device); }
        public override void OnPickupUseDown() { if (device == 4) desk.drawing = true; }
        public override void OnPickupUseUp() { if (device == 4) desk.drawing = false; }
    }
}
