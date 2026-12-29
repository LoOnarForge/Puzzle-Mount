using System.Collections.Generic;
using UnityEngine;

public enum ArchGatePieceCategory
{
    Basic,
    Beveled
}

public enum ArchGateStyle
{
    Pentagon = 5,
    Hexagon = 6,
    Octagon = 8,
    Dodecagon = 12,
    Circle22 = 22
}

[System.Serializable]
public class ArchGatePieceSettings
{
    public ArchGatePieceCategory category = ArchGatePieceCategory.Basic;
    public int variantIndex;
}

[System.Serializable]
public class ArchGateRandomizerSettingsSnapshot
{
    public bool IsSameMaterial;
    public bool IsBasic;
    public bool IsBeveled;
    public ArchGateStyle ArchStyle;
    public int ArchPieceCount;
    public Material[] Materials;

    public List<GameObject> PentagonBasicArch = new List<GameObject>();
    public List<GameObject> PentagonBeveledArch = new List<GameObject>();

    public List<GameObject> HexagonBasicArch = new List<GameObject>();
    public List<GameObject> HexagonBeveledArch = new List<GameObject>();

    public List<GameObject> OctagonBasicArch = new List<GameObject>();
    public List<GameObject> OctagonBeveledArch = new List<GameObject>();

    public List<GameObject> DodecagonBasicArch = new List<GameObject>();
    public List<GameObject> DodecagonBeveledArch = new List<GameObject>();

    public List<GameObject> Circle22BasicArch = new List<GameObject>();
    public List<GameObject> Circle22BeveledArch = new List<GameObject>();

    public ArchGatePieceSettings[] PieceSettings = new ArchGatePieceSettings[ArchGateRandomizer.MaxArchPieces];
}

[ExecuteAlways]
public class ArchGateRandomizer : MonoBehaviour
{
    public const int MaxArchPieces = 22;
    public const int MinArchPieces = 3;
    public const int DefaultPentagonPieceCount = 3;
    private const int PentagonMinPieces = 3;
    private const int PentagonMaxPieces = 4;
    private const float HalfStepOffset = 0.5f;

    private static readonly Vector3 PieceDefaultLocalScale = new Vector3(100f, 100f, 100f);

    private const float MeshUprightPitchDegrees = -90f;
    private const float FullRotationDegrees = 360f;
    private const float MinValidScale = 0.0001f;
    private const float PositionEpsilonSqr = 0.0000001f;
    private const float RotationEpsilonDegrees = 0.01f;
    private const int MaxAdjacentDuplicateResolveAttempts = 32;

    private static readonly ArchGatePieceCategory[] PentagonCategories =
    {
        ArchGatePieceCategory.Basic,
        ArchGatePieceCategory.Beveled
    };

    private static readonly Quaternion MeshUprightRotation = Quaternion.Euler(MeshUprightPitchDegrees, 0f, 0f);

    [SerializeField] private bool isSameMaterial;
    [SerializeField] private bool isBasic;
    [SerializeField] private bool isBeveled;
    [SerializeField] private ArchGateStyle archStyle = ArchGateStyle.Pentagon;

    [SerializeField] private Transform referenceChild;
    [SerializeField] private int archPieceCount = DefaultPentagonPieceCount;
    [SerializeField] private ArchGatePieceSettings[] pieceSettings = new ArchGatePieceSettings[MaxArchPieces];

    [SerializeField] private List<GameObject> pentagonBasicArch = new List<GameObject>();
    [SerializeField] private List<GameObject> pentagonBeveledArch = new List<GameObject>();

    [SerializeField] private List<GameObject> hexagonBasicArch = new List<GameObject>();
    [SerializeField] private List<GameObject> hexagonBeveledArch = new List<GameObject>();

    [SerializeField] private List<GameObject> octagonBasicArch = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonBeveledArch = new List<GameObject>();

    [SerializeField] private List<GameObject> dodecagonBasicArch = new List<GameObject>();
    [SerializeField] private List<GameObject> dodecagonBeveledArch = new List<GameObject>();

    [SerializeField] private List<GameObject> circle22BasicArch = new List<GameObject>();
    [SerializeField] private List<GameObject> circle22BeveledArch = new List<GameObject>();

