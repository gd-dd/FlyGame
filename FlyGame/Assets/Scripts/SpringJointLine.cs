using UnityEngine;

public class SpringJointLine : MonoBehaviour
{
    private LineRenderer lineRenderer;
    private SpringJoint springJoint;

    [SerializeField] private float defaultWidth = 0.07f;  // 距离等于基准值时的默认线宽

    void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        springJoint = GetComponent<SpringJoint>();

        if (lineRenderer == null || springJoint == null) return;

        if (lineRenderer.material == null)
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));

        lineRenderer.positionCount = 2;
        lineRenderer.useWorldSpace = true;

        // 初始化 connectedAnchor：世界空间小球上方 1 米
        Vector3 targetWorldPos = transform.position + Vector3.up * 1f;

        if (springJoint.connectedBody != null)
        {
            // 有 connectedBody：把 connectedBody 放到目标位置，挂点归零
            springJoint.connectedBody.transform.position = targetWorldPos;
            springJoint.connectedAnchor = Vector3.zero;
        }
        else
        {
            // 无 connectedBody：锚点直接设为世界坐标
            springJoint.connectedAnchor = targetWorldPos;
        }
    }

    void Update()
    {
        if (lineRenderer == null || springJoint == null) return;

        Vector3 start = transform.TransformPoint(springJoint.anchor);
        Vector3 end;
        if (springJoint.connectedBody != null)
            end = springJoint.connectedBody.transform.TransformPoint(springJoint.connectedAnchor);
        else
            end = springJoint.connectedAnchor;

        // 计算两点距离
        float distance = Vector3.Distance(start, end);

        // 基准值 = maxDistance - minDistance
        float range = springJoint.maxDistance - springJoint.minDistance;

        // width = defaultWidth × √(range / distance)
        // 距离 = 基准值    →  width = defaultWidth
        // 距离 = 2×基准值  →  width = defaultWidth / √2
        // 距离 = 0.5×基准值 →  width = defaultWidth × √2
        float width = defaultWidth;
        if (range > 0f && distance > 0.001f)
        {
            width = defaultWidth * Mathf.Sqrt(range / distance);
        }

        lineRenderer.startWidth = width;
        lineRenderer.endWidth   = width;
        lineRenderer.SetPosition(0, start);
        lineRenderer.SetPosition(1, end);
    }
}

