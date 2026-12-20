using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PillarRandomizer))]
public class PillarRandomizerEditor : Editor
{
    private const float SmallSpace = 8f;
    private const float MediumSpace = 15f;
    private const float LargeSpace = 20f;

    private static readonly PillarPieceCategory[] PentagonCategories =
    {
        PillarPieceCategory.Basic,
        PillarPieceCategory.Beveled
    };

    private static readonly string[] PentagonCategoryLabels =
    {
        nameof(PillarPieceCategory.Basic),
        nameof(PillarPieceCategory.Beveled)
    };

    private static PillarRandomizerSettingsSnapshot settingsClipboard;

    // Draws the custom inspector for PillarRandomizer.
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var randomizer = (PillarRandomizer)target;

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
            Undo.RecordObject(randomizer, "Paste Pillar Randomizer Settings");
            randomizer.ImportSettingsSnapshot(settingsClipboard);
            randomizer.RandomizePillar();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        if (GUILayout.Button("Randomize"))
        {
            Undo.RecordObject(randomizer, "Randomize Pillar");
            randomizer.RandomizePillar();
            EditorUtility.SetDirty(randomizer);
        }

        if (GUILayout.Button("Full Randomize"))
        {
            Undo.RecordObject(randomizer, "Full Randomize Pillar");
            randomizer.FullRandomizePillar();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        if (GUILayout.Button("Reset Settings"))
        {
            Undo.RecordObject(randomizer, "Reset Pillar Randomizer Settings");
            randomizer.ResetSettingsToDefault();
            randomizer.RandomizePillar();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            Repaint();
            GUIUtility.ExitGUI();
            return;
        }

        EditorGUILayout.Space(SmallSpace);

        EditorGUI.BeginChangeCheck();

        DrawProperty("isColliderEnabled");
        DrawProperty("isAxisFlipped");
        DrawProperty("isSameMaterial");

        SerializedProperty columnStyleProp = serializedObject.FindProperty("columnStyle");
        if (columnStyleProp != null)
            EditorGUILayout.PropertyField(columnStyleProp, new GUIContent("Column Style"));

        PillarColumnStyle activeStyle = columnStyleProp != null
            ? (PillarColumnStyle)columnStyleProp.intValue
            : PillarColumnStyle.Hexagon;

        EditorGUILayout.Space(MediumSpace);
        SerializedProperty countProp = serializedObject.FindProperty("stackPieceCount");
        int previousCount = countProp.intValue;
        EditorGUILayout.IntSlider(countProp, 1, PillarRandomizer.MaxStackPieces, new GUIContent("Stack Piece Count"));
        bool stackCountChanged = countProp.intValue != previousCount;

        int count = countProp.intValue;
        SerializedProperty settings = serializedObject.FindProperty("stackPieceSettings");

        for (int i = 0; i < count; i++)
        {
            EditorGUILayout.Space(SmallSpace);
            EditorGUILayout.LabelField($"Stack Piece {i + 1} settings", EditorStyles.boldLabel);

            if (i >= settings.arraySize)
                continue;

            SerializedProperty piece = settings.GetArrayElementAtIndex(i);
            SerializedProperty category = piece.FindPropertyRelative("category");
            SerializedProperty variantIndex = piece.FindPropertyRelative("variantIndex");
            SerializedProperty stretchLevel = piece.FindPropertyRelative("stretchLevel");

            PillarPieceCategory cat = DrawCategoryField(category, activeStyle);
            int maxVariant = randomizer.GetVariantSliderMax(activeStyle, cat);
            variantIndex.intValue = EditorGUILayout.IntSlider(
                new GUIContent("Variant (0 = random)"),
                variantIndex.intValue,
                0,
                maxVariant);

            Rect stretchRect = EditorGUILayout.GetControlRect();
            Rect sliderRect = EditorGUI.PrefixLabel(stretchRect, new GUIContent("Stretch"));
            stretchLevel.intValue = Mathf.RoundToInt(
                GUI.HorizontalSlider(
                    sliderRect,
                    stretchLevel.intValue,
                    PillarRandomizer.MinStretchLevel,
                    PillarRandomizer.MaxStretchLevel));
        }

        DrawPentagonPiecePools();
        DrawStylePiecePools("Hexagon", "hexagon");
        DrawStylePiecePools("Octagon", "octagon");

        EditorGUILayout.Space(MediumSpace);
        DrawProperty("materials");

        bool layoutSettingsChanged = EditorGUI.EndChangeCheck();

        EditorGUILayout.Space(LargeSpace);

        EditorGUI.BeginChangeCheck();
        DrawProperty("referenceChild");
        bool referenceChanged = EditorGUI.EndChangeCheck();

        serializedObject.ApplyModifiedProperties();

        if (referenceChanged && !layoutSettingsChanged)
            randomizer.RegisterStackSlotAssignments();
        else if (stackCountChanged)
            randomizer.RandomizePillar();
        else if (layoutSettingsChanged)
            randomizer.ApplyPillar();

        if (layoutSettingsChanged || referenceChanged)
            EditorUtility.SetDirty(target);
    }

    private static PillarPieceCategory DrawCategoryField(SerializedProperty category, PillarColumnStyle activeStyle)
    {
        if (activeStyle != PillarColumnStyle.Pentagon)
        {
            EditorGUILayout.PropertyField(category);
            return (PillarPieceCategory)category.enumValueIndex;
        }

        PillarPieceCategory clamped = PillarRandomizer.ClampCategoryForStyle(
            activeStyle,
            (PillarPieceCategory)category.enumValueIndex);
        int currentIndex = clamped == PillarPieceCategory.Beveled ? 1 : 0;
        int selectedIndex = EditorGUILayout.Popup(new GUIContent("Category"), currentIndex, PentagonCategoryLabels);
        PillarPieceCategory chosen = PentagonCategories[selectedIndex];
        category.enumValueIndex = (int)chosen;
        return chosen;
    }

    private void DrawPentagonPiecePools()
    {
        EditorGUILayout.Space(MediumSpace);
        EditorGUILayout.LabelField("Pentagon", EditorStyles.boldLabel);

        DrawProperty("pentagonBasicPillar", "Basic Pillar");
        DrawProperty("pentagonBasicPillarBeveled", "Basic Pillar Beveled");
    }

    private void DrawStylePiecePools(string headerTitle, string prefix)
    {
        EditorGUILayout.Space(MediumSpace);
        EditorGUILayout.LabelField(headerTitle, EditorStyles.boldLabel);

        DrawProperty(prefix + "BasicPillar", "Basic Pillar");
        DrawProperty(prefix + "BasicPillarBeveled", "Basic Pillar Beveled");
        DrawProperty(prefix + "InwardPillar", "Inward Pillar");
        DrawProperty(prefix + "OutwardPillar", "Outward Pillar");
        DrawProperty(prefix + "DiscPillar", "Disc Pillar");
        DrawProperty(prefix + "ZigPillar", "Zig Pillar");
        DrawProperty(prefix + "ZigzagPillar", "Zigzag Pillar");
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
