using UnityEngine;
using UnityEngine.ProBuilder;
using System.Collections.Generic;
using System.Linq;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteInEditMode]
[DisallowMultipleComponent]
public class AutoSoftDeformer : MonoBehaviour
{
    [Header("Soft Selection")]
    [SerializeField] private float radius = 3f;
    [SerializeField] private AnimationCurve falloff = AnimationCurve.EaseInOut(0, 1, 1, 0);

    private ProBuilderMesh pbMesh;

    // Cached state
    private Vector3[] basePositions;
    private readonly Dictionary<int, Vector3> lastKnownPositions = new();
    private bool isDeforming = false;

    private void OnEnable()
    {
        if (Application.isPlaying) return;
        pbMesh = GetComponent<ProBuilderMesh>();
        CacheBasePositions();
    }

    private void Update()
    {
        if (Application.isPlaying) return;
        if (pbMesh == null) return;

        int[] selected = pbMesh.selectedVertices?.ToArray();
        if (selected == null || selected.Length == 0)
        {
            EndDeformationIfNeeded();
            return;
        }

        if (!SelectionHasMoved(selected))
            return;

        BeginDeformationIfNeeded();
        ApplySoftDeformation(selected);
        CacheLastKnownPositions(selected);
    }

    // ----------------------------
    // Deformation lifecycle
    // ----------------------------

    private void BeginDeformationIfNeeded()
    {
        if (isDeforming) return;

#if UNITY_EDITOR
        Undo.RecordObject(pbMesh, "Soft Deform");
#endif
        isDeforming = true;
    }

    private void EndDeformationIfNeeded()
    {
        if (!isDeforming) return;

        isDeforming = false;
        CacheBasePositions();
    }

    // ----------------------------
    // Core logic
    // ----------------------------

    private void ApplySoftDeformation(int[] selected)
    {
        if (basePositions == null || basePositions.Length != pbMesh.positions.Count)
            CacheBasePositions();

        Vector3[] newPositions = basePositions.ToArray();

        // Compute offsets of selected vertices
        Dictionary<int, Vector3> offsets = new();
        foreach (int idx in selected)
        {
            Vector3 offset = pbMesh.positions[idx] - basePositions[idx];
            offsets[idx] = offset;
            newPositions[idx] = pbMesh.positions[idx];
        }

        // Apply falloff to unselected vertices
        for (int i = 0; i < newPositions.Length; i++)
        {
            if (offsets.ContainsKey(i)) continue;

            float bestInfluence = 0f;
            Vector3 bestOffset = Vector3.zero;

            foreach (var pair in offsets)
            {
                float dist = Vector3.Distance(basePositions[pair.Key], basePositions[i]);
                if (dist > radius) continue;

                float influence = falloff.Evaluate(dist / radius);
                if (influence > bestInfluence)
                {
                    bestInfluence = influence;
                    bestOffset = pair.Value * influence;
                }
            }

            if (bestInfluence > 0f)
                newPositions[i] = basePositions[i] + bestOffset;
        }

        pbMesh.positions = newPositions;
        pbMesh.ToMesh();
        pbMesh.Refresh();
    }

    // ----------------------------
    // State helpers
    // ----------------------------

    private bool SelectionHasMoved(int[] selected)
    {
        foreach (int idx in selected)
        {
            if (!lastKnownPositions.TryGetValue(idx, out var lastPos))
                return true;

            if (pbMesh.positions[idx] != lastPos)
                return true;
        }
        return false;
    }

    private void CacheLastKnownPositions(int[] selected)
    {
        lastKnownPositions.Clear();
        foreach (int idx in selected)
            lastKnownPositions[idx] = pbMesh.positions[idx];
    }

    private void CacheBasePositions()
    {
        pbMesh.ToMesh();
        pbMesh.Refresh();
        basePositions = pbMesh.positions.ToArray();
        lastKnownPositions.Clear();
    }

#if UNITY_EDITOR
    [ContextMenu("Undo Last Deformation")]
    private void ManualUndo()
    {
        Undo.PerformUndo();
        CacheBasePositions();
    }
#endif
}
