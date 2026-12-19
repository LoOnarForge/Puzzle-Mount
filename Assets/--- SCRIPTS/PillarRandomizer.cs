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

public enum PillarColumnYRotationMode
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
    public bool isStretched;
}

[System.Serializable]
public class PillarRandomizerSettingsSnapshot
{
    public bool IsColliderEnabled;
    public bool IsXAxisFlip;
    public bool IsSameMaterial;
    public PillarColumnYRotationMode ColumnYRotationMode;
    public int StackPieceCount;
    public Material[] Materials;
    public List<GameObject> BasicPillar = new List<GameObject>();
    public List<GameObject> BasicPillarBeveled = new List<GameObject>();
    public List<GameObject> InwardPillar = new List<GameObject>();
    public List<GameObject> OutwardPillar = new List<GameObject>();
    public List<GameObject> DiscPillar = new List<GameObject>();
    public List<GameObject> ZigPillar = new List<GameObject>();
    public List<GameObject> ZigzagPillar = new List<GameObject>();
    public PillarStackPieceSettings[] StackPieceSettings = new PillarStackPieceSettings[PillarRandomizer.MaxStackPieces];
}

[ExecuteAlways]
public class PillarRandomizer : MonoBehaviour
{
    public const int MaxStackPieces = 10;
    public const int DefaultStackPieceCount = 5;

    private static readonly Vector3 PillarPieceDefaultLocalScale = new Vector3(100f, 100f, 100f);

    private const float PieceStackSpacingMeters = 1f;
    private const float StretchedHeightMultiplier = 2f;
    private const float FlipAngleDegrees = 180f;
    private const float MinValidScaleY = 0.0001f;
    private const float PositionEpsilonSqr = 0.0000001f;
    private const int MaxAdjacentDuplicateResolveAttempts = 64;

    private struct PieceSpawnState
    {
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
        public Mesh SpawnMesh;
    }

    [FormerlySerializedAs("isMeshEnabled")]
    [SerializeField] private bool isColliderEnabled;
    [SerializeField] private bool isXAxisFlip;
    [SerializeField] private bool isSameMaterial;
    [SerializeField] private PillarColumnYRotationMode columnYRotationMode = PillarColumnYRotationMode.Hexagon;

    [Space(30)]
    [SerializeField] private Transform referenceChild;

    [Space(30)]
    [SerializeField] private int stackPieceCount = 1;

    [SerializeField] private Transform[] stackPieceSlots = new Transform[MaxStackPieces];

    [SerializeField] private PillarStackPieceSettings[] stackPieceSettings = new PillarStackPieceSettings[MaxStackPieces];
    [SerializeField, HideInInspector] private bool[] appliedStretchStates = new bool[MaxStackPieces];

    [Space(30)]
    [SerializeField] private Material[] materials;

    [SerializeField] private List<GameObject> basicPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> basicPillarBeveled = new List<GameObject>();
    [SerializeField] private List<GameObject> inwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> outwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> discPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigzagPillar = new List<GameObject>();

    private readonly Dictionary<Mesh, List<GameObject>> meshToVariantPool = new Dictionary<Mesh, List<GameObject>>();
    private readonly PieceSpawnState[] spawnBaselines = new PieceSpawnState[MaxStackPieces];
    private readonly Transform[] spawnBaselinePiece = new Transform[MaxStackPieces];
    private readonly bool[] spawnBaselineCaptured = new bool[MaxStackPieces];
    private readonly bool[] stackFlipLocked = new bool[MaxStackPieces];
    private readonly bool[] stackFlipValues = new bool[MaxStackPieces];
    private readonly int[] stackFlipRandomizationKey = new int[MaxStackPieces];