    [SerializeField] private Material[] materials;

    // --- Unity Lifecycle ---

    private void OnEnable()
    {
        ApplyReferenceChildVisibility();
    }

    private void OnValidate()
    {
        archPieceCount = ClampPieceCount(archStyle, archPieceCount);
        EnsureSettingsArraySize();

        for (int i = 0; i < MaxArchPieces; i++)
            pieceSettings[i].category = ClampCategoryForStyle(archStyle, pieceSettings[i].category);
    }

    // --- Public API ---

    // Returns the minimum number of ring pieces supported by the specified arch style.
    public static int GetMinPiecesForStyle(ArchGateStyle style)
    {
        if (style == ArchGateStyle.Pentagon)
            return PentagonMinPieces;

        return MinArchPieces;
    }

    // Returns the maximum number of ring pieces supported by the specified arch style.
    public static int GetMaxPiecesForStyle(ArchGateStyle style)
    {
        if (style == ArchGateStyle.Pentagon)
            return PentagonMaxPieces;

        return Mathf.Clamp((int)style - 1, MinArchPieces, MaxArchPieces);
    }

    private static int ClampPieceCount(ArchGateStyle style, int count)
    {
        return Mathf.Clamp(count, GetMinPiecesForStyle(style), GetMaxPiecesForStyle(style));
    }

    // Clamps a piece category to one supported by the specified arch style.
    public static ArchGatePieceCategory ClampCategoryForStyle(ArchGateStyle style, ArchGatePieceCategory category)
    {
        return category;
    }

    // Refreshes piece active states and reference child visibility after hierarchy or reference changes.
    public void RegisterSlotAssignments()
    {
        EnsureSettingsArraySize();

        Transform[] pieces = ResolveArchPieces();
        SetPieceActiveStates(pieces);
        ApplyReferenceChildVisibility();
    }

    // Rebuilds the arch from current settings without re-randomizing existing random meshes or materials.
    public void ApplyArch()
    {
        ApplyArchInternal(randomize: false);
    }

    // Re-randomizes meshes (for pieces set to variant 0) and materials, then rebuilds the arch.
    public void RandomizeArch()
    {
        ApplyArchInternal(randomize: true);
    }

    // Randomly assigns category, variant, and materials for active pieces while preserving toggles, style, and count.
    public void FullRandomizeArch()
    {
        EnsureSettingsArraySize();

        ArchGatePieceCategory[] availableCategories = GetAvailableCategories(archStyle);
        int count = ClampPieceCount(archStyle, archPieceCount);

        for (int i = 0; i < count; i++)
        {
            ArchGatePieceCategory chosenCategory = availableCategories[Random.Range(0, availableCategories.Length)];
            int maxVariant = GetVariantSliderMax(archStyle, chosenCategory);

            pieceSettings[i].category = chosenCategory;
            pieceSettings[i].variantIndex = Random.Range(0, maxVariant + 1);
        }

        ApplyArchInternal(randomize: true);
    }

    // Returns the effective category for a slot based on isBasic/isBeveled locks and available pools.
    public ArchGatePieceCategory ResolveEffectiveCategory(ArchGateStyle style, ArchGatePieceCategory slotCategory)
    {
        ArchGatePieceCategory chosen;
        if (isBasic && !isBeveled)
            chosen = ArchGatePieceCategory.Basic;
        else if (!isBasic && isBeveled)
            chosen = ArchGatePieceCategory.Beveled;
        else
            chosen = ClampCategoryForStyle(style, slotCategory);

        if (chosen == ArchGatePieceCategory.Beveled && !HasPoolForCategory(style, ArchGatePieceCategory.Beveled))
            return ArchGatePieceCategory.Basic;

        return chosen;
    }

    // Returns true if the specified style has at least one prefab in the given category pool.
    public bool HasPoolForCategory(ArchGateStyle style, ArchGatePieceCategory category)
    {
        List<GameObject> pool = GetRawPoolForCategory(style, category);
        return pool != null && pool.Count > 0;
    }

    // Returns the prefab pool list for the active arch style and given piece category.
    public List<GameObject> GetPoolForCategory(ArchGatePieceCategory category)
    {
        return GetPoolForCategory(archStyle, category);
    }

