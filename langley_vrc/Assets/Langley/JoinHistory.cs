using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class JoinHistory : UdonSharpBehaviour
    {
        public GameObject terminal;
        public Text[] details, names;

        // The initial callbacks include players already here. Record when the
        // local client first saw each visit, even with the panel turned off.
        public const int Capacity = 12;
        private int[] ids = new int[Capacity];
        private string[] times = new string[Capacity];
        private string[] players = new string[Capacity];
        private string[] states = new string[Capacity];
        private int count;
        private int next;

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player)) return;
            ids[next] = player.playerId;
            times[next] = DateTime.Now.ToString("HH:mm:ss");
            players[next] = player.displayName.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            states[next] = player.isLocal ? "You" : "Online";
            next = (next + 1) % Capacity;
            if (count < Capacity) count++;
            if (terminal.activeSelf) Draw();
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (player == null) return;
            for (int i = 0; i < count; i++)
            {
                if (ids[i] == player.playerId) states[i] = "Left";
            }
            if (terminal.activeSelf) Draw();
        }

        public override void Interact()
        {
            bool show = !terminal.activeSelf;
            if (show) Draw();
            terminal.SetActive(show);
            InteractionText = show ? "关闭副屏" : "查看加入历史";
        }

        private void Draw()
        {
            for (int row = 0; row < count; row++)
            {
                int i = (next + Capacity - count + row) % Capacity;
                details[row].text = times[i] + "    " + ids[i].ToString().PadRight(8) + states[i];
                names[row].text = players[i];
            }
        }
    }
}
