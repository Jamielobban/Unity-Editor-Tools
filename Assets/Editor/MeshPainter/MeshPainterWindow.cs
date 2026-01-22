using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class MeshPainterWindow : EditorWindow
{
    [Serializable]
    public class PaintPrefab
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;

        [Header("Optional Overrides")]
        public bool overrideScale = false;
        public float minScale = 0.8f;
        public float maxScale = 1.2f;

        public bool overrideYaw = false;
        public float yawMin = 0f;
        public float yawMax = 360f;
    }

    public enum PaintMode { Add, Erase }

    [Header("Mode")]
    [SerializeField] private PaintMode mode = PaintMode.Add;

    [Header("Prefabs (Weighted)")]
    [SerializeField] private List<PaintPrefab> prefabs = new List<PaintPrefab>();

    [Header("Brush")]
    [SerializeField] private float brushSize = 5f;
    [SerializeField] private int density = 5;
    [SerializeField] private float strokeSpacing = 1.0f;

    [Header("Filtering")]
    [SerializeField] private LayerMask terrainLayer = -1;
    [SerializeField] private bool useSlopeFilter = true;
    [SerializeField] private float maxSlopeAngle = 35f;

    [Header("Anti-overlap")]
    [SerializeField] private bool useMinSeparation = true;
    [SerializeField] private float minSeparation = 1.0f; // meters in XZ
    [SerializeField] private int placementAttempts = 12; // tries per instance

    [Header("Seed / Regenerate")]
    [SerializeField] private bool useSeed = true;
    [SerializeField] private int seed = 12345;

    [Header("Parent Container")]
    [SerializeField] private string parentName = "Painted_Vegetation";
    [SerializeField] private bool eraseOnlyFromParent = true;

    [Header("Orientation (Defaults)")]
    [SerializeField] private bool alignWithNormal = true;
    [SerializeField] private bool randomYaw = true;
    [SerializeField] private float yawMin = 0f;
    [SerializeField] private float yawMax = 360f;

    [Header("Scale (Defaults)")]
    [SerializeField] private float minScale = 0.8f;
    [SerializeField] private float maxScale = 1.2f;

    // Drag state
    private bool isPainting = false;
    private Vector3 lastStampPos;
    private bool hasLastStamp = false;

    private Vector2 scroll;

    // Stroke history for Regenerate
    [Serializable]
    private struct Stroke
    {
        public Vector3 center;
        public Stroke(Vector3 c) { center = c; }
    }
    [SerializeField] private List<Stroke> strokes = new List<Stroke>();

    // Spatial hash for anti-overlap (XZ grid)
    private Dictionary<Vector2Int, List<Vector3>> grid = new Dictionary<Vector2Int, List<Vector3>>();
    private float gridCellSize = 1f;

    [MenuItem("Tools/Mesh Painter (Pro)")]
    public static void ShowWindow() => GetWindow<MeshPainterWindow>("Mesh Painter Pro");

    private void OnEnable() => SceneView.duringSceneGui += OnSceneGUI;
    private void OnDisable() => SceneView.duringSceneGui -= OnSceneGUI;

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        GUILayout.Label("Mesh Painter Pro", EditorStyles.boldLabel);

        mode = (PaintMode)EditorGUILayout.EnumPopup("Mode", mode);

        EditorGUILayout.Space(8);
        DrawPrefabListUI();

        EditorGUILayout.Space(10);
        GUILayout.Label("Brush", EditorStyles.miniBoldLabel);
        brushSize = EditorGUILayout.Slider("Brush Size", brushSize, 0.5f, 20f);
        density = EditorGUILayout.IntSlider("Density / Stamp", density, 1, 80);
        strokeSpacing = EditorGUILayout.Slider("Stroke Spacing (m)", strokeSpacing, 0.05f, 5f);

        EditorGUILayout.Space(10);
        GUILayout.Label("Filtering", EditorStyles.miniBoldLabel);
        terrainLayer = LayerMaskField("Terrain Layer", terrainLayer);

        useSlopeFilter = EditorGUILayout.Toggle("Use Slope Filter", useSlopeFilter);
        using (new EditorGUI.DisabledScope(!useSlopeFilter))
            maxSlopeAngle = EditorGUILayout.Slider("Max Slope Angle", maxSlopeAngle, 0f, 89.9f);

        EditorGUILayout.Space(10);
        GUILayout.Label("Anti-overlap", EditorStyles.miniBoldLabel);
        useMinSeparation = EditorGUILayout.Toggle("Use Min Separation", useMinSeparation);
        using (new EditorGUI.DisabledScope(!useMinSeparation))
        {
            minSeparation = EditorGUILayout.Slider("Min Separation (m)", minSeparation, 0.05f, 10f);
            placementAttempts = EditorGUILayout.IntSlider("Placement Attempts", placementAttempts, 1, 50);
        }

        EditorGUILayout.Space(10);
        GUILayout.Label("Seed / Regenerate", EditorStyles.miniBoldLabel);
        useSeed = EditorGUILayout.Toggle("Use Seed", useSeed);
        using (new EditorGUI.DisabledScope(!useSeed))
            seed = EditorGUILayout.IntField("Seed", seed);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Clear Stroke History")) strokes.Clear();
        if (GUILayout.Button("Regenerate From Strokes")) RegenerateFromStrokes();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(10);
        GUILayout.Label("Parent", EditorStyles.miniBoldLabel);
        parentName = EditorGUILayout.TextField("Parent Name", parentName);
        eraseOnlyFromParent = EditorGUILayout.Toggle("Erase Only From Parent", eraseOnlyFromParent);

        EditorGUILayout.Space(10);
        GUILayout.Label("Orientation (Defaults)", EditorStyles.miniBoldLabel);
        alignWithNormal = EditorGUILayout.Toggle("Align To Normal", alignWithNormal);
        randomYaw = EditorGUILayout.Toggle("Random Yaw", randomYaw);
        using (new EditorGUI.DisabledScope(!randomYaw))
        {
            yawMin = EditorGUILayout.Slider("Yaw Min", yawMin, 0f, 360f);
            yawMax = EditorGUILayout.Slider("Yaw Max", yawMax, 0f, 360f);
        }

        EditorGUILayout.Space(10);
        GUILayout.Label("Scale (Defaults)", EditorStyles.miniBoldLabel);
        minScale = EditorGUILayout.Slider("Min Scale", minScale, 0.1f, 1f);
        maxScale = EditorGUILayout.Slider("Max Scale", maxScale, 1f, 5f);

        EditorGUILayout.Space(10);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Clear All Painted")) ClearAllPainted();
        if (GUILayout.Button("Select Parent")) SelectParent();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "SHIFT + LMB = paint\nDrag to paint continuously.\n" +
            "Erase mode deletes within brush radius.\n" +
            "Seed + Regenerate makes results deterministic per stroke history.\n" +
            "Min Separation prevents clumps/overlap.",
            MessageType.Info
        );

        EditorGUILayout.EndScrollView();
    }


    private void OnSceneGUI(SceneView sceneView)
    {
        Event e = Event.current;

        if (e.type == EventType.Layout)
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);

        if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, terrainLayer))
        {
            Handles.color = (mode == PaintMode.Add)
                ? new Color(0f, 1f, 0f, 0.15f)
                : new Color(1f, 0f, 0f, 0.12f);

            Handles.DrawSolidDisc(hit.point, hit.normal, brushSize);

            bool shift = e.shift;
            bool lmbDown = (e.type == EventType.MouseDown && e.button == 0);
            bool lmbDrag = (e.type == EventType.MouseDrag && e.button == 0);
            bool lmbUp = (e.type == EventType.MouseUp && e.button == 0);

            if (shift && lmbDown)
            {
                isPainting = true;
                hasLastStamp = false;

                DoStrokeAt(hit.point, hit.normal, recordStroke: (mode == PaintMode.Add));
                e.Use();
            }

            if (isPainting && shift && lmbDrag)
            {
                if (!hasLastStamp || Vector3.Distance(hit.point, lastStampPos) >= strokeSpacing)
                {
                    DoStrokeAt(hit.point, hit.normal, recordStroke: (mode == PaintMode.Add));
                }
                e.Use();
            }

            if (lmbUp)
            {
                isPainting = false;
                hasLastStamp = false;
            }
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
            sceneView.Repaint();
    }

    private void DoStrokeAt(Vector3 center, Vector3 normal, bool recordStroke)
    {
        lastStampPos = center;
        hasLastStamp = true;

        if (mode == PaintMode.Erase)
        {
            Erase(center);
            return;
        }

        if (!HasAnyValidPrefab()) return;

        if (recordStroke)
            strokes.Add(new Stroke(center));

        GameObject parent = GetOrCreateParent();

        // Setup spatial grid (for anti-overlap) seeded with existing children
        if (useMinSeparation)
            RebuildGridFromParent(parent);

        int strokeIndex = Mathf.Max(0, strokes.Count - 1);
        var rng = CreateStrokeRng(strokeIndex);

        for (int i = 0; i < density; i++)
        {
            bool placed = TryPlaceOne(center, rng, parent, strokeIndex, i);
            // If we fail (due to min separation attempts), we just skip this instance.
        }
    }

    private bool TryPlaceOne(Vector3 strokeCenter, System.Random rng, GameObject parent, int strokeIndex, int instanceIndex)
    {
        int tries = useMinSeparation ? Mathf.Max(1, placementAttempts) : 1;

        for (int attempt = 0; attempt < tries; attempt++)
        {
            // Random point in circle (deterministic if rng is deterministic)
            Vector2 rnd = RandomInsideUnitCircle(rng) * brushSize;
            Vector3 rayOrigin = strokeCenter + new Vector3(rnd.x, 10f, rnd.y);

            if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 60f, terrainLayer))
                continue;

            if (useSlopeFilter && !PassesSlope(hit.normal))
                continue;

            if (useMinSeparation && !CanPlaceAt(hit.point))
                continue;

            PaintPrefab chosen = ChooseWeightedPrefab(rng);
            if (chosen == null || chosen.prefab == null)
                continue;

            GameObject newObj = (GameObject)PrefabUtility.InstantiatePrefab(chosen.prefab);
            Undo.RegisterCreatedObjectUndo(newObj, "Paint Prefab");
            newObj.transform.SetParent(parent.transform);
            newObj.transform.position = hit.point;

            // Rotation: base align + yaw
            Quaternion baseRot = Quaternion.identity;
            if (alignWithNormal)
                baseRot = Quaternion.FromToRotation(Vector3.up, hit.normal);

            Vector3 yawAxis = alignWithNormal ? hit.normal : Vector3.up;

            float y0 = yawMin, y1 = yawMax;
            bool doYaw = randomYaw;

            if (chosen.overrideYaw)
            {
                y0 = chosen.yawMin; y1 = chosen.yawMax;
                doYaw = true;
            }

            float yaw = doYaw ? RandRange(rng, Mathf.Min(y0, y1), Mathf.Max(y0, y1)) : 0f;
            Quaternion yawRot = Quaternion.AngleAxis(yaw, yawAxis);
            newObj.transform.rotation = yawRot * baseRot;

            // Scale
            float s0 = minScale, s1 = maxScale;
            if (chosen.overrideScale) { s0 = chosen.minScale; s1 = chosen.maxScale; }
            float s = RandRange(rng, Mathf.Min(s0, s1), Mathf.Max(s0, s1));
            newObj.transform.localScale = Vector3.one * s;

            if (useMinSeparation)
                AddPlaced(hit.point);

            return true;
        }

        return false;
    }

    private void RegenerateFromStrokes()
    {
        if (!HasAnyValidPrefab()) return;

        GameObject parent = GetOrCreateParent();

        // Clear existing children (Undo-safe)
        // NOTE: We destroy children, not the parent, so the reference stays stable.
        var children = new List<GameObject>();
        foreach (Transform child in parent.transform)
            children.Add(child.gameObject);

        foreach (var go in children)
            Undo.DestroyObjectImmediate(go);

        // Reset spatial hash
        if (useMinSeparation)
        {
            grid.Clear();
            gridCellSize = Mathf.Max(0.01f, minSeparation);
        }

        // Deterministically replay strokes
        for (int s = 0; s < strokes.Count; s++)
        {
            var rng = CreateStrokeRng(s);

            for (int i = 0; i < density; i++)
            {
                // We can skip physics ray hits if the terrain moved; regen respects current scene.
                TryPlaceOne(strokes[s].center, rng, parent, s, i);
            }
        }
    }

    // ---------- Anti-overlap (Spatial Hash) ----------
    private void RebuildGridFromParent(GameObject parent)
    {
        grid.Clear();
        gridCellSize = Mathf.Max(0.01f, minSeparation);

        foreach (Transform child in parent.transform)
            AddPlaced(child.position);
    }

    private Vector2Int Cell(Vector3 pos)
    {
        int x = Mathf.FloorToInt(pos.x / gridCellSize);
        int z = Mathf.FloorToInt(pos.z / gridCellSize);
        return new Vector2Int(x, z);
    }

    private void AddPlaced(Vector3 pos)
    {
        var c = Cell(pos);
        if (!grid.TryGetValue(c, out var list))
        {
            list = new List<Vector3>(8);
            grid[c] = list;
        }
        list.Add(pos);
    }

    private bool CanPlaceAt(Vector3 pos)
    {
        float minSepSqr = minSeparation * minSeparation;
        var c = Cell(pos);

        // Check neighboring cells
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                var nc = new Vector2Int(c.x + dx, c.y + dz);
                if (!grid.TryGetValue(nc, out var list)) continue;

                for (int i = 0; i < list.Count; i++)
                {
                    Vector3 p = list[i];
                    float dxz = pos.x - p.x;
                    float dz2 = pos.z - p.z;
                    float distSqr = (dxz * dxz) + (dz2 * dz2);
                    if (distSqr < minSepSqr)
                        return false;
                }
            }
        }

        return true;
    }

    // ---------- Deterministic RNG helpers ----------
    private System.Random CreateStrokeRng(int strokeIndex)
    {
        if (!useSeed)
            return new System.Random(Environment.TickCount ^ (strokeIndex * 19349663));

        // Mix the seed with stroke index for deterministic but varied strokes
        unchecked
        {
            int mixed = seed;
            mixed = mixed * 486187739 + strokeIndex * 19349663;
            return new System.Random(mixed);
        }
    }

    private static float RandRange(System.Random rng, float min, float max)
    {
        double t = rng.NextDouble(); // [0,1)
        return (float)(min + (max - min) * t);
    }

    private static Vector2 RandomInsideUnitCircle(System.Random rng)
    {
        // Rejection sampling (deterministic)
        for (int i = 0; i < 20; i++)
        {
            float x = (float)(rng.NextDouble() * 2.0 - 1.0);
            float y = (float)(rng.NextDouble() * 2.0 - 1.0);
            if (x * x + y * y <= 1f)
                return new Vector2(x, y);
        }
        // Fallback (very rare)
        return Vector2.zero;
    }

    // ---------- Prefab selection ----------
    private bool HasAnyValidPrefab()
    {
        if (prefabs == null || prefabs.Count == 0) return false;
        for (int i = 0; i < prefabs.Count; i++)
        {
            var p = prefabs[i];
            if (p != null && p.prefab != null && p.weight > 0f)
                return true;
        }
        return false;
    }

    private PaintPrefab ChooseWeightedPrefab(System.Random rng)
    {
        float total = 0f;
        for (int i = 0; i < prefabs.Count; i++)
        {
            var p = prefabs[i];
            if (p == null || p.prefab == null || p.weight <= 0f) continue;
            total += p.weight;
        }
        if (total <= 0f) return null;

        float r = RandRange(rng, 0f, total);
        float acc = 0f;

        for (int i = 0; i < prefabs.Count; i++)
        {
            var p = prefabs[i];
            if (p == null || p.prefab == null || p.weight <= 0f) continue;

            acc += p.weight;
            if (r <= acc) return p;
        }

        return prefabs[prefabs.Count - 1];
    }

    // ---------- Slope ----------
    private bool PassesSlope(Vector3 normal)
    {
        float angle = Vector3.Angle(normal, Vector3.up);
        return angle <= maxSlopeAngle;
    }

    // ---------- Parent / utility ----------
    private GameObject GetOrCreateParent()
    {
        if (string.IsNullOrWhiteSpace(parentName))
            parentName = "Painted_Vegetation";

        GameObject parent = GameObject.Find(parentName);
        if (parent == null)
        {
            parent = new GameObject(parentName);
            Undo.RegisterCreatedObjectUndo(parent, "Create Painter Parent");
        }
        return parent;
    }

    private void ClearAllPainted()
    {
        GameObject parent = GameObject.Find(parentName);
        if (parent != null)
            Undo.DestroyObjectImmediate(parent);
    }

    private void SelectParent()
    {
        GameObject parent = GameObject.Find(parentName);
        if (parent != null)
            Selection.activeGameObject = parent;
    }

    private void Erase(Vector3 center)
    {
        GameObject parent = GameObject.Find(parentName);

        if (eraseOnlyFromParent && parent == null) return;

        var toDelete = new List<GameObject>();

        if (eraseOnlyFromParent)
        {
            foreach (Transform child in parent.transform)
            {
                if (child == null) continue;
                if (Vector3.Distance(child.position, center) <= brushSize)
                    toDelete.Add(child.gameObject);
            }
        }
        else
        {
            // Safe default: still prefer parent children only.
            if (parent != null)
            {
                foreach (Transform child in parent.transform)
                {
                    if (child == null) continue;
                    if (Vector3.Distance(child.position, center) <= brushSize)
                        toDelete.Add(child.gameObject);
                }
            }
        }

        foreach (var go in toDelete)
            Undo.DestroyObjectImmediate(go);
    }

    private LayerMask LayerMaskField(string label, LayerMask layerMask)
    {
        string[] layers = new string[32];
        for (int i = 0; i < 32; i++) layers[i] = LayerMask.LayerToName(i);
        return EditorGUILayout.MaskField(label, layerMask, layers);
    }

    // ---------- Prefab list UI ----------
    private void DrawPrefabListUI()
    {
        GUILayout.Label("Prefabs (Weighted)", EditorStyles.miniBoldLabel);

        if (prefabs == null) prefabs = new List<PaintPrefab>();

        int removeIndex = -1;
        for (int i = 0; i < prefabs.Count; i++)
        {
            EditorGUILayout.BeginVertical("box");

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"#{i + 1}", GUILayout.Width(28));
            prefabs[i].prefab = (GameObject)EditorGUILayout.ObjectField(prefabs[i].prefab, typeof(GameObject), false);
            if (GUILayout.Button("X", GUILayout.Width(22))) removeIndex = i;
            EditorGUILayout.EndHorizontal();

            prefabs[i].weight = EditorGUILayout.Slider("Weight", prefabs[i].weight, 0f, 10f);

            prefabs[i].overrideScale = EditorGUILayout.Toggle("Override Scale", prefabs[i].overrideScale);
            using (new EditorGUI.DisabledScope(!prefabs[i].overrideScale))
            {
                prefabs[i].minScale = EditorGUILayout.Slider("Min Scale", prefabs[i].minScale, 0.1f, 1f);
                prefabs[i].maxScale = EditorGUILayout.Slider("Max Scale", prefabs[i].maxScale, 1f, 5f);
            }

            prefabs[i].overrideYaw = EditorGUILayout.Toggle("Override Yaw", prefabs[i].overrideYaw);
            using (new EditorGUI.DisabledScope(!prefabs[i].overrideYaw))
            {
                prefabs[i].yawMin = EditorGUILayout.Slider("Yaw Min", prefabs[i].yawMin, 0f, 360f);
                prefabs[i].yawMax = EditorGUILayout.Slider("Yaw Max", prefabs[i].yawMax, 0f, 360f);
            }

            EditorGUILayout.EndVertical();
        }

        if (removeIndex >= 0 && removeIndex < prefabs.Count)
            prefabs.RemoveAt(removeIndex);

        if (GUILayout.Button("+ Add Prefab Entry"))
            prefabs.Add(new PaintPrefab());
    }
}