    private PillarColumnYRotationMode lastColumnRotationMode;
    private int columnRotationStep = -1;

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
    }

    public void RegisterStackSlotAssignments()
    {
        EnsureSettingsArraySize();

        Transform[] pieces = ResolveStackPiecesForSlots();
        SetStackPieceActiveStates(pieces);
        CaptureLayoutBaselinesIfNeeded(pieces, stackPieceCount);
        ApplyReferenceChildVisibility();
    }

    public void ApplyPillar()
    {
        EnsureSettingsArraySize();
        EnsureMeshLookup();

        if (referenceChild == null && transform.childCount > 0)
            referenceChild = transform.GetChild(0);

        ApplyReferenceChildVisibility();

        Transform[] pieces = ResolveStackPiecesForSlots();
        SetStackPieceActiveStates(pieces);

        int count = stackPieceCount;

        CaptureLayoutBaselinesIfNeeded(pieces, count);

        var flipStates = new bool[count];
        Quaternion columnYRotationOffset = PickRandomColumnYRotationOffset();

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
            {
                flipStates[i] = false;
                continue;
            }

            PillarStackPieceSettings settings = stackPieceSettings[i];
            if (!spawnBaselineCaptured[i])
            {
                ApplyMeshFromSettings(piece, settings);
                flipStates[i] = false;
                continue;
            }

            ResetPieceToBaseline(piece, spawnBaselines[i]);
            ApplyMeshFromSettings(piece, settings);
            ApplyColumnYRotationOffset(piece, spawnBaselines[i], columnYRotationOffset);
            flipStates[i] = ApplyStackFlip(piece, i, null);
        }

        ResolveAdjacentDuplicates(pieces, count, flipStates, columnYRotationOffset);

        ApplyStretchStackLayout(pieces, count);
        ApplyStackPositionsFromReference(pieces, count, flipStates);

        Material sharedMaterial = isSameMaterial ? PickRandomMaterial() : null;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || !piece.gameObject.activeSelf)
                continue;

            if (!isColliderEnabled)
                StripMeshCollider(piece);
            else
                SyncMeshCollider(piece);

            MeshRenderer renderer = GetPieceMeshRenderer(piece);
            if (renderer == null)
                continue;

            renderer.enabled = true;

            if (isSameMaterial)
            {
                if (sharedMaterial != null)
                    renderer.sharedMaterial = sharedMaterial;
            }
            else
            {
                Material chosen = PickRandomMaterial();
                if (chosen != null)
                    renderer.sharedMaterial = chosen;
            }
        }

        ApplyReferenceChildVisibility();

#if UNITY_EDITOR
        if (!Application.isPlaying)
            UnityEditor.SceneView.RepaintAll();
