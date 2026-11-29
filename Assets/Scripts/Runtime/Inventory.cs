using System;
using UnityEngine;

namespace Wilds
{
    public enum ItemType { Log, Stone }

    public class Inventory : MonoBehaviour
    {
        public int Logs;
        public int Stones;
        public event Action Changed;

        public void Add(ItemType t, int n)
        {
            if (t == ItemType.Log) Logs += n; else Stones += n;
            Changed?.Invoke();
        }

        public bool Has(int logs, int stones) { return Logs >= logs && Stones >= stones; }

        public bool Spend(int logs, int stones)
        {
            if (!Has(logs, stones)) return false;
            Logs -= logs; Stones -= stones;
            Changed?.Invoke();
            return true;
        }
    }
}
