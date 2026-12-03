using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A goblin walking down a lane.
///
/// Networking approach ("deterministic path replication"): instead of streaming a position every
/// tick with a NetworkTransform, the server sends a few values ONCE at spawn (lane, type, speed,
/// spawn time). Every peer then computes the position itself from the shared server clock:
///     distance = (ServerTime - spawnTime) * speed
/// Movement costs zero bandwidth after spawn and is perfectly smooth on every client.
/// Only HP changes are replicated (NetworkVariable), and only the server decides deaths and leaks.
/// </summary>
public class Enemy : NetworkBehaviour
{
    public static readonly List<Enemy> Active = new List<Enemy>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active.Clear();

    readonly NetworkVariable<int> lane = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> type = new NetworkVariable<int>(0);
    readonly NetworkVariable<int> maxHp = new NetworkVariable<int>(1);
    readonly NetworkVariable<int> hp = new NetworkVariable<int>(1);
    readonly NetworkVariable<float> speed = new NetworkVariable<float>(0f);
    readonly NetworkVariable<double> spawnTime = new NetworkVariable<double>(0);

    public int Lane => lane.Value;
    public EnemyType Type => (EnemyType)type.Value;
    public bool IsDead { get; private set; }

    Transform hpFill;
    float scale = 1f;

    /// <summary>Server only, called BEFORE Spawn() so the values arrive with the spawn message.</summary>
    public void ServerInit(int laneIndex, EnemyType enemyType, int health, double serverNow)
    {
        lane.Value = laneIndex;
        type.Value = (int)enemyType;
        maxHp.Value = health;
        hp.Value = health;
        speed.Value = GameBalance.Enemies[(int)enemyType].Speed;
        spawnTime.Value = serverNow;
    }

    public float Distance => Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - spawnTime.Value) * speed.Value);

    public Vector3 WorldPosition =>
        MapBuilder.Instance.PositionAtDistance(Lane, Distance) + Vector3.up * (0.4f * scale + 0.02f);

    public override void OnNetworkSpawn()
    {
        IsDead = false;
        Active.Add(this);
        BuildVisuals();
        transform.position = WorldPosition;
    }

    public override void OnNetworkDespawn() { Active.Remove(this); }

    public override void OnDestroy()
    {
        Active.Remove(this);
        base.OnDestroy();
    }

    void BuildVisuals()
    {
        var stats = GameBalance.Enemies[type.Value];
        scale = stats.Scale;
        Visuals.Prim(PrimitiveType.Capsule, transform, Vector3.zero, new Vector3(0.45f, 0.4f, 0.45f) * scale, stats.Color);
        // little "eyes" so they read as creatures facing the camera
        Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(-0.08f, 0.18f * scale, -0.2f * scale), Vector3.one * 0.07f, Color.yellow, false);
        Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0.08f, 0.18f * scale, -0.2f * scale), Vector3.one * 0.07f, Color.yellow, false);
        // health bar
        float barY = 0.5f * scale + 0.15f;
        Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0f, barY, 0f), new Vector3(0.62f, 0.08f, 0.06f), Color.black, false);
        hpFill = Visuals.Prim(PrimitiveType.Cube, transform, new Vector3(0f, barY, -0.03f), new Vector3(0.6f, 0.07f, 0.06f), Color.green, false).transform;
    }

    void Update()
    {
        if (!IsSpawned || MapBuilder.Instance == null) return;

        transform.position = WorldPosition;

        if (hpFill != null)
        {
            float f = maxHp.Value > 0 ? Mathf.Clamp01((float)hp.Value / maxHp.Value) : 0f;
            hpFill.localScale = new Vector3(0.6f * f, 0.07f, 0.06f);
            var p = hpFill.localPosition;
            hpFill.localPosition = new Vector3(-0.3f * (1f - f), p.y, p.z);
        }

        if (IsServer && !IsDead && Distance >= MapBuilder.Instance.PathLength)
        {
            IsDead = true;
            MatchManager.Instance.ServerEnemyReachedBase(this);
        }
    }

    /// <summary>Server only. Towers call this.</summary>
    public void ServerTakeDamage(int amount)
    {
        if (!IsServer || IsDead) return;
        hp.Value = Mathf.Max(0, hp.Value - amount);
        if (hp.Value == 0)
        {
            IsDead = true;
            MatchManager.Instance.ServerEnemyKilled(this);
        }
    }
}
