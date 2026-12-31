using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wilds
{
    public enum RunState { Ready, Running }

    /// <summary>Owner of run state. Survival sandbox: the first goal is to light a campfire; no lose state by design.</summary>
    public class GameLoop : MonoBehaviour
    {
        public BuildSystem build;
        public bool FirstFireLit { get; private set; }
        public RunState State { get; private set; } = RunState.Ready;
        public event Action<RunState> StateChanged;

        void Awake() { build.Ignited += OnIgnited; }
        void Start() { Set(RunState.Running); }
        void OnDestroy() { if (build != null) build.Ignited -= OnIgnited; }

        void OnIgnited() => FirstFireLit = true;

        void Set(RunState s) { State = s; StateChanged?.Invoke(s); }
        public void Restart() { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
    }
}
