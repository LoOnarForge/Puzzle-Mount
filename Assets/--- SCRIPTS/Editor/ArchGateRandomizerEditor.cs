using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ArchGateRandomizer))]
public class ArchGateRandomizerEditor : Editor
{
    private const float SmallSpace = 8f;
    private const float MediumSpace = 15f;
    private const float LargeSpace = 20f;

    private static ArchGateRandomizerSettingsSnapshot settingsClipboard;

    // Draws the custom inspector for ArchGateRandomizer.
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var randomizer = (ArchGateRandomizer)target;

        EditorGUILayout.Space(SmallSpace);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Copy Settings"))
            settingsClipboard = randomizer.ExportSettingsSnapshot();

        EditorGUI.BeginDisabledGroup(settingsClipboard == null);
        bool pasteClicked = GUILayout.Button("Paste Settings");
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();

        if (pasteClicked)
        {
            Undo.RecordObject(randomizer, "Paste Arch Gate Randomizer Settings");
            randomizer.ImportSettingsSnapshot(settingsClipboard);
            randomizer.RandomizeArch();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        if (GUILayout.Button("Randomize"))
        {
            Undo.RecordObject(randomizer, "Randomize Arch Gate");
            randomizer.RandomizeArch();
            EditorUtility.SetDirty(randomizer);
        }

        if (GUILayout.Button("Full Randomize"))
        {
            Undo.RecordObject(randomizer, "Full Randomize Arch Gate");
            randomizer.FullRandomizeArch();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        if (GUILayout.Button("Reset Settings"))
        {
            Undo.RecordObject(randomizer, "Reset Arch Gate Randomizer Settings");
            randomizer.ResetSettingsToDefault();
            randomizer.RandomizeArch();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        EditorGUILayout.Space(SmallSpace);

        EditorGUI.BeginChangeCheck();

        DrawProperty("isSameMaterial");
        DrawProperty("isBasic");
        DrawProperty("isBeveled");

        SerializedProperty archStyleProp = serializedObject.FindProperty("archStyle");
        if (archStyleProp != null)
            EditorGUILayout.PropertyField(archStyleProp, new GUIContent("Arch Style"));

        ArchGateStyle activeStyle = archStyleProp != null
            ? (ArchGateStyle)archStyleProp.intValue
            : ArchGateStyle.Pentagon;

        int minPieces = ArchGateRandomizer.GetMinPiecesForStyle(activeStyle);
        int maxPieces = ArchGateRandomizer.GetMaxPiecesForStyle(activeStyle);

        EditorGUILayout.Space(MediumSpace);
        SerializedProperty countProp = serializedObject.FindProperty("archPieceCount");
        int previousCount = countProp.intValue;
        EditorGUILayout.IntSlider(countProp, minPieces, maxPieces, new GUIContent("Arch Piece Count"));
        bool countChanged = countProp.intValue != previousCount;

        int count = Mathf.Clamp(countProp.intValue, minPieces, maxPieces);
        SerializedProperty settings = serializedObject.FindProperty("pieceSettings");

        for (int i = 0; i < count; i++)
        {
            EditorGUILayout.Space(SmallSpace);
            EditorGUILayout.LabelField($"Arch Piece {i + 1} settings", EditorStyles.boldLabel);

            if (i >= settings.arraySize)
                continue;

            SerializedProperty piece = settings.GetArrayElementAtIndex(i);
            SerializedProperty category = piece.FindPropertyRelative("category");
            SerializedProperty variantIndex = piece.FindPropertyRelative("variantIndex");

            EditorGUILayout.PropertyField(category, new GUIContent("Category"));
            ArchGatePieceCategory cat = (ArchGatePieceCategory)category.enumValueIndex;
            int maxVariant = randomizer.GetVariantSliderMax(activeStyle, cat);
            variantIndex.intValue = EditorGUILayout.IntSlider(
                new GUIContent("Variant (0 = random)"),
                variantIndex.intValue,
                0,
                maxVariant);
        }

        DrawStylePiecePools("Pentagon", "pentagon");
        DrawStylePiecePools("Hexagon", "hexagon");
        DrawStylePiecePools("Octagon", "octagon");
        DrawStylePiecePools("Dodecagon (12)", "dodecagon");
        DrawStylePiecePools("Circle 22", "circle22");

        EditorGUILayout.Space(MediumSpace);
        DrawProperty("materials");

        bool layoutSettingsChanged = EditorGUI.EndChangeCheck();

        EditorGUILayout.Space(LargeSpace);

        EditorGUI.BeginChangeCheck();
        DrawProperty("referenceChild");
        bool referenceChanged = EditorGUI.EndChangeCheck();

        serializedObject.ApplyModifiedProperties();

        if (referenceChanged && !layoutSettingsChanged)
            randomizer.RegisterSlotAssignments();
        else if (countChanged)
            randomizer.RandomizeArch();
        else if (layoutSettingsChanged)
            randomizer.ApplyArch();

        if (layoutSettingsChanged || referenceChanged)
            EditorUtility.SetDirty(target);
    }

    private void DrawStylePiecePools(string headerTitle, string prefix)
    {
        EditorGUILayout.Space(MediumSpace);
        EditorGUILayout.LabelField(headerTitle, EditorStyles.boldLabel);

        DrawProperty(prefix + "BasicArch", "Basic Arch");
        DrawProperty(prefix + "BeveledArch", "Beveled Arch");
    }

    private void DrawProperty(string name, string labelOverride = null)
    {
        SerializedProperty prop = serializedObject.FindProperty(name);
        if (prop == null)
            return;

        if (labelOverride != null)
            EditorGUILayout.PropertyField(prop, new GUIContent(labelOverride));
        else
            EditorGUILayout.PropertyField(prop);
    }
}
