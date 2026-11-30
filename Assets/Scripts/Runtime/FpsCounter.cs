using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// "60 FPS | 16.7 ms" in a corner of the HUD, averaged over half a second, coloured green / amber / red. It allocates
    /// nothing while running: every label it can show is built once, up front.
    /// </summary>
    public class FpsCounter : MonoBehaviour
    {
        public Text fpsText, msText;
        public float interval = 0.5f;

        public float Fps { get; private set; }
        public float FrameMs { get; private set; }

        static string[] fpsLabels, msLabels;
        static readonly Color Good = new Color(0.55f, 0.95f, 0.55f), Fair = new Color(1f, 0.82f, 0.35f), Bad = new Color(1f, 0.45f, 0.40f);
        float acc; int frames;

        void Awake()
        {
            if (fpsLabels != null) return;
            fpsLabels = new string[241];
            for (int i = 0; i < fpsLabels.Length; i++) fpsLabels[i] = i + " FPS";
            msLabels = new string[2001];                                  // 0.0 .. 200.0 ms in tenths
            for (int i = 0; i < msLabels.Length; i++) msLabels[i] = "| " + (i / 10) + "." + (i % 10) + " ms";
        }

        void Update()
        {
            acc += Time.unscaledDeltaTime; frames++;
            if (acc < interval) return;
            Fps = frames / acc; FrameMs = acc * 1000f / frames;
            acc = 0f; frames = 0;
            int f = Mathf.Clamp(Mathf.RoundToInt(Fps), 0, fpsLabels.Length - 1);
            int m = Mathf.Clamp(Mathf.RoundToInt(FrameMs * 10f), 0, msLabels.Length - 1);
            if (fpsText != null) { fpsText.text = fpsLabels[f]; fpsText.color = f >= 55 ? Good : f >= 30 ? Fair : Bad; }
            if (msText != null) msText.text = msLabels[m];
        }
    }
}
