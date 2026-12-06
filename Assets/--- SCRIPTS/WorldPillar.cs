using System.Collections.Generic;
using UnityEngine;

public enum PillarYRotationMode
{
    Pentagon = 5,
    Hexagon = 6,
    Octagon = 8,
}

public class WorldPillar : MonoBehaviour
{
    private const float FlippedXLocalYOffset = 1f;

    private static readonly Dictionary<Mesh, List<GameObject>> MeshToVariantPool = new Dictionary<Mesh, List<GameObject>>();

    [SerializeField] private bool isMeshEnabled;
    [SerializeField] private bool isYAxisRandom;
    [SerializeField] private bool isXAxisFlip;
    [SerializeField] private PillarYRotationMode yRotationMode = PillarYRotationMode.Hexagon;
    [SerializeField] private bool isSameMaterial;

    [SerializeField] private Material[] materials;

    [SerializeField] private List<Transform> pillarPieces = new List<Transform>();

    [SerializeField] private List<GameObject> basicPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> basicPillarBeveled = new List<GameObject>();
    [SerializeField] private List<GameObject> inwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> outwardPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> discPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigPillar = new List<GameObject>();
    [SerializeField] private List<GameObject> zigzagPillar = new List<GameObject>();

    private void Awake()
    {
        EnsureMeshLookup();

        Material sharedMaterial = null;
        if (isSameMaterial)
            sharedMaterial = PickRandomMaterial();

        int ySteps = (int)yRotationMode;
        IList<Transform> pieces = GetPillarPieces();
        for (int i = 0; i < pieces.Count; i++)
        {
            Transform piece = pieces[i];
            if (piece == null)
                continue;

            Vector3 savedLocalPos = piece.localPosition;
            Quaternion savedLocalRot = piece.localRotation;

            ApplyRandomVariant(piece);

            bool flipX = isXAxisFlip && Random.value < 0.5f;

            if (isYAxisRandom)
            {
                float pieceY = Random.Range(0, ySteps) * (360f / ySteps);
                Vector3 prefabEuler = savedLocalRot.eulerAngles;
                piece.localRotation = Quaternion.Euler(prefabEuler.x, pieceY, prefabEuler.z);
            }

            if (flipX)
            {
                piece.localRotation = piece.localRotation * Quaternion.AngleAxis(180f, Vector3.right);
                Vector3 pos = savedLocalPos;
                pos.y += FlippedXLocalYOffset;
                piece.localPosition = pos;
            }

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
    }

    private IList<Transform> GetPillarPieces()
    {
        if (pillarPieces != null && pillarPieces.Count > 0)
            return pillarPieces;

        var children = new List<Transform>(transform.childCount);
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null)
                children.Add(child);
        }

        return children;
    }

    private void EnsureMeshLookup()
    {
        RegisterVariantPool(basicPillar);
        RegisterVariantPool(basicPillarBeveled);
        RegisterVariantPool(inwardPillar);
        RegisterVariantPool(outwardPillar);
        RegisterVariantPool(discPillar);
        RegisterVariantPool(zigPillar);
        RegisterVariantPool(zigzagPillar);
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

    private void ApplyRandomVariant(Transform piece)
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

        GameObject chosenPrefab = pool[Random.Range(0, pool.Count)];
        if (chosenPrefab == null)
            return;

        Mesh chosenMesh = GetMeshFromPrefab(chosenPrefab);
        if (chosenMesh == null)
            return;

        pieceFilter.sharedMesh = chosenMesh;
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
}