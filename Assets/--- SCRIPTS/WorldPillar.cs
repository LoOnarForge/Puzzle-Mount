using System.Collections.Generic;
using UnityEngine;

public class WorldPillar : MonoBehaviour
{
    private const float FlippedXLocalYOffset = 1f;
    private const int MaxAdjacentDuplicateResolveAttempts = 64;

    private struct PieceSpawnState
    {
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
    }

    private static readonly Dictionary<Mesh, List<GameObject>> MeshToVariantPool = new Dictionary<Mesh, List<GameObject>>();
    private static readonly HashSet<Mesh> MeshesEligibleForFootprintAlign = new HashSet<Mesh>();

    [Tooltip("If off, this component does nothing in Awake (unchecking other options still runs Awake unless this is off). Disable the component entirely on prefabs that must stay untouched.")]
    [SerializeField] private bool applyOnAwake = true;
    [SerializeField] private bool isMeshEnabled;
    [SerializeField] private bool isXAxisFlip;
    [SerializeField] private bool alignPiecesToFirst = true;
    [Tooltip("Off: no footprint scaling. On: beveled pieces above hierarchy child 0 scale to child 0 footprint (basic shaft and child 0 never scale).")]
    [SerializeField] private bool isScalable;
    [SerializeField] private bool isSameMaterial;

    [SerializeField] private Material[] materials;

    [Tooltip("After this pillar randomizes, each listed pillar copies settings and look (meshes/materials/flip), not positions. Turn Apply On Awake off on those pillars.")]
    [SerializeField] private List<WorldPillar> connectedColumnPillars = new List<WorldPillar>();

    [Space(30)]
    [SerializeField] private List<GameObject> basicPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> basicPillarBeveled = new List<GameObject>();
    [SerializeField] private List<GameObject> inwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> outwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> discPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigzagPillar = new List<GameObject>();

    private bool skipAwakeBecauseDriverSynced;

