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
    public bool IsScalable;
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
    private const float FlippedPieceLiftMeters = 1f;
    private const float StretchedStackLiftMeters = 1f;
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
    [SerializeField] private bool isScalable;
    [SerializeField] private bool isSameMaterial;
    [SerializeField] private PillarColumnYRotationMode columnYRotationMode = PillarColumnYRotationMode.Hexagon;

    [Space(30)]
    [SerializeField] private Transform referenceChild;

    [Space(30)]
    [SerializeField] private int stackPieceCount = 1;

    [SerializeField] private Transform[] stackPieceSlots = new Transform[MaxStackPieces];

    [SerializeField] private PillarStackPieceSettings[] stackPieceSettings = new PillarStackPieceSettings[MaxStackPieces];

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
    private readonly bool[] spawnBaselineCaptured = new bool[MaxStackPieces];

    private void OnEnable()
    {
        ApplyReferenceChildVisibility();
    }

    private void Awake()
    {
        if (!Application.isPlaying)
            return;

        ApplyPillar();
    }

    private void OnValidate()
    {
        stackPieceCount = Mathf.Clamp(stackPieceCount, 1, MaxStackPieces);
        EnsureSettingsArraySize();
#if UNITY_EDITOR
        if (!Application.isPlaying)
            ApplyPillar();
#endif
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
        bool runtime = Application.isPlaying;

        CaptureLayoutBaselinesIfNeeded(pieces, count);

        float referenceFootprint = 0f;
        bool hasReferenceFootprint = false;
        if (runtime
            && isScalable
            && referenceChild != null
            && TryGetMeshFootprintSpan(referenceChild, referenceChild.localRotation.eulerAngles.y, out float refSpan))
        {
            referenceFootprint = refSpan;
            hasReferenceFootprint = true;
        }

        var flipStates = new bool[count];
        Quaternion columnYRotationOffset = runtime ? PickRandomColumnYRotationOffset() : Quaternion.identity;

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
            {
                flipStates[i] = false;
                continue;
            }

            PillarStackPieceSettings settings = stackPieceSettings[i];
            if (runtime && spawnBaselineCaptured[i])
            {
                ResetPieceToBaseline(piece, spawnBaselines[i]);
                ApplyMeshFromSettings(piece, settings);
                ApplyColumnYRotationOffset(piece, spawnBaselines[i], columnYRotationOffset);
                flipStates[i] = ApplyFlipAndScale(
                    piece,
                    spawnBaselines[i],
                    null,
                    ref hasReferenceFootprint,
                    ref referenceFootprint);
            }
            else
            {
                ApplyMeshFromSettings(piece, settings);
                piece.localScale = PillarPieceDefaultLocalScale;
                flipStates[i] = false;
            }
        }

        if (runtime)
            ResolveAdjacentDuplicates(pieces, count, flipStates, columnYRotationOffset, ref hasReferenceFootprint, ref referenceFootprint);

        bool[] layoutFlipStates = runtime ? flipStates : new bool[count];
        ApplyStackColumnPositions(pieces, count, layoutFlipStates);
        ApplyStretchStackLayout(pieces, count);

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

        for (int i = 0; i < MaxStackPieces; i++)
        {
            Transform assigned = stackPieceSlots[i];
            if (assigned != null && assigned != referenceChild)
                resolved[i] = assigned;
        }

        int ordinal = 0;
        for (int c = 0; c < transform.childCount; c++)
        {
            Transform child = transform.GetChild(c);
            if (child == null || child == referenceChild)
                continue;

            while (ordinal < MaxStackPieces && resolved[ordinal] != null)
                ordinal++;

            if (ordinal >= MaxStackPieces)
                break;

            resolved[ordinal] = child;
            ordinal++;
        }

        return resolved;
    }

    private void SetStackPieceActiveStates(Transform[] pieces)
    {
        for (int i = 0; i < MaxStackPieces; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || piece == referenceChild)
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

        referenceChild.gameObject.SetActive(true);

        bool show = !Application.isPlaying;
        foreach (Renderer r in referenceChild.GetComponentsInChildren<Renderer>(true))
            r.enabled = show;

        foreach (Collider c in referenceChild.GetComponentsInChildren<Collider>(true))
            c.enabled = show;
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
            IsScalable = isScalable,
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
        isScalable = snapshot.IsScalable;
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
            spawnBaselineCaptured[i] = false;
        }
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
    }

    private void CaptureLayoutBaselinesIfNeeded(Transform[] pieces, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || spawnBaselineCaptured[i])
                continue;

            spawnBaselines[i] = new PieceSpawnState
            {
                LocalPosition = piece.localPosition,
                LocalRotation = piece.localRotation,
                LocalScale = piece.localScale,
                SpawnMesh = GetPieceMesh(piece)
            };
            spawnBaselineCaptured[i] = true;
        }
    }

    private bool TryGetStackSlotLocalPosition(int stackIndex, bool[] flipStates, out Vector3 localPosition)
    {
        localPosition = default;
        if (referenceChild == null || stackIndex < 0 || stackIndex >= MaxStackPieces)
            return false;

        localPosition = referenceChild.localPosition;
        localPosition.y += stackIndex * PieceStackSpacingMeters;
        localPosition.y += GetStretchLiftBelowIndex(stackIndex);

        if (flipStates != null && stackIndex < flipStates.Length && flipStates[stackIndex])
            localPosition.y += FlippedPieceLiftMeters;

        return true;
    }

    private void ApplyStackColumnPositions(Transform[] pieces, int count, bool[] flipStates)
    {
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null || !TryGetStackSlotLocalPosition(i, flipStates, out Vector3 localPosition))
                continue;

            piece.localPosition = localPosition;
        }
    }

    private float GetStretchLiftBelowIndex(int stackIndex)
    {
        float lift = 0f;
        for (int j = 0; j < stackIndex; j++)
        {
            if (stackPieceSettings[j].isStretched)
                lift += StretchedStackLiftMeters;
        }

        return lift;
    }

    private void ApplyStretchStackLayout(Transform[] pieces, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            float baseY = Application.isPlaying && spawnBaselineCaptured[i]
                ? spawnBaselines[i].LocalScale.y
                : PillarPieceDefaultLocalScale.y;

            if (!stackPieceSettings[i].isStretched)
            {
                if (Application.isPlaying)
                {
                    Vector3 scale = piece.localScale;
                    scale.y = baseY;
                    piece.localScale = scale;
                }
                else
                {
                    piece.localScale = PillarPieceDefaultLocalScale;
                }

                continue;
            }

            Vector3 worldPosition = piece.position;

            if (Application.isPlaying)
            {
                Vector3 scale = piece.localScale;
                scale.y = baseY * 2f;
                piece.localScale = scale;
            }
            else
            {
                Vector3 scale = PillarPieceDefaultLocalScale;
                scale.y = PillarPieceDefaultLocalScale.y * 2f;
                piece.localScale = scale;
            }

            piece.position = worldPosition;
        }
    }

    private static void ResetPieceToBaseline(Transform piece, PieceSpawnState baseline)
    {
        piece.localRotation = baseline.LocalRotation;
        piece.localScale = baseline.LocalScale;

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

    private bool ApplyFlipAndScale(
        Transform piece,
        PieceSpawnState baseline,
        bool? oppositeToLowerFlip,
        ref bool hasReferenceFootprint,
        ref float referenceFootprint)
    {
        bool flipX = oppositeToLowerFlip.HasValue && isXAxisFlip
            ? !oppositeToLowerFlip.Value
            : isXAxisFlip && Random.value < 0.5f;

        if (isScalable
            && hasReferenceFootprint
            && UsesBeveledVariantPool(piece)
            && TryGetMeshFootprintSpan(piece, piece.localRotation.eulerAngles.y, out float footprintSpan)
            && footprintSpan > 0.0001f)
        {
            float scaleMul = referenceFootprint / footprintSpan;
            piece.localScale = new Vector3(
                baseline.LocalScale.x * scaleMul,
                baseline.LocalScale.y,
                baseline.LocalScale.z * scaleMul);
        }

        if (flipX)
            piece.localRotation *= Quaternion.AngleAxis(180f, Vector3.right);

        return flipX;
    }

    private Quaternion PickRandomColumnYRotationOffset()
    {
        int sides = (int)columnYRotationMode;
        int step = Random.Range(0, sides);
        return Quaternion.Euler(0f, step * (360f / sides), 0f);
    }

    private static void ApplyColumnYRotationOffset(
        Transform piece,
        PieceSpawnState baseline,
        Quaternion columnOffset)
    {
        piece.localRotation = baseline.LocalRotation * columnOffset;
    }

    private void ResolveAdjacentDuplicates(
        Transform[] pieces,
        int count,
        bool[] flipStates,
        Quaternion columnYRotationOffset,
        ref bool hasReferenceFootprint,
        ref float referenceFootprint)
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

            bool flipped = ApplyFlipAndScale(
                upper,
                baseline,
                flipList[duplicateIndex - 1],
                ref hasReferenceFootprint,
                ref referenceFootprint);
            flipList[duplicateIndex] = flipped;
            flipStates[duplicateIndex] = flipped;

            if (GetPieceMesh(upper) == lowerMesh && flipList[duplicateIndex - 1] == flipList[duplicateIndex] && isXAxisFlip)
            {
                upper.localRotation *= Quaternion.AngleAxis(180f, Vector3.right);
                flipList[duplicateIndex] = !flipList[duplicateIndex];
                flipStates[duplicateIndex] = flipList[duplicateIndex];
            }
        }
    }

    private bool UsesBeveledVariantPool(Transform piece)
    {
        Mesh mesh = GetPieceMesh(piece);
        return mesh != null
               && meshToVariantPool.TryGetValue(mesh, out List<GameObject> pool)
               && ReferenceEquals(pool, basicPillarBeveled);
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

    private static bool TryGetMeshFootprintSpan(Transform piece, float yawDegrees, out float footprintSpan)
    {
        footprintSpan = 0f;
        Mesh mesh = GetPieceMesh(piece);
        if (mesh == null)
            return false;

        Bounds bounds = mesh.bounds;
        Quaternion yaw = Quaternion.Euler(0f, yawDegrees, 0f);
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;

        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 corner = center + Vector3.Scale(extents, new Vector3(sx, sy, sz));
                    Vector3 rotated = yaw * corner;
                    minX = Mathf.Min(minX, rotated.x);
                    maxX = Mathf.Max(maxX, rotated.x);
                    minZ = Mathf.Min(minZ, rotated.z);
                    maxZ = Mathf.Max(maxZ, rotated.z);
                }
            }
        }

        footprintSpan = Mathf.Max(maxX - minX, maxZ - minZ);
        return footprintSpan > 0.0001f;
    }
}