using UdonSharp;
using UnityEngine;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class BedCollision : UdonSharpBehaviour
    {
        public GameObject[] solids;
        public Renderer ink;
        public Texture solidIcon, passIcon;
        private bool solid = true;

        public override void Interact()
        {
            solid = !solid;
            for (int i = 0; i < solids.Length; ++i)
                solids[i].layer = solid ? 0 : 17;
            ink.material.mainTexture = solid ? solidIcon : passIcon;
        }
    }
}
