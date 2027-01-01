using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Wilds.Gameplay;
using Symbol = Wilds.Gameplay.SiteIcon.Symbol;

namespace Wilds
{
    /// <summary>Builds the whole mobile HUD in code: joystick, look area, action buttons, build menu, inventory, goal, messages.</summary>
    public partial class TouchUI : MonoBehaviour
    {
        public InputBridge input;
        public PlayerActions actions;
        public Inventory inventory;
        public BuildSystem build;
        public GameLoop loop;

        /// <summary>White line icons (Assets/Art/UI/Icons). A button whose icon is missing shows its name instead.</summary>
        [System.Serializable]
        public class HudIcons { public Sprite hit, shoot, jump, pickup, build, sun, moon, view1st, view3rd, log; }
        public HudIcons icons = new HudIcons();

        Font font;
        Text inventoryText, resourceText, messageText;
        Image hitIcon, horaIcon, viewIcon;
        CameraRig rig;
        TimeOfDay tod;
        float labelTimer;
        GameObject actionGroup, buildMenu, previewGroup, siteGroup;
        Text pickupHint;
        RectTransform supply, remove;
        SiteIcon removeIcon, actionIcon;
        readonly SiteIcon[] materialIcons = new SiteIcon[3];
        readonly Text[] counts = new Text[3];
        static readonly Color Amber = new Color(1f, 0.75f, 0.35f);
        int secondsShown;
        string currentHint;
        float confirmUntil;
        bool inventoryDirty;
        internal BuildSiteState ShownSite { get; private set; }
        internal long ShownRevision { get; private set; }
        internal bool ConfirmingRemoval => confirmUntil > Time.time;
        Coroutine msgRoutine;

