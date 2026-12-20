using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum PillarPieceCategory
{
    Basic,
    Beveled,
    Inward,
    Outward,
    Disc,
    Zig,
    Zigzag
}

public enum PillarColumnStyle
{
    Pentagon = 5,
    Hexagon = 6,
    Octagon = 8,
}

[System.Serializable]
public class PillarStackPieceSettings
{
    public PillarPieceCategory category = PillarPieceCategory.Basic;
    public int variantIndex;
    public int stretchLevel;
}

[System.Serializable]
public class PillarRandomizerSettingsSnapshot
{
    public bool IsColliderEnabled;
    public bool IsAxisFlipped;
    public bool IsSameMaterial;
    public PillarColumnStyle ColumnStyle;
    public int StackPieceCount;
    public Material[] Materials;

    public List<GameObject> PentagonBasicPillar = new List<GameObject>();
    public List<GameObject> PentagonBasicPillarBeveled = new List<GameObject>();

    public List<GameObject> HexagonBasicPillar = new List<GameObject>();
    public List<GameObject> HexagonBasicPillarBeveled = new List<GameObject>();
    public List<GameObject> HexagonInwardPillar = new List<GameObject>();
    public List<GameObject> HexagonOutwardPillar = new List<GameObject>();
    public List<GameObject> HexagonDiscPillar = new List<GameObject>();
    public List<GameObject> HexagonZigPillar = new List<GameObject>();
    public List<GameObject> HexagonZigzagPillar = new List<GameObject>();

    public List<GameObject> OctagonBasicPillar = new List<GameObject>();
    public List<GameObject> OctagonBasicPillarBeveled = new List<GameObject>();
    public List<GameObject> OctagonInwardPillar = new List<GameObject>();
    public List<GameObject> OctagonOutwardPillar = new List<GameObject>();
    public List<GameObject> OctagonDiscPillar = new List<GameObject>();
    public List<GameObject> OctagonZigPillar = new List<GameObject>();
    public List<GameObject> OctagonZigzagPillar = new List<GameObject>();

    public PillarStackPieceSettings[] StackPieceSettings = new PillarStackPieceSettings[PillarRandomizer.MaxStackPieces];
}

[ExecuteAlways]
public class PillarRandomizer : MonoBehaviour
{
    public const int MaxStackPieces = 10;
    public const int DefaultStackPieceCount = 5;
    public const int MinStretchLevel = -1;
    public const int MaxStretchLevel = 3;

    private static readonly Vector3 PillarPieceDefaultLocalScale = new Vector3(100f, 100f, 100f);

    private const float PieceStackSpacingMeters = 1f;
    private const float HalfScaleMultiplier = 0.5f;
    private const float MeshUprightPitchDegrees = -90f;
    private const float FlipAngleDegrees = 180f;
    private const float FullRotationDegrees = 360f;
    private const float FlipRandomChance = 0.5f;
    private const float MinValidScale = 0.0001f;
    private const float PositionEpsilonSqr = 0.0000001f;
    private const float RotationEpsilonDegrees = 0.01f;
    private const int CategoryHashMultiplier = 397;
    private const int MaxAdjacentDuplicateResolveAttempts = 64;

    private static readonly PillarPieceCategory[] PentagonCategories =
    {
        PillarPieceCategory.Basic,
        PillarPieceCategory.Beveled
    };

    private static readonly PillarPieceCategory[] FullCategories =
    {
        PillarPieceCategory.Basic,
        PillarPieceCategory.Beveled,
        PillarPieceCategory.Inward,
        PillarPieceCategory.Outward,
        PillarPieceCategory.Disc,
        PillarPieceCategory.Zig,
        PillarPieceCategory.Zigzag
    };

    private static readonly Quaternion MeshUprightRotation = Quaternion.Euler(MeshUprightPitchDegrees, 0f, 0f);

    private struct PieceSpawnState
    {
        public Mesh SpawnMesh;
    }

