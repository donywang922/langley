using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDeskGrip : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public int device;

        public override void OnPickup()
        {
            if (desk) desk.Lift(device);
        }

        public override void OnDrop()
        {
            if (desk) desk.Release(device);
        }

        public override void OnPickupUseDown()
        {
            if (desk && device == 4) desk.drawing = true;
        }

        public override void OnPickupUseUp()
        {
            if (desk && device == 4) desk.drawing = false;
        }
    }
}