        void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var events = EventSystem.current ?? FindFirstObjectByType<EventSystem>();
            if (events == null) events = new GameObject("EventSystem").AddComponent<EventSystem>();
            if (!events.TryGetComponent<InputSystemUIInputModule>(out var module))
                module = events.gameObject.AddComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null) module.AssignDefaultActions();
            module.enabled = true;
            BuildCanvas();
        }

        void OnEnable()
        {
            inventory.Changed += RefreshInventory;
            if (actions != null) actions.Message += ShowMessage;
            build.Message += ShowMessage;
            build.PreviewChanged += OnPreviewChanged;
        }

        void OnDisable()
        {
            if (matOpen) CloseMat();
            inventory.Changed -= RefreshInventory;
            if (actions != null) actions.Message -= ShowMessage;
            build.Message -= ShowMessage;
            build.PreviewChanged -= OnPreviewChanged;
        }

        void Start()
        {
            RefreshInventory();
            tod = FindFirstObjectByType<TimeOfDay>();
            RefreshLabels();
            if (rig != null) { rig.ViewChanged += OnViewChanged; OnViewChanged(rig.FirstPerson); }
        }

        void OnDestroy() { if (rig != null) rig.ViewChanged -= OnViewChanged; }

        /// <summary>GOLPEAR with empty hands (an axe), DISPARAR with a firearm out (a sight).</summary>
        public void SetHitLabel(string t)
        {
            SetIcon(hitIcon, t == "DISPARAR" ? icons.shoot : icons.hit);
            var caption = hitIcon == null ? actionGroup.transform.Find("Golpear/Label") : null;      // no icons in this scene
            if (caption != null) caption.GetComponent<Text>().text = t;
        }

        static void SetIcon(Image im, Sprite s) { if (im != null && s != null && im.sprite != s) im.sprite = s; }

        /// <summary>Multiplayer: the local survivor spawns after the HUD is built; its messages go to this HUD from then on.</summary>
        public void BindActions(PlayerActions a)
        {
            if (actions == a) return;
            if (actions != null && isActiveAndEnabled) actions.Message -= ShowMessage;
            actions = a;
            if (actions != null && isActiveAndEnabled) actions.Message += ShowMessage;
        }

        void OnViewChanged(bool firstPerson) { SetIcon(viewIcon, firstPerson ? icons.view1st : icons.view3rd); }

        void Update()
        {
            UpdateCraftControls();
            if (matOpen) return;
            RefreshInteraction();
            UpdateDrinkControl();
            labelTimer -= Time.unscaledDeltaTime;
            if (labelTimer > 0f) return;
            labelTimer = 0.3f; RefreshLabels();
        }

        void RefreshLabels()
        {
            if (tod != null) SetIcon(horaIcon, tod.Moment >= 3 ? icons.moon : icons.sun);      // 3 = Anochecer, 4 = Noche
            if (rig != null) OnViewChanged(rig.FirstPerson);      // the rig may load the saved view after this HUD starts
        }

        void RefreshInventory()
        {
            inventoryText.text = inventory.Logs.ToString();
            var pack = inventory.State;
            resourceText.text = $"Palos {pack[ItemId.Stick]}   Hojas {pack[ItemId.Leaf]}   Piedras {pack[ItemId.Stone]}";
            inventoryDirty = true;
            RefreshCraftControls();
        }

        internal void AskRemoval()
        {
            confirmUntil = Time.time + 3f;
            removeIcon.Show(Symbol.Check);
            removeIcon.color = Amber;
        }

        void RefreshInteraction()
        {
            bool active = !build.Previewing && !buildMenu.activeSelf;
            var hint = active && actions != null ? actions.PickupHint : null;
            if (hint != currentHint)
            {
                currentHint = hint;
                pickupHint.text = hint == null ? "" : "Recoger · " + hint;
            }
            var site = active ? build.Focus : null;
            int seconds = site == null ? 0 : (int)System.Math.Ceiling(site.FuelSeconds);
            if (site == ShownSite)
            {
                if (site == null) return;
                if (ShownRevision == site.Revision && !inventoryDirty && (confirmUntil == 0 || ConfirmingRemoval))
                {
                    if (secondsShown != seconds) ShowTime(seconds);
                    return;
                }
            }

            if (site != ShownSite || site == null || site.Revision != ShownRevision || !ConfirmingRemoval)
                confirmUntil = 0;
            ShownSite = site;
            siteGroup.SetActive(site != null);
            if (site == null) return;
            inventoryDirty = false;
            ShownRevision = site.Revision;
            secondsShown = seconds;
            bool ready = site.Status == BuildStatus.Completed;
            remove.gameObject.SetActive(!ready);
            removeIcon.Show(ConfirmingRemoval ? Symbol.Check : Symbol.Remove);
            removeIcon.color = ConfirmingRemoval ? Amber : Color.white;
            for (int i = 0; i < counts.Length; i++)
            {
                materialIcons[i].gameObject.SetActive(false);
                counts[i].gameObject.SetActive(false);
            }
            if (ready)
            {
                bool feed = site.IsLit || seconds == 0;
                PlaceSupply(feed ? 222 : 160, false);
                actionIcon.Show(feed ? Symbol.Plus : Symbol.Fire);
                actionIcon.color = Amber;
                if (feed)
                {
                    materialIcons[0].gameObject.SetActive(true);
                    materialIcons[0].Show(Symbol.Leaf);
                    materialIcons[0].color = Color.white;
                    materialIcons[0].rectTransform.anchoredPosition = new Vector2(25, 0);
                }
                counts[0].gameObject.SetActive(true);
                counts[0].rectTransform.anchoredPosition = new Vector2(feed ? -50 : -20, 0);
                counts[0].color = site.IsLit ? Amber : Color.white;
                ShowTime(seconds);
                return;
            }

            var cost = site.Plan.Cost;
            bool stone = cost[ItemId.Stone] > 0;
            int slots = cost[ItemId.Log] > 0 ? 1 : stone ? 3 : 2;
            float width = 70 + 108 * slots;
            PlaceSupply(width, true);
            actionIcon.Show(Symbol.Plus);
            actionIcon.color = Color.white;
            var next = site.NextMaterial(inventory.State);
            if (slots == 1) MaterialCount(0, ItemId.Log, Symbol.Log, next);
            else
            {
                MaterialCount(0, ItemId.Stick, Symbol.Stick, next);
                MaterialCount(1, ItemId.Leaf, Symbol.Leaf, next);
                if (stone) MaterialCount(2, ItemId.Stone, Symbol.Stone, next);
            }
        }

        void ShowTime(int seconds)
        {
            secondsShown = seconds;
            counts[0].text = $"{seconds / 60}:{seconds % 60:00}";
        }

        void PlaceSupply(float width, bool removable)
        {
            supply.sizeDelta = new Vector2(width, 108);
            supply.anchoredPosition = new Vector2(removable ? 64 : 0, 108);
            remove.anchoredPosition = new Vector2(-width / 2 - 8, 108);
            actionIcon.rectTransform.anchoredPosition = new Vector2(width / 2 - 36, 0);
        }

        void MaterialCount(int slot, ItemId item, Symbol icon, ItemId next)
        {
            var site = ShownSite;
            var tint = site.Needed(item) == 0 ? new Color(0.6f, 0.85f, 0.64f) :
                item == next ? Amber : Color.white;
            Counter(slot, -supply.sizeDelta.x / 2 + 40 + slot * 108, icon,
                $"{site.Delivered(item)}/{site.Plan.Cost[item]}", tint);
        }

        void Counter(int slot, float x, Symbol icon, string value, Color tint)
        {
            var glyph = materialIcons[slot];
            var count = counts[slot];
            glyph.gameObject.SetActive(true);
            glyph.rectTransform.anchoredPosition = new Vector2(x, 0);
            glyph.Show(icon);
            glyph.color = tint;
            count.gameObject.SetActive(true);
            count.rectTransform.anchoredPosition = new Vector2(x + 47, 0);
            count.text = value;
            count.color = tint;
        }

        void OnPreviewChanged(bool on)
        {
            actionGroup.SetActive(!on);
            previewGroup.SetActive(on);
            buildMenu.SetActive(false);
            if (on) ShowMessage("Marca gratis en verde · Busca suelo plano y seco");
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
            // fully transparent and culled: it takes touches without being blended over 60% of the screen every frame
            var look = Panel(root, "LookArea", new Vector2(0.4f, 0), new Vector2(1, 1), Color.clear);
            look.GetComponent<CanvasRenderer>().cullTransparentMesh = true;
            look.gameObject.AddComponent<LookArea>().input = input;

            // joystick: bottom-left. The pivot is the centre: VirtualJoystick measures the finger from it
            var jbase = Img(root, "Joystick", null, Color.white, Vector2.zero, Vector2.zero, new Vector2(300, 300), new Vector2(260, 260));
            HudStyle.Paint(jbase.GetComponent<Image>(), HudStyle.Fill);
            var knob = Img(jbase, "Knob", null, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, 130), Vector2.zero);
            HudStyle.Paint(knob.GetComponent<Image>(), new Color(0.90f, 0.92f, 0.95f, 0.38f));
            knob.GetComponent<Image>().raycastTarget = false;
            var joy = jbase.gameObject.AddComponent<VirtualJoystick>();
            joy.input = input; joy.knob = knob; joy.radius = 110f;

            // HUD. Logs: a small icon and the count
            var logs = Img(root, "Logs", null, Color.white, new Vector2(0, 1), new Vector2(0, 1), new Vector2(124, 60), new Vector2(102, -62));
            HudStyle.Paint(logs.GetComponent<Image>(), HudStyle.Fill);
            logs.GetComponent<Image>().raycastTarget = false;
            if (icons.log != null) Icon(logs, icons.log, 42, new Vector2(-30, 0));
            inventoryText = Label(logs, "Count", 30, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(60, 0), new Vector2(60, 60));
            inventoryText.color = Color.white;
            resourceText = Label(root, "Resources", 28, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -106), new Vector2(720, 48));
            messageText = Label(root, "Message", 38, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(1200, 70));
            messageText.rectTransform.pivot = new Vector2(0.5f, 1);

            // normal action buttons (bottom-right)
            actionGroup = new GameObject("Actions", typeof(RectTransform));
            var ag = (RectTransform)actionGroup.transform; ag.SetParent(root, false);
            Stretch(ag);
            hitIcon = IconButton(ag, "Golpear", icons.hit, 112, new Vector2(1, 0), new Vector2(-170, 190), new Vector2(240, 240), () => input.RequestHit());
            ag.Find("Golpear").gameObject.AddComponent<HoldButton>().input = input;            // held = automatic fire
            IconButton(ag, "Saltar", icons.jump, 88, new Vector2(1, 0), new Vector2(-440, 330), new Vector2(190, 190), () => input.RequestJump());
            IconButton(ag, "Recoger", icons.pickup, 88, new Vector2(1, 0), new Vector2(-440, 120), new Vector2(190, 190), () => input.RequestPickup());

            // top centre: HORA (next of the 5 moments), VISTA (1st / 3rd person), CONSTRUIR (build menu)
            var top = new Vector2(0.5f, 1); var pillSize = new Vector2(132, 76);
            horaIcon = IconButton(root, "Hora", icons.sun, 44, top, new Vector2(-156, -62), pillSize,
                                  () => { if (tod != null) { tod.NextMoment(); ShowMessage(tod.MomentName); RefreshLabels(); } });
            rig = FindFirstObjectByType<CameraRig>();
            viewIcon = IconButton(root, "Vista", icons.view3rd, 44, top, new Vector2(0, -62), pillSize, () => { if (input != null) input.RequestToggleView(); });
            IconButton(ag, "Construir", icons.build, 44, top, new Vector2(156, -62), pillSize, () => buildMenu.SetActive(!buildMenu.activeSelf));

            // FPS counter: bottom-left corner, under the joystick, small and quiet
            var pill = Panel(root, "FpsCounter", Vector2.zero, Vector2.zero, new Color(0.04f, 0.05f, 0.06f, 0.55f));
            pill.pivot = Vector2.zero; pill.sizeDelta = new Vector2(250, 44); pill.anchoredPosition = new Vector2(24, 18);
            pill.GetComponent<Image>().raycastTarget = false;
            var fps = pill.gameObject.AddComponent<FpsCounter>();
            fps.fpsText = Label(pill, "Fps", 24, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(12, -4), new Vector2(110, 36));
            fps.msText = Label(pill, "Ms", 24, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(112, -4), new Vector2(136, 36));
            fps.fpsText.text = "-- FPS"; fps.msText.text = "| -- ms";

            // build menu
            buildMenu = new GameObject("BuildMenu", typeof(RectTransform), typeof(Image));
            var bm = (RectTransform)buildMenu.transform; bm.SetParent(root, false);
            bm.anchorMin = bm.anchorMax = bm.pivot = new Vector2(0.5f, 1);            // under the top buttons
            bm.anchoredPosition = new Vector2(0, -130); bm.sizeDelta = new Vector2(520, 60 + 110 * build.Menu.Length);
            buildMenu.GetComponent<Image>().color = new Color(HudStyle.Fill.r, HudStyle.Fill.g, HudStyle.Fill.b, 0.8f);
            for (int i = 0; i < build.Menu.Length; i++)
            {
                int idx = i; var d = build.Menu[i];
                int seconds = StarterRules.InitialFuel(d.Plan);
                string title = seconds > 0 ? $"{d.label} · {seconds / 60} min" : d.label;
                string cost = d.Cost;
                Button(bm, "Opt" + i, title + "\n" + cost, new Vector2(0.5f, 1), new Vector2(0, -70 - 110 * i), new Vector2(460, 95), 28, () => build.BeginPreview(idx));
            }
            buildMenu.SetActive(false);

            // preview buttons
            previewGroup = new GameObject("PreviewButtons", typeof(RectTransform));
            var pg = (RectTransform)previewGroup.transform; pg.SetParent(root, false);
            Stretch(pg);
            Button(pg, "Confirmar", "MARCAR", new Vector2(1, 0), new Vector2(-190, 190), new Vector2(280, 130), 34, () => build.Confirm());
            Button(pg, "Cancelar", "CANCELAR", new Vector2(1, 0), new Vector2(-190, 340), new Vector2(280, 90), 30, () => build.EndPreview());
            Button(pg, "Girar", "GIRAR", new Vector2(1, 0), new Vector2(-190, 450), new Vector2(280, 90), 30, build.Rotate);
            previewGroup.SetActive(false);

            // Keep pickup available even if a resource lies inside a pending plan.
            var bottom = new Vector2(0.5f, 0);
            pickupHint = Label(ag, "PickupTarget", 30, TextAnchor.MiddleCenter, bottom, new Vector2(0, 300), new Vector2(540, 60));
            siteGroup = new GameObject("Worksite", typeof(RectTransform));
            var group = (RectTransform)siteGroup.transform;
            group.SetParent(ag, false);
            Stretch(group);
            supply = Pressable(group, "Aportar", bottom, Vector2.zero, new Vector2(286, 108), null);
            supply.gameObject.AddComponent<SiteButton>().Hud = this;
            actionIcon = Glyph(supply, 42);
            var center = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < counts.Length; i++)
            {
                materialIcons[i] = Glyph(supply, 38);
                counts[i] = Label(supply, "Amount", 28, TextAnchor.MiddleCenter,
                    center, Vector2.zero, new Vector2(74, 50));
                counts[i].rectTransform.pivot = center;
            }

            remove = Pressable(group, "Retirar", bottom, Vector2.zero, new Vector2(108, 108), null);
            removeIcon = Glyph(remove, 48);
            var cancel = remove.gameObject.AddComponent<SiteButton>();
            cancel.Hud = this;
            var ring = Icon(remove, HudStyle.HoldRing, 112, Vector2.zero);
            ring.color = Amber;
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillAmount = 0;
            cancel.Ring = ring;
            siteGroup.SetActive(false);
            BuildCraftControls(root, ag);
            BuildDrinkControl(ag);
        }

        static SiteIcon Glyph(RectTransform parent, float size)
        {
            var go = new GameObject("Symbol", typeof(RectTransform), typeof(CanvasRenderer), typeof(SiteIcon));
            var glyph = go.GetComponent<SiteIcon>();
            glyph.rectTransform.SetParent(parent, false);
            glyph.rectTransform.sizeDelta = new Vector2(size, size);
            glyph.raycastTarget = false;
            return glyph;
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

        RectTransform Pressable(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos; r.sizeDelta = size;
            var b = go.GetComponent<UnityEngine.UI.Button>(); b.targetGraphic = go.GetComponent<Image>();
            if (onClick != null) b.onClick.AddListener(onClick);
            HudStyle.Paint(b);
            return r;
        }

        /// <summary>A button with only an icon. The compact ones take touches a little outside their shape (48 dp minimum).</summary>
        Image IconButton(RectTransform parent, string name, Sprite icon, float iconSize, Vector2 anchor, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var r = Pressable(parent, name, anchor, pos, size, onClick);
            float extra = Mathf.Max(0f, (120f - size.y) * 0.5f);
            r.GetComponent<Image>().raycastPadding = new Vector4(0f, -extra, 0f, -extra);      // negative = larger
            if (icon == null) { Caption(r, name.ToUpperInvariant(), size.y < 100f ? 20 : 28); return null; }
            return Icon(r, icon, iconSize, Vector2.zero);
        }

        Image Icon(RectTransform parent, Sprite s, float size, Vector2 pos)
        {
            var c = new Vector2(0.5f, 0.5f);
            var im = Img(parent, "Icon", s, Color.white, c, c, new Vector2(size, size), pos).GetComponent<Image>();
            im.raycastTarget = false;
            return im;
        }

        void Button(RectTransform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            Caption(Pressable(parent, name, anchor, pos, size, onClick), label, fontSize);
        }

        void Caption(RectTransform parent, string label, int fontSize)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform; r.SetParent(parent, false); Stretch(r);
            var t = go.GetComponent<Text>();
            t.font = font; t.text = label; t.fontSize = fontSize; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
        }
    }
}