    // Returns the prefab pool list for the specified arch style and piece category, defaulting to Basic if Beveled is empty.
    public List<GameObject> GetPoolForCategory(ArchGateStyle style, ArchGatePieceCategory category)
    {
        ArchGatePieceCategory effective = ResolveEffectiveCategory(style, category);
        return GetRawPoolForCategory(style, effective);
    }

    private List<GameObject> GetRawPoolForCategory(ArchGateStyle style, ArchGatePieceCategory category)
    {
        category = ClampCategoryForStyle(style, category);

        switch (style)
        {
            case ArchGateStyle.Pentagon:
                return category == ArchGatePieceCategory.Beveled
                    ? pentagonBeveledArch
                    : pentagonBasicArch;

            case ArchGateStyle.Hexagon:
                return category == ArchGatePieceCategory.Beveled
                    ? hexagonBeveledArch
                    : hexagonBasicArch;

            case ArchGateStyle.Octagon:
                return category == ArchGatePieceCategory.Beveled
                    ? octagonBeveledArch
                    : octagonBasicArch;

            case ArchGateStyle.Dodecagon:
                return category == ArchGatePieceCategory.Beveled
                    ? dodecagonBeveledArch
                    : dodecagonBasicArch;

            case ArchGateStyle.Circle22:
                return category == ArchGatePieceCategory.Beveled
                    ? circle22BeveledArch
                    : circle22BasicArch;

            default:
                return null;
        }
    }

    // Returns the maximum variant slider value for the active arch style and given category.
    public int GetVariantSliderMax(ArchGatePieceCategory category)
    {
        return GetVariantSliderMax(archStyle, category);
    }

    // Returns the maximum variant slider value for the specified arch style and category.
    public int GetVariantSliderMax(ArchGateStyle style, ArchGatePieceCategory category)
    {
        List<GameObject> pool = GetPoolForCategory(style, category);
        return pool == null || pool.Count == 0 ? 0 : pool.Count;
    }

    // Exports current inspector settings into a snapshot for Copy Settings.
    public ArchGateRandomizerSettingsSnapshot ExportSettingsSnapshot()
    {
        EnsureSettingsArraySize();

        var snapshot = new ArchGateRandomizerSettingsSnapshot
        {
            IsSameMaterial = isSameMaterial,
            IsBasic = isBasic,
            IsBeveled = isBeveled,
            ArchStyle = archStyle,
            ArchPieceCount = archPieceCount,
            Materials = materials,

            PentagonBasicArch = new List<GameObject>(pentagonBasicArch),
            PentagonBeveledArch = new List<GameObject>(pentagonBeveledArch),

            HexagonBasicArch = new List<GameObject>(hexagonBasicArch),
            HexagonBeveledArch = new List<GameObject>(hexagonBeveledArch),

            OctagonBasicArch = new List<GameObject>(octagonBasicArch),
            OctagonBeveledArch = new List<GameObject>(octagonBeveledArch),

            DodecagonBasicArch = new List<GameObject>(dodecagonBasicArch),
            DodecagonBeveledArch = new List<GameObject>(dodecagonBeveledArch),

            Circle22BasicArch = new List<GameObject>(circle22BasicArch),
            Circle22BeveledArch = new List<GameObject>(circle22BeveledArch)
        };

        for (int i = 0; i < MaxArchPieces; i++)
        {
            ArchGatePieceSettings piece = pieceSettings[i];
            snapshot.PieceSettings[i] = new ArchGatePieceSettings
            {
                category = piece.category,
                variantIndex = piece.variantIndex
            };
        }

        return snapshot;
    }

