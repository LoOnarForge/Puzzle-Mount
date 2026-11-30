using UnityEngine;

public class ZFightingRandomizer : MonoBehaviour
{
    [SerializeField] private Transform[] meshTransforms;
    [Tooltip("Last digit of grid X times this value (e.g. digit 3 and 0.0001 → 0.0003). Change to test how small the offset can be.")]
    [SerializeField] private float digitUnit = 0.0001f;

    private Vector3[] restingLocalPositions;
    private bool hasCachedRestingPositions;

    private void Awake()
    {
        if ((meshTransforms == null || meshTransforms.Length == 0) &&
            (GetComponent<MeshFilter>() != null || GetComponent<MeshRenderer>() != null))
        {
            meshTransforms = new[] { transform };
        }

        ApplyPositionBasedOffset();
    }

    // Recomputes offset from each mesh's world X/Y and applies it to localPosition (X, Y, Z).
    public void ApplyPositionBasedOffset()
    {
        if (meshTransforms == null || meshTransforms.Length == 0)
            return;

        EnsureRestingPositionsCached();

        for (int i = 0; i < meshTransforms.Length; i++)
        {
            Transform meshTransform = meshTransforms[i];
            if (meshTransform == null)
                continue;

            float signedDelta = GetSignedDeltaFromPosition(meshTransform.position);
            Vector3 delta = new Vector3(signedDelta, signedDelta, signedDelta);
            meshTransform.localPosition = restingLocalPositions[i] + delta;
        }
    }

    private void EnsureRestingPositionsCached()
    {
        if (hasCachedRestingPositions && restingLocalPositions != null &&
            restingLocalPositions.Length == meshTransforms.Length)
            return;

        restingLocalPositions = new Vector3[meshTransforms.Length];
        for (int i = 0; i < meshTransforms.Length; i++)
        {
            Transform meshTransform = meshTransforms[i];
            restingLocalPositions[i] = meshTransform != null ? meshTransform.localPosition : Vector3.zero;
        }

        hasCachedRestingPositions = true;
    }

    private float GetSignedDeltaFromPosition(Vector3 worldPosition)
    {
        int gridX = Mathf.RoundToInt(worldPosition.x);
        int gridY = Mathf.RoundToInt(worldPosition.y);

        int lastDigitX = LastDecimalDigit(gridX);
        float magnitude = lastDigitX * digitUnit;

        bool yIsOdd = (gridY & 1) != 0;
        return yIsOdd ? -magnitude : magnitude;
    }

    private static int LastDecimalDigit(int value)
    {
        int digit = value % 10;
        if (digit < 0)
            digit += 10;
        return digit;
    }
}