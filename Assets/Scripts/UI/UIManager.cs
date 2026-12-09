using UnityEngine;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }

    [SerializeField] private Transform cameraTransform;
    [SerializeField] private float distance;
    [SerializeField] private float heightOffset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void PlaceInFrontOfUser(GameObject menuRoot)
    {
        if (cameraTransform == null)
            return;

        Vector3 forward = cameraTransform.forward;

        forward.y = 0f;

        if (forward.sqrMagnitude < 0.001f)
            return;

        forward.Normalize();

        menuRoot.transform.position = cameraTransform.position + forward * distance + Vector3.up * heightOffset;

        menuRoot.transform.rotation = Quaternion.LookRotation(forward);
    }
}
