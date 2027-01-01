using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>A survivor's life, whoever keeps it: SoloLife playing alone, PlayerHealth in a room.</summary>
    public interface ISurvivorLife
    {
        int Current { get; }
        bool Alive { get; }
        /// <summary>A blow from the island itself (a cannibal). In a room only the host may call it.</summary>
        void Wound(int amount);
    }

    /// <summary>
    /// The health bar (top left) and the red flash of a blow, for this device's survivor. Only shows what it is told: the same
    /// one in Solo and in a room. The rules of healing are here too, so both lives follow them.
    /// </summary>
    public class LifeHud : MonoBehaviour
    {
        public const int Max = 100;
        public const float HealAfter = 10f, HealEvery = 0.5f;            // s without a blow; then 1 HP every half second

        RectTransform fill;
        Image flash, fillImage;
        Text text;
        float alpha;

        public static LifeHud Create(Transform owner)
        {
            var go = new GameObject("HealthCanvas", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(owner, false);
            var hud = go.AddComponent<LifeHud>();
            hud.Build();
            return hud;
        }

        public void Show(int hp)
        {
            float t = Mathf.Clamp01(hp / (float)Max);
            fill.anchorMax = new Vector2(t, 1f);
            fillImage.color = Color.Lerp(new Color(0.85f, 0.18f, 0.12f), new Color(0.35f, 0.80f, 0.30f), t);
            text.text = hp + " / " + Max;
        }

        public void Flash(float strength) { alpha = Mathf.Max(alpha, strength); }

        void Update()
        {
            if (alpha <= 0f) return;
            alpha = Mathf.MoveTowards(alpha, 0f, Time.deltaTime * 1.6f);
            flash.color = new Color(0.85f, 0.05f, 0.03f, alpha);
            flash.enabled = alpha > 0f;
        }

        void Build()
        {
            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)transform;

            // red hit flash over the whole screen (no raycasts: touches go through)
            var fgo = new GameObject("HitFlash", typeof(RectTransform), typeof(Image));
            var fr = (RectTransform)fgo.transform; fr.SetParent(root, false);
            fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
            flash = fgo.GetComponent<Image>(); flash.raycastTarget = false; flash.enabled = false;

            // health bar: top left, under the inventory and goal lines
            var bg = new GameObject("HealthBar", typeof(RectTransform), typeof(Image));
            var br = (RectTransform)bg.transform; br.SetParent(root, false);
            br.anchorMin = br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 1f);
            br.anchoredPosition = new Vector2(40f, -185f); br.sizeDelta = new Vector2(360f, 34f);
            var bgi = bg.GetComponent<Image>(); bgi.color = new Color(0.04f, 0.05f, 0.06f, 0.65f); bgi.raycastTarget = false;
            var fl = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill = (RectTransform)fl.transform; fill.SetParent(br, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(3f, 3f); fill.offsetMax = new Vector2(-3f, -3f);
            fillImage = fl.GetComponent<Image>(); fillImage.raycastTarget = false;
            var tgo = new GameObject("Hp", typeof(RectTransform), typeof(Text), typeof(Outline));
            var tr = (RectTransform)tgo.transform; tr.SetParent(br, false);
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
            text = tgo.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = 24; text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter; text.color = Color.white; text.raycastTarget = false;
            Show(Max);
        }
    }
}
