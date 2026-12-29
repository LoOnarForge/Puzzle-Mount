using UnityEngine;

[DefaultExecutionOrder(-100)]
public class ZFightingRandomizer : MonoBehaviour
{
    private const float ScaleStepPerDigit = 0.0001f;

    [SerializeField] private Transform[] meshTransforms;

    private Vector3[] restingLocalScales;
    private bool hasCachedRestingScales;
    private int stableRandomThousandthsDigit;

    private void Awake()
    {
        stableRandomThousandthsDigit = Mathf.Abs(GetInstanceID()) % 10;

        if ((meshTransforms == null || meshTransforms.Length == 0) &&
            (GetComponent<MeshFilter>() != null || GetComponent<MeshRenderer>() != null))
        {
            meshTransforms = new[] { transform };
        }

        ApplyPositionBasedScale();
    }

    // Uniform micro-scale from this object's grid position; one shrink multiplier for all listed meshes.
    public void ApplyPositionBasedScale()
    {
        if (meshTransforms == null || meshTransforms.Length == 0)
            return;

        EnsureRestingScalesCached();

        float scaleMultiplier = GetScaleMultiplierFromPosition(transform.position);
        for (int i = 0; i < meshTransforms.Length; i++)
        {
            Transform meshTransform = meshTransforms[i];
            if (meshTransform == null)
                continue;

            meshTransform.localScale = restingLocalScales[i] * scaleMultiplier;
        }
    }

    private void EnsureRestingScalesCached()
    {
        if (hasCachedRestingScales && restingLocalScales != null &&
            restingLocalScales.Length == meshTransforms.Length)
            return;

        restingLocalScales = new Vector3[meshTransforms.Length];
        for (int i = 0; i < meshTransforms.Length; i++)
        {
            Transform meshTransform = meshTransforms[i];
            restingLocalScales[i] = meshTransform != null ? meshTransform.localScale : Vector3.one;
        }

        hasCachedRestingScales = true;
    }

    private float GetScaleMultiplierFromPosition(Vector3 worldPosition)
    {
        int gridX = Mathf.RoundToInt(worldPosition.x);
        int gridY = Mathf.RoundToInt(worldPosition.y);
        int gridZ = Mathf.RoundToInt(worldPosition.z);

        int digitSum = LastDecimalDigit(gridX)
            + LastDecimalDigit(gridY)
            + LastDecimalDigit(gridZ)
            + stableRandomThousandthsDigit;

        if (digitSum <= 0)
            digitSum = 1;

        float magnitude = digitSum * ScaleStepPerDigit;
        return 1f - magnitude;
    }

    private static int LastDecimalDigit(int value)
    {
        int digit = value % 10;
        if (digit < 0)
            digit += 10;
        return digit;
    }
}
