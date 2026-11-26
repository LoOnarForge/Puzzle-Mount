using UnityEditor;
using UnityEngine;

[FilePath("ProjectSettings/PuzzleMountPrefabGridSnap.asset", FilePathAttribute.Location.ProjectFolder)]
internal sealed class PrefabPlacementGridSnapSettings : ScriptableSingleton<PrefabPlacementGridSnapSettings>
{
    [SerializeField] private bool snapPlacedPrefabsToIntegerGrid = true;

    public bool SnapPlacedPrefabsToIntegerGrid => snapPlacedPrefabsToIntegerGrid;

    public void SetSnapPlacedPrefabsToIntegerGrid(bool enabled)
    {
        if (snapPlacedPrefabsToIntegerGrid == enabled)
            return;

        snapPlacedPrefabsToIntegerGrid = enabled;
        Save(true);
    }
}