#endif
    }

    private Transform[] ResolveStackPiecesForSlots()
    {
        var resolved = new Transform[MaxStackPieces];
        var seen = new HashSet<Transform>();

        for (int i = 0; i < MaxStackPieces; i++)
        {
            Transform assigned = stackPieceSlots[i];
            if (assigned != null && assigned != referenceChild && seen.Add(assigned))
                resolved[i] = assigned;
        }

        return resolved;
    }

    private void SetStackPieceActiveStates(Transform[] pieces)
    {
        int visibleCount = stackPieceCount;
        var shouldBeActive = new HashSet<Transform>();

        for (int i = 0; i < visibleCount && i < MaxStackPieces; i++)
        {
            Transform piece = pieces[i];
            if (piece != null && piece != referenceChild)
                shouldBeActive.Add(piece);
        }

        for (int c = 0; c < transform.childCount; c++)
        {
            Transform child = transform.GetChild(c);
            if (child == null || child == referenceChild)
                continue;

            bool active = shouldBeActive.Contains(child);
            if (child.gameObject.activeSelf != active)
                child.gameObject.SetActive(active);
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

        foreach (Renderer r in referenceChild.GetComponentsInChildren<Renderer>(true))
            r.enabled = true;

        foreach (Collider c in referenceChild.GetComponentsInChildren<Collider>(true))
            c.enabled = true;
    }

    public List<GameObject> GetPoolForCategory(PillarPieceCategory category)
    {
        switch (category)
        {
            case PillarPieceCategory.Basic: return basicPillar;
            case PillarPieceCategory.Beveled: return basicPillarBeveled;
            case PillarPieceCategory.Inward: return inwardPillar;
            case PillarPieceCategory.Outward: return outwardPillar;
            case PillarPieceCategory.Disc: return discPillar;
            case PillarPieceCategory.Zig: return zigPillar;
            default: return zigzagPillar;
        }
    }

    public int GetVariantSliderMax(PillarPieceCategory category)
    {
        List<GameObject> pool = GetPoolForCategory(category);
        return pool == null || pool.Count == 0 ? 0 : pool.Count;
    }

    public PillarRandomizerSettingsSnapshot ExportSettingsSnapshot()
    {
        EnsureSettingsArraySize();

        var snapshot = new PillarRandomizerSettingsSnapshot
        {
            IsColliderEnabled = isColliderEnabled,
            IsXAxisFlip = isXAxisFlip,
            IsSameMaterial = isSameMaterial,
            ColumnYRotationMode = columnYRotationMode,
            StackPieceCount = stackPieceCount,
            Materials = materials,
            BasicPillar = new List<GameObject>(basicPillar),
            BasicPillarBeveled = new List<GameObject>(basicPillarBeveled),
            InwardPillar = new List<GameObject>(inwardPillar),
            OutwardPillar = new List<GameObject>(outwardPillar),
            DiscPillar = new List<GameObject>(discPillar),
            ZigPillar = new List<GameObject>(zigPillar),
            ZigzagPillar = new List<GameObject>(zigzagPillar)
        };

        for (int i = 0; i < MaxStackPieces; i++)
        {
            PillarStackPieceSettings piece = stackPieceSettings[i];
            snapshot.StackPieceSettings[i] = new PillarStackPieceSettings
            {
                category = piece.category,
                variantIndex = piece.variantIndex,
                isStretched = piece.isStretched
            };
        }

        return snapshot;
    }

    public void ImportSettingsSnapshot(PillarRandomizerSettingsSnapshot snapshot)
    {
        if (snapshot == null)
            return;

        EnsureSettingsArraySize();

        isColliderEnabled = snapshot.IsColliderEnabled;
        isXAxisFlip = snapshot.IsXAxisFlip;
        isSameMaterial = snapshot.IsSameMaterial;
        columnYRotationMode = snapshot.ColumnYRotationMode;
        stackPieceCount = snapshot.StackPieceCount;

        materials = snapshot.Materials;
        basicPillar = new List<GameObject>(snapshot.BasicPillar);
        basicPillarBeveled = new List<GameObject>(snapshot.BasicPillarBeveled);
        inwardPillar = new List<GameObject>(snapshot.InwardPillar);
        outwardPillar = new List<GameObject>(snapshot.OutwardPillar);
        discPillar = new List<GameObject>(snapshot.DiscPillar);
        zigPillar = new List<GameObject>(snapshot.ZigPillar);
        zigzagPillar = new List<GameObject>(snapshot.ZigzagPillar);

        for (int i = 0; i < MaxStackPieces; i++)
        {
            PillarStackPieceSettings from = snapshot.StackPieceSettings[i];
            if (from == null)
                continue;

            stackPieceSettings[i].category = from.category;
            stackPieceSettings[i].variantIndex = from.variantIndex;
            stackPieceSettings[i].isStretched = from.isStretched;
        }
    }

    public void CopySettingsFrom(PillarRandomizer source)
    {
        if (source == null || source == this)
            return;

        ImportSettingsSnapshot(source.ExportSettingsSnapshot());
    }

    public void ResetSettingsToDefault()
    {
        EnsureSettingsArraySize();
        stackPieceCount = DefaultStackPieceCount;

        for (int i = 0; i < MaxStackPieces; i++)
        {
            stackPieceSettings[i].category = PillarPieceCategory.Basic;
            stackPieceSettings[i].variantIndex = 0;
            stackPieceSettings[i].isStretched = false;
        }

        ClearLayoutBaselines();
    }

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

    private void EnsureSettingsArraySize()
    {
        if (stackPieceSettings == null || stackPieceSettings.Length != MaxStackPieces)
        {
            var resized = new PillarStackPieceSettings[MaxStackPieces];
            if (stackPieceSettings != null)
            {
                for (int i = 0; i < Mathf.Min(stackPieceSettings.Length, MaxStackPieces); i++)
                    resized[i] = stackPieceSettings[i];
            }

            for (int i = 0; i < MaxStackPieces; i++)
            {
                if (resized[i] == null)
                    resized[i] = new PillarStackPieceSettings();
            }

            stackPieceSettings = resized;
        }

        if (stackPieceSlots == null || stackPieceSlots.Length != MaxStackPieces)
        {
            var resizedSlots = new Transform[MaxStackPieces];
            if (stackPieceSlots != null)
            {
                for (int i = 0; i < Mathf.Min(stackPieceSlots.Length, MaxStackPieces); i++)
                    resizedSlots[i] = stackPieceSlots[i];
            }

            stackPieceSlots = resizedSlots;
        }

        if (appliedStretchStates == null || appliedStretchStates.Length != MaxStackPieces)
        {
            var resizedStretch = new bool[MaxStackPieces];
            if (appliedStretchStates != null)
            {
                for (int i = 0; i < Mathf.Min(appliedStretchStates.Length, MaxStackPieces); i++)
                    resizedStretch[i] = appliedStretchStates[i];
            }

            appliedStretchStates = resizedStretch;
        }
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
                appliedStretchStates[i] = false;
            }

            if (spawnBaselineCaptured[i])
                continue;

            Quaternion baseRotation = piece.localRotation;
            if (IsPieceXFlipped(piece))
                baseRotation *= Quaternion.Euler(FlipAngleDegrees, 0f, 0f);

            spawnBaselines[i] = new PieceSpawnState
            {
                LocalPosition = piece.localPosition,
                LocalRotation = baseRotation,
                LocalScale = piece.localScale,
                SpawnMesh = GetPieceMesh(piece)
            };
            spawnBaselinePiece[i] = piece;
            spawnBaselineCaptured[i] = true;
        }
    }

    private void ApplyPlayModeColumnLayout()
    {
        Transform[] pieces = ResolveStackPiecesForSlots();
        int count = stackPieceCount;
        var flipStates = new bool[count];

        for (int i = 0; i < count; i++)
            flipStates[i] = pieces[i] != null && IsPieceXFlipped(pieces[i]);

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

    private static bool IsPieceXFlipped(Transform piece)
    {
        return (piece.localRotation * Vector3.up).y < 0f;
    }

    private float GetReferenceScaleY()
    {
        if (referenceChild != null && Mathf.Abs(referenceChild.localScale.y) > MinValidScaleY)
            return Mathf.Abs(referenceChild.localScale.y);

        return PillarPieceDefaultLocalScale.y;
    }

    private float GetPieceHeightMeters(Transform piece)
    {
        float referenceScaleY = GetReferenceScaleY();
        float pieceScaleY = Mathf.Abs(piece.localScale.y);
        if (pieceScaleY <= MinValidScaleY)
            return PieceStackSpacingMeters;

        return PieceStackSpacingMeters * (pieceScaleY / referenceScaleY);
    }

    private void ApplyStretchStackLayout(Transform[] pieces, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            bool wantStretched = stackPieceSettings[i].isStretched;
            if (appliedStretchStates[i] == wantStretched)
                continue;

            Vector3 scale = piece.localScale;
            scale.y = wantStretched
                ? scale.y * StretchedHeightMultiplier
                : scale.y / StretchedHeightMultiplier;
            piece.localScale = scale;
            appliedStretchStates[i] = wantStretched;
        }
    }

    private static void ResetPieceToBaseline(Transform piece, PieceSpawnState baseline)
    {
        piece.localRotation = baseline.LocalRotation;

        MeshFilter filter = GetPieceMeshFilter(piece);
        if (filter != null && baseline.SpawnMesh != null)
            filter.sharedMesh = baseline.SpawnMesh;
    }

    private void ApplyMeshFromSettings(Transform piece, PillarStackPieceSettings settings)
    {
        List<GameObject> pool = GetPoolForCategory(settings.category);
        if (pool == null || pool.Count == 0)
            return;

        MeshFilter filter = GetPieceMeshFilter(piece);
        if (filter == null)
            return;

        int index = Mathf.Clamp(settings.variantIndex, 0, pool.Count);
        Mesh mesh;
        if (index == 0)
            mesh = GetMeshFromPrefab(PickVariantPrefab(pool, null));
        else
            mesh = GetMeshFromPrefab(pool[index - 1]);

        if (mesh != null)
            filter.sharedMesh = mesh;
    }

    private static int GetStackPieceRandomizationKey(PillarStackPieceSettings settings)
    {
        return ((int)settings.category * 397) ^ settings.variantIndex;
    }

    private bool ApplyStackFlip(Transform piece, int stackIndex, bool? oppositeToLowerFlip)
    {
        bool flipX;
        if (!isXAxisFlip)
        {
            flipX = false;
        }
        else if (oppositeToLowerFlip.HasValue)
        {
            flipX = !oppositeToLowerFlip.Value;
            stackFlipValues[stackIndex] = flipX;
            stackFlipLocked[stackIndex] = true;
            stackFlipRandomizationKey[stackIndex] = GetStackPieceRandomizationKey(stackPieceSettings[stackIndex]);
        }
        else
        {
            int key = GetStackPieceRandomizationKey(stackPieceSettings[stackIndex]);
            if (stackFlipLocked[stackIndex] && stackFlipRandomizationKey[stackIndex] == key)
                flipX = stackFlipValues[stackIndex];
            else
            {
                flipX = Random.value < 0.5f;
                stackFlipValues[stackIndex] = flipX;
                stackFlipLocked[stackIndex] = true;
                stackFlipRandomizationKey[stackIndex] = key;
            }
        }

        ApplyPieceYawAndXFlip(piece, piece.localRotation.eulerAngles.y, flipX);

        return flipX;
    }

    private static void ApplyPieceYawAndXFlip(Transform piece, float yawDegrees, bool flipX)
    {
        float pitchX = flipX ? FlipAngleDegrees : 0f;
        piece.localRotation = Quaternion.Euler(pitchX, yawDegrees, 0f);
    }

    private static float GetCombinedColumnYawDegrees(PieceSpawnState baseline, Quaternion columnOffset)
    {
        return baseline.LocalRotation.eulerAngles.y + columnOffset.eulerAngles.y;
    }

    private Quaternion PickRandomColumnYRotationOffset()
    {
        int sides = (int)columnYRotationMode;
        if (columnRotationStep < 0 || lastColumnRotationMode != columnYRotationMode)
        {
            columnRotationStep = Random.Range(0, sides);
            lastColumnRotationMode = columnYRotationMode;
        }

        return Quaternion.Euler(0f, columnRotationStep * (360f / sides), 0f);
    }

    private static void ApplyColumnYRotationOffset(
        Transform piece,
        PieceSpawnState baseline,
        Quaternion columnOffset)
    {
        ApplyPieceYawAndXFlip(piece, GetCombinedColumnYawDegrees(baseline, columnOffset), flipX: false);
    }

    private void ResolveAdjacentDuplicates(
        Transform[] pieces,
        int count,
        bool[] flipStates,
        Quaternion columnYRotationOffset)
    {
        var list = new List<Transform>(count);
        var flipList = new List<bool>(count);
        for (int i = 0; i < count; i++)
        {
            list.Add(pieces[i]);
            flipList.Add(flipStates[i]);
        }

        for (int attempt = 0; attempt < MaxAdjacentDuplicateResolveAttempts; attempt++)
        {
            int duplicateIndex = FindAdjacentDuplicateIndex(list, flipList);
            if (duplicateIndex < 0)
                return;

            Transform upper = list[duplicateIndex];
            PillarStackPieceSettings settings = stackPieceSettings[duplicateIndex];
            PieceSpawnState baseline = spawnBaselines[duplicateIndex];
            Mesh lowerMesh = GetPieceMesh(list[duplicateIndex - 1]);
            List<GameObject> pool = GetPoolForCategory(settings.category);
            if (pool == null || pool.Count == 0)
                return;

            ResetPieceToBaseline(upper, baseline);
            ApplyMeshFromSettings(upper, settings);
            ApplyColumnYRotationOffset(upper, baseline, columnYRotationOffset);

            bool flipped = ApplyStackFlip(upper, duplicateIndex, flipList[duplicateIndex - 1]);
            flipList[duplicateIndex] = flipped;
            flipStates[duplicateIndex] = flipped;

            if (GetPieceMesh(upper) == lowerMesh && flipList[duplicateIndex - 1] == flipList[duplicateIndex] && isXAxisFlip)
            {
                flipList[duplicateIndex] = !flipList[duplicateIndex];
                flipStates[duplicateIndex] = flipList[duplicateIndex];
                stackFlipValues[duplicateIndex] = flipList[duplicateIndex];
                stackFlipLocked[duplicateIndex] = true;
                ApplyPieceYawAndXFlip(upper, GetCombinedColumnYawDegrees(baseline, columnYRotationOffset), flipList[duplicateIndex]);
            }
        }
    }

    private void EnsureMeshLookup()
    {
        meshToVariantPool.Clear();
        RegisterVariantPool(basicPillar);
        RegisterVariantPool(basicPillarBeveled);
        RegisterVariantPool(inwardPillar);
        RegisterVariantPool(outwardPillar);
        RegisterVariantPool(discPillar);
        RegisterVariantPool(zigPillar);
        RegisterVariantPool(zigzagPillar);
    }

    private void RegisterVariantPool(List<GameObject> variants)
    {
        if (variants == null)
            return;

        for (int i = 0; i < variants.Count; i++)
        {
            Mesh mesh = GetMeshFromPrefab(variants[i]);
            if (mesh != null && !meshToVariantPool.ContainsKey(mesh))
                meshToVariantPool.Add(mesh, variants);
        }
    }

    private static GameObject PickVariantPrefab(List<GameObject> pool, Mesh avoidMesh)
    {
        if (avoidMesh == null || pool.Count == 1)
            return pool[Random.Range(0, pool.Count)];

        for (int attempt = 0; attempt < 8; attempt++)
        {
            GameObject candidate = pool[Random.Range(0, pool.Count)];
            Mesh mesh = GetMeshFromPrefab(candidate);
            if (mesh != null && mesh != avoidMesh)
                return candidate;
        }

        return pool[Random.Range(0, pool.Count)];
    }

    private static int FindAdjacentDuplicateIndex(IList<Transform> pieces, List<bool> flipStates)
    {
        for (int i = 1; i < pieces.Count; i++)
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

    private void StripMeshCollider(Transform piece)
    {
        MeshCollider col = piece.GetComponent<MeshCollider>();
        if (col == null)
            return;

        if (Application.isPlaying)
            Destroy(col);
        else
            DestroyImmediate(col);
    }

    private static void SyncMeshCollider(Transform piece)
    {
        MeshCollider col = piece.GetComponent<MeshCollider>();
        Mesh mesh = GetPieceMesh(piece);
        if (col != null && mesh != null)
            col.sharedMesh = mesh;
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