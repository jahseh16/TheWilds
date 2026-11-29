using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wilds
{
    public enum RunState { Ready, Running, Won }

    /// <summary>Owner of run state. Survival sandbox: the first goal is to light a campfire; no lose state by design.</summary>
    public class GameLoop : MonoBehaviour
    {
        public BuildSystem build;
        public string goalBuildLabel = "Fogata";
        public RunState State { get; private set; } = RunState.Ready;
        public event Action<RunState> StateChanged;

        void Awake() { build.Placed += OnPlaced; }
        void Start() { Set(RunState.Running); }
        void OnDestroy() { if (build != null) build.Placed -= OnPlaced; }

        void OnPlaced(BuildDef d)
        {
            if (State == RunState.Running && d.label == goalBuildLabel) Set(RunState.Won);
        }

        void Set(RunState s) { State = s; StateChanged?.Invoke(s); }
        public void Restart() { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
    }
}
