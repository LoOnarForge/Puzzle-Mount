using UnityEngine;

public class Steps : MonoBehaviour
{
    public bool isPreStep;
    public bool isArch;
    public bool isSkull01;
    public bool isSkull02;

    public GameObject preStep;
    public GameObject archMeshes;
    public GameObject archColliders;

    [Header("Skulls")]
    public GameObject skull01;
    public GameObject skull02;

    private void Awake()
    {
        if (preStep != null)
            preStep.SetActive(isPreStep);

        if (archMeshes != null)
            archMeshes.SetActive(isArch);

        if (archColliders != null)
            archColliders.SetActive(isArch);

        if (skull01 != null)
            skull01.SetActive(isSkull01);

        if (skull02 != null)
            skull02.SetActive(isSkull02);
    }
}