    // Applies a previously exported settings snapshot for Paste Settings.
    public void ImportSettingsSnapshot(ArchGateRandomizerSettingsSnapshot snapshot)
    {
        if (snapshot == null)
            return;

        EnsureSettingsArraySize();

        isSameMaterial = snapshot.IsSameMaterial;
        isBasic = snapshot.IsBasic;
        isBeveled = snapshot.IsBeveled;
        archStyle = snapshot.ArchStyle;
        archPieceCount = ClampPieceCount(archStyle, snapshot.ArchPieceCount);
        materials = snapshot.Materials;

        pentagonBasicArch = new List<GameObject>(snapshot.PentagonBasicArch);
        pentagonBeveledArch = new List<GameObject>(snapshot.PentagonBeveledArch);

        hexagonBasicArch = new List<GameObject>(snapshot.HexagonBasicArch);
        hexagonBeveledArch = new List<GameObject>(snapshot.HexagonBeveledArch);

        octagonBasicArch = new List<GameObject>(snapshot.OctagonBasicArch);
        octagonBeveledArch = new List<GameObject>(snapshot.OctagonBeveledArch);

        dodecagonBasicArch = new List<GameObject>(snapshot.DodecagonBasicArch);
        dodecagonBeveledArch = new List<GameObject>(snapshot.DodecagonBeveledArch);

        circle22BasicArch = new List<GameObject>(snapshot.Circle22BasicArch);
        circle22BeveledArch = new List<GameObject>(snapshot.Circle22BeveledArch);

        for (int i = 0; i < MaxArchPieces; i++)
        {
            ArchGatePieceSettings from = snapshot.PieceSettings[i];
            if (from == null)
                continue;

            pieceSettings[i].category = ClampCategoryForStyle(archStyle, from.category);
            pieceSettings[i].variantIndex = from.variantIndex;
        }
    }

    // Resets piece count and per-piece settings to defaults.
    public void ResetSettingsToDefault()
    {
        EnsureSettingsArraySize();
        archPieceCount = ClampPieceCount(archStyle, DefaultPentagonPieceCount);

        for (int i = 0; i < MaxArchPieces; i++)
        {
            pieceSettings[i].category = ArchGatePieceCategory.Basic;
            pieceSettings[i].variantIndex = 0;
        }
    }

    // --- Core Rebuild ---

    private void ApplyArchInternal(bool randomize)
    {
        EnsureSettingsArraySize();

        if (referenceChild == null && transform.childCount > 0)
            referenceChild = transform.GetChild(0);

        archPieceCount = ClampPieceCount(archStyle, archPieceCount);

        Transform[] pieces = ResolveArchPieces();
        SetPieceActiveStates(pieces);

        int count = archPieceCount;
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            ArchGatePieceSettings settings = pieceSettings[i];
            settings.category = ClampCategoryForStyle(archStyle, settings.category);
            bool randomizeThisPiece = randomize && settings.variantIndex == 0;

            ApplyMeshFromSettings(piece, settings, randomizeThisPiece);
        }

        if (randomize)
            ResolveAdjacentDuplicates(pieces, count);

