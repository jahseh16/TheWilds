using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using S = Wilds.MenuStyle;

namespace Wilds
{
    /// <summary>The screens of NetworkMenu, built in code like the touch HUD (1920x1080 reference; the column of buttons keeps to
    /// the left, inside the safe area, and the number pad to the right thumb). A screen that is not shown is switched off.</summary>
    public partial class NetworkMenu
    {
        enum Page { None, Main, Join, Lobby, Pause, Character }

        const float Column = 640f;
        const float FadeSpeed = 6f;                                      // 1/s, between screens

        Page page;
        RectTransform safe;
        readonly CanvasGroup[] pages = new CanvasGroup[6];
        CanvasGroup shade;
        Image curtain;
        float curtainGoal;
        GameObject pauseButton;
        InputField nameField;
        Text mainStatus, joinStatus, lobbyCode, lobbyNote, lobbyStatus, pauseCode, pauseNames;
        Button joinButton, startButton;
        string typed = "";
        readonly Text[] digits = new Text[RoomCode.Length], players = new Text[4];
        readonly Image[] digitBars = new Image[RoomCode.Length], playerMarks = new Image[4];
        Rect appliedSafe;

        void BuildView()
        {
            var go = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;

            var dark = S.Fill(go.transform, "Sombra");
            dark.gameObject.AddComponent<RawImage>().texture = S.Shade;
            shade = dark.gameObject.AddComponent<CanvasGroup>();
            safe = S.Fill(go.transform, "Zona");

            BuildMain(NewPage(Page.Main));
            BuildJoin(NewPage(Page.Join));
            BuildLobby(NewPage(Page.Lobby));
            BuildPause(NewPage(Page.Pause));
            BuildCharacter(NewPage(Page.Character));

            // in the game: one small button in the free top right corner, like the other pills of the HUD
            var r = S.Rect(safe, "Pausa", -40, -32, 124, 60, Vector2.one);
            var im = r.gameObject.AddComponent<Image>();
            var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = im; b.onClick.AddListener(Pause);
            HudStyle.Paint(b);
            for (int i = -1; i <= 1; i++) S.Bar(r, 45, i * 10, 34, 4, new Color(1f, 1f, 1f, 0.9f));
            pauseButton = r.gameObject;
            pauseButton.SetActive(false);

            curtain = S.Fill(go.transform, "Telon").gameObject.AddComponent<Image>();
            curtain.color = Color.black;                                 // the scene's first frames stay hidden
            curtainGoal = 0f;
        }

        RectTransform NewPage(Page p)
        {
            var r = S.Fill(safe, p.ToString());
            var g = pages[(int)p] = r.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f; r.gameObject.SetActive(false);
            var column = S.Rect(r, "Columna", 130, 0, Column, 0);
            return column;
        }

        void BuildMain(RectTransform c)
        {
            S.Heading(c, "THE WILDS", 300, Column, 124);
            S.Button(c, "INICIAR", "Un jugador", 0, 84, Column, 112, 46, true, () => PickCharacter(StartSolo));
            S.Button(c, "CREAR SALA", "Mismo Wi-Fi", 0, -42, Column, 96, 40, false, () => PickCharacter(CreateRoom));
            S.Button(c, "UNIRSE", "Código de 6 números", 0, -154, Column, 96, 40, false, () => PickCharacter(() => { typed = ""; RefreshDigits(); Show(Page.Join); }));
            S.Label(c, "TU NOMBRE", 0, -270, 190, 72, 27, S.Stone);
            nameField = S.Field(c, "Sobreviviente", 190, -270, Column - 190, 72, 20);
            nameField.text = PlayerPrefs.GetString(NameKey, "");
            mainStatus = S.Label(c, "", 0, -372, Column + 60, 80, 29, S.Alarm);
        }

