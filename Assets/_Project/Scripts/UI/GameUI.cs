using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// All screens drawn with Unity's immediate-mode GUI (no Canvas setup needed):
/// Main Menu -> Lobby (player list, ready, map select, chat) -> HUD (gold/HP/waves, tower bar, chat) -> Game Over.
/// Scaled to a 720p virtual resolution so it looks the same at any window size.
/// </summary>
public class GameUI : MonoBehaviour
{
    public static GameUI Instance { get; private set; }

    public bool ChatFocused { get; private set; }

    const float VirtualHeight = 720f;
    const string ChatControl = "chat";

    readonly List<Rect> uiRects = new List<Rect>();
    float scale = 1f;
    string chatInput = "";
    Vector2 chatScroll;
    int lastChatCount;
    string localIp;

    GUIStyle title, header, rich, centered, chatLine;
    Texture2D panelTex;

    void Awake()
    {
        Instance = this;
        localIp = ConnectionManager.LocalIPv4();
    }

    /// <summary>Used by PlacementController so clicks on UI don't build towers.</summary>
    public bool IsPointerOverUI(Vector2 screenPos)
    {
        var p = new Vector2(screenPos.x, Screen.height - screenPos.y) / scale;
        foreach (var r in uiRects) if (r.Contains(p)) return true;
        return false;
    }

