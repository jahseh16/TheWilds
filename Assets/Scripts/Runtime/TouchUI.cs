using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>Builds the whole mobile HUD in code: joystick, look area, action buttons, build menu, inventory, goal, messages.</summary>
    public class TouchUI : MonoBehaviour
    {
        public InputBridge input;
        public PlayerActions actions;
        public Inventory inventory;
        public BuildSystem build;
        public GameLoop loop;

        Font font;
        Text inventoryText, goalText, messageText, horaText, viewText;
        static string[] horaLabels;                      // "HORA: Día" ... built once: no string garbage in Update
        CameraRig rig;
        TimeOfDay tod;
        float labelTimer;
        GameObject actionGroup, buildMenu, previewGroup, winPanel;
        Coroutine msgRoutine;
        Sprite circle;

        void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            circle = MakeCircle();
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            BuildCanvas();
        }

        void OnEnable()
        {
            inventory.Changed += RefreshInventory;
            if (actions != null) actions.Message += ShowMessage;
            build.Message += ShowMessage;
            build.PreviewChanged += OnPreviewChanged;
            loop.StateChanged += OnState;
        }

        void OnDisable()
        {
            inventory.Changed -= RefreshInventory;
            if (actions != null) actions.Message -= ShowMessage;
            build.Message -= ShowMessage;
            build.PreviewChanged -= OnPreviewChanged;
            loop.StateChanged -= OnState;
        }

        void Start()
        {
            RefreshInventory();
            tod = FindFirstObjectByType<TimeOfDay>();
            if (horaLabels == null) { horaLabels = new string[TimeOfDay.MomentNames.Length]; for (int i = 0; i < horaLabels.Length; i++) horaLabels[i] = "HORA: " + TimeOfDay.MomentNames[i]; }
            RefreshLabels();
            if (rig != null) { rig.ViewChanged += OnViewChanged; OnViewChanged(rig.FirstPerson); }
        }

        void OnDestroy() { if (rig != null) rig.ViewChanged -= OnViewChanged; }

        /// <summary>Multiplayer: the local survivor spawns after the HUD is built; its messages go to this HUD from then on.</summary>
        Text hitLabel;
        /// <summary>GOLPEAR with empty hands, DISPARAR with a firearm out.</summary>
        public void SetHitLabel(string t) { if (hitLabel != null && hitLabel.text != t) hitLabel.text = t; }

        public void BindActions(PlayerActions a)
        {
            if (actions == a) return;
            if (actions != null && isActiveAndEnabled) actions.Message -= ShowMessage;
            actions = a;
            if (actions != null && isActiveAndEnabled) actions.Message += ShowMessage;
        }

        void OnViewChanged(bool firstPerson) { if (viewText != null) viewText.text = "VISTA\n" + (firstPerson ? "1ª" : "3ª"); }

        void Update()
        {
            labelTimer -= Time.unscaledDeltaTime;
            if (labelTimer > 0f) return;
            labelTimer = 0.3f; RefreshLabels();
        }

        void RefreshLabels()
        {
            if (horaText != null && tod != null && horaLabels != null) { var l = horaLabels[tod.Moment]; if (!ReferenceEquals(horaText.text, l)) horaText.text = l; }
        }

        void RefreshInventory() { inventoryText.text = "Troncos: " + inventory.Logs; }

        void OnPreviewChanged(bool on)
        {
            actionGroup.SetActive(!on);
            previewGroup.SetActive(on);
            buildMenu.SetActive(false);
            if (on) ShowMessage("Verde = puedes construir, rojo = no");
        }

        void OnState(RunState s)
        {
            if (s == RunState.Running) goalText.text = "Meta: reúne 5 troncos, abre Construir y enciende una fogata";
            if (s == RunState.Won) { goalText.text = "¡Fogata encendida!"; winPanel.SetActive(true); }
        }

        void ShowMessage(string m)
        {
            messageText.text = m;
            if (msgRoutine != null) StopCoroutine(msgRoutine);
            msgRoutine = StartCoroutine(ClearMessage());
        }

        IEnumerator ClearMessage() { yield return new WaitForSeconds(2.5f); messageText.text = ""; }

        // ---------- construction of the UI ----------

        void BuildCanvas()
        {
            var cgo = new GameObject("TouchCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            // look area: right 60% of the screen, below every button
            var look = Panel(root, "LookArea", new Vector2(0.4f, 0), new Vector2(1, 1), new Color(0, 0, 0, 0.02f));
            look.gameObject.AddComponent<LookArea>().input = input;

            // joystick: bottom-left
            var jbase = Img(root, "Joystick", circle, new Color(1, 1, 1, 0.22f), new Vector2(0, 0), new Vector2(0, 0), new Vector2(300, 300), new Vector2(110, 110));
            jbase.pivot = Vector2.zero;
            var knob = Img(jbase, "Knob", circle, new Color(1, 1, 1, 0.55f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, 130), Vector2.zero);
            knob.GetComponent<Image>().raycastTarget = false;
            var joy = jbase.gameObject.AddComponent<VirtualJoystick>();
            joy.input = input; joy.knob = knob; joy.radius = 110f;

            // HUD
            inventoryText = Label(root, "Inventory", 40, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -30), new Vector2(900, 60));
            goalText = Label(root, "Goal", 30, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -90), new Vector2(1100, 90));
            messageText = Label(root, "Message", 38, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(1200, 70));
            messageText.rectTransform.pivot = new Vector2(0.5f, 1);

            // normal action buttons (bottom-right)
            actionGroup = new GameObject("Actions", typeof(RectTransform));
            var ag = (RectTransform)actionGroup.transform; ag.SetParent(root, false);
            Stretch(ag);
            hitLabel = Button(ag, "Golpear", "GOLPEAR", new Vector2(1, 0), new Vector2(-170, 190), new Vector2(240, 240), new Color(0.80f, 0.40f, 0.20f, 0.85f), 34, () => input.RequestHit());
            var golpear = ag.Find("Golpear");
            if (golpear != null) golpear.gameObject.AddComponent<HoldButton>().input = input;   // held = automatic fire
            Button(ag, "Saltar", "SALTAR", new Vector2(1, 0), new Vector2(-440, 330), new Vector2(190, 190), new Color(0.35f, 0.50f, 0.78f, 0.85f), 28, () => input.RequestJump());
            Button(ag, "Recoger", "RECOGER", new Vector2(1, 0), new Vector2(-440, 120), new Vector2(190, 190), new Color(0.35f, 0.62f, 0.35f, 0.85f), 28, () => input.RequestPickup());
            Button(ag, "Construir", "CONSTRUIR", new Vector2(1, 1), new Vector2(-150, -70), new Vector2(260, 90), new Color(0.30f, 0.45f, 0.70f, 0.85f), 30, () => buildMenu.SetActive(!buildMenu.activeSelf));

            // atmosphere (top row, left of CONSTRUIR): HORA jumps to the next of the 5 moments. No quality button: always High.
            horaText = Button(root, "Hora", "HORA", new Vector2(1, 1), new Vector2(-470, -70), new Vector2(300, 90), new Color(0.55f, 0.38f, 0.62f, 0.85f), 26,
                              () => { if (tod != null) { tod.NextMoment(); ShowMessage(tod.MomentName); RefreshLabels(); } });

            // FPS counter: bottom-left corner, under the joystick, small and quiet
            var pill = Panel(root, "FpsCounter", Vector2.zero, Vector2.zero, new Color(0.04f, 0.05f, 0.06f, 0.55f));
            pill.pivot = Vector2.zero; pill.sizeDelta = new Vector2(250, 44); pill.anchoredPosition = new Vector2(24, 18);
            pill.GetComponent<Image>().raycastTarget = false;
            var fps = pill.gameObject.AddComponent<FpsCounter>();
            fps.fpsText = Label(pill, "Fps", 24, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(12, -4), new Vector2(110, 36));
            fps.msText = Label(pill, "Ms", 24, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(112, -4), new Vector2(136, 36));
            fps.fpsText.text = "-- FPS"; fps.msText.text = "| -- ms";

            // camera view (1st / 3rd person): a small dark round button above GOLPEAR, clear of the joystick, the action buttons
            // and CONFIRMAR/CANCELAR; always visible
            rig = FindFirstObjectByType<CameraRig>();
            var ring = Img(root, "VistaRing", circle, new Color(1f, 1f, 1f, 0.30f), new Vector2(1, 0), new Vector2(1, 0), new Vector2(142, 142), new Vector2(-170, 475));
            ring.GetComponent<Image>().raycastTarget = false;                    // a thin light rim around the dark disc
            viewText = Button(root, "Vista", "VISTA\n3ª", new Vector2(1, 0), new Vector2(-170, 475), new Vector2(134, 134), new Color(0.06f, 0.07f, 0.08f, 0.88f), 26,
                              () => { if (input != null) input.RequestToggleView(); });
            var vb = viewText.GetComponentInParent<UnityEngine.UI.Button>();
            var cb = vb.colors; cb.highlightedColor = Color.white; cb.selectedColor = Color.white; cb.pressedColor = new Color(0.55f, 0.75f, 0.95f); vb.colors = cb;
            viewText.lineSpacing = 0.85f; viewText.color = new Color(0.92f, 0.95f, 0.97f);

            // build menu
            buildMenu = new GameObject("BuildMenu", typeof(RectTransform), typeof(Image));
            var bm = (RectTransform)buildMenu.transform; bm.SetParent(root, false);
            bm.anchorMin = bm.anchorMax = new Vector2(1, 1); bm.pivot = new Vector2(1, 1);
            bm.anchoredPosition = new Vector2(-40, -180); bm.sizeDelta = new Vector2(520, 60 + 110 * build.defs.Length);
            buildMenu.GetComponent<Image>().color = new Color(0.08f, 0.1f, 0.08f, 0.8f);
            for (int i = 0; i < build.defs.Length; i++)
            {
                int idx = i; var d = build.defs[i];
                string cost = (d.logs > 0 ? d.logs + " troncos" : "") + (d.logs > 0 && d.stones > 0 ? ", " : "") + (d.stones > 0 ? d.stones + " piedras" : "");
                Button(bm, "Opt" + i, d.label + "\n" + cost, new Vector2(0.5f, 1), new Vector2(0, -70 - 110 * i), new Vector2(460, 95), new Color(0.35f, 0.5f, 0.3f, 0.95f), 28, () => build.BeginPreview(idx));
            }
            buildMenu.SetActive(false);

            // preview buttons
            previewGroup = new GameObject("PreviewButtons", typeof(RectTransform));
            var pg = (RectTransform)previewGroup.transform; pg.SetParent(root, false);
            Stretch(pg);
            Button(pg, "Confirmar", "CONFIRMAR", new Vector2(1, 0), new Vector2(-190, 190), new Vector2(280, 130), new Color(0.2f, 0.65f, 0.25f, 0.9f), 34, () => build.Confirm());
            Button(pg, "Cancelar", "CANCELAR", new Vector2(1, 0), new Vector2(-190, 340), new Vector2(280, 90), new Color(0.7f, 0.25f, 0.2f, 0.9f), 30, () => build.EndPreview());
            previewGroup.SetActive(false);

            // win panel
            winPanel = new GameObject("WinPanel", typeof(RectTransform), typeof(Image));
            var wp = (RectTransform)winPanel.transform; wp.SetParent(root, false);
            wp.anchorMin = wp.anchorMax = new Vector2(0.5f, 0.5f); wp.sizeDelta = new Vector2(760, 380);
            winPanel.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.05f, 0.9f);
            var wt = Label(wp, "WinText", 52, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(700, 100));
            wt.text = "¡Fogata encendida!\nSobreviviste la primera noche";
            Button(wp, "Seguir", "SEGUIR JUGANDO", new Vector2(0.5f, 0), new Vector2(-190, 80), new Vector2(330, 90), new Color(0.3f, 0.55f, 0.3f, 1), 28, () => winPanel.SetActive(false));
            Button(wp, "Reiniciar", "REINICIAR", new Vector2(0.5f, 0), new Vector2(190, 80), new Vector2(330, 90), new Color(0.6f, 0.4f, 0.2f, 1), 28, () => loop.Restart());
            winPanel.SetActive(false);
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        RectTransform Panel(RectTransform parent, string name, Vector2 amin, Vector2 amax, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = amin; r.anchorMax = amax; r.offsetMin = r.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = c;
            return r;
        }

        RectTransform Img(RectTransform parent, string name, Sprite s, Color c, Vector2 amin, Vector2 amax, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = amin; r.anchorMax = amax; r.sizeDelta = size; r.anchoredPosition = pos;
            var im = go.GetComponent<Image>(); im.sprite = s; im.color = c;
            return r;
        }

        Text Label(RectTransform parent, string name, int size, TextAnchor anchor, Vector2 anchorPoint, Vector2 pos, Vector2 dim)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchorPoint; r.pivot = new Vector2(anchorPoint.x, 1);
            r.anchoredPosition = pos; r.sizeDelta = dim;
            var t = go.GetComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = anchor; t.color = new Color(0.97f, 0.94f, 0.85f);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            go.GetComponent<Outline>().effectColor = new Color(0.1f, 0.12f, 0.08f, 0.9f);
            return t;
        }

        Text Button(RectTransform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color c, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos; r.sizeDelta = size;
            var im = go.GetComponent<Image>(); im.sprite = circle.texture.width > 0 && size.x == size.y ? circle : null; im.color = c;
            go.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(onClick);
            var tgo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var tr = (RectTransform)tgo.transform; tr.SetParent(r, false); Stretch(tr);
            var t = tgo.GetComponent<Text>();
            t.font = font; t.text = label; t.fontSize = fontSize; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            return t;
        }

        static Sprite MakeCircle()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    byte a = (byte)(Mathf.Clamp01(c - d + 1f) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
