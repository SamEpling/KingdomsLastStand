using System.Collections.Generic;
using UnityEngine;


public class MapBuilder : MonoBehaviour
{
    public static MapBuilder Instance { get; private set; }

    public const int Width = 9;
    public const int Height = 14;
    public const float LaneSpacing = 12f;

    public static readonly string[] MapNames = { "Switchback", "Serpent" };

    static Vector2Int V(int x, int y) => new Vector2Int(x, y);


    static readonly Vector2Int[][] Corners =
    {
        new[] { V(1, 13), V(1, 10), V(7, 10), V(7, 6), V(1, 6), V(1, 2), V(4, 2), V(4, 0) },
        new[] { V(4, 13), V(4, 11), V(1, 11), V(1, 7), V(7, 7), V(7, 3), V(2, 3), V(2, 0) },
    };

    [Header("Rendering")]
    [Tooltip("Any URP Lit material asset. Required so the shader is included in builds.")]
    [SerializeField] Material baseMaterial;

    [Header("Camera framing")]
    [SerializeField] float cameraHeight = 15f;
    [SerializeField] float cameraBack = 7f;

    public int CurrentMap { get; private set; } = -1;
    public float PathLength { get; private set; }

    readonly HashSet<Vector2Int> pathCells = new HashSet<Vector2Int>();
    readonly List<Vector3> waypoints = new List<Vector3>();
    readonly List<float> cumulative = new List<float>();  
    GameObject root;

    static readonly Color GrassA = new Color(0.33f, 0.58f, 0.30f);
    static readonly Color GrassB = new Color(0.30f, 0.54f, 0.28f);
    static readonly Color PathColor = new Color(0.78f, 0.67f, 0.46f);
    static readonly Color BorderColor = new Color(0.22f, 0.20f, 0.18f);
    static readonly Color StoneColor = new Color(0.62f, 0.62f, 0.66f);
    static readonly Color PortalColor = new Color(0.25f, 0.08f, 0.30f);

    void Awake()
    {
        Instance = this;
        if (baseMaterial != null) Visuals.SetBaseMaterial(baseMaterial);
        else Debug.LogWarning("MapBuilder: assign Base Material or builds will render magenta.");
    }

    void Start() { Build(0); }

    public Vector3 LaneOrigin(int lane) => new Vector3(lane * LaneSpacing, 0f, 0f);

    public Vector3 CellToWorld(int lane, Vector2Int cell) => LaneOrigin(lane) + new Vector3(cell.x, 0f, cell.y);

    public bool InBounds(Vector2Int c) => c.x >= 0 && c.x < Width && c.y >= 0 && c.y < Height;

    public bool IsPath(Vector2Int c) => pathCells.Contains(c);

    public bool WorldToCell(Vector3 world, out int lane, out Vector2Int cell)
    {
        for (int l = 0; l < 2; l++)
        {
            var local = world - LaneOrigin(l);
            var c = new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.z));
            if (InBounds(c)) { lane = l; cell = c; return true; }
        }
        lane = -1;
        cell = default;
        return false;
    }

    public Vector3 PositionAtDistance(int lane, float distance)
    {
        if (waypoints.Count == 0) return LaneOrigin(lane);
        distance = Mathf.Clamp(distance, 0f, PathLength);
        for (int i = 1; i < waypoints.Count; i++)
        {
            if (distance <= cumulative[i])
            {
                float segLen = cumulative[i] - cumulative[i - 1];
                float t = segLen > 0f ? (distance - cumulative[i - 1]) / segLen : 1f;
                return LaneOrigin(lane) + Vector3.Lerp(waypoints[i - 1], waypoints[i], t);
            }
        }
        return LaneOrigin(lane) + waypoints[waypoints.Count - 1];
    }

    public void Build(int mapIndex)
    {
        mapIndex = Mathf.Clamp(mapIndex, 0, Corners.Length - 1);
        if (mapIndex == CurrentMap && root != null) return;
        CurrentMap = mapIndex;

        if (root != null) Destroy(root);
        root = new GameObject("Map_" + MapNames[mapIndex]);
        ComputePath(Corners[mapIndex]);

        for (int lane = 0; lane < 2; lane++)
        {
            var laneRoot = new GameObject("Lane_" + GameBalance.SlotNames[lane]).transform;
            laneRoot.SetParent(root.transform, false);
            laneRoot.localPosition = LaneOrigin(lane);

            for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
            {
                var c = V(x, y);
                var color = IsPath(c) ? PathColor : ((x + y) % 2 == 0 ? GrassA : GrassB);
                Visuals.Prim(PrimitiveType.Cube, laneRoot, new Vector3(x, -0.05f, y), new Vector3(0.96f, 0.1f, 0.96f), color, false);
            }


            Visuals.Prim(PrimitiveType.Cube, laneRoot, new Vector3((Width - 1) / 2f, -0.2f, (Height - 1) / 2f),
                new Vector3(Width + 0.4f, 0.2f, Height + 0.4f), BorderColor, false);


            var start = waypoints[0];
            Visuals.Prim(PrimitiveType.Cube, laneRoot, start + new Vector3(0f, 0.6f, 0.45f), new Vector3(1f, 1.2f, 0.15f), PortalColor);


            var end = waypoints[waypoints.Count - 1] + new Vector3(0f, 0f, -0.9f);
            var team = GameBalance.SlotColors[lane];
            Visuals.Prim(PrimitiveType.Cube, laneRoot, end + new Vector3(0f, 0.45f, 0f), new Vector3(1.8f, 0.9f, 0.9f), StoneColor);
            Visuals.Prim(PrimitiveType.Cube, laneRoot, end + new Vector3(-0.8f, 0.8f, 0f), new Vector3(0.45f, 1.6f, 0.45f), StoneColor);
            Visuals.Prim(PrimitiveType.Cube, laneRoot, end + new Vector3(0.8f, 0.8f, 0f), new Vector3(0.45f, 1.6f, 0.45f), StoneColor);
            Visuals.Prim(PrimitiveType.Cube, laneRoot, end + new Vector3(-0.8f, 1.75f, 0f), new Vector3(0.5f, 0.3f, 0.5f), team);
            Visuals.Prim(PrimitiveType.Cube, laneRoot, end + new Vector3(0.8f, 1.75f, 0f), new Vector3(0.5f, 0.3f, 0.5f), team);
        }

        PositionCamera();
    }

    void ComputePath(Vector2Int[] corners)
    {
        pathCells.Clear();
        waypoints.Clear();
        cumulative.Clear();

        for (int i = 0; i < corners.Length; i++)
        {
            waypoints.Add(new Vector3(corners[i].x, 0f, corners[i].y));
            if (i == 0) { pathCells.Add(corners[0]); continue; }

            var a = corners[i - 1];
            var b = corners[i];
            var step = new Vector2Int(System.Math.Sign(b.x - a.x), System.Math.Sign(b.y - a.y));
            var c = a;
            while (c != b) { c += step; pathCells.Add(c); }
        }

        float total = 0f;
        cumulative.Add(0f);
        for (int i = 1; i < waypoints.Count; i++)
        {
            total += Vector3.Distance(waypoints[i - 1], waypoints[i]);
            cumulative.Add(total);
        }
        PathLength = total;
    }

    void PositionCamera()
    {
        var cam = Camera.main;
        if (cam == null) return;
        float cx = (LaneSpacing + Width - 1) / 2f;
        cam.transform.position = new Vector3(cx, cameraHeight, -cameraBack);
        cam.transform.LookAt(new Vector3(cx, 0f, (Height - 1) / 2f - 1f));
    }
}
