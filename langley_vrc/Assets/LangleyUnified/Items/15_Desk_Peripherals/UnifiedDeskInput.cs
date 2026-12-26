using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDeskInput : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public int action;

        public override void Interact()
        {
            if (!desk) return;
            if (action >= 10) desk.PlayKey(action - 10);
            else if (action == 7) desk.ToggleMusic();
            else desk.SelectPage(action);
        }
    }
}