        void BuildJoin(RectTransform c)
        {
            S.Heading(c, "UNIRSE", 300, Column, 84);
            S.Label(c, "Escribe el código que ve tu amigo en su pantalla.\nLos dos tienen que estar en el mismo Wi-Fi.", 0, 168, Column, 84, 30, S.Stone);
            for (int i = 0; i < digits.Length; i++)
            {
                float x = i * 104 + (i > 2 ? 28 : 0);
                var box = S.Box(c, "Numero", x, 36, 92, 124, S.Plate);
                digits[i] = S.Label(box.transform, "", 0, 2, 92, 124, 70, S.Bone, true, TextAnchor.MiddleCenter);
                digitBars[i] = S.Bar(box.transform, 14, -48, 64, 4, S.Moss);
            }
            joinStatus = S.Label(c, "", 0, -92, Column + 60, 84, 29, S.Alarm);
            joinButton = S.Button(c, "UNIRSE A LA SALA", null, 0, -206, 420, 104, 40, true, JoinRoom);
            S.Button(c, "VOLVER", null, 440, -206, 200, 104, 34, false, () => Show(Page.Main));

            // number pad: right middle
            var pad = S.Rect(c.parent, "Teclado", -130, -10, 500, 532, new Vector2(1f, 0.5f));
            for (int i = 0; i < 12; i++)
            {
                float x = i % 3 * 170, y = 201 - i / 3 * 134;
                if (i == 9) S.Button(pad, "BORRAR", null, x, y, 160, 124, 32, false, () => { typed = ""; RefreshDigits(); });
                else if (i == 11) S.Button(pad, "ATRÁS", null, x, y, 160, 124, 32, false, EraseDigit);
                else { int n = i == 10 ? 0 : i + 1; S.Button(pad, n.ToString(), null, x, y, 160, 124, 58, false, () => AddDigit(n), null, true); }
            }
            RefreshDigits();
        }

        void BuildLobby(RectTransform c)
        {
            S.Heading(c, "SALA", 356, Column, 72);
            S.Label(c, "CÓDIGO", 0, 264, Column, 36, 28, S.Stone);
            lobbyCode = S.Label(c, "", -4, 176, Column + 100, 130, 132, S.Bone, true);
            lobbyNote = S.Label(c, "", 0, 72, Column, 76, 29, S.Stone);
            for (int i = 0; i < players.Length; i++) PlayerRow(c, i, -6 - i * 66, out playerMarks[i], out players[i]);
            lobbyStatus = S.Label(c, "", 0, -340, 420, 104, 30, S.Stone);
            startButton = S.Button(c, "INICIAR PARTIDA", null, 0, -340, 420, 104, 40, true, StartRoom);
            S.Button(c, "SALIR", null, 440, -340, 200, 104, 34, false, LeaveLobby);
        }

        void PlayerRow(RectTransform c, int i, float y, out Image mark, out Text name)
        {
            var row = S.Box(c, "Jugador", 0, y, Column, 58, S.Plate);
            mark = S.Bar(row.transform, 0, 0, 6, 58, S.Moss);
            name = S.Label(row.transform, "", 30, 0, Column - 60, 58, 30, S.Bone);
        }

        void BuildPause(RectTransform c)
        {
            S.Heading(c, "PAUSA", 280, Column, 84);
            pauseCode = S.Label(c, "", 0, 150, Column + 60, 48, 36, S.Bone);
            pauseNames = S.Label(c, "", 0, 92, Column + 60, 44, 29, S.Stone);
            S.Button(c, "VOLVER AL JUEGO", "", 0, -10, Column, 108, 44, true, Resume);
            S.Button(c, "SALIR AL MENÚ", "", 0, -132, Column, 96, 38, false, LeaveGame);
            S.Label(c, "El progreso no se guarda al salir.", 0, -214, Column, 44, 28, S.Stone);
        }

        // ---------- what they show ----------

        void Show(Page p)
        {
            page = p;
            if (pages[(int)p] != null) pages[(int)p].gameObject.SetActive(true);
            if (p == Page.Main || p == Page.Join) Say("", false);
            if (p == Page.Lobby) RefreshLobby();
            if (p == Page.Pause)
            {
                pauseCode.text = online ? "Código de la sala:  " + RoomCode.Pretty(code) : "";
                NetworkPlayer.All.RemoveAll(x => x == null);
                string list = "";
                foreach (var x in NetworkPlayer.All) list += (list.Length > 0 ? "  ·  " : "") + x.DisplayName;
                pauseNames.text = online ? "En la isla:  " + list : "";
            }
            pauseButton.SetActive(playing && p == Page.None);
        }

        void Say(string s, bool error)
        {
            if (error && page == Page.Character) Show(Page.Main);        // the line for messages is there
            var t = page == Page.Join ? joinStatus : mainStatus;
            t.text = s; t.color = error ? S.Alarm : S.Stone;
        }