    private void Awake()
    {
        if (!applyOnAwake || skipAwakeBecauseDriverSynced)
            return;

        EnsureMeshLookup();

        Material sharedMaterial = null;
        if (isSameMaterial)
            sharedMaterial = PickRandomMaterial();

        IList<Transform> pieces = GetPillarPieces();
        var spawnStates = new List<PieceSpawnState>(pieces.Count);
        var flipStates = new List<bool>(pieces.Count);

        for (int i = 0; i < pieces.Count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
            {
                spawnStates.Add(default);
                flipStates.Add(false);
                continue;
            }

            spawnStates.Add(new PieceSpawnState
            {
                LocalPosition = piece.localPosition,
                LocalRotation = piece.localRotation,
                LocalScale = piece.localScale
            });
            flipStates.Add(false);
        }

        float referenceFootprint = 0f;
        bool hasReferenceFootprint = false;
        for (int i = 0; i < pieces.Count; i++)
        {
            if (pieces[i] == null)
                continue;

            flipStates[i] = RandomizePillarPiece(
                pieces[i],
                spawnStates[i],
                ref hasReferenceFootprint,
                ref referenceFootprint);
        }

        ResolveAdjacentDuplicatePieces(pieces, spawnStates, flipStates, ref hasReferenceFootprint, ref referenceFootprint);

        for (int i = 0; i < pieces.Count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            if (!isMeshEnabled)
                StripMeshCollider(piece);
            else
                SyncMeshCollider(piece);

            MeshRenderer renderer = piece.GetComponent<MeshRenderer>();
            if (renderer == null)
                continue;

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

        if (connectedColumnPillars != null)
        {
            for (int i = 0; i < connectedColumnPillars.Count; i++)
            {
                WorldPillar column = connectedColumnPillars[i];
                if (column != null && column != this)
                    column.SyncFromDriver(this);
            }
        }
    }

    private void SyncFromDriver(WorldPillar driver)
    {
        if (driver == null)
            return;

        skipAwakeBecauseDriverSynced = true;
        CopySettingsFrom(driver);
        EnsureMeshLookup();

        IList<Transform> driverPieces = driver.GetPillarPieces();
        IList<Transform> pieces = GetPillarPieces();
        int count = Mathf.Min(driverPieces.Count, pieces.Count);

        for (int i = 0; i < count; i++)
        {
            Transform piece = pieces[i];
            Transform driverPiece = driverPieces[i];
            if (piece == null || driverPiece == null)
                continue;

            Mesh driverMesh = GetPieceMesh(driverPiece);
            MeshFilter filter = piece.GetComponent<MeshFilter>();
            if (filter != null && driverMesh != null)
            {
                if (driver.TryGetBasicOrBeveledPoolForMesh(driverMesh, out List<GameObject> pool))
                    ApplyRandomVariantFromPool(piece, pool, driverMesh);
                else
                    filter.sharedMesh = driverMesh;
            }

            if (!isMeshEnabled)
                StripMeshCollider(piece);
            else
                SyncMeshCollider(piece);

            MeshRenderer renderer = GetPieceRenderer(piece);
            MeshRenderer driverRenderer = GetPieceRenderer(driverPiece);
            if (renderer != null && driverRenderer != null)
                renderer.sharedMaterial = driverRenderer.sharedMaterial;
        }
    }

    private static MeshRenderer GetPieceRenderer(Transform piece)
    {
        MeshRenderer renderer = piece.GetComponent<MeshRenderer>();
        if (renderer != null)
            return renderer;

        return piece.GetComponentInChildren<MeshRenderer>();
    }

    private void CopySettingsFrom(WorldPillar source)
    {
        isMeshEnabled = source.isMeshEnabled;
        isXAxisFlip = source.isXAxisFlip;
        alignPiecesToFirst = source.alignPiecesToFirst;
        isScalable = source.isScalable;
        isSameMaterial = source.isSameMaterial;
        materials = source.materials;
        basicPillar = source.basicPillar;
        basicPillarBeveled = source.basicPillarBeveled;
        inwardPillar = source.inwardPillar;
        outwardPillar = source.outwardPillar;
        discPillar = source.discPillar;
        zigPillar = source.zigPillar;
        zigzagPillar = source.zigzagPillar;
    }

    private bool TryGetBasicOrBeveledPoolForMesh(Mesh mesh, out List<GameObject> pool)
    {
        pool = null;
        if (mesh == null)
            return false;

        if (IsMeshInVariantList(mesh, basicPillar))
        {
            pool = basicPillar;
            return true;
        }

        if (IsMeshInVariantList(mesh, basicPillarBeveled))
        {
            pool = basicPillarBeveled;
            return true;
        }

        return false;
    }

    private static bool IsMeshInVariantList(Mesh mesh, List<GameObject> variants)
    {
        if (variants == null || variants.Count == 0)
            return false;

        for (int i = 0; i < variants.Count; i++)
        {
            Mesh variantMesh = GetMeshFromPrefab(variants[i]);
            if (variantMesh == mesh)
                return true;
        }

        return false;
    }

    private void ResolveAdjacentDuplicatePieces(
        IList<Transform> pieces,
        List<PieceSpawnState> spawnStates,
        List<bool> flipStates,
        ref bool hasReferenceFootprint,
        ref float referenceFootprint)
    {
        for (int attempt = 0; attempt < MaxAdjacentDuplicateResolveAttempts; attempt++)
        {
            int duplicateIndex = FindAdjacentDuplicateIndex(pieces, flipStates);
            if (duplicateIndex < 0)
                return;

            Mesh avoidMesh = GetPieceMesh(pieces[duplicateIndex - 1]);
            flipStates[duplicateIndex] = RandomizePillarPiece(
                pieces[duplicateIndex],
                spawnStates[duplicateIndex],
                ref hasReferenceFootprint,
                ref referenceFootprint,
                avoidMesh);
        }
    }

    private static int FindAdjacentDuplicateIndex(IList<Transform> pieces, List<bool> flipStates)
    {
        for (int i = 1; i < pieces.Count; i++)
        {
            Transform lower = pieces[i - 1];
            Transform upper = pieces[i];
            if (lower == null || upper == null)
                continue;

            Mesh lowerMesh = GetPieceMesh(lower);
            Mesh upperMesh = GetPieceMesh(upper);
            if (lowerMesh == null || upperMesh == null || lowerMesh != upperMesh)
                continue;

            if (flipStates[i - 1] == flipStates[i])
                return i;
        }

        return -1;
    }

    private bool RandomizePillarPiece(
        Transform piece,
        PieceSpawnState spawn,
        ref bool hasReferenceFootprint,
        ref float referenceFootprint,
        Mesh avoidMesh = null)
    {
        piece.localPosition = spawn.LocalPosition;
        piece.localRotation = spawn.LocalRotation;
        piece.localScale = spawn.LocalScale;

        ApplyRandomVariant(piece, avoidMesh);

        bool flipX = isXAxisFlip && Random.value < 0.5f;

        if (alignPiecesToFirst && isScalable
            && TryGetMeshFootprintSpan(piece, spawn.LocalRotation.eulerAngles.y, out float footprintSpan))
        {
            if (IsReferenceStackPiece(piece))
            {
                referenceFootprint = footprintSpan;
                hasReferenceFootprint = true;
            }
            else if (hasReferenceFootprint
                && UsesBeveledVariantPool(piece)
                && footprintSpan > 0.0001f)
            {
                float scaleMul = referenceFootprint / footprintSpan;
                piece.localScale = new Vector3(
                    spawn.LocalScale.x * scaleMul,
                    spawn.LocalScale.y,
                    spawn.LocalScale.z * scaleMul);
            }
        }

        if (flipX)
        {
            piece.localRotation = piece.localRotation * Quaternion.AngleAxis(180f, Vector3.right);
            Vector3 pos = spawn.LocalPosition;
            pos.y += FlippedXLocalYOffset;
            piece.localPosition = pos;
        }

        return flipX;
    }

    private static Mesh GetPieceMesh(Transform piece)
    {
        MeshFilter filter = piece.GetComponent<MeshFilter>();
        return filter != null ? filter.sharedMesh : null;
    }

    private IList<Transform> GetPillarPieces()
    {
        var pieces = new List<Transform>(transform.childCount);
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null)
                pieces.Add(child);
        }

