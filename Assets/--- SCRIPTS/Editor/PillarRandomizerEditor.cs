using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PillarRandomizer))]
public class PillarRandomizerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawProperty("isColliderEnabled");
        DrawProperty("isXAxisFlip");
        DrawProperty("isScalable");
        DrawProperty("isSameMaterial");

        EditorGUILayout.Space(15);
        DrawProperty("referenceChild");

        EditorGUILayout.Space(15);
        SerializedProperty countProp = serializedObject.FindProperty("stackPieceCount");
        EditorGUILayout.IntSlider(countProp, 1, PillarRandomizer.MaxStackPieces, new GUIContent("Stack Piece Count"));

        var randomizer = (PillarRandomizer)target;
        int count = countProp.intValue;

        SerializedProperty slots = serializedObject.FindProperty("stackPieceSlots");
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

            EditorGUILayout.PropertyField(category);
            PillarPieceCategory cat = (PillarPieceCategory)category.enumValueIndex;
            int maxVariant = randomizer.GetVariantSliderMax(cat);
            variantIndex.intValue = EditorGUILayout.IntSlider(
                new GUIContent("Variant (0 = random)"),
                variantIndex.intValue,
                0,
                maxVariant);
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

        EditorGUILayout.Space(15);
        EditorGUILayout.LabelField("Stack piece transforms (10 slots)", EditorStyles.boldLabel);
        for (int i = 0; i < PillarRandomizer.MaxStackPieces; i++)
        {
            if (i < slots.arraySize)
                EditorGUILayout.PropertyField(slots.GetArrayElementAtIndex(i), new GUIContent($"Slot {i + 1}"));
        }

        serializedObject.ApplyModifiedProperties();

        if (GUI.changed)
        {
            randomizer.ApplyPillar();
            EditorUtility.SetDirty(target);
        }
    }

    private void DrawProperty(string name)
    {
        SerializedProperty prop = serializedObject.FindProperty(name);
        if (prop != null)
            EditorGUILayout.PropertyField(prop);
    }

}