using UnityEditor;
using UnityEngine;

public class PrefabPlacementGridSnapEditorWindow : EditorWindow
{
    private const string MenuPath = "Window/Puzzle Mount/Int Snap";
    private const float ToolButtonWidth = 124f;

    [MenuItem(MenuPath)]
    public static void Open()
    {
        PrefabPlacementGridSnapEditorWindow window = GetWindow<PrefabPlacementGridSnapEditorWindow>();
        window.titleContent = new GUIContent("Int Snap");
        window.minSize = new Vector2(ToolButtonWidth + 16f, 44f);
        window.Show();
        window.Focus();
    }

    private void OnGUI()
    {
        PrefabPlacementGridSnapSettings settings = PrefabPlacementGridSnapSettings.instance;
        bool snapEnabled = settings.SnapPlacedPrefabsToIntegerGrid;

        EditorGUILayout.Space(6f);
        EditorGUILayout.BeginHorizontal();

        EditorGUI.BeginChangeCheck();
        bool toggleOn = GUILayout.Toggle(
            snapEnabled,
            snapEnabled ? "Snap: ON" : "Snap: OFF",
            "Button",
            GUILayout.Width(ToolButtonWidth),
            GUILayout.Height(22f));

        if (EditorGUI.EndChangeCheck())
            settings.SetSnapPlacedPrefabsToIntegerGrid(toggleOn);

        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }
}