        ApplyArchTransforms(pieces, count);
        ApplyPieceMaterials(pieces, count, randomize);
        ApplyReferenceChildVisibility();
        RecordEditorModifications(pieces);

#if UNITY_EDITOR
        if (!Application.isPlaying)
            UnityEditor.SceneView.RepaintAll();
#endif
    }

    // --- Slots & Visibility ---

    private Transform[] ResolveArchPieces()
    {
        var resolved = new Transform[MaxArchPieces];
        int slot = 0;

        for (int c = 0; c < transform.childCount && slot < MaxArchPieces; c++)
        {
            Transform child = transform.GetChild(c);
            if (child == null || child == referenceChild)
                continue;

            resolved[slot++] = child;
        }

        return resolved;
    }

    private void SetPieceActiveStates(Transform[] pieces)
    {
        for (int i = 0; i < pieces.Length; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            bool active = i < archPieceCount;
            if (piece.gameObject.activeSelf != active)
                piece.gameObject.SetActive(active);
        }
    }

    private void ApplyReferenceChildVisibility()
    {
        if (referenceChild == null)
            return;

        if (Application.isPlaying)
            referenceChild.gameObject.SetActive(false);
    }

    private ArchGatePieceCategory[] GetAvailableCategories(ArchGateStyle style)
    {
        if (isBasic && !isBeveled)
            return new[] { ArchGatePieceCategory.Basic };

        if (!isBasic && isBeveled)
        {
            return HasPoolForCategory(style, ArchGatePieceCategory.Beveled)
                ? new[] { ArchGatePieceCategory.Beveled }
                : new[] { ArchGatePieceCategory.Basic };
        }

        ArchGatePieceCategory[] candidates = PentagonCategories;
        var populated = new List<ArchGatePieceCategory>(candidates.Length);

        for (int i = 0; i < candidates.Length; i++)
        {
            List<GameObject> pool = GetRawPoolForCategory(style, candidates[i]);
            if (pool != null && pool.Count > 0)
                populated.Add(candidates[i]);
        }

        return populated.Count > 0 ? populated.ToArray() : candidates;
    }

    private void EnsureSettingsArraySize()
    {
        pieceSettings = ResizeArray(pieceSettings, MaxArchPieces);
        for (int i = 0; i < MaxArchPieces; i++)
        {
            if (pieceSettings[i] == null)
                pieceSettings[i] = new ArchGatePieceSettings();
        }
    }

    private static T[] ResizeArray<T>(T[] source, int targetLength)
    {
        if (source != null && source.Length == targetLength)
            return source;

        var resized = new T[targetLength];
        if (source != null)
        {
            int copyCount = Mathf.Min(source.Length, targetLength);
            for (int i = 0; i < copyCount; i++)
                resized[i] = source[i];
        }

        return resized;
    }

    // --- Arch Layout & Transforms ---

    private void ApplyArchTransforms(Transform[] pieces, int count)
    {
        Vector3 centerPos = referenceChild != null ? referenceChild.localPosition : Vector3.zero;
        Vector3 targetScale = GetReferenceScale();
        float stepDegrees = FullRotationDegrees / (int)archStyle;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            if ((piece.localPosition - centerPos).sqrMagnitude > PositionEpsilonSqr)
                piece.localPosition = centerPos;

            if ((piece.localScale - targetScale).sqrMagnitude > PositionEpsilonSqr)
                piece.localScale = targetScale;

            float slotAngle = GetSlotAngleDegrees(i, count, stepDegrees);
            Quaternion targetRot = Quaternion.Euler(0f, 0f, slotAngle) * MeshUprightRotation;
            if (Quaternion.Angle(piece.localRotation, targetRot) > RotationEpsilonDegrees)
                piece.localRotation = targetRot;
        }
    }

    private static float GetSlotAngleDegrees(int slotIndex, int pieceCount, float stepDegrees)
    {
        if (pieceCount % 2 == 0)
        {
            float ringOffset = (slotIndex / 2) + HalfStepOffset;
            float evenSign = slotIndex % 2 == 0 ? -1f : 1f;
            return evenSign * ringOffset * stepDegrees;
        }

        if (slotIndex == 0)
            return 0f;

        int ringStep = (slotIndex + 1) / 2;
        float oddSign = slotIndex % 2 == 1 ? -1f : 1f;
        return oddSign * ringStep * stepDegrees;
    }

    private Vector3 GetReferenceScale()
    {
        if (referenceChild == null)
            return PieceDefaultLocalScale;

        Vector3 s = referenceChild.localScale;
        if (Mathf.Abs(s.x) <= MinValidScale || Mathf.Abs(s.y) <= MinValidScale || Mathf.Abs(s.z) <= MinValidScale)
            return PieceDefaultLocalScale;

        return s;
    }

    // --- Meshes, Duplicates & Materials ---

    private void ApplyMeshFromSettings(Transform piece, ArchGatePieceSettings settings, bool randomize)
    {
        List<GameObject> pool = GetPoolForCategory(settings.category);
        if (pool == null || pool.Count == 0)
            return;

        MeshFilter filter = GetPieceMeshFilter(piece);
        if (filter == null)
            return;

        int index = Mathf.Clamp(settings.variantIndex, 0, pool.Count);
        if (index == 0)
        {
            if (!randomize && PoolContainsMesh(pool, filter.sharedMesh))
                return;

            Mesh randomMesh = GetMeshFromPrefab(pool[Random.Range(0, pool.Count)]);
            if (randomMesh != null)
                filter.sharedMesh = randomMesh;

            return;
        }

        Mesh chosenMesh = GetMeshFromPrefab(pool[index - 1]);
        if (chosenMesh != null)
            filter.sharedMesh = chosenMesh;
    }

    private void ResolveAdjacentDuplicates(Transform[] pieces, int count)
    {
        for (int attempt = 0; attempt < MaxAdjacentDuplicateResolveAttempts; attempt++)
        {
            int duplicateIndex = FindAdjacentDuplicateIndex(pieces, count);
            if (duplicateIndex < 0)
                return;

            ArchGatePieceSettings settings = pieceSettings[duplicateIndex];
            if (settings.variantIndex != 0)
                return;

            List<GameObject> pool = GetPoolForCategory(settings.category);
            if (pool == null || pool.Count <= 1)
                return;

            ApplyMeshFromSettings(pieces[duplicateIndex], settings, randomize: true);
        }
    }

    private static int FindAdjacentDuplicateIndex(Transform[] pieces, int count)
    {
        for (int i = 1; i < count; i++)
        {
            if (pieces[i - 1] == null || pieces[i] == null)
                continue;

            Mesh prevMesh = GetPieceMesh(pieces[i - 1]);
            Mesh currMesh = GetPieceMesh(pieces[i]);
            if (prevMesh != null && prevMesh == currMesh)
                return i;
        }

        return -1;
    }

    private void ApplyPieceMaterials(Transform[] pieces, int count, bool randomizeMaterials)
    {
        Material sharedMaterial = randomizeMaterials && isSameMaterial ? PickRandomMaterial() : null;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || !piece.gameObject.activeSelf)
                continue;

            MeshRenderer renderer = GetPieceMeshRenderer(piece);
            if (renderer == null)
                continue;

            renderer.enabled = true;

            if (!randomizeMaterials)
                continue;

            Material chosen = isSameMaterial ? sharedMaterial : PickRandomMaterial();
            if (chosen != null)
                renderer.sharedMaterial = chosen;
        }
    }

    private Material PickRandomMaterial()
    {
        if (materials == null || materials.Length == 0)
            return null;

        int valid = 0;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != null)
                valid++;
        }

        if (valid == 0)
            return null;

        int pick = Random.Range(0, valid);
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] == null)
                continue;

            if (pick-- == 0)
                return materials[i];
        }

        return null;
    }

    private static bool PoolContainsMesh(List<GameObject> pool, Mesh mesh)
    {
        if (mesh == null || pool == null)
            return false;

        for (int i = 0; i < pool.Count; i++)
        {
            if (GetMeshFromPrefab(pool[i]) == mesh)
                return true;
        }

        return false;
    }

    private static MeshFilter GetPieceMeshFilter(Transform piece)
    {
        if (piece == null)
            return null;

        MeshFilter filter = piece.GetComponent<MeshFilter>();
        return filter != null ? filter : piece.GetComponentInChildren<MeshFilter>();
    }

    private static MeshRenderer GetPieceMeshRenderer(Transform piece)
    {
        if (piece == null)
            return null;

        MeshRenderer renderer = piece.GetComponent<MeshRenderer>();
        return renderer != null ? renderer : piece.GetComponentInChildren<MeshRenderer>();
    }

    private static Mesh GetPieceMesh(Transform piece)
    {
        MeshFilter filter = GetPieceMeshFilter(piece);
        return filter != null ? filter.sharedMesh : null;
    }

    private static Mesh GetMeshFromPrefab(GameObject prefab)
    {
        if (prefab == null)
            return null;

        MeshFilter filter = prefab.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
            return filter.sharedMesh;

        filter = prefab.GetComponentInChildren<MeshFilter>();
        return filter != null ? filter.sharedMesh : null;
    }

    private void RecordEditorModifications(Transform[] pieces)
    {
#if UNITY_EDITOR
        if (Application.isPlaying)
            return;

        RecordEditorObjectModification(this);

        if (pieces == null)
            return;

        for (int i = 0; i < pieces.Length; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            RecordEditorObjectModification(piece.gameObject);
            RecordEditorObjectModification(piece);

            MeshFilter filter = GetPieceMeshFilter(piece);
            if (filter != null)
                RecordEditorObjectModification(filter);

            MeshRenderer renderer = GetPieceMeshRenderer(piece);
            if (renderer != null)
                RecordEditorObjectModification(renderer);
        }
#endif
    }

    private static void RecordEditorObjectModification(Object obj)
    {
#if UNITY_EDITOR
        if (Application.isPlaying || obj == null)
            return;

        UnityEditor.EditorUtility.SetDirty(obj);
        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
#endif
    }
}
