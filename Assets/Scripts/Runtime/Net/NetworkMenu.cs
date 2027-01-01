using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Wilds
{
    /// <summary>
    /// The start menu of the island and the rooms for 2-4 players on one Wi-Fi (Netcode for GameObjects, direct connection):
    ///  - INICIAR plays alone with the scene's own survivor: no network at all;
    ///  - CREAR SALA opens this device as host and shows its 6-number code (RoomCode) with who has joined. When the host starts,
    ///    the server places a survivor for everyone; who joins later with the same code comes straight in;
    ///  - UNIRSE takes the code on a number pad;
    ///  - all three first ask who one plays as, man or woman (NetworkMenu.Character.cs).
    /// Until the game starts the survivor, its camera rig and the touch HUD wait switched off and the camera looks into the
    /// forest. Leaving a game reloads the scene into this menu (nothing is saved). With a PerfProbe run the menu stays away, so
    /// the measurements start in the game as always. The screens are built in NetworkMenu.View.cs.
    /// </summary>
    public partial class NetworkMenu : MonoBehaviour
    {
        [SerializeField] NetworkManager network;
        [SerializeField] TouchUI hud;
        [SerializeField, Range(2, 4)] int maxPlayers = 4;
        [SerializeField] ushort port = 7777;
        [Header("Where survivors appear (the scene's Player, when there is one)")]
        [SerializeField] Vector3 spawnCenter = new Vector3(367f, 15f, 190f);
        [SerializeField] float spawnYaw;
        [SerializeField] float spawnSpacing = 2.2f;
        [Header("Forest behind the menu: x, z, yaw, pitch")]
        [SerializeField] Vector4 menuView = new Vector4(540f, 340f, 200f, -2f);

        const string NameKey = "wilds_player_name", LobbyMessage = "wilds.lobby";
        static string carriedStatus;                    // a message for the menu after a reload ("El anfitrión cerró la sala")

        PlayerController scenePlayer;
        CameraRig rig;
        InputBridge input;
        GameObject hudCanvas;
        string code = "";
        bool matWasOpen;                                // last frame: the key that closes the crafting mat must not open the pause
        bool playing, online, joined, started, leaving, cancelling, reloading, busy;
        int oldSleep;
        readonly Dictionary<ulong, string> names = new Dictionary<ulong, string>();      // server only
        readonly HashSet<ulong> women = new HashSet<ulong>();                            // server only: who plays as the woman
        readonly List<string> roster = new List<string>();                               // what the lobby shows, on every device

        static readonly Vector2[] SpawnOffsets = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, -1f) };

        /// <summary>The menu of this scene (null before it wakes, or while PerfProbe measures).</summary>
        public static NetworkMenu Instance { get; private set; }

        // ---------- life ----------

        void Awake()
        {
            if (FindAnyObjectByType<PerfProbe>() != null) { enabled = false; return; }
            Instance = this;
            if (network == null) network = FindAnyObjectByType<NetworkManager>();
            if (hud == null) hud = FindAnyObjectByType<TouchUI>();
            input = FindAnyObjectByType<InputBridge>();
            rig = FindAnyObjectByType<CameraRig>();
            scenePlayer = FindAnyObjectByType<PlayerController>();
            if (scenePlayer != null) { spawnCenter = scenePlayer.transform.position; spawnYaw = scenePlayer.transform.eulerAngles.y; }
            HoldSurvivor(true);
            oldSleep = Screen.sleepTimeout;
        }

        void OnEnable()
        {
            NetworkPlayer.LocalSpawned += OnLocalSpawned;
            if (network == null) return;
            network.ConnectionApprovalCallback = Approve;
            network.OnClientConnectedCallback += OnClientConnected;
            network.OnClientDisconnectCallback += OnClientDisconnected;
            network.OnClientStopped += OnClientStopped;
        }

        void OnDisable()
        {
            StopBlur();
            NetworkPlayer.LocalSpawned -= OnLocalSpawned;
            if (network == null) return;
            if (network.ConnectionApprovalCallback == Approve) network.ConnectionApprovalCallback = null;
            network.OnClientConnectedCallback -= OnClientConnected;
            network.OnClientDisconnectCallback -= OnClientDisconnected;
            network.OnClientStopped -= OnClientStopped;
        }

        void OnDestroy() { if (Instance == this) { Instance = null; Screen.sleepTimeout = oldSleep; } }

        void Start()
        {
            if (network != null && NetworkManager.Singleton != network) network.SetSingleton();
            var tc = hud != null ? hud.transform.Find("TouchCanvas") : null;
            hudCanvas = tc != null ? tc.gameObject : null;
            if (hudCanvas != null) hudCanvas.SetActive(false);
            BuildView();
            Show(Page.Main);
            if (!string.IsNullOrEmpty(carriedStatus)) { Say(carriedStatus, true); carriedStatus = null; }
        }

        void HoldSurvivor(bool hold)
        {
            if (rig != null) rig.enabled = !hold;
            if (scenePlayer == null) return;
            scenePlayer.enabled = !hold;
            if (scenePlayer.TryGetComponent(out PlayerActions a)) a.enabled = !hold;
        }

        void Update()
        {
            Animate();
            var kb = Keyboard.current;                                   // on Android the back button is Escape
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) Back();
            if (page == Page.Join) TypeDigits(kb);
        }

        void LateUpdate()
        {
            matWasOpen = input != null && input.Crafting;
            UpdateBlur();
            if (playing) return;
            var cam = Camera.main;
            if (cam == null) return;
            // a slow look around, like someone standing still among the trees
            float t = Time.unscaledTime;
            var p = new Vector3(menuView.x, 0f, menuView.y);
            var ter = WildsTerrain.At(p);
            p.y = (ter != null ? ter.SampleHeight(p) + ter.transform.position.y : spawnCenter.y) + 1.7f + 0.03f * Mathf.Sin(t * 0.9f);
            cam.transform.SetPositionAndRotation(p, Quaternion.Euler(menuView.w + 0.5f * Mathf.Sin(t * 0.17f), menuView.z + 3f * Mathf.Sin(t * 0.11f), 0f));
        }

        void Back()
        {
            if (playing) { if (page == Page.Pause) Resume(); else if (!matWasOpen && (input == null || !input.Crafting)) Pause(); }
            else if (page == Page.Join || page == Page.Character) Show(Page.Main);
            else if (page == Page.Lobby) LeaveLobby();
        }

        // ---------- playing alone ----------

        void StartSolo()
        {
            if (busy || playing) return;
            busy = true;
            SaveName();
            StartCoroutine(Solo());
        }

        IEnumerator Solo()
        {
            yield return Darken();
            if (network != null && network.gameObject.activeSelf) network.gameObject.SetActive(false);      // no session: nothing of it runs
            DressScenePlayer();
            if (scenePlayer != null && !scenePlayer.TryGetComponent(out SoloLife _)) scenePlayer.gameObject.AddComponent<SoloLife>();      // in a room, PlayerHealth
            HoldSurvivor(false);
            EnterGame(false);
        }

        void EnterGame(bool withOthers)
        {
            playing = true; online = withOthers; busy = false;
            if (input != null)
            {
                // keys typed into the menu must not fire as soon as the survivor appears
                input.ConsumeHit(); input.ConsumePickup(); input.ConsumeJump(); input.ConsumeToggleView();
            }
            if (hudCanvas != null) hudCanvas.SetActive(true);
            Show(Page.None);
            Lighten();
        }

        // ---------- rooms ----------

        void CreateRoom()
        {
            if (!Ready()) return;
            var ip = RoomCode.LocalAddress();
            if (ip == null) { Say("Conéctate a un Wi-Fi o activa tu zona Wi-Fi para crear una sala", true); return; }
            SaveName();
            names.Clear(); women.Clear(); started = false; joined = true; cancelling = false;
            network.NetworkConfig.ConnectionData = Introduction();
            Transport().SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (!network.StartHost()) { Say("No se pudo abrir la sala. Cierra el juego y vuelve a intentarlo", true); return; }
            code = RoomCode.Encode(ip);
            Debug.Log("[Red] Sala " + code + " en " + ip + ":" + port);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;               // a host whose screen goes dark drops everybody
            Show(Page.Lobby);
            TellLobby();
        }

        void JoinRoom()
        {
            if (!Ready() || typed.Length != RoomCode.Length) return;
            var own = RoomCode.LocalAddress();
            if (own == null) { Say("Conéctate al mismo Wi-Fi que tu amigo", true); return; }
            if (!RoomCode.TryDecode(typed, own, out IPAddress host)) { Say("Ese código no es correcto. Revisa los números", true); return; }
            SaveName();
            code = typed; joined = cancelling = started = false; roster.Clear();
            network.NetworkConfig.ConnectionData = Introduction();
            Transport().SetConnectionData(host.ToString(), port);
            if (!network.StartClient()) { Say("No se pudo conectar", true); return; }
            network.CustomMessagingManager.RegisterNamedMessageHandler(LobbyMessage, OnLobbyMessage);
            Debug.Log("[Red] Buscando la sala " + code + " en " + host + ":" + port);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Show(Page.Lobby);
        }

        /// <summary>Host: a survivor for everyone in the room.</summary>
        void StartRoom()
        {
            if (busy || started || network == null || !network.IsServer) return;
            busy = started = true;
            StartCoroutine(Room());
        }

        IEnumerator Room()
        {
            yield return Darken();
            if (network == null || !network.IsServer) { busy = false; yield break; }      // the room closed meanwhile
            if (scenePlayer != null) scenePlayer.gameObject.SetActive(false);              // its place is free for the first of them
            int slot = 0;
            foreach (ulong id in new List<ulong>(network.ConnectedClientsIds))
            {
                var body = Instantiate(PlayerPrefab(id), SpawnPoint(slot++), Quaternion.Euler(0f, spawnYaw, 0f));
                body.GetComponent<NetworkObject>().SpawnAsPlayerObject(id);
            }
        }

        void LeaveLobby()
        {
            if (busy) return;
            cancelling = true;
            Screen.sleepTimeout = oldSleep;
            bool host = network.IsServer;
            if (network.IsListening) network.Shutdown();
            Show(host ? Page.Main : Page.Join);
        }

        bool Ready()
        {
            if (busy || playing || network == null) return false;
            return !network.IsListening && !network.ShutdownInProgress;
        }

        void SaveName()
        {
            NetworkPlayer.PendingName = NetworkPlayer.CleanName(nameField.text);
            if (string.IsNullOrWhiteSpace(nameField.text)) return;
            PlayerPrefs.SetString(NameKey, NetworkPlayer.PendingName); PlayerPrefs.Save();
        }

        UnityTransport Transport() => (UnityTransport)network.NetworkConfig.NetworkTransport;

        // ---------- connection life ----------

        /// <summary>Server side: at most maxPlayers. Before the start nobody gets a body yet; later, at once.</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            if (names.Count >= maxPlayers)
            {
                response.Approved = false;
                response.Reason = "La sala está llena (" + maxPlayers + " de " + maxPlayers + ")";
                return;
            }
            ReadIntroduction(request.Payload, out string n, out bool isWoman);
            if (isWoman) women.Add(request.ClientNetworkId); else women.Remove(request.ClientNetworkId);
            response.Approved = true;
            response.CreatePlayerObject = started;
            if (started) { response.Position = SpawnPoint(names.Count); response.Rotation = Quaternion.Euler(0f, spawnYaw, 0f); }
            if (started && isWoman && womanPlayer != null) response.PlayerPrefabHash = womanPlayer.GetComponent<NetworkObject>().PrefabIdHash;
            names[request.ClientNetworkId] = n;
        }

        void OnClientConnected(ulong id)
        {
            if (network.IsServer) TellLobby();
            else if (id == network.LocalClientId) { joined = true; RefreshLobby(); }
        }

        void OnClientDisconnected(ulong id)
        {
            if (!network.IsServer || id == NetworkManager.ServerClientId) return;
            names.Remove(id); women.Remove(id);
            TellLobby();
        }

        /// <summary>Server: the names in the room, to itself and to every connected device.</summary>
        void TellLobby()
        {
            roster.Clear(); roster.AddRange(names.Values);
            RefreshLobby();
            if (network.CustomMessagingManager == null || network.ShutdownInProgress) return;
            using var w = new FastBufferWriter(1024, Allocator.Temp);
            w.WriteValueSafe((byte)roster.Count);
            foreach (string n in roster) w.WriteValueSafe(new FixedString64Bytes(n));
            foreach (ulong id in network.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) network.CustomMessagingManager.SendNamedMessage(LobbyMessage, id, w);
        }

        void OnLobbyMessage(ulong sender, FastBufferReader r)
        {
            if (sender != NetworkManager.ServerClientId) return;
            r.ReadValueSafe(out byte count);
            roster.Clear();
            for (int i = 0; i < count && i < maxPlayers; i++) { r.ReadValueSafe(out FixedString64Bytes n); roster.Add(n.ToString()); }
            joined = true;
            RefreshLobby();
        }

        void OnLocalSpawned(NetworkPlayer p)
        {
            if (scenePlayer != null) scenePlayer.gameObject.SetActive(false);
            Blackout();                                                  // the camera has just jumped to the survivor: fade in from black
            EnterGame(true);
        }

        void OnClientStopped(bool wasHost)
        {
            if (cancelling) { cancelling = false; return; }
            if (playing || leaving)
            {
                if (!leaving) carriedStatus = wasHost ? "La sala se cerró" : "Se perdió la conexión con el anfitrión";
                Reload();
                return;
            }
            // never got in, or the host closed the room before starting. Netcode's own reasons are not for players ("[...]")
            string reason = network != null ? network.DisconnectReason : "";
            busy = false;
            Screen.sleepTimeout = oldSleep;
            Show(wasHost ? Page.Main : Page.Join);
            Say(!string.IsNullOrEmpty(reason) && reason.StartsWith("La sala") ? reason
                : joined ? "El anfitrión cerró la sala"
                : "No encontré la sala " + RoomCode.Pretty(code) + ". Revisa el código y que los dos estén en el mismo Wi-Fi", true);
        }

        /// <summary>Where a survivor reappears after dying: its own start spot on the island.</summary>
        public Vector3 RespawnPoint(ulong clientId) => SpawnPoint((int)(clientId % (ulong)SpawnOffsets.Length));

        Vector3 SpawnPoint(int slot)
        {
            var o = SpawnOffsets[slot % SpawnOffsets.Length] * spawnSpacing;
            Vector3 p = spawnCenter + Quaternion.Euler(0f, spawnYaw, 0f) * new Vector3(o.x, 0f, o.y);
            float ground = float.NegativeInfinity;
            var ter = WildsTerrain.At(p);
            if (ter != null) ground = ter.SampleHeight(p) + ter.transform.position.y;
            // rocks, logs or buildings on that spot: stand on top of them. Not the crown of a tree: start just over head height
            if (Physics.Raycast(new Vector3(p.x, Mathf.Max(p.y, ground) + 3f, p.z), Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore)
                && !(hit.collider is CharacterController))
                ground = Mathf.Max(ground, hit.point.y);
            if (!float.IsNegativeInfinity(ground)) p.y = ground + 0.08f;
            return p;
        }

        // ---------- pause and leaving ----------

        /// <summary>A game is running (alone or in a room), not the menu; and where its survivors start.</summary>
        public bool Playing => playing;
        public bool Online => online;
        public Vector3 StartPoint => spawnCenter;
        /// <summary>The pause screen is open over the game.</summary>
        public bool Paused => playing && page == Page.Pause;

        void Pause()
        {
            if (input != null) input.SetCrafting(true);                  // the survivor stands still; the world goes on
            Show(Page.Pause);
        }

        void Resume()
        {
            if (input != null) input.SetCrafting(false);
            Show(Page.None);
        }

        void LeaveGame()
        {
            if (leaving) return;
            leaving = busy = true;
            if (online && network != null && network.IsListening) { carriedStatus = null; network.Shutdown(); }   // -> OnClientStopped -> Reload
            else Reload();
        }

        void Reload()
        {
            if (reloading) return;
            reloading = true;
            Blackout();
            // the NetworkManager lives in DontDestroyOnLoad: remove it (end of this frame) and load the scene on the next
            // one, so the reloaded scene's NetworkManager becomes NetworkManager.Singleton
            if (network != null) Destroy(network.gameObject);
            StartCoroutine(LoadNextFrame(gameObject.scene.name));
        }

        static IEnumerator LoadNextFrame(string scene)
        {
            yield return null;
            SceneManager.LoadScene(scene);
        }
    }
}