    [FormerlySerializedAs("isMeshEnabled")]
    [SerializeField] private bool isColliderEnabled;
    [FormerlySerializedAs("isXAxisFlip")]
    [SerializeField] private bool isAxisFlipped;
    [SerializeField] private bool isSameMaterial;
    [FormerlySerializedAs("columnYRotationMode")]
    [SerializeField] private PillarColumnStyle columnStyle = PillarColumnStyle.Hexagon;

    [SerializeField] private Transform referenceChild;
    [SerializeField] private int stackPieceCount = 1;
    [SerializeField] private PillarStackPieceSettings[] stackPieceSettings = new PillarStackPieceSettings[MaxStackPieces];

    [SerializeField] private List<GameObject> pentagonBasicPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> pentagonBasicPillarBeveled = new List<GameObject>();

    [FormerlySerializedAs("basicPillar")]
    [SerializeField] private List<GameObject> hexagonBasicPillar = new List<GameObject>();
    [FormerlySerializedAs("basicPillarBeveled")]
    [SerializeField] private List<GameObject> hexagonBasicPillarBeveled = new List<GameObject>();
    [FormerlySerializedAs("inwardPillar")]
    [SerializeField] private List<GameObject> hexagonInwardPillar = new List<GameObject>();
    [FormerlySerializedAs("outwardPillar")]
    [SerializeField] private List<GameObject> hexagonOutwardPillar = new List<GameObject>();
    [FormerlySerializedAs("discPillar")]
    [SerializeField] private List<GameObject> hexagonDiscPillar = new List<GameObject>();
    [FormerlySerializedAs("zigPillar")]
    [SerializeField] private List<GameObject> hexagonZigPillar = new List<GameObject>();
    [FormerlySerializedAs("zigzagPillar")]
    [SerializeField] private List<GameObject> hexagonZigzagPillar = new List<GameObject>();

    [SerializeField] private List<GameObject> octagonBasicPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonBasicPillarBeveled = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonInwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonOutwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonDiscPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonZigPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> octagonZigzagPillar = new List<GameObject>();

    [SerializeField] private Material[] materials;

    private readonly PieceSpawnState[] spawnBaselines = new PieceSpawnState[MaxStackPieces];
    private readonly Transform[] spawnBaselinePiece = new Transform[MaxStackPieces];
    private readonly bool[] spawnBaselineCaptured = new bool[MaxStackPieces];
    private readonly bool[] stackFlipLocked = new bool[MaxStackPieces];
    private readonly bool[] stackFlipValues = new bool[MaxStackPieces];
    private readonly int[] stackFlipRandomizationKey = new int[MaxStackPieces];

    private PillarColumnStyle lastColumnStyle;
    private int columnRotationStep = -1;

    // --- Unity Lifecycle ---

    private void OnEnable()
    {
        ApplyReferenceChildVisibility();

        if (Application.isPlaying)
            ApplyPlayModeColumnLayout();
    }

    private void OnValidate()
    {
        stackPieceCount = Mathf.Clamp(stackPieceCount, 1, MaxStackPieces);
        EnsureSettingsArraySize();

        for (int i = 0; i < MaxStackPieces; i++)
        {
            stackPieceSettings[i].category = ClampCategoryForStyle(columnStyle, stackPieceSettings[i].category);
            stackPieceSettings[i].stretchLevel = Mathf.Clamp(stackPieceSettings[i].stretchLevel, MinStretchLevel, MaxStretchLevel);
        }
    }

    // --- Public API ---

    // Refreshes stack piece visibility, baselines, and reference visibility after hierarchy or reference changes.
    public void RegisterStackSlotAssignments()
    {
        EnsureSettingsArraySize();

        Transform[] pieces = ResolveStackPieces();
        SetStackPieceActiveStates(pieces);
        CaptureLayoutBaselinesIfNeeded(pieces, stackPieceCount);
        ApplyReferenceChildVisibility();
    }