        return pieces;
    }

    private bool IsReferenceStackPiece(Transform piece)
    {
        return piece != null
               && piece.parent == transform
               && piece.GetSiblingIndex() == 0;
    }

    private bool UsesBeveledVariantPool(Transform piece)
    {
        MeshFilter filter = piece.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
            return false;

        Mesh mesh = filter.sharedMesh;
        if (!MeshToVariantPool.TryGetValue(mesh, out List<GameObject> pool) || pool == null)
            return false;

        return ReferenceEquals(pool, basicPillarBeveled);
    }

    private void EnsureMeshLookup()
    {
        RegisterFootprintAlignMeshes(basicPillar);
        RegisterFootprintAlignMeshes(basicPillarBeveled);
        RegisterVariantPool(basicPillar);
        RegisterVariantPool(basicPillarBeveled);
        RegisterVariantPool(inwardPillar);
        RegisterVariantPool(outwardPillar);
        RegisterVariantPool(discPillar);
        RegisterVariantPool(zigPillar);
        RegisterVariantPool(zigzagPillar);
    }

    private static void RegisterFootprintAlignMeshes(List<GameObject> variants)
    {
        if (variants == null || variants.Count == 0)
            return;

        for (int i = 0; i < variants.Count; i++)
        {
            Mesh mesh = GetMeshFromPrefab(variants[i]);
            if (mesh != null)
                MeshesEligibleForFootprintAlign.Add(mesh);
        }
    }

    private static void RegisterVariantPool(List<GameObject> variants)
    {
        if (variants == null || variants.Count == 0)
            return;

        for (int i = 0; i < variants.Count; i++)
        {
            GameObject variant = variants[i];
            if (variant == null)
                continue;

            Mesh mesh = GetMeshFromPrefab(variant);
            if (mesh == null)
                continue;

            if (!MeshToVariantPool.ContainsKey(mesh))
                MeshToVariantPool.Add(mesh, variants);
        }
    }

    private void ApplyRandomVariant(Transform piece, Mesh avoidMesh = null)
    {
        MeshFilter pieceFilter = piece.GetComponent<MeshFilter>();
        if (pieceFilter == null || pieceFilter.sharedMesh == null)
            return;

        if (!MeshToVariantPool.TryGetValue(pieceFilter.sharedMesh, out List<GameObject> pool)
            || pool == null
            || pool.Count == 0)
        {
            return;
        }

        ApplyRandomVariantFromPool(piece, pool, avoidMesh);
    }

    private static void ApplyRandomVariantFromPool(Transform piece, List<GameObject> pool, Mesh avoidMesh = null)
    {
        if (pool == null || pool.Count == 0)
            return;

        MeshFilter pieceFilter = piece.GetComponent<MeshFilter>();
        if (pieceFilter == null)
            return;

        GameObject chosenPrefab = PickVariantPrefab(pool, avoidMesh);
        if (chosenPrefab == null)
            return;

        Mesh chosenMesh = GetMeshFromPrefab(chosenPrefab);
        if (chosenMesh == null)
            return;

        pieceFilter.sharedMesh = chosenMesh;
    }

    private static GameObject PickVariantPrefab(List<GameObject> pool, Mesh avoidMesh)
    {
        if (avoidMesh == null || pool.Count == 1)
            return pool[Random.Range(0, pool.Count)];

        for (int attempt = 0; attempt < 8; attempt++)
        {
            GameObject candidate = pool[Random.Range(0, pool.Count)];
            if (candidate == null)
                continue;

            Mesh mesh = GetMeshFromPrefab(candidate);
            if (mesh != null && mesh != avoidMesh)
                return candidate;
        }

        for (int i = 0; i < pool.Count; i++)
        {
            GameObject candidate = pool[i];
            if (candidate == null)
                continue;

            Mesh mesh = GetMeshFromPrefab(candidate);
            if (mesh != null && mesh != avoidMesh)
                return candidate;
        }

        return pool[Random.Range(0, pool.Count)];
    }

    private static void StripMeshCollider(Transform piece)
    {
        MeshCollider meshCollider = piece.GetComponent<MeshCollider>();
        if (meshCollider != null)
            Destroy(meshCollider);
    }

    private static void SyncMeshCollider(Transform piece)
    {
        MeshCollider meshCollider = piece.GetComponent<MeshCollider>();
        if (meshCollider == null)
            return;

        MeshFilter filter = piece.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
            meshCollider.sharedMesh = filter.sharedMesh;
    }

    private Material PickRandomMaterial()
    {
        if (materials == null || materials.Length == 0)
            return null;

        int validCount = 0;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != null)
                validCount++;
        }

        if (validCount == 0)
            return null;

        int pick = Random.Range(0, validCount);
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] == null)
                continue;

            if (pick == 0)
                return materials[i];

            pick--;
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
        if (filter != null)
            return filter.sharedMesh;

        return null;
    }

    private static bool TryGetMeshFootprintSpan(Transform piece, float yawDegrees, out float footprintSpan)
    {
        footprintSpan = 0f;
        MeshFilter filter = piece.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
            return false;

        Bounds bounds = filter.sharedMesh.bounds;
        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        Quaternion yaw = Quaternion.Euler(0f, yawDegrees, 0f);

        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity;
        float maxZ = float.NegativeInfinity;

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

        float sizeX = maxX - minX;
        float sizeZ = maxZ - minZ;
        footprintSpan = Mathf.Max(sizeX, sizeZ);
        return footprintSpan > 0.0001f;
    }
}