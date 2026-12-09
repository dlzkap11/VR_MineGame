using UnityEngine;

/// <summary>
/// 자식 구름들을 바람 방향으로 흘려보내고, 중심에서 바람 방향으로 wrapRadius 를 넘으면 반대편으로 되돌린다.
/// 경계 근처에서는 크기를 줄였다가 반대편에서 다시 키워서 순간이동이 보이지 않게 한다.
/// 구름이 움직여야 하므로 이 오브젝트와 자식은 Static 이면 안 된다.
/// </summary>
public class CloudDrift : MonoBehaviour
{
    [Tooltip("바람 속도 (m/s). x = 월드 X, y = 월드 Z")]
    [SerializeField] private Vector2 windVelocity = new Vector2(1.5f, -1.15f);
    [Tooltip("중심에서 바람 방향으로 이 거리를 넘으면 반대편으로 되돌린다.")]
    [SerializeField] private float wrapRadius = 500f;
    [Tooltip("경계에서 이 거리 안쪽부터 크기를 줄인다.")]
    [SerializeField] private float fadeDistance = 80f;

    private Transform[] clouds;
    private Vector3[] baseScales;

    private void Awake()
    {
        clouds = new Transform[transform.childCount];
        baseScales = new Vector3[clouds.Length];
        for (int i = 0; i < clouds.Length; i++)
        {
            clouds[i] = transform.GetChild(i);
            baseScales[i] = clouds[i].localScale;
        }
    }

    private void Update()
    {
        Vector3 wind = new Vector3(windVelocity.x, 0f, windVelocity.y);
        if (wind.sqrMagnitude < 0.0001f)
            return;

        Vector3 windDir = wind.normalized;
        Vector3 delta = wind * Time.deltaTime;
        Vector3 center = transform.position;

        for (int i = 0; i < clouds.Length; i++)
        {
            Vector3 position = clouds[i].position + delta;
            float along = Vector3.Dot(position - center, windDir);
            if (along > wrapRadius)
            {
                position -= windDir * (2f * wrapRadius);
                along -= 2f * wrapRadius;
            }
            clouds[i].position = position;

            float fade = Mathf.Clamp01((wrapRadius - Mathf.Abs(along)) / fadeDistance);
            clouds[i].localScale = baseScales[i] * Mathf.SmoothStep(0f, 1f, fade);
        }
    }
}
