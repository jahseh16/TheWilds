using System;
using UnityEngine;

namespace Wilds
{
    public enum CannibalKind : byte { Leader, Normal, Woman, Shaman }

    /// <summary>What a cannibal's body does once, on every device. Flinch is only heard.</summary>
    public enum CannibalAct : byte { None, Scratch, Punch, Heavy, Shout, Hurt, Stagger, Flinch, Die, DieBack, DieSlow }

    public enum CannibalCue { Hurt, Death, Effort, Steps, Blow, Scream }

    /// <summary>One kind of cannibal. A new one is a new entry in CannibalDirector: nothing else to write.</summary>
    [Serializable]
    public class CannibalType
    {
        public CannibalKind kind;
        public GameObject prefab;
        public int hp = 80, damage = 12;
        public float speed = 5f;                     // m/s running (the survivor runs at 5.6)
        public int pool = 1;                         // how many can exist at once
        public bool woman;                           // voice
        [Tooltip("Its two ways of striking.")] public CannibalAct strike = CannibalAct.Scratch, other = CannibalAct.Punch;
    }
}