    // Rebuilds the pillar from current settings without re-randomizing existing random meshes or materials.
    public void ApplyPillar()
    {
        ApplyPillarInternal(randomize: false);
    }

    // Re-randomizes meshes (only for pieces set to variant 0), random flips, and materials, then rebuilds the pillar.
    public void RandomizePillar()
    {
        ApplyPillarInternal(randomize: true);
    }

    // Randomly assigns category, variant, flips, and materials for active pieces while preserving core toggles, style, count, and stretch.
    public void FullRandomizePillar()
    {
        EnsureSettingsArraySize();

        PillarPieceCategory[] availableCategories = GetAvailableCategories(columnStyle);

        for (int i = 0; i < stackPieceCount; i++)
        {
            PillarPieceCategory chosenCategory = availableCategories[Random.Range(0, availableCategories.Length)];
            int maxVariant = GetVariantSliderMax(columnStyle, chosenCategory);

            stackPieceSettings[i].category = chosenCategory;
            stackPieceSettings[i].variantIndex = Random.Range(0, maxVariant + 1);
            stackFlipLocked[i] = false;
        }

        ApplyPillarInternal(randomize: true);
    }

    // Returns the prefab pool list for the active column style and given piece category.
    public List<GameObject> GetPoolForCategory(PillarPieceCategory category)
    {
        return GetPoolForCategory(columnStyle, category);
    }

    // Clamps a category to one supported by the specified column style.
    public static PillarPieceCategory ClampCategoryForStyle(PillarColumnStyle style, PillarPieceCategory category)
    {
        if (style == PillarColumnStyle.Pentagon &&
            category != PillarPieceCategory.Basic &&
            category != PillarPieceCategory.Beveled)
        {
            return PillarPieceCategory.Basic;
        }

        return category;
    }

    // Returns the prefab pool list for the specified column style and piece category.
    public List<GameObject> GetPoolForCategory(PillarColumnStyle style, PillarPieceCategory category)
    {
        category = ClampCategoryForStyle(style, category);

        switch (style)
        {
            case PillarColumnStyle.Pentagon:
                return category == PillarPieceCategory.Beveled
                    ? pentagonBasicPillarBeveled
                    : pentagonBasicPillar;

            case PillarColumnStyle.Octagon:
                switch (category)
                {
                    case PillarPieceCategory.Basic: return octagonBasicPillar;
                    case PillarPieceCategory.Beveled: return octagonBasicPillarBeveled;
                    case PillarPieceCategory.Inward: return octagonInwardPillar;
                    case PillarPieceCategory.Outward: return octagonOutwardPillar;
                    case PillarPieceCategory.Disc: return octagonDiscPillar;
                    case PillarPieceCategory.Zig: return octagonZigPillar;
                    default: return octagonZigzagPillar;
                }

            default:
                switch (category)
                {
                    case PillarPieceCategory.Basic: return hexagonBasicPillar;
                    case PillarPieceCategory.Beveled: return hexagonBasicPillarBeveled;
                    case PillarPieceCategory.Inward: return hexagonInwardPillar;
                    case PillarPieceCategory.Outward: return hexagonOutwardPillar;
                    case PillarPieceCategory.Disc: return hexagonDiscPillar;
                    case PillarPieceCategory.Zig: return hexagonZigPillar;
                    default: return hexagonZigzagPillar;
                }
        }
    }

    // Returns the maximum variant slider value for the active column style and given category.
    public int GetVariantSliderMax(PillarPieceCategory category)
    {
        return GetVariantSliderMax(columnStyle, category);
    }

    // Returns the maximum variant slider value for the specified column style and category.
    public int GetVariantSliderMax(PillarColumnStyle style, PillarPieceCategory category)
    {
        List<GameObject> pool = GetPoolForCategory(style, category);
        return pool == null || pool.Count == 0 ? 0 : pool.Count;
    }

