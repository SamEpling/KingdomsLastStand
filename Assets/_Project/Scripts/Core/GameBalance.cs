using UnityEngine;

public enum TowerType { Archer = 0, Cannon = 1, Ballista = 2 }
public enum EnemyType { Goblin = 0, Brute = 1, Raider = 2 }
public enum MatchState { Lobby = 0, Playing = 1, GameOver = 2 }

public struct TowerStats
{
    public string Name;
    public int Cost;
    public float Range;
    public int Damage;
    public float Cooldown;
    public float Splash;
    public Color Color;
}

public struct EnemyStats
{
    public string Name;
    public int BaseHp;
    public float Speed;
    public int LeakDamage;
    public int Reward;   
    public float Scale;
    public Color Color;
}


public static class GameBalance
{
    public const int MaxPlayers = 2;
    public const int StartingGold = 120;
    public const int StartingBaseHp = 20;

    public const float FirstWaveDelay = 10f; 
    public const float WaveInterval = 25f;     
    public const float SpawnInterval = 0.9f;  
    public const float SendSpawnInterval = 0.6f;

    public const int KillsPerSend = 2;

    public static int EnemiesInWave(int wave) => 6 + 2 * (wave - 1);
    public const float HpGrowthPerWave = 1.25f;
    public static float HpMultiplier(int wave) => Mathf.Pow(HpGrowthPerWave, Mathf.Max(0, wave - 1));
    public static int WaveBonus(int wave) => 20 + 5 * wave;
    public static bool IsBrute(int wave, int indexInWave) => wave >= 3 && indexInWave % 4 == 3;

    public static readonly string[] SlotNames = { "Blue", "Red" };
    public static readonly string[] SlotHex = { "#5B95FF", "#FF6152" };
    public static readonly Color[] SlotColors = { new Color(0.30f, 0.55f, 1f), new Color(1f, 0.38f, 0.32f) };

    public static readonly TowerStats[] Towers =
    {
        new TowerStats { Name = "Archer",   Cost = 50,  Range = 3.0f, Damage = 10, Cooldown = 0.6f, Splash = 0f,   Color = new Color(0.35f, 0.80f, 0.35f) },
        new TowerStats { Name = "Cannon",   Cost = 90,  Range = 2.5f, Damage = 24, Cooldown = 1.5f, Splash = 1.1f, Color = new Color(0.25f, 0.25f, 0.28f) },
        new TowerStats { Name = "Ballista", Cost = 140, Range = 5.5f, Damage = 60, Cooldown = 2.4f, Splash = 0f,   Color = new Color(0.85f, 0.70f, 0.25f) },
    };

    public static readonly EnemyStats[] Enemies =
    {
        new EnemyStats { Name = "Goblin", BaseHp = 30,  Speed = 1.5f, LeakDamage = 1, Reward = 5,  Scale = 1.00f, Color = new Color(0.45f, 0.75f, 0.25f) },
        new EnemyStats { Name = "Brute",  BaseHp = 110, Speed = 0.9f, LeakDamage = 3, Reward = 12, Scale = 1.35f, Color = new Color(0.40f, 0.30f, 0.20f) },
        new EnemyStats { Name = "Raider", BaseHp = 40,  Speed = 2.2f, LeakDamage = 2, Reward = 6,  Scale = 0.90f, Color = new Color(0.85f, 0.15f, 0.55f) },
    };
}