        void RefreshLobby()
        {
            if (lobbyCode == null || playing) return;
            bool host = network != null && network.IsServer;
            lobbyCode.text = RoomCode.Pretty(code);
            lobbyNote.text = host ? "Pásale este código a tu amigo.\nLos dos tienen que estar en el mismo Wi-Fi."
                : joined ? "Ya estás dentro. La partida empieza cuando el anfitrión la inicie." : "Buscando la sala en tu Wi-Fi...";
            for (int i = 0; i < players.Length; i++)
            {
                bool here = i < roster.Count, free = (host || joined) && i < maxPlayers;
                players[i].transform.parent.gameObject.SetActive(here || free);
                players[i].text = here ? roster[i] + (i == 0 ? "   ·   anfitrión" : "") : "Lugar libre";
                players[i].color = here ? S.Bone : new Color(S.Stone.r, S.Stone.g, S.Stone.b, 0.6f);
                playerMarks[i].enabled = here;
            }
            startButton.gameObject.SetActive(host);
            lobbyStatus.text = host ? "" : joined ? "Esperando al anfitrión..." : "Conectando...";
        }

        void AddDigit(int n)
        {
            if (typed.Length >= RoomCode.Length) return;
            typed += n; RefreshDigits();
        }

        void EraseDigit()
        {
            if (typed.Length == 0) return;
            typed = typed.Substring(0, typed.Length - 1); RefreshDigits();
        }

        void RefreshDigits()
        {
            for (int i = 0; i < digits.Length; i++)
            {
                digits[i].text = i < typed.Length ? typed[i].ToString() : "";
                digitBars[i].color = i == typed.Length ? S.Bone : i < typed.Length ? S.Moss : S.Rim;
            }
            joinButton.interactable = typed.Length == RoomCode.Length;
            if (joinStatus.text.Length > 0) joinStatus.text = "";
        }

        void TypeDigits(Keyboard kb)
        {
            for (int n = 0; n <= 9; n++)
                if (kb[n == 0 ? Key.Digit0 : Key.Digit1 + (n - 1)].wasPressedThisFrame || kb[Key.Numpad0 + n].wasPressedThisFrame) AddDigit(n);
            if (kb.backspaceKey.wasPressedThisFrame) EraseDigit();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) JoinRoom();
        }

        // ---------- fades ----------

        void Animate()
        {
            if (safe == null) return;
            FitSafeArea();
            float d = Mathf.Min(Time.unscaledDeltaTime, 0.05f);          // a long loading frame must not swallow the fade
            for (int i = 1; i < pages.Length; i++)
            {
                var g = pages[i];
                bool on = i == (int)page;
                if (!on && !g.gameObject.activeSelf) continue;
                g.interactable = g.blocksRaycasts = on;
                // the old screen leaves before the new one is readable over it
                g.alpha = Mathf.MoveTowards(g.alpha, on ? 1f : 0f, d * (on ? FadeSpeed : FadeSpeed * 2f));
                if (!on && g.alpha <= 0f) g.gameObject.SetActive(false);
            }
            float want = page == Page.None ? 0f : 1f;
            if (shade.alpha != want || shade.gameObject.activeSelf != (want > 0f))
            {
                shade.alpha = Mathf.MoveTowards(shade.alpha, want, d * FadeSpeed);
                bool show = shade.alpha > 0f || want > 0f;
                if (shade.gameObject.activeSelf != show) shade.gameObject.SetActive(show);
            }
            if (curtain.gameObject.activeSelf || curtainGoal > 0f)
            {
                float a = Mathf.MoveTowards(curtain.color.a, curtainGoal, d * (curtainGoal > 0f ? 4f : 1.6f));
                curtain.color = new Color(0f, 0f, 0f, a);
                bool show = a > 0f || curtainGoal > 0f;
                if (curtain.gameObject.activeSelf != show) curtain.gameObject.SetActive(show);
            }
        }

        void FitSafeArea()
        {
            var a = Screen.safeArea;
            if (a == appliedSafe || Screen.width == 0 || Screen.height == 0) return;
            appliedSafe = a;
            safe.anchorMin = new Vector2(a.xMin / Screen.width, 0f); safe.anchorMax = new Vector2(a.xMax / Screen.width, 1f);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        IEnumerator Darken()
        {
            curtain.gameObject.SetActive(true); curtainGoal = 1f;
            while (curtain.color.a < 1f) yield return null;
        }

        void Blackout() { curtain.gameObject.SetActive(true); curtain.color = Color.black; curtainGoal = 1f; }
        void Lighten() => curtainGoal = 0f;
    }
}
