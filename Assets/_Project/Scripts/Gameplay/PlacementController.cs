using UnityEngine;

/// <summary>
/// Local-only input for building towers. Shows a green/red preview tile, checks the rules
/// locally for instant feedback, then sends a placement REQUEST to the server, which re-checks
/// everything (gold, tile, ownership) before spawning the tower.
/// </summary>
public class PlacementController : MonoBehaviour
{
    public static PlacementController Instance { get; private set; }

    public int Selected { get; private set; } = -1;

    GameObject preview;
    Renderer previewRenderer;
    static readonly Color ValidColor = new Color(0.3f, 1f, 0.3f);
    static readonly Color InvalidColor = new Color(1f, 0.25f, 0.25f);

    void Awake() { Instance = this; }

    void Start()
    {
        preview = Visuals.Prim(PrimitiveType.Cube, null, Vector3.zero, new Vector3(0.9f, 0.12f, 0.9f), ValidColor, false);
        preview.name = "PlacementPreview";
        previewRenderer = preview.GetComponent<Renderer>();
        preview.SetActive(false);
    }

    public void Select(int towerType) { Selected = Selected == towerType ? -1 : towerType; }

    void Update()
    {
        var mm = MatchManager.Instance;
        bool playing = mm != null && mm.IsSpawned && mm.State.Value == MatchState.Playing;
        int mySlot = playing ? mm.LocalSlot : -1;
        if (mySlot < 0) { Selected = -1; Hide(); return; }

        bool typing = GameUI.Instance != null && GameUI.Instance.ChatFocused;
        if (!typing)
        {
            for (int i = 0; i < GameBalance.Towers.Length; i++)
                if (InputUtil.DigitPressed(i + 1)) Select(i);
            if (InputUtil.CancelPressed) Selected = -1;
        }
        if (Selected < 0) { Hide(); return; }

        var mouse = InputUtil.MousePosition;
        if (GameUI.Instance != null && GameUI.Instance.IsPointerOverUI(mouse)) { Hide(); return; }

        var cam = Camera.main;
        if (cam == null) { Hide(); return; }
        var ray = cam.ScreenPointToRay(mouse);
        if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter)) { Hide(); return; }

        var map = MapBuilder.Instance;
        if (!map.WorldToCell(ray.GetPoint(enter), out int lane, out Vector2Int cell) || lane != mySlot) { Hide(); return; }

        var stats = GameBalance.Towers[Selected];
        bool valid = !map.IsPath(cell) && !Tower.IsOccupied(lane, cell) && mm.GoldOf(mySlot) >= stats.Cost;

        preview.SetActive(true);
        preview.transform.position = map.CellToWorld(lane, cell) + Vector3.up * 0.06f;
        previewRenderer.sharedMaterial = Visuals.Mat(valid ? ValidColor : InvalidColor);

        if (valid && InputUtil.LeftClickPressed)
            mm.RequestPlaceTowerRpc(Selected, cell.x, cell.y);
    }

    void Hide() { if (preview != null && preview.activeSelf) preview.SetActive(false); }
}
