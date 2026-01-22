#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public class ProBuilderSoftDeformerStatusWindow : EditorWindow
{
    private static ProBuilderSoftDeformerStatusWindow instance;

    [MenuItem("Tools/ProBuilder/Soft Deformer Status")]
    public static void ShowWindow()
    {
        instance = GetWindow<ProBuilderSoftDeformerStatusWindow>("Soft Deformer");
        instance.minSize = new Vector2(260, 120);
    }

    public static void RepaintIfOpen()
    {
        if (instance != null)
            instance.Repaint();
    }

    private void OnEnable()
    {
        instance = this;
        EditorApplication.hierarchyChanged += Repaint;
    }

    private void OnDisable()
    {
        EditorApplication.hierarchyChanged -= Repaint;
        if (instance == this) instance = null;
    }

    private void OnGUI()
    {
        int meshCount = ProBuilderSoftDeformerInstaller.CountMeshes();
        int activeCount = ProBuilderSoftDeformerInstaller.CountActiveDeformers();

        // ✅ The tiny status label you asked for
        EditorGUILayout.LabelField($"Soft Deformer active on {activeCount} meshes", EditorStyles.boldLabel);

        EditorGUILayout.Space(6);

        EditorGUILayout.LabelField($"ProBuilder meshes in scene: {meshCount}");
        EditorGUILayout.LabelField($"Has deformer component: {activeCount}");

        EditorGUILayout.Space(8);

        bool enabled = ProBuilderSoftDeformerInstaller.IsEnabled;
        bool newEnabled = EditorGUILayout.ToggleLeft("Auto-install on hierarchy changes", enabled);
        if (newEnabled != enabled)
            ProBuilderSoftDeformerInstaller.SetEnabled(newEnabled);

        EditorGUILayout.Space(8);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Install Missing"))
            ProBuilderSoftDeformerInstaller.InstallMissingOnce();

        if (GUILayout.Button("Remove From All"))
            ProBuilderSoftDeformerInstaller.RemoveFromAll();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);

        EditorGUILayout.HelpBox(
            "Auto-install ensures every ProBuilderMesh gets AutoSoftDeformer.\n" +
            "Use Install Missing to apply once without keeping it always-on.",
            MessageType.Info
        );
    }
}
#endif
