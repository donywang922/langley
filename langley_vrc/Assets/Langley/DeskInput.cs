using UdonSharp;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class DeskInput : UdonSharpBehaviour
    {
        public Workstation desk;
        public int action;

        public override void Interact()
        {
            if (action >= 10) desk.PlayKey(action - 10);
            else desk.SelectPage(action);
        }
    }
}
