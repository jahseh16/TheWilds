using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using S = Wilds.MenuStyle;

namespace Wilds
{
    /// <summary>
    /// Who one plays as: the page between the main menu and the game, the same for playing alone, creating a room and joining.
    ///  - the choice is remembered on the device. Alone, the scene's own survivor puts the woman's body on before it wakes; in a
    ///    room it travels in the connection request and the server spawns that player's prefab, so every device sees it;
    ///  - the voice goes with the body (SurvivorVoice.woman);
    ///  - and the blur of the forest behind the entry pages (MenuBlurPass): gone, material included, once the game starts.
    /// </summary>
    public partial class NetworkMenu
    {
        [Header("Man / woman")]
        [SerializeField] GameObject womanVisual;                         // Ch02, for the scene's own survivor
        [SerializeField] GameObject womanPlayer;                         // NetworkPlayerWoman, for the rooms
        [SerializeField] Texture2D manPortrait, womanPortrait;
        [SerializeField] Shader blurShader;                              // referenced so it ships in the build

        const string WomanKey = "wilds_woman";
        bool woman;
        Action afterCharacter;
        readonly Image[] cards = new Image[2], cardMarks = new Image[2];
        readonly RawImage[] portraits = new RawImage[2];
        readonly Text[] cardNames = new Text[2];
        Material blurMaterial;
        MenuBlurPass blurPass;

        /// <summary>The blur is running (false in the game, always).</summary>
        public bool Blurred => blurPass != null;

        // ---------- the page ----------

        void BuildCharacter(RectTransform c)
        {
            woman = PlayerPrefs.GetInt(WomanKey, 0) == 1;
            S.Heading(c, "PERSONAJE", 300, Column, 84);
            S.Label(c, "Elige con quién vas a sobrevivir.", 0, 184, Column, 48, 30, S.Stone);
            S.Button(c, "CONTINUAR", null, 0, -206, 420, 104, 40, true, () => { var next = afterCharacter; if (next != null) next(); });
            S.Button(c, "VOLVER", null, 440, -206, 200, 104, 34, false, () => Show(Page.Main));
            for (int i = 0; i < 2; i++) Card(c.parent, i);
            Choose(woman);
        }

        void Card(Transform page, int i)
        {
            bool isWoman = i == 1;
            const float w = 420f, h = 840f;
            var box = cards[i] = S.Box(page, isWoman ? "Mujer" : "Hombre", i == 1 ? -110 : -110 - w - 30, 0, w, h, S.Plate, new Vector2(1f, 0.5f));
            box.raycastTarget = true;
            var b = box.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.targetGraphic = box;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => Choose(isWoman));
            var p = S.Rect(box.transform, "Retrato", 0, 40, 380, 760, new Vector2(0.5f, 0.5f));
            portraits[i] = p.gameObject.AddComponent<RawImage>(); portraits[i].texture = isWoman ? womanPortrait : manPortrait; portraits[i].raycastTarget = false;
            cardNames[i] = S.Label(box.transform, isWoman ? "MUJER" : "HOMBRE", 0, -h * 0.5f + 48, w, 64, 46, S.Bone, true, TextAnchor.MiddleCenter);
            cardMarks[i] = S.Bar(box.transform, 0, -h * 0.5f + 4, w, 8, S.Moss);
        }

        void Choose(bool isWoman)
        {
            woman = isWoman;
            PlayerPrefs.SetInt(WomanKey, woman ? 1 : 0); PlayerPrefs.Save();
            for (int i = 0; i < 2; i++)
            {
                bool on = (i == 1) == woman;
                cards[i].color = on ? S.PlateLit : S.Plate;
                cardMarks[i].enabled = on;
                portraits[i].color = on ? Color.white : new Color(0.42f, 0.44f, 0.42f, 0.9f);
                cardNames[i].color = on ? S.Bone : S.Stone;
            }
        }

        /// <summary>Main menu button: first who, then what.</summary>
        void PickCharacter(Action next)
        {
            if (busy || playing) return;
            afterCharacter = next; Show(Page.Character);
        }

        // ---------- who spawns ----------

        /// <summary>Alone: the scene's survivor, still switched off, changes its body.</summary>
        void DressScenePlayer()
        {
            if (!woman || scenePlayer == null || womanVisual == null || !scenePlayer.TryGetComponent(out AvatarAnimator avatar)) return;
            avatar.Wear(womanVisual);
            if (!scenePlayer.TryGetComponent(out SurvivorVoice voice)) voice = scenePlayer.gameObject.AddComponent<SurvivorVoice>();
            voice.woman = true;
        }

        /// <summary>What a device tells the host when it enters: one letter for the body, then the name.</summary>
        byte[] Introduction() => System.Text.Encoding.UTF8.GetBytes((woman ? "M" : "H") + NetworkPlayer.PendingName);

        static void ReadIntroduction(byte[] data, out string name, out bool isWoman)
        {
            string s = data != null && data.Length > 0 && data.Length <= 64 ? System.Text.Encoding.UTF8.GetString(data) : "H";
            isWoman = s[0] == 'M'; name = NetworkPlayer.CleanName(s.Substring(1));
        }

        GameObject PlayerPrefab(ulong id) => womanPlayer != null && women.Contains(id) ? womanPlayer : network.NetworkConfig.PlayerPrefab;

        // ---------- blur ----------

        bool EntryPage => !playing && page != Page.None && page != Page.Pause;

        void UpdateBlur()
        {
            if (EntryPage == (blurPass != null)) return;
            if (EntryPage)
            {
                if (blurShader == null || !blurShader.isSupported) return;
                blurMaterial = new Material(blurShader) { hideFlags = HideFlags.DontSave };
                blurPass = new MenuBlurPass(blurMaterial);
                RenderPipelineManager.beginCameraRendering += EnqueueBlur;
            }
            else StopBlur();
        }

        void StopBlur()
        {
            if (blurPass == null) return;
            RenderPipelineManager.beginCameraRendering -= EnqueueBlur;
            blurPass = null;
            Destroy(blurMaterial); blurMaterial = null;
        }

        void EnqueueBlur(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game || camera != Camera.main) return;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data.scriptableRenderer != null) data.scriptableRenderer.EnqueuePass(blurPass);
        }
    }
}
