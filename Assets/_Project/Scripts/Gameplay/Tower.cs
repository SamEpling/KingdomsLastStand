using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A defensive tower. Targeting and damage run ONLY on the server (authoritative).
/// Clients receive a cosmetic FireFxRpc so they can draw the shot.
/// </summary>
public class Tower : NetworkBehaviour
{
    public static readonly List<Tower> All = new List<Tower>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    readonly NetworkVariable<int> slot = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> type = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> cellX = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> cellY = new NetworkVariable<int>(0);

    public int Slot => slot.Value;
    public TowerType Type => (TowerType)type.Value;
    public Vector2Int Cell => new Vector2Int(cellX.Value, cellY.Value);

    float cooldown;
    float muzzleHeight = 1f;
    static readonly List<Enemy> hits = new List<Enemy>();

    /// <summary>Server only, called BEFORE Spawn().</summary>
    public void ServerInit(int ownerSlot, TowerType towerType, Vector2Int cell)
    {
        slot.Value = ownerSlot;
        type.Value = (int)towerType;
        cellX.Value = cell.x;
        cellY.Value = cell.y;
    }

    public static bool IsOccupied(int lane, Vector2Int cell)
    {
        foreach (var t in All) if (t != null && t.Slot == lane && t.Cell == cell) return true;
        return false;
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (MapBuilder.Instance != null) transform.position = MapBuilder.Instance.CellToWorld(Slot, Cell);
        BuildVisuals();
    }

    public override void OnNetworkDespawn() { All.Remove(this); }

    public override void OnDestroy()
    {
        All.Remove(this);
        base.OnDestroy();
    }

    void BuildVisuals()
    {
        var stats = GameBalance.Towers[type.Value];
        var team = GameBalance.SlotColors[Mathf.Clamp(Slot, 0, 1)];
        Visuals.Prim(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.8f, 0.08f, 0.8f), team);

        switch (Type)
        {
            case TowerType.Archer:
                Visuals.Prim(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.55f, 0f), new Vector3(0.38f, 0.4f, 0.38f), stats.Color);
                Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0f, 1.0f, 0f), new Vector3(0.5f, 0.12f, 0.5f), team);
                muzzleHeight = 1.05f;
                break;
            case TowerType.Cannon:
                Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0f, 0.4f, 0f), new Vector3(0.6f, 0.5f, 0.6f), stats.Color);
                Visuals.Prim(PrimitiveType.Sphere, transform, new Vector3(0f, 0.8f, 0f), Vector3.one * 0.42f, Color.black);
                muzzleHeight = 0.85f;
                break;
            default: // Ballista
                Visuals.Prim(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.7f, 0f), new Vector3(0.28f, 0.6f, 0.28f), stats.Color);
                Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0f, 1.35f, 0f), new Vector3(0.8f, 0.1f, 0.15f), new Color(0.45f, 0.3f, 0.15f));
                muzzleHeight = 1.4f;
                break;
        }
    }

    void Update()
    {
        if (!IsServer || !IsSpawned) return;
        var mm = MatchManager.Instance;
        if (mm == null || mm.State.Value != MatchState.Playing) return;

        cooldown -= Time.deltaTime;
        if (cooldown > 0f) return;

        var stats = GameBalance.Towers[type.Value];
        var p = transform.position;
        float rangeSq = stats.Range * stats.Range;

        // Target the enemy furthest along the path (closest to our castle) that is in range.
        Enemy target = null;
        float best = -1f;
        foreach (var e in Enemy.Active)
        {
            if (e == null || e.IsDead || e.Lane != Slot) continue;
            var ep = e.WorldPosition;
            float dx = ep.x - p.x, dz = ep.z - p.z;
            if (dx * dx + dz * dz > rangeSq) continue;
            float d = e.Distance;
            if (d > best) { best = d; target = e; }
        }
        if (target == null) return;

        var targetPos = target.WorldPosition;

        // Collect first, then damage: kills despawn enemies and modify Enemy.Active.
        hits.Clear();
        if (stats.Splash > 0f)
        {
            float splashSq = stats.Splash * stats.Splash;
            foreach (var e in Enemy.Active)
            {
                if (e == null || e.IsDead || e.Lane != Slot) continue;
                var ep = e.WorldPosition;
                float dx = ep.x - targetPos.x, dz = ep.z - targetPos.z;
                if (dx * dx + dz * dz <= splashSq) hits.Add(e);
            }
        }
        else hits.Add(target);

        foreach (var e in hits) e.ServerTakeDamage(stats.Damage);
        cooldown = stats.Cooldown;
        FireFxRpc(targetPos);
    }

    [Rpc(SendTo.ClientsAndHost)]
    void FireFxRpc(Vector3 targetPos)
    {
        var stats = GameBalance.Towers[type.Value];
        float width = Type == TowerType.Cannon ? 0.18f : 0.07f;
        Visuals.Beam(transform.position + Vector3.up * muzzleHeight, targetPos, stats.Color == Color.black ? Color.gray : stats.Color, width, 0.09f);
    }
}
