using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PillarRandomizer))]
public class PillarRandomizerEditor : Editor
{
    private static PillarRandomizerSettingsSnapshot settingsClipboard;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var randomizer = (PillarRandomizer)target;

        EditorGUILayout.Space(8);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Copy Settings"))
            settingsClipboard = randomizer.ExportSettingsSnapshot();

        EditorGUI.BeginDisabledGroup(settingsClipboard == null);
        if (GUILayout.Button("Paste Settings"))
        {
            Undo.RecordObject(randomizer, "Paste Pillar Randomizer Settings");
            randomizer.ImportSettingsSnapshot(settingsClipboard);
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            randomizer.ApplyPillar();
        }

        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Reset Settings"))
        {
            Undo.RecordObject(randomizer, "Reset Pillar Randomizer Settings");
            randomizer.ResetSettingsToDefault();
            EditorUtility.SetDirty(randomizer);
            serializedObject.Update();
            randomizer.ApplyPillar();
        }

        EditorGUILayout.Space(8);

        EditorGUI.BeginChangeCheck();

        DrawProperty("isColliderEnabled");
        DrawProperty("isXAxisFlip");
        DrawProperty("isSameMaterial");
        DrawProperty("columnYRotationMode");

        EditorGUILayout.Space(15);
        SerializedProperty countProp = serializedObject.FindProperty("stackPieceCount");
        EditorGUILayout.IntSlider(countProp, 1, PillarRandomizer.MaxStackPieces, new GUIContent("Stack Piece Count"));

        int count = countProp.intValue;

        SerializedProperty settings = serializedObject.FindProperty("stackPieceSettings");

        for (int i = 0; i < count; i++)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField($"Stack Piece {i + 1} settings", EditorStyles.boldLabel);

            if (i >= settings.arraySize)
                continue;

            SerializedProperty piece = settings.GetArrayElementAtIndex(i);
            SerializedProperty category = piece.FindPropertyRelative("category");
            SerializedProperty variantIndex = piece.FindPropertyRelative("variantIndex");
            SerializedProperty isStretched = piece.FindPropertyRelative("isStretched");

            EditorGUILayout.PropertyField(category);
            PillarPieceCategory cat = (PillarPieceCategory)category.enumValueIndex;
            int maxVariant = randomizer.GetVariantSliderMax(cat);
            variantIndex.intValue = EditorGUILayout.IntSlider(
                new GUIContent("Variant (0 = random)"),
                variantIndex.intValue,
                0,
                maxVariant);
            EditorGUILayout.PropertyField(isStretched);
        }

        EditorGUILayout.Space(15);
        DrawProperty("materials");
        DrawProperty("basicPillar");
        DrawProperty("basicPillarBeveled");
        DrawProperty("inwardPillar");
        DrawProperty("outwardPillar");
        DrawProperty("discPillar");
        DrawProperty("zigPillar");
        DrawProperty("zigzagPillar");

        bool layoutSettingsChanged = EditorGUI.EndChangeCheck();

        EditorGUILayout.Space(20);

        EditorGUI.BeginChangeCheck();
        DrawProperty("referenceChild");

        EditorGUILayout.Space(20);
        EditorGUILayout.LabelField("Stack piece transforms (10 slots)", EditorStyles.boldLabel);
        SerializedProperty slots = serializedObject.FindProperty("stackPieceSlots");
        for (int i = 0; i < PillarRandomizer.MaxStackPieces; i++)
        {
            if (i < slots.arraySize)
                EditorGUILayout.PropertyField(slots.GetArrayElementAtIndex(i), new GUIContent($"Slot {i + 1}"));
        }

        bool slotAssignmentsChanged = EditorGUI.EndChangeCheck();

        serializedObject.ApplyModifiedProperties();

        if (slotAssignmentsChanged && !layoutSettingsChanged)
            randomizer.RegisterStackSlotAssignments();
        else if (layoutSettingsChanged)
            randomizer.ApplyPillar();

        if (layoutSettingsChanged || slotAssignmentsChanged)
            EditorUtility.SetDirty(target);
    }

    private void DrawProperty(string name)
    {
        SerializedProperty prop = serializedObject.FindProperty(name);
        if (prop != null)
            EditorGUILayout.PropertyField(prop);
    }

}