    // Exports current inspector settings into a snapshot for Copy Settings.
    public PillarRandomizerSettingsSnapshot ExportSettingsSnapshot()
    {
        EnsureSettingsArraySize();

        var snapshot = new PillarRandomizerSettingsSnapshot
        {
            IsColliderEnabled = isColliderEnabled,
            IsAxisFlipped = isAxisFlipped,
            IsSameMaterial = isSameMaterial,
            ColumnStyle = columnStyle,
            StackPieceCount = stackPieceCount,
            Materials = materials,

            PentagonBasicPillar = new List<GameObject>(pentagonBasicPillar),
            PentagonBasicPillarBeveled = new List<GameObject>(pentagonBasicPillarBeveled),

            HexagonBasicPillar = new List<GameObject>(hexagonBasicPillar),
            HexagonBasicPillarBeveled = new List<GameObject>(hexagonBasicPillarBeveled),
            HexagonInwardPillar = new List<GameObject>(hexagonInwardPillar),
            HexagonOutwardPillar = new List<GameObject>(hexagonOutwardPillar),
            HexagonDiscPillar = new List<GameObject>(hexagonDiscPillar),
            HexagonZigPillar = new List<GameObject>(hexagonZigPillar),
            HexagonZigzagPillar = new List<GameObject>(hexagonZigzagPillar),

            OctagonBasicPillar = new List<GameObject>(octagonBasicPillar),
            OctagonBasicPillarBeveled = new List<GameObject>(octagonBasicPillarBeveled),
            OctagonInwardPillar = new List<GameObject>(octagonInwardPillar),
            OctagonOutwardPillar = new List<GameObject>(octagonOutwardPillar),
            OctagonDiscPillar = new List<GameObject>(octagonDiscPillar),
            OctagonZigPillar = new List<GameObject>(octagonZigPillar),
            OctagonZigzagPillar = new List<GameObject>(octagonZigzagPillar)
        };

        for (int i = 0; i < MaxStackPieces; i++)
        {
            PillarStackPieceSettings piece = stackPieceSettings[i];
            snapshot.StackPieceSettings[i] = new PillarStackPieceSettings
            {
                category = piece.category,
                variantIndex = piece.variantIndex,
                stretchLevel = piece.stretchLevel
            };
        }

        return snapshot;
    }

    // Applies a previously exported settings snapshot for Paste Settings.
    public void ImportSettingsSnapshot(PillarRandomizerSettingsSnapshot snapshot)
    {
        if (snapshot == null)
            return;

        EnsureSettingsArraySize();

        isColliderEnabled = snapshot.IsColliderEnabled;
        isAxisFlipped = snapshot.IsAxisFlipped;
        isSameMaterial = snapshot.IsSameMaterial;
        columnStyle = snapshot.ColumnStyle;
        stackPieceCount = snapshot.StackPieceCount;
        materials = snapshot.Materials;

        pentagonBasicPillar = new List<GameObject>(snapshot.PentagonBasicPillar);
        pentagonBasicPillarBeveled = new List<GameObject>(snapshot.PentagonBasicPillarBeveled);

        hexagonBasicPillar = new List<GameObject>(snapshot.HexagonBasicPillar);
        hexagonBasicPillarBeveled = new List<GameObject>(snapshot.HexagonBasicPillarBeveled);
        hexagonInwardPillar = new List<GameObject>(snapshot.HexagonInwardPillar);
        hexagonOutwardPillar = new List<GameObject>(snapshot.HexagonOutwardPillar);
        hexagonDiscPillar = new List<GameObject>(snapshot.HexagonDiscPillar);
        hexagonZigPillar = new List<GameObject>(snapshot.HexagonZigPillar);
        hexagonZigzagPillar = new List<GameObject>(snapshot.HexagonZigzagPillar);

        octagonBasicPillar = new List<GameObject>(snapshot.OctagonBasicPillar);
        octagonBasicPillarBeveled = new List<GameObject>(snapshot.OctagonBasicPillarBeveled);
        octagonInwardPillar = new List<GameObject>(snapshot.OctagonInwardPillar);
        octagonOutwardPillar = new List<GameObject>(snapshot.OctagonOutwardPillar);
        octagonDiscPillar = new List<GameObject>(snapshot.OctagonDiscPillar);
        octagonZigPillar = new List<GameObject>(snapshot.OctagonZigPillar);
        octagonZigzagPillar = new List<GameObject>(snapshot.OctagonZigzagPillar);

        for (int i = 0; i < MaxStackPieces; i++)
        {
            PillarStackPieceSettings from = snapshot.StackPieceSettings[i];
            if (from == null)
                continue;

            stackPieceSettings[i].category = from.category;
            stackPieceSettings[i].variantIndex = from.variantIndex;
            stackPieceSettings[i].stretchLevel = Mathf.Clamp(from.stretchLevel, MinStretchLevel, MaxStretchLevel);
        }
    }

