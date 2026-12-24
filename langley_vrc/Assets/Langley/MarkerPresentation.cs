using QvPen.UdonScript;
using UdonSharp;
using UnityEngine;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MarkerPresentation : UdonSharpBehaviour
    {
        public QvPen_Pen pen;
        public Transform cap;
        public Animator capAnimator;
        public Transform box;
        public GameObject menu;

        private bool posted;

        private void Update() => _Refresh();

        public void _Refresh()
        {
            // QvPen replicates StartUsing/EndUsing, including to late joiners.
            // Local IsUser also covers the frame before the network event.
            bool held = pen.isHeld || pen.IsUser;
            if (posted != held)
            {
                posted = held;
                if (capAnimator) capAnimator.SetBool("Posted", held);
            }

            Vector3 delta = pen.transform.position - box.position;
            bool inside = Mathf.Abs(delta.x) < .046f && Mathf.Abs(delta.z) < .077f
                          && delta.y > -.01f && delta.y < .176f;
            if (menu.activeSelf == inside)
                menu.SetActive(!inside);
        }
    }
}
