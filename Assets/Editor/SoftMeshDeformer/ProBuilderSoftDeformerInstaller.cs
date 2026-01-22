#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;

[InitializeOnLoad]
public static class ProBuilderSoftDeformerInstaller
{
    private const string PrefKeyEnabled = "PBSoftDeformerInstallerEnabled";

    static ProBuilderSoftDeformerInstaller()
    {
        // Restore toggle state on editor launch
        SetEnabled(EditorPrefs.GetBool(PrefKeyEnabled, true));
        EditorApplication.delayCall += RefreshStatus;
    }

    public static bool IsEnabled => EditorPrefs.GetBool(PrefKeyEnabled, true);

    public static void SetEnabled(bool enabled)
    {
        EditorPrefs.SetBool(PrefKeyEnabled, enabled);

        // Avoid double subscribing
        EditorApplication.hierarchyChanged -= TryInstall;

        if (enabled)
            EditorApplication.hierarchyChanged += TryInstall;

        RefreshStatus();
    }

    public static void TryInstall()
    {
        // Only act if enabled
        if (!IsEnabled) return;

        var meshes = Object.FindObjectsByType<ProBuilderMesh>(FindObjectsSortMode.None);
        foreach (var mesh in meshes)
        {
            if (!mesh.TryGetComponent(out AutoSoftDeformer _))
                mesh.gameObject.AddComponent<AutoSoftDeformer>();
        }

        RefreshStatus();
    }

    public static void InstallMissingOnce()
    {
        var meshes = Object.FindObjectsByType<ProBuilderMesh>(FindObjectsSortMode.None);
        foreach (var mesh in meshes)
        {
            if (!mesh.TryGetComponent(out AutoSoftDeformer _))
                Undo.AddComponent<AutoSoftDeformer>(mesh.gameObject);
        }

        RefreshStatus();
    }

    public static void RemoveFromAll()
    {
        var deformers = Object.FindObjectsByType<AutoSoftDeformer>(FindObjectsSortMode.None);
        foreach (var d in deformers)
        {
            if (d == null) continue;
            Undo.DestroyObjectImmediate(d);
        }

        RefreshStatus();
    }

    public static int CountMeshes()
    {
        return Object.FindObjectsByType<ProBuilderMesh>(FindObjectsSortMode.None).Length;
    }

    public static int CountActiveDeformers()
    {
        // “Active” = ProBuilderMesh that has AutoSoftDeformer
        var meshes = Object.FindObjectsByType<ProBuilderMesh>(FindObjectsSortMode.None);
        int count = 0;
        foreach (var m in meshes)
        {
            if (m != null && m.GetComponent<AutoSoftDeformer>() != null)
                count++;
        }
        return count;
    }

    private static void RefreshStatus()
    {
        // Repaint status window if it’s open
        ProBuilderSoftDeformerStatusWindow.RepaintIfOpen();
    }
}
#endif