    // Resets stack count, per-piece settings, and cached layout baselines to defaults.
    public void ResetSettingsToDefault()
    {
        EnsureSettingsArraySize();
        stackPieceCount = DefaultStackPieceCount;

        for (int i = 0; i < MaxStackPieces; i++)
        {
            stackPieceSettings[i].category = PillarPieceCategory.Basic;
            stackPieceSettings[i].variantIndex = 0;
            stackPieceSettings[i].stretchLevel = 0;
        }

        ClearLayoutBaselines();
    }

    // --- Core Rebuild ---

    private void ApplyPillarInternal(bool randomize)
    {
        EnsureSettingsArraySize();

        if (referenceChild == null && transform.childCount > 0)
            referenceChild = transform.GetChild(0);

        Transform[] pieces = ResolveStackPieces();
        SetStackPieceActiveStates(pieces);

        int count = stackPieceCount;
        CaptureLayoutBaselinesIfNeeded(pieces, count);

        var flipStates = new bool[count];
        float columnYawDegrees = GetColumnYawDegrees(PickRandomColumnYRotationOffset());

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            PillarStackPieceSettings settings = stackPieceSettings[i];
            settings.category = ClampCategoryForStyle(columnStyle, settings.category);
            bool randomizeThisPiece = randomize && settings.variantIndex == 0;

            if (randomizeThisPiece)
                stackFlipLocked[i] = false;

            ApplyMeshFromSettings(piece, settings, randomizeThisPiece);
            flipStates[i] = ApplyStackFlip(piece, i, columnYawDegrees, null);
        }

        if (randomize)
            ResolveAdjacentDuplicates(pieces, count, flipStates, columnYawDegrees);