    void EnsureStyles()
    {
        if (title != null) return;
        panelTex = new Texture2D(1, 1);
        panelTex.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.12f, 0.88f));
        panelTex.Apply();

        GUI.skin.label.fontSize = 16;
        GUI.skin.button.fontSize = 16;
        GUI.skin.textField.fontSize = 16;
        GUI.skin.box.normal.background = panelTex;

        title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        header = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, richText = true };
        rich = new GUIStyle(GUI.skin.label) { richText = true };
        centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true, fontSize = 18 };
        chatLine = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true, fontSize = 14 };
    }

    Rect Panel(Rect r)
    {
        uiRects.Add(r);
        GUI.Box(r, GUIContent.none);
        return r;
    }

    static Rect Inset(Rect r, float pad = 12f) => new Rect(r.x + pad, r.y + pad, r.width - pad * 2, r.height - pad * 2);

    void OnGUI()
    {
        if (Event.current.type == EventType.Layout) uiRects.Clear();
        EnsureStyles();

        scale = Screen.height / VirtualHeight;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float W = Screen.width / scale, H = VirtualHeight;

        var nm = NetworkManager.Singleton;
        var cm = ConnectionManager.Instance;
        var mm = MatchManager.Instance;
        bool connected = nm != null && (nm.IsServer || nm.IsClient);

        ChatFocused = GUI.GetNameOfFocusedControl() == ChatControl;
        HandleChatKeys();

        if (!connected || cm == null) { DrawMainMenu(W, H, cm); return; }
        if (mm == null || !mm.IsSpawned) { DrawConnecting(W, H, cm); return; }

        switch (mm.State.Value)
        {
            case MatchState.Lobby: DrawLobby(W, H, nm, cm, mm); break;
            case MatchState.Playing: DrawHud(W, H, mm); break;
            case MatchState.GameOver: DrawHud(W, H, mm); DrawGameOver(W, H, nm, mm); break;
        }
        DrawChat(W, H);
    }

    // ------------------------------------------------------------------ Main menu
    void DrawMainMenu(float W, float H, ConnectionManager cm)
    {
        var r = Panel(new Rect(W / 2 - 210, 110, 420, 440));
        GUILayout.BeginArea(Inset(r, 18));
        GUILayout.Label("Kingdom's Last Stand", title);
        GUILayout.Label("<i>Competitive 1v1 tower defense</i>", centered);
        GUILayout.Space(14);

        if (cm == null) { GUILayout.Label("ConnectionManager missing on GameRoot."); GUILayout.EndArea(); return; }

        GUILayout.Label("Your name");
        cm.PlayerName = GUILayout.TextField(cm.PlayerName, 16);
        GUILayout.Label("Host IP (to join)");
        cm.JoinAddress = GUILayout.TextField(cm.JoinAddress, 40);
        GUILayout.Label("Port");
        cm.Port = GUILayout.TextField(cm.Port, 5);
        GUILayout.Space(10);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host Room", GUILayout.Height(40))) cm.Host();
        if (GUILayout.Button("Join Room", GUILayout.Height(40))) cm.Join();
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Quit", GUILayout.Height(30))) Application.Quit();

        if (!string.IsNullOrEmpty(cm.Status)) GUILayout.Label($"<color=#FFD966>{cm.Status}</color>", rich);
        GUILayout.EndArea();
    }

    void DrawConnecting(float W, float H, ConnectionManager cm)
    {
        var r = Panel(new Rect(W / 2 - 160, 260, 320, 130));
        GUILayout.BeginArea(Inset(r));
        GUILayout.Label("Connecting...", header);
        GUILayout.Label($"{cm.JoinAddress}:{cm.Port}");
        if (GUILayout.Button("Cancel")) cm.Leave();
        GUILayout.EndArea();
    }

    // ------------------------------------------------------------------ Lobby
    void DrawLobby(float W, float H, NetworkManager nm, ConnectionManager cm, MatchManager mm)
    {
        var r = Panel(new Rect(W / 2 - 240, 70, 480, 420));
        GUILayout.BeginArea(Inset(r, 16));
        GUILayout.Label("Room Lobby", header);
        GUILayout.Label(nm.IsServer
            ? $"Hosting on <b>{localIp}:{cm.Port}</b>. Your opponent joins with this IP."
            : $"Connected to <b>{cm.JoinAddress}:{cm.Port}</b>", rich);
        GUILayout.Space(8);

        GUILayout.Label($"Players ({mm.Players.Count}/{GameBalance.MaxPlayers})", header);
        for (int s = 0; s < GameBalance.MaxPlayers; s++)
        {
            string team = $"<color={GameBalance.SlotHex[s]}><b>{GameBalance.SlotNames[s]}</b></color>";
            if (mm.TryGetPlayerInSlot(s, out var p))
            {
                string tags = (p.ClientId == NetworkManager.ServerClientId ? " (Host)" : "") + (p.ClientId == nm.LocalClientId ? " (You)" : "");
                string ready = p.Ready ? "<color=#7CFC7C>READY</color>" : "<color=#AAAAAA>not ready</color>";
                GUILayout.Label($"{team}  {p.Name}{tags}  -  {ready}", rich);
            }
            else GUILayout.Label($"{team}  <color=#888888>waiting for player...</color>", rich);
        }
        GUILayout.Space(8);

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Map: <b>{MapBuilder.MapNames[mm.MapIndex.Value]}</b>", rich, GUILayout.Width(220));
        if (nm.IsServer)
        {
            if (GUILayout.Button("<", GUILayout.Width(40))) mm.SelectMapRpc(mm.MapIndex.Value - 1);
            if (GUILayout.Button(">", GUILayout.Width(40))) mm.SelectMapRpc(mm.MapIndex.Value + 1);
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(8);

        bool ready2 = mm.TryGetLocalPlayer(out var me) && me.Ready;
        if (GUILayout.Button(ready2 ? "Unready" : "Ready Up", GUILayout.Height(36))) mm.SetReadyRpc(!ready2);

        if (nm.IsServer)
        {
            GUI.enabled = mm.CanStart();
            if (GUILayout.Button("Start Match", GUILayout.Height(36))) mm.StartMatchRpc();
            GUI.enabled = true;
            if (!mm.CanStart()) GUILayout.Label("<color=#AAAAAA>Everyone must be ready to start.</color>", rich);
        }
        else GUILayout.Label("<color=#AAAAAA>Waiting for the host to start...</color>", rich);

        if (GUILayout.Button("Leave Room")) cm.Leave();
        GUILayout.EndArea();
    }

    // ------------------------------------------------------------------ In-game HUD
    void DrawHud(float W, float H, MatchManager mm)
    {
        var top = Panel(new Rect(0, 0, W, 58));
        for (int s = 0; s < 2; s++)
        {
            var area = s == 0 ? new Rect(14, 6, 420, 48) : new Rect(W - 434, 6, 420, 48);
            var style = new GUIStyle(rich) { alignment = s == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight };
            if (mm.TryGetPlayerInSlot(s, out var p))
            {
                string you = s == mm.LocalSlot ? " (You)" : "";
                GUI.Label(area,
                    $"<color={GameBalance.SlotHex[s]}><b>{p.Name}{you}</b></color>\n" +
                    $"HP <b>{mm.BaseHpOf(s)}</b>   Gold <b>{mm.GoldOf(s)}</b>   Kills {mm.KillsOf(s)}   Sent {mm.SentOf(s)}", style);
            }
            else GUI.Label(area, $"<color=#888888>{GameBalance.SlotNames[s]} lane: empty</color>", style);
        }

        double now = NetworkManager.Singleton.ServerTime.Time;
        int secs = Mathf.Max(0, Mathf.CeilToInt((float)(mm.NextWaveAt.Value - now)));
        string waveText = mm.Wave.Value == 0 ? $"First wave in {secs}s" : $"Wave {mm.Wave.Value}   -   next in {secs}s";
        GUI.Label(new Rect(W / 2 - 200, 6, 400, 48), $"<b>{waveText}</b>\n<size=13>Every {GameBalance.KillsPerSend} kills sends a Raider to your opponent</size>", centered);

        DrawLaneLabels(mm);

        if (mm.State.Value == MatchState.Playing && mm.LocalSlot >= 0) DrawTowerBar(W, H, mm);

        var leave = Panel(new Rect(W - 130, H - 52, 120, 42));
        if (GUI.Button(Inset(leave, 4), "Leave")) ConnectionManager.Instance.Leave();
    }

    void DrawLaneLabels(MatchManager mm)
    {
        var cam = Camera.main;
        var map = MapBuilder.Instance;
        if (cam == null || map == null) return;
        for (int s = 0; s < 2; s++)
        {
            var world = map.LaneOrigin(s) + new Vector3((MapBuilder.Width - 1) / 2f, 0f, MapBuilder.Height + 0.3f);
            var sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0) continue;
            var gp = new Vector2(sp.x, Screen.height - sp.y) / scale;
            string label = mm.TryGetPlayerInSlot(s, out var p) ? p.Name.ToString() : "(empty)";
            GUI.Label(new Rect(gp.x - 150, gp.y - 30, 300, 28), $"<color={GameBalance.SlotHex[s]}><b>{label}</b></color>", centered);
        }
    }

    void DrawTowerBar(float W, float H, MatchManager mm)
    {
        int slot = mm.LocalSlot;
        int gold = mm.GoldOf(slot);
        var pc = PlacementController.Instance;
        int n = GameBalance.Towers.Length;
        float bw = 170f;
        float barW = bw * n + 20;
        float barX = Mathf.Max(W / 2 - barW / 2, 360f); // never overlap the chat panel
        var bar = Panel(new Rect(barX, H - 80, barW, 72));

        for (int i = 0; i < n; i++)
        {
            var st = GameBalance.Towers[i];
            bool selected = pc != null && pc.Selected == i;
            GUI.enabled = gold >= st.Cost || selected;
            GUI.backgroundColor = selected ? Color.yellow : Color.white;
            var br = new Rect(bar.x + 10 + i * bw, bar.y + 8, bw - 8, 56);
            if (GUI.Button(br, $"[{i + 1}] {st.Name} - {st.Cost}g\n<size=12>dmg {st.Damage}  range {st.Range}{(st.Splash > 0 ? "  splash" : "")}</size>",
                    new GUIStyle(GUI.skin.button) { richText = true }))
                pc?.Select(i);
        }
        GUI.enabled = true;
        GUI.backgroundColor = Color.white;

        if (pc != null && pc.Selected >= 0)
        {
            var hint = Panel(new Rect(bar.x, bar.y - 34, bar.width, 30));
            var hintStyle = new GUIStyle(centered) { fontSize = 14, wordWrap = false, clipping = TextClipping.Overflow };
            GUI.Label(hint, "Click a green tile in your lane to build  -  Right-click / Esc to cancel", hintStyle);
        }
    }

    // ------------------------------------------------------------------ Game over
    void DrawGameOver(float W, float H, NetworkManager nm, MatchManager mm)
    {
        var r = Panel(new Rect(W / 2 - 220, 200, 440, 250));
        GUILayout.BeginArea(Inset(r, 18));

        int winner = mm.WinnerSlot.Value;
        int me = mm.LocalSlot;
        string headline = winner < 0 ? "Game Over"
            : winner == me ? "<color=#7CFC7C>VICTORY!</color>"
            : "<color=#FF6152>DEFEAT</color>";
        GUILayout.Label(headline, title);
        GUILayout.Label(mm.EndReason.Value.ToString(), centered);
        GUILayout.Label($"Survived to wave {mm.Wave.Value}", centered);
        GUILayout.Space(10);

        if (nm.IsServer)
        {
            if (GUILayout.Button("Return to Lobby", GUILayout.Height(36))) mm.ReturnToLobbyRpc();
        }
        else GUILayout.Label("<color=#AAAAAA>Waiting for the host...</color>", centered);
        if (GUILayout.Button("Leave Room")) ConnectionManager.Instance.Leave();
        GUILayout.EndArea();
    }

    // ------------------------------------------------------------------ Chat
    void HandleChatKeys()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown || !ChatFocused) return;
        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
        {
            SendChat();
            e.Use();
        }
        else if (e.keyCode == KeyCode.Escape)
        {
            GUI.FocusControl(null);
            e.Use();
        }
    }

    void SendChat()
    {
        if (!string.IsNullOrWhiteSpace(chatInput) && ChatManager.Instance != null) ChatManager.Instance.Send(chatInput);
        chatInput = "";
        GUI.FocusControl(null);
    }

    void DrawChat(float W, float H)
    {
        var chat = ChatManager.Instance;
        if (chat == null) return;

        var r = Panel(new Rect(10, H - 262, 340, 252));
        GUILayout.BeginArea(Inset(r, 8));
        GUILayout.Label("<b>Room Chat</b>", rich);

        if (chat.Log.Count != lastChatCount) { lastChatCount = chat.Log.Count; chatScroll.y = float.MaxValue; }
        chatScroll = GUILayout.BeginScrollView(chatScroll, GUILayout.Height(165));
        foreach (var line in chat.Log) GUILayout.Label(line, chatLine);
        GUILayout.EndScrollView();

        GUILayout.BeginHorizontal();
        GUI.SetNextControlName(ChatControl);
        chatInput = GUILayout.TextField(chatInput, ChatManager.MaxMessageLength);
        if (GUILayout.Button("Send", GUILayout.Width(60))) SendChat();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
