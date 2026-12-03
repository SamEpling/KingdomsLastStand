using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class MatchManager : NetworkBehaviour
{
    public static MatchManager Instance { get; private set; }

    [Header("Network prefabs (must also be in the NetworkManager's prefab list)")]
    [SerializeField] NetworkObject enemyPrefab;
    [SerializeField] NetworkObject towerPrefab;

    [Tooltip("Lets the host start a match alone for testing. Only the Blue lane is used.")]
    [SerializeField] bool allowSoloStart = true;

    public NetworkList<PlayerData> Players;
    public readonly NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.Lobby);
    public readonly NetworkVariable<int> MapIndex = new NetworkVariable<int>(0);
    public readonly NetworkVariable<int> Wave = new NetworkVariable<int>(0);
    public readonly NetworkVariable<double> NextWaveAt = new NetworkVariable<double>(0);
    public readonly NetworkVariable<int> WinnerSlot = new NetworkVariable<int>(-1);
    public readonly NetworkVariable<FixedString64Bytes> EndReason = new NetworkVariable<FixedString64Bytes>();

    readonly NetworkVariable<int> gold0 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> gold1 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> baseHp0 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> baseHp1 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> kills0 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> kills1 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> sent0 = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> sent1 = new NetworkVariable<int>(0);

    NetworkVariable<int> GoldVar(int s) => s == 0 ? gold0 : gold1;
    NetworkVariable<int> HpVar(int s) => s == 0 ? baseHp0 : baseHp1;
    NetworkVariable<int> KillsVar(int s) => s == 0 ? kills0 : kills1;
    NetworkVariable<int> SentVar(int s) => s == 0 ? sent0 : sent1;

    public int GoldOf(int slot) => GoldVar(slot).Value;
    public int BaseHpOf(int slot) => HpVar(slot).Value;
    public int KillsOf(int slot) => KillsVar(slot).Value;
    public int SentOf(int slot) => SentVar(slot).Value;

    class LaneSpawner
    {
        public bool Active;
        public int WaveRemaining;
        public int WaveIndex;
        public float WaveTimer;
        public int SendQueue;
        public float SendTimer;
        public int KillProgress;

        public void Reset()
        {
            WaveRemaining = WaveIndex = SendQueue = KillProgress = 0;
            WaveTimer = SendTimer = 0f;
        }
    }
    readonly LaneSpawner[] lanes = { new LaneSpawner(), new LaneSpawner() };
    bool nameSubmitted;

    double Now => NetworkManager.ServerTime.Time;


    void Awake()
    {
        Instance = this;
        Players = new NetworkList<PlayerData>();
    }

    void Start()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) { Debug.LogError("MatchManager: no NetworkManager in the scene."); return; }
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = ApproveConnection;
        nm.OnClientDisconnectCallback += HandleClientDisconnect;
    }

    public override void OnDestroy()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null)
        {
            nm.OnClientDisconnectCallback -= HandleClientDisconnect;
            nm.ConnectionApprovalCallback = null;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        nameSubmitted = false;
        if (!IsServer) return;

        Players.Clear();
        State.Value = MatchState.Lobby;
        Wave.Value = 0;
        WinnerSlot.Value = -1;
        EndReason.Value = default;
        foreach (var l in lanes) { l.Reset(); l.Active = false; }
    }

    public override void OnNetworkDespawn() { nameSubmitted = false; }

    void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.CreatePlayerObject = false;
        if (request.ClientNetworkId == NetworkManager.ServerClientId) { response.Approved = true; return; }

        int connected = NetworkManager.Singleton.ConnectedClientsIds.Count;
        if (connected >= GameBalance.MaxPlayers)
        {
            response.Approved = false;
            response.Reason = "The room is full (2/2).";
        }
        else if (State.Value != MatchState.Lobby)
        {
            response.Approved = false;
            response.Reason = "A match is already in progress.";
        }
        else response.Approved = true;
    }

    void HandleClientDisconnect(ulong clientId)
    {
        if (!IsServer || !IsSpawned || clientId == NetworkManager.ServerClientId) return;
        int i = IndexOf(clientId);
        if (i < 0) return;

        var pd = Players[i];
        Players.RemoveAt(i);
        ChatManager.Instance?.ServerSystemMessage($"{pd.Name} left the room.");

        if (State.Value == MatchState.Playing && lanes[pd.Slot].Active)
        {
            lanes[pd.Slot].Active = false;
            EndMatch(1 - pd.Slot, $"{pd.Name} disconnected.");
        }
    }


    int IndexOf(ulong clientId)
    {
        for (int i = 0; i < Players.Count; i++) if (Players[i].ClientId == clientId) return i;
        return -1;
    }

    bool SlotTaken(int slot)
    {
        foreach (var p in Players) if (p.Slot == slot) return true;
        return false;
    }

    public bool TryGetPlayerInSlot(int slot, out PlayerData data)
    {
        foreach (var p in Players) if (p.Slot == slot) { data = p; return true; }
        data = default;
        return false;
    }

    public bool TryGetLocalPlayer(out PlayerData data)
    {
        data = default;
        if (!IsSpawned) return false;
        int i = IndexOf(NetworkManager.LocalClientId);
        if (i < 0) return false;
        data = Players[i];
        return true;
    }

    public int LocalSlot => TryGetLocalPlayer(out var p) ? p.Slot : -1;

    public string NameOf(ulong clientId)
    {
        int i = IndexOf(clientId);
        return i >= 0 ? Players[i].Name.ToString() : "Player";
    }

    public string NameInSlot(int slot) => TryGetPlayerInSlot(slot, out var p) ? p.Name.ToString() : GameBalance.SlotNames[slot];

    public bool CanStart()
    {
        if (State.Value != MatchState.Lobby || Players.Count == 0) return false;
        foreach (var p in Players) if (!p.Ready) return false;
        return Players.Count == GameBalance.MaxPlayers || allowSoloStart;
    }

    public static string Sanitize(string s, int maxLen)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            if (c < 128 && (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-')) sb.Append(c);
            if (sb.Length >= maxLen) break;
        }
        return sb.ToString().Trim();
    }


    [Rpc(SendTo.Server)]
    void SubmitNameRpc(string requestedName, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        string clean = Sanitize(requestedName, 16);
        if (clean.Length == 0) clean = "Player";

        int i = IndexOf(sender);
        if (i >= 0)
        {
            var existing = Players[i];
            existing.Name = clean;
            Players[i] = existing;
            return;
        }

        int slot = SlotTaken(0) ? 1 : 0;
        if (SlotTaken(slot)) return;

        Players.Add(new PlayerData { ClientId = sender, Slot = slot, Name = clean, Ready = false });
        ChatManager.Instance?.ServerSystemMessage($"{clean} joined the room.");
    }

    [Rpc(SendTo.Server)]
    public void SetReadyRpc(bool ready, RpcParams rpcParams = default)
    {
        if (State.Value != MatchState.Lobby) return;
        int i = IndexOf(rpcParams.Receive.SenderClientId);
        if (i < 0) return;
        var p = Players[i];
        p.Ready = ready;
        Players[i] = p;
    }

    [Rpc(SendTo.Server)]
    public void SelectMapRpc(int index, RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId || State.Value != MatchState.Lobby) return;
        int n = MapBuilder.MapNames.Length;
        MapIndex.Value = ((index % n) + n) % n;
    }

    [Rpc(SendTo.Server)]
    public void StartMatchRpc(RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId || !CanStart()) return;
        ServerStartMatch();
    }

    [Rpc(SendTo.Server)]
    public void ReturnToLobbyRpc(RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId || State.Value != MatchState.GameOver) return;
        CleanupBoard();
        for (int i = 0; i < Players.Count; i++)
        {
            var p = Players[i];
            p.Ready = false;
            Players[i] = p;
        }
        Wave.Value = 0;
        State.Value = MatchState.Lobby;
    }


    [Rpc(SendTo.Server)]
    public void RequestPlaceTowerRpc(int towerType, int x, int y, RpcParams rpcParams = default)
    {
        if (State.Value != MatchState.Playing) return;
        int i = IndexOf(rpcParams.Receive.SenderClientId);
        if (i < 0) return;
        int slot = Players[i].Slot;

        if (towerType < 0 || towerType >= GameBalance.Towers.Length) return;
        var map = MapBuilder.Instance;
        var cell = new Vector2Int(x, y);
        if (!map.InBounds(cell) || map.IsPath(cell) || Tower.IsOccupied(slot, cell)) return;

        var stats = GameBalance.Towers[towerType];
        var gold = GoldVar(slot);
        if (gold.Value < stats.Cost) return;
        gold.Value -= stats.Cost;

        var no = Instantiate(towerPrefab, map.CellToWorld(slot, cell), Quaternion.identity);
        no.GetComponent<Tower>().ServerInit(slot, (TowerType)towerType, cell);
        no.Spawn(true);
    }


    void Update()
    {
        if (!IsSpawned) return;

        if (MapBuilder.Instance != null) MapBuilder.Instance.Build(MapIndex.Value);

        if (IsClient && !nameSubmitted)
        {
            nameSubmitted = true;
            SubmitNameRpc(ConnectionManager.Instance != null ? ConnectionManager.Instance.PlayerName : "Player");
        }

        if (!IsServer || State.Value != MatchState.Playing) return;

        double now = Now;
        if (now >= NextWaveAt.Value) StartNextWave(now);

        float dt = Time.deltaTime;
        for (int s = 0; s < lanes.Length; s++)
        {
            var lane = lanes[s];
            if (!lane.Active) continue;

            if (lane.WaveRemaining > 0)
            {
                lane.WaveTimer -= dt;
                if (lane.WaveTimer <= 0f)
                {
                    var type = GameBalance.IsBrute(Wave.Value, lane.WaveIndex) ? EnemyType.Brute : EnemyType.Goblin;
                    SpawnEnemy(s, type);
                    lane.WaveIndex++;
                    lane.WaveRemaining--;
                    lane.WaveTimer = GameBalance.SpawnInterval;
                }
            }

            if (lane.SendQueue > 0)
            {
                lane.SendTimer -= dt;
                if (lane.SendTimer <= 0f)
                {
                    SpawnEnemy(s, EnemyType.Raider);
                    lane.SendQueue--;
                    lane.SendTimer = GameBalance.SendSpawnInterval;
                }
            }
        }
    }

    void ServerStartMatch()
    {
        CleanupBoard();
        for (int s = 0; s < lanes.Length; s++)
        {
            lanes[s].Reset();
            lanes[s].Active = SlotTaken(s);
            GoldVar(s).Value = GameBalance.StartingGold;
            HpVar(s).Value = GameBalance.StartingBaseHp;
            KillsVar(s).Value = 0;
            SentVar(s).Value = 0;
        }
        Wave.Value = 0;
        WinnerSlot.Value = -1;
        EndReason.Value = default;
        NextWaveAt.Value = Now + GameBalance.FirstWaveDelay;
        State.Value = MatchState.Playing;
        ChatManager.Instance?.ServerSystemMessage(
            $"Match started on {MapBuilder.MapNames[MapIndex.Value]}. First wave in {GameBalance.FirstWaveDelay:0}s!");
    }

    void StartNextWave(double now)
    {
        Wave.Value++;
        NextWaveAt.Value = now + GameBalance.WaveInterval;
        int count = GameBalance.EnemiesInWave(Wave.Value);
        for (int s = 0; s < lanes.Length; s++)
        {
            if (!lanes[s].Active) continue;
            lanes[s].WaveRemaining += count;
            lanes[s].WaveIndex = 0;
            lanes[s].WaveTimer = 0f;
            if (Wave.Value > 1) GoldVar(s).Value += GameBalance.WaveBonus(Wave.Value);
        }
    }

    void SpawnEnemy(int lane, EnemyType type)
    {
        if (enemyPrefab == null) { Debug.LogError("MatchManager: Enemy Prefab is not assigned."); return; }
        var stats = GameBalance.Enemies[(int)type];
        int hp = Mathf.RoundToInt(stats.BaseHp * GameBalance.HpMultiplier(Mathf.Max(1, Wave.Value)));

        var no = Instantiate(enemyPrefab, MapBuilder.Instance.PositionAtDistance(lane, 0f), Quaternion.identity);
        no.GetComponent<Enemy>().ServerInit(lane, type, hp, Now);
        no.Spawn(true);
    }

    public void ServerEnemyKilled(Enemy e)
    {
        if (!IsServer) return;
        int s = e.Lane;
        if (State.Value == MatchState.Playing)
        {
            var stats = GameBalance.Enemies[(int)e.Type];
            GoldVar(s).Value += stats.Reward;
            KillsVar(s).Value++;

            var lane = lanes[s];
            lane.KillProgress++;
            if (lane.KillProgress >= GameBalance.KillsPerSend)
            {
                lane.KillProgress -= GameBalance.KillsPerSend;
                int other = 1 - s;
                if (lanes[other].Active)
                {
                    lanes[other].SendQueue++;
                    SentVar(s).Value++;
                }
            }
        }
        if (e.IsSpawned) e.NetworkObject.Despawn(true);
    }

    public void ServerEnemyReachedBase(Enemy e)
    {
        if (!IsServer) return;
        int s = e.Lane;
        if (State.Value == MatchState.Playing)
        {
            var hp = HpVar(s);
            hp.Value = Mathf.Max(0, hp.Value - GameBalance.Enemies[(int)e.Type].LeakDamage);
            if (hp.Value == 0)
            {
                int other = 1 - s;
                EndMatch(lanes[other].Active ? other : -1, $"{NameInSlot(s)}'s kingdom has fallen!");
            }
        }
        if (e.IsSpawned) e.NetworkObject.Despawn(true);
    }

    void EndMatch(int winnerSlot, string reason)
    {
        if (State.Value != MatchState.Playing) return;
        if (reason.Length > 60) reason = reason.Substring(0, 60);
        WinnerSlot.Value = winnerSlot;
        EndReason.Value = reason;
        State.Value = MatchState.GameOver;
        ChatManager.Instance?.ServerSystemMessage(winnerSlot >= 0 ? $"{NameInSlot(winnerSlot)} wins! {reason}" : reason);
    }

    void CleanupBoard()
    {
        foreach (var e in new List<Enemy>(Enemy.Active))
            if (e != null && e.IsSpawned) e.NetworkObject.Despawn(true);
        foreach (var t in new List<Tower>(Tower.All))
            if (t != null && t.IsSpawned) t.NetworkObject.Despawn(true);
        foreach (var l in lanes) l.Reset();
    }
}