        ApplyStretchStackLayout(pieces, count);
        ApplyStackPositionsFromReference(pieces, count, flipStates);
        ApplyPieceCollidersAndMaterials(pieces, count, randomize);
        ApplyReferenceChildVisibility();
        RecordEditorModifications(pieces);

#if UNITY_EDITOR
        if (!Application.isPlaying)
            UnityEditor.SceneView.RepaintAll();
#endif
    }

    // --- Slots & Visibility ---

    private Transform[] ResolveStackPieces()
    {
        var resolved = new Transform[MaxStackPieces];
        int slot = 0;

        for (int c = 0; c < transform.childCount && slot < MaxStackPieces; c++)
        {
            Transform child = transform.GetChild(c);
            if (child == null || child == referenceChild)
                continue;

            resolved[slot++] = child;
        }

        return resolved;
    }

    private void SetStackPieceActiveStates(Transform[] pieces)
    {
        for (int i = 0; i < pieces.Length; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            bool active = i < stackPieceCount;
            if (piece.gameObject.activeSelf != active)
                piece.gameObject.SetActive(active);
        }
    }

    private void ApplyReferenceChildVisibility()
    {
        if (referenceChild == null)
            return;

        if (Application.isPlaying)
        {
            referenceChild.gameObject.SetActive(false);
            return;
        }

        referenceChild.gameObject.SetActive(true);

        Vector3 refRight = referenceChild.localRotation * Vector3.right;
        float baseYaw = Mathf.Atan2(-refRight.z, refRight.x) * Mathf.Rad2Deg;
        Quaternion uprightRotation = Quaternion.Euler(0f, baseYaw, 0f) * MeshUprightRotation;
        if (Quaternion.Angle(referenceChild.localRotation, uprightRotation) > RotationEpsilonDegrees)
        {
            referenceChild.localRotation = uprightRotation;
            RecordEditorObjectModification(referenceChild);
        }

        foreach (Renderer r in referenceChild.GetComponentsInChildren<Renderer>(true))
            r.enabled = true;

        foreach (Collider c in referenceChild.GetComponentsInChildren<Collider>(true))
            c.enabled = true;
    }

    private PillarPieceCategory[] GetAvailableCategories(PillarColumnStyle style)
    {
        PillarPieceCategory[] candidates = style == PillarColumnStyle.Pentagon
            ? PentagonCategories
            : FullCategories;

        var populated = new List<PillarPieceCategory>(candidates.Length);
        for (int i = 0; i < candidates.Length; i++)
        {
            List<GameObject> pool = GetPoolForCategory(style, candidates[i]);
            if (pool != null && pool.Count > 0)
                populated.Add(candidates[i]);
        }

        return populated.Count > 0 ? populated.ToArray() : candidates;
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

            MeshCollider col = piece.GetComponent<MeshCollider>();
            if (col != null)
                RecordEditorObjectModification(col);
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

    private void EnsureSettingsArraySize()
    {
        stackPieceSettings = ResizeArray(stackPieceSettings, MaxStackPieces);
        for (int i = 0; i < MaxStackPieces; i++)
        {
            if (stackPieceSettings[i] == null)
                stackPieceSettings[i] = new PillarStackPieceSettings();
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

    // --- Baselines, Stretching & Stacking ---

    private void ClearLayoutBaselines()
    {
        for (int i = 0; i < MaxStackPieces; i++)
        {
            spawnBaselines[i] = default;
            spawnBaselinePiece[i] = null;
            spawnBaselineCaptured[i] = false;
            stackFlipLocked[i] = false;
            stackFlipValues[i] = false;
            stackFlipRandomizationKey[i] = 0;
        }

        columnRotationStep = -1;
    }

    private void CaptureLayoutBaselinesIfNeeded(Transform[] pieces, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            if (spawnBaselineCaptured[i] && spawnBaselinePiece[i] != piece)
            {
                spawnBaselineCaptured[i] = false;
                stackFlipLocked[i] = false;
            }

            if (spawnBaselineCaptured[i])
                continue;

            spawnBaselines[i] = new PieceSpawnState
            {
                SpawnMesh = GetPieceMesh(piece)
            };
            spawnBaselinePiece[i] = piece;
            spawnBaselineCaptured[i] = true;
        }
    }

    private static void ResetPieceMeshToBaseline(Transform piece, PieceSpawnState baseline)
    {
        MeshFilter filter = GetPieceMeshFilter(piece);
        if (filter != null && baseline.SpawnMesh != null)
            filter.sharedMesh = baseline.SpawnMesh;
    }

    private void ApplyPlayModeColumnLayout()
    {
        Transform[] pieces = ResolveStackPieces();
        int count = stackPieceCount;
        var flipStates = new bool[count];

        for (int i = 0; i < count; i++)
            flipStates[i] = pieces[i] != null && IsPieceFlipped(pieces[i]);

        ApplyStackPositionsFromReference(pieces, count, flipStates);
    }

    private void ApplyStackPositionsFromReference(Transform[] pieces, int count, bool[] flipStates)
    {
        if (referenceChild == null)
            return;

        Vector3 refPos = referenceChild.localPosition;
        float currentY = refPos.y;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            float pieceHeight = GetPieceHeightMeters(piece);
            bool isFlipped = flipStates != null && i < flipStates.Length && flipStates[i];

            Vector3 pos = refPos;
            pos.y = currentY + (isFlipped ? pieceHeight : 0f);

            if ((piece.localPosition - pos).sqrMagnitude > PositionEpsilonSqr)
                piece.localPosition = pos;

            currentY += pieceHeight;
        }
    }

    private void ApplyStretchStackLayout(Transform[] pieces, int count)
    {
        float referenceScale = GetReferenceHeightScale();

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            Vector3 scale = piece.localScale;
            scale.y = referenceScale;
            scale.z = referenceScale * GetStretchMultiplier(stackPieceSettings[i].stretchLevel);
            piece.localScale = scale;
        }
    }

    private static float GetStretchMultiplier(int stretchLevel)
    {
        int clamped = Mathf.Clamp(stretchLevel, MinStretchLevel, MaxStretchLevel);
        if (clamped < 0)
            return HalfScaleMultiplier;

        return clamped + 1f;
    }

    private static bool IsPieceFlipped(Transform piece)
    {
        return (piece.localRotation * Vector3.forward).y < 0f;
    }

    private float GetReferenceHeightScale()
    {
        if (referenceChild != null && Mathf.Abs(referenceChild.localScale.z) > MinValidScale)
            return Mathf.Abs(referenceChild.localScale.z);

        return PillarPieceDefaultLocalScale.z;
    }

    private float GetPieceHeightMeters(Transform piece)
    {
        float referenceScale = GetReferenceHeightScale();
        float pieceScaleZ = Mathf.Abs(piece.localScale.z);
        if (pieceScaleZ <= MinValidScale)
            return PieceStackSpacingMeters;

        return PieceStackSpacingMeters * (pieceScaleZ / referenceScale);
    }

    // --- Meshes, Rotation, Flip & Duplicate Resolution ---

    private void ApplyMeshFromSettings(Transform piece, PillarStackPieceSettings settings, bool randomize)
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

            Mesh randomMesh = GetMeshFromPrefab(PickVariantPrefab(pool));
            if (randomMesh != null)
                filter.sharedMesh = randomMesh;

            return;
        }

        Mesh chosenMesh = GetMeshFromPrefab(pool[index - 1]);
        if (chosenMesh != null)
            filter.sharedMesh = chosenMesh;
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

    private static GameObject PickVariantPrefab(List<GameObject> pool)
    {
        return pool[Random.Range(0, pool.Count)];
    }

    private static int GetStackPieceRandomizationKey(PillarStackPieceSettings settings)
    {
        return ((int)settings.category * CategoryHashMultiplier) ^ settings.variantIndex;
    }

    private bool ApplyStackFlip(Transform piece, int stackIndex, float columnYawDegrees, bool? oppositeToLowerFlip)
    {
        bool flip;
        if (!isAxisFlipped)
        {
            flip = false;
        }
        else if (oppositeToLowerFlip.HasValue)
        {
            flip = !oppositeToLowerFlip.Value;
            stackFlipValues[stackIndex] = flip;
            stackFlipLocked[stackIndex] = true;
            stackFlipRandomizationKey[stackIndex] = GetStackPieceRandomizationKey(stackPieceSettings[stackIndex]);
        }
        else
        {
            int key = GetStackPieceRandomizationKey(stackPieceSettings[stackIndex]);
            if (stackFlipLocked[stackIndex] && stackFlipRandomizationKey[stackIndex] == key)
            {
                flip = stackFlipValues[stackIndex];
            }
            else
            {
                flip = Random.value < FlipRandomChance;
                stackFlipValues[stackIndex] = flip;
                stackFlipLocked[stackIndex] = true;
                stackFlipRandomizationKey[stackIndex] = key;
            }
        }

        ApplyPieceOrientation(piece, columnYawDegrees, flip);
        return flip;
    }

    private static void ApplyPieceOrientation(Transform piece, float yawDegrees, bool flip)
    {
        float flipRoll = flip ? FlipAngleDegrees : 0f;
        piece.localRotation = Quaternion.Euler(0f, yawDegrees, flipRoll) * MeshUprightRotation;
    }

    private float GetColumnYawDegrees(Quaternion columnOffset)
    {
        float baseYaw = 0f;
        if (referenceChild != null)
        {
            Vector3 refRight = referenceChild.localRotation * Vector3.right;
            baseYaw = Mathf.Atan2(-refRight.z, refRight.x) * Mathf.Rad2Deg;
        }

        return baseYaw + columnOffset.eulerAngles.y;
    }

    private Quaternion PickRandomColumnYRotationOffset()
    {
        int sides = (int)columnStyle;
        if (columnRotationStep < 0 || lastColumnStyle != columnStyle)
        {
            columnRotationStep = Random.Range(0, sides);
            lastColumnStyle = columnStyle;
        }

        return Quaternion.Euler(0f, columnRotationStep * (FullRotationDegrees / sides), 0f);
    }

    private void ResolveAdjacentDuplicates(
        Transform[] pieces,
        int count,
        bool[] flipStates,
        float columnYawDegrees)
    {
        for (int attempt = 0; attempt < MaxAdjacentDuplicateResolveAttempts; attempt++)
        {
            int duplicateIndex = FindAdjacentDuplicateIndex(pieces, count, flipStates);
            if (duplicateIndex < 0)
                return;

            Transform upper = pieces[duplicateIndex];
            PillarStackPieceSettings settings = stackPieceSettings[duplicateIndex];
            PieceSpawnState baseline = spawnBaselines[duplicateIndex];
            Mesh lowerMesh = GetPieceMesh(pieces[duplicateIndex - 1]);
            List<GameObject> pool = GetPoolForCategory(settings.category);
            if (pool == null || pool.Count == 0)
                return;

            ResetPieceMeshToBaseline(upper, baseline);
            ApplyMeshFromSettings(upper, settings, randomize: settings.variantIndex == 0);

            bool flipped = ApplyStackFlip(upper, duplicateIndex, columnYawDegrees, flipStates[duplicateIndex - 1]);
            flipStates[duplicateIndex] = flipped;

            if (GetPieceMesh(upper) == lowerMesh && flipStates[duplicateIndex - 1] == flipStates[duplicateIndex] && isAxisFlipped)
            {
                flipStates[duplicateIndex] = !flipStates[duplicateIndex];
                stackFlipValues[duplicateIndex] = flipStates[duplicateIndex];
                stackFlipLocked[duplicateIndex] = true;
                ApplyPieceOrientation(upper, columnYawDegrees, flipStates[duplicateIndex]);
            }
        }
    }

    private static int FindAdjacentDuplicateIndex(Transform[] pieces, int count, bool[] flipStates)
    {
        for (int i = 1; i < count; i++)
        {
            if (pieces[i - 1] == null || pieces[i] == null)
                continue;

            Mesh lowerMesh = GetPieceMesh(pieces[i - 1]);
            Mesh upperMesh = GetPieceMesh(pieces[i]);
            if (lowerMesh != null && lowerMesh == upperMesh && flipStates[i - 1] == flipStates[i])
                return i;
        }

        return -1;
    }

    // --- Colliders, Materials & Mesh Helpers ---

    private void ApplyPieceCollidersAndMaterials(Transform[] pieces, int count, bool randomizeMaterials)
    {
        Material sharedMaterial = randomizeMaterials && isSameMaterial ? PickRandomMaterial() : null;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || !piece.gameObject.activeSelf)
                continue;

            UpdatePieceCollider(piece);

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

    private void UpdatePieceCollider(Transform piece)
    {
        MeshCollider col = piece.GetComponent<MeshCollider>();
        if (col == null)
            return;

        col.enabled = isColliderEnabled;

        if (isColliderEnabled)
        {
            Mesh mesh = GetPieceMesh(piece);
            if (mesh != null)
                col.sharedMesh = mesh;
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
}
