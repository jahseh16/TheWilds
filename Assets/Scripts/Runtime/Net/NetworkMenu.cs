using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The room menu shown when the island loads (co-op, 2-4 players, Netcode for GameObjects):
    ///  - CREAR SALA: a Unity Relay room through Multiplayer Services (6-letter code, works across the internet without
    ///    opening ports). With no internet or no Relay, it falls back to a direct host on this device's local IP (same Wi-Fi);
    ///  - UNIRSE: a room code (Relay) or an IP address (direct, "192.168.1.20" or "192.168.1.20:7777");
    ///  - JUGAR SOLO: a local host on 127.0.0.1, one click.
    /// While the menu is open the scene camera keeps its authored view and the touch HUD is hidden. The server approves
    /// each connection (at most `maxPlayers`) and places the survivor on a spawn spot on the ground.
    /// When the session ends after playing, the scene reloads into this menu.
    /// </summary>
    public class NetworkMenu : MonoBehaviour
    {
        [SerializeField] NetworkManager network;
        [SerializeField] TouchUI hud;
        [SerializeField, Range(2, 4)] int maxPlayers = 4;
        [SerializeField] ushort port = 7777;
        [Header("Spawn (beach / forest edge)")]
        [SerializeField] Vector3 spawnCenter = new Vector3(560f, 3f, 150f);
        [SerializeField] float spawnYaw;
        [SerializeField] float spawnSpacing = 2.2f;

        const string NameKey = "wilds_player_name";
        static string carriedStatus;                    // a message for the menu after a reload ("La sala se cerró")

        GameObject menuRoot, hudCanvas, roomBar;
        InputField nameField, codeField;
        Text statusText, roomText;
        Button[] menuButtons;
        Font font;
        ISession session;
        string roomLabel = "";
        bool busy, playing, leaving, reloading;
        float barTimer;

        static readonly Vector2[] SpawnOffsets = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, -1f) };

        void Awake()
        {
            Instance = this;
            if (network == null) network = FindAnyObjectByType<NetworkManager>();
            if (hud == null) hud = FindAnyObjectByType<TouchUI>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void OnEnable()
        {
            NetworkPlayer.LocalSpawned += OnLocalSpawned;
            if (network != null)
            {
                network.ConnectionApprovalCallback = Approve;
                network.OnClientStopped += OnClientStopped;
            }
        }

        void OnDisable()
        {
            NetworkPlayer.LocalSpawned -= OnLocalSpawned;
            if (network != null)
            {
                if (network.ConnectionApprovalCallback == Approve) network.ConnectionApprovalCallback = null;
                network.OnClientStopped -= OnClientStopped;
            }
        }

        void Start()
        {
            // Multiplayer Services and NetworkManager.Singleton users must see this scene's manager
            if (network != null && NetworkManager.Singleton != network) network.SetSingleton();
            var tc = hud != null ? hud.transform.Find("TouchCanvas") : null;
            hudCanvas = tc != null ? tc.gameObject : null;
            if (hudCanvas != null) hudCanvas.SetActive(false);
            BuildMenu();
            if (!string.IsNullOrEmpty(carriedStatus)) { SetStatus(carriedStatus); carriedStatus = null; }
        }

        // ---------- buttons ----------

        async void OnCreateRoom()
        {
            if (!BeginAttempt("Creando sala...")) return;
            try
            {
                if (await ServicesReady())
                {
                    try
                    {
                        var options = new SessionOptions { MaxPlayers = maxPlayers, IsPrivate = true }.WithRelayNetwork();
                        session = await MultiplayerService.Instance.CreateSessionAsync(options);
                        roomLabel = "Código de sala: " + session.Code;
                        return;                                   // the local survivor spawns -> OnLocalSpawned
                    }
                    catch (Exception e) { Debug.LogWarning("[Red] Relay no disponible, sala por IP local: " + e.Message); session = null; }
                }
                if (this == null) return;
                string ip = LocalIPv4();
                Transport().SetConnectionData("127.0.0.1", port, "0.0.0.0");
                if (!network.StartHost()) { Fail("No se pudo abrir la sala"); return; }
                roomLabel = "IP de sala: " + ip + (port != 7777 ? ":" + port : "") + " (misma Wi-Fi)";
            }
            catch (Exception e) { Fail("Error al crear la sala: " + e.Message); }
        }

        async void OnJoin()
        {
            string code = codeField.text.Trim();
            if (code.Length == 0) { SetStatus("Escribe el código de sala o la IP del anfitrión"); return; }
            if (!BeginAttempt("Conectando...")) return;
            try
            {
                if (LooksLikeIp(code, out string ip, out ushort p))
                {
                    Transport().SetConnectionData(ip, p);
                    if (!network.StartClient()) { Fail("No se pudo conectar a " + ip); return; }
                    roomLabel = "IP de sala: " + ip;
                    return;                                       // OnLocalSpawned, or OnClientStopped on a timeout
                }
                if (!await ServicesReady()) { Fail("Sin conexión a los servicios: usa la IP del anfitrión"); return; }
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.ToUpperInvariant());
                roomLabel = "Código de sala: " + session.Code;
            }
            catch (Exception e) { session = null; Fail("No se pudo unir: " + Short(e.Message)); }
        }

        void OnSolo()
        {
            if (!BeginAttempt("Iniciando...")) return;
            Transport().SetConnectionData("127.0.0.1", port, "127.0.0.1");
            if (!network.StartHost()) { Fail("No se pudo iniciar la partida"); return; }
            roomLabel = "Partida solo";
        }

        async void OnLeave()
        {
            if (leaving) return;
            leaving = true;
            carriedStatus = "Saliste de la sala";
            if (session != null) { try { await session.LeaveAsync(); } catch (Exception e) { Debug.LogWarning("[Red] " + e.Message); } }
            if (network != null && network.IsListening) network.Shutdown(); else Reload();
        }

        // ---------- connection life ----------

        void OnLocalSpawned(NetworkPlayer p)
        {
            busy = false; playing = true;
            if (menuRoot != null) menuRoot.SetActive(false);
            if (hudCanvas != null) hudCanvas.SetActive(true);
            if (roomBar != null) roomBar.SetActive(true);
            RefreshBar();
        }

        void OnClientStopped(bool wasHost)
        {
            if (playing || leaving)
            {
                if (!leaving) carriedStatus = wasHost ? "La sala se cerró" : "Se perdió la conexión con el anfitrión";
                Reload();
                return;
            }
            // a join that never got in (wrong IP, room full, timeout): back to the menu as it was
            // our own reasons (room full) are shown as they are; Netcode's internal ones are not for players
            string reason = network != null ? network.DisconnectReason : "";
            bool own = !string.IsNullOrEmpty(reason) && !reason.StartsWith("[");
            Fail(own ? reason : "No se pudo conectar: revisa el código / IP y que estén en la misma red");
        }

        /// <summary>Server side: at most maxPlayers, and every survivor on its own spot on the ground.</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int slot = network.ConnectedClientsIds.Count;
            if (slot >= maxPlayers)
            {
                response.Approved = false;
                response.Reason = "La sala está llena (" + maxPlayers + "/" + maxPlayers + ")";
                return;
            }
            response.Approved = true;
            response.CreatePlayerObject = true;
            response.Position = SpawnPoint(slot);
            response.Rotation = Quaternion.Euler(0f, spawnYaw, 0f);
        }

        /// <summary>The room menu of this scene (null before it wakes).</summary>
        public static NetworkMenu Instance { get; private set; }

        /// <summary>Where a survivor reappears after dying: its own start spot on the island.</summary>
        public Vector3 RespawnPoint(ulong clientId) => SpawnPoint((int)(clientId % (ulong)SpawnOffsets.Length));

        Vector3 SpawnPoint(int slot)
        {
            var o = SpawnOffsets[slot % SpawnOffsets.Length] * spawnSpacing;
            Vector3 p = spawnCenter + Quaternion.Euler(0f, spawnYaw, 0f) * new Vector3(o.x, 0f, o.y);
            float ground = float.NegativeInfinity;
            var ter = Terrain.activeTerrain;
            if (ter != null) ground = ter.SampleHeight(p) + ter.transform.position.y;
            // rocks, logs or buildings on that spot: stand on top of them
            if (Physics.Raycast(new Vector3(p.x, Mathf.Max(p.y, ground) + 40f, p.z), Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                ground = Mathf.Max(ground, hit.point.y);
            if (!float.IsNegativeInfinity(ground)) p.y = ground + 0.08f;
            return p;
        }

        void Update()
        {
            if (!playing || roomBar == null) return;
            barTimer -= Time.unscaledDeltaTime;
            if (barTimer <= 0f) { barTimer = 1f; RefreshBar(); }
        }

        void RefreshBar()
        {
            if (roomText == null) return;
            NetworkPlayer.All.RemoveAll(x => x == null);
            string t = roomLabel + "   ·   Jugadores: " + NetworkPlayer.All.Count + "/" + maxPlayers;
            if (roomText.text != t) roomText.text = t;
        }

        // ---------- helpers ----------

        bool BeginAttempt(string status)
        {
            if (busy || network == null) return false;
            if (network.IsListening) return false;
            busy = true;
            NetworkPlayer.PendingName = NetworkPlayer.CleanName(nameField.text);
            PlayerPrefs.SetString(NameKey, NetworkPlayer.PendingName); PlayerPrefs.Save();
            SetButtons(false);
            SetStatus(status);
            return true;
        }

        void Fail(string message)
        {
            if (this == null) return;
            busy = false;
            SetButtons(true);
            SetStatus(message);
            Debug.Log("[Red] " + message);
        }

        void Reload()
        {
            if (reloading) return;
            reloading = true;
            // the NetworkManager lives in DontDestroyOnLoad: remove it (end of this frame) and load the scene on the next
            // one, so the reloaded scene's NetworkManager becomes NetworkManager.Singleton
            if (network != null) Destroy(network.gameObject);
            StartCoroutine(LoadNextFrame(gameObject.scene.name));
        }

        static System.Collections.IEnumerator LoadNextFrame(string scene)
        {
            yield return null;
            SceneManager.LoadScene(scene);
        }

        UnityTransport Transport() => (UnityTransport)network.NetworkConfig.NetworkTransport;

        static async Task<bool> ServicesReady()
        {
            // offline the anonymous sign-in can take a long HTTP timeout: give it 8 s, then use the direct (IP) path
            try
            {
                var signIn = PlayerAuthentication.SignedIn;
                if (await Task.WhenAny(signIn, Task.Delay(8000)) != signIn) return false;
                return signIn.Result;
            }
            catch (Exception) { return false; }
        }

        static bool LooksLikeIp(string s, out string ip, out ushort port)
        {
            ip = s; port = 7777;
            int colon = s.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(s.Substring(colon + 1), out var p)) { ip = s.Substring(0, colon); port = p; }
            return IPAddress.TryParse(ip, out var a) && a.AddressFamily == AddressFamily.InterNetwork;
        }

        /// <summary>This device's address on the local network (Wi-Fi / LAN), for a direct room.</summary>
        static string LocalIPv4()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address)) return ua.Address.ToString();
                }
            }
            catch (Exception) { }
            try
            {
                // fallback: the address a UDP socket would use (no packet is sent)
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("10.255.255.255", 1);
                    return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
                }
            }
            catch (Exception) { return "127.0.0.1"; }
        }

        static string Short(string m) => string.IsNullOrEmpty(m) ? "" : (m.Length > 90 ? m.Substring(0, 90) + "..." : m);

        void SetStatus(string s) { if (statusText != null) statusText.text = s; }

        void SetButtons(bool on)
        {
            if (menuButtons == null) return;
            foreach (var b in menuButtons) if (b != null) b.interactable = on;
        }

        // ---------- UI (built in code, like the touch HUD; 1920x1080 reference, readable on a phone) ----------

        void BuildMenu()
        {
            var cgo = new GameObject("NetworkCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            // menu panel, centred
            var panel = Rect(root, "Menu", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 760));
            panel.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.07f, 0.06f, 0.82f);
            menuRoot = panel.gameObject;
            Label(panel, "THE WILDS  ·  COOPERATIVO", 54, FontStyle.Bold, new Vector2(0, 310), new Vector2(900, 80));
            Label(panel, "de 1 a " + maxPlayers + " jugadores", 28, FontStyle.Normal, new Vector2(0, 255), new Vector2(900, 40)).color = new Color(0.8f, 0.85f, 0.8f);

            nameField = Field(panel, "Nombre", "Tu nombre / apodo", new Vector2(0, 170), new Vector2(760, 90));
            nameField.characterLimit = 20;
            nameField.text = PlayerPrefs.GetString(NameKey, "");

            var create = MenuButton(panel, "CREAR SALA (HOST)", new Vector2(0, 55), new Vector2(760, 100), new Color(0.80f, 0.45f, 0.20f, 0.95f), OnCreateRoom);
            codeField = Field(panel, "Codigo", "Código de sala o IP", new Vector2(-140, -70), new Vector2(480, 90));
            codeField.characterLimit = 21;
            var join = MenuButton(panel, "UNIRSE", new Vector2(255, -70), new Vector2(250, 90), new Color(0.30f, 0.50f, 0.75f, 0.95f), OnJoin);
            var solo = MenuButton(panel, "JUGAR SOLO", new Vector2(0, -190), new Vector2(760, 100), new Color(0.32f, 0.58f, 0.34f, 0.95f), OnSolo);
            menuButtons = new[] { create, join, solo };
            statusText = Label(panel, "", 28, FontStyle.Normal, new Vector2(0, -300), new Vector2(900, 90));
            statusText.color = new Color(1f, 0.9f, 0.6f);

            // in-game room bar: room code / IP and players at the bottom centre (between the joystick and the action
            // buttons), SALIR under CONSTRUIR (top right)
            var bar = Rect(root, "RoomBar", new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            bar.anchorMin = Vector2.zero; bar.anchorMax = Vector2.one; bar.offsetMin = bar.offsetMax = Vector2.zero;
            roomBar = bar.gameObject;
            var pill = Rect(bar, "Info", new Vector2(0.5f, 0f), new Vector2(0, 146), new Vector2(900, 50));   // above the 6-slot hotbar
            pill.pivot = new Vector2(0.5f, 0f);
            var pimg = pill.gameObject.AddComponent<Image>(); pimg.color = new Color(0.04f, 0.05f, 0.06f, 0.55f); pimg.raycastTarget = false;
            roomText = Label(pill, "", 26, FontStyle.Bold, Vector2.zero, new Vector2(880, 46));
            var leave = MenuButton(bar, "SALIR", Vector2.zero, new Vector2(200, 70), new Color(0.55f, 0.20f, 0.18f, 0.85f), OnLeave);
            var lr = (RectTransform)leave.transform; lr.anchorMin = lr.anchorMax = new Vector2(1, 1); lr.anchoredPosition = new Vector2(-150, -170);
            roomBar.SetActive(false);
        }

        static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        Text Label(Transform parent, string text, int size, FontStyle style, Vector2 pos, Vector2 box)
        {
            var r = Rect(parent, "Label", new Vector2(0.5f, 0.5f), pos, box);
            var t = r.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.fontStyle = style; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.raycastTarget = false; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        Button MenuButton(Transform parent, string text, Vector2 pos, Vector2 size, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var r = Rect(parent, text, new Vector2(0.5f, 0.5f), pos, size);
            r.gameObject.AddComponent<Image>().color = color;
            var b = r.gameObject.AddComponent<Button>();
            b.onClick.AddListener(onClick);
            var t = Label(r, text, 34, FontStyle.Bold, Vector2.zero, size);
            ((RectTransform)t.transform).anchorMin = Vector2.zero; ((RectTransform)t.transform).anchorMax = Vector2.one;
            ((RectTransform)t.transform).sizeDelta = Vector2.zero;
            return b;
        }

        InputField Field(Transform parent, string name, string placeholder, Vector2 pos, Vector2 size)
        {
            var r = Rect(parent, name, new Vector2(0.5f, 0.5f), pos, size);
            r.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
            var f = r.gameObject.AddComponent<InputField>();
            var ph = Label(r, placeholder, 32, FontStyle.Italic, Vector2.zero, size - new Vector2(40, 0));
            ph.color = new Color(0.35f, 0.35f, 0.35f, 0.9f); ph.alignment = TextAnchor.MiddleLeft;
            var tx = Label(r, "", 34, FontStyle.Normal, Vector2.zero, size - new Vector2(40, 0));
            tx.color = new Color(0.08f, 0.08f, 0.08f); tx.alignment = TextAnchor.MiddleLeft; tx.supportRichText = false;
            tx.horizontalOverflow = HorizontalWrapMode.Overflow;
            f.textComponent = tx; f.placeholder = ph;
            f.lineType = InputField.LineType.SingleLine;
            return f;
        }
    }
}
