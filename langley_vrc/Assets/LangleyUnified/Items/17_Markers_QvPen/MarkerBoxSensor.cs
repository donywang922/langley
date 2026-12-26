using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Single trigger-collider sensor on the marker box (replaces 9 Update loops).
    /// Shows QvPen clear/respawn menu only when at least one marker is pulled out of the box.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MarkerBoxSensor : UdonSharpBehaviour
    {
        public GameObject[] menus;
        public int totalMarkers = 9;
        private int insideCount;

        private void Start()
        {
            insideCount = totalMarkers;
            RefreshUI();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other || !other.GetComponentInParent<MarkerCapController>()) return;
            insideCount = Mathf.Min(totalMarkers, insideCount + 1);
            RefreshUI();
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other || !other.GetComponentInParent<MarkerCapController>()) return;
            insideCount = Mathf.Max(0, insideCount - 1);
            RefreshUI();
        }

        private void RefreshUI()
        {
            bool show = insideCount < totalMarkers;
            if (menus == null) return;
            for (int i = 0; i < menus.Length; i++)
            {
                if (menus[i]) menus[i].SetActive(show);
            }
        }
    }
}
