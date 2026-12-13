// CameraOrbit.cs — マウスドラッグでオービット、ホイールでズーム
using UnityEngine;

public class CameraOrbit : MonoBehaviour
{
    public Transform target;
    public float distance = 13.5f;
    public float yaw = 0f;       // Y軸回転 (度)
    public float pitch = 52f;    // 俯角 (度)
    public float minDistance = 7f, maxDistance = 22f;
    public float minPitch = 18f, maxPitch = 78f;

    void Start()
    {
        if (target == null)
        {
            var t = new GameObject("CameraTarget");
            t.transform.position = new Vector3(0, 1.2f, 0); // 9層の立体盤の中心あたり
            target = t.transform;
        }
        Apply();
    }

    void LateUpdate()
    {
        // UIの上にマウスがある時は回転しない (GameManager が制御する場合はここでは判定しない)
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (Input.GetMouseButton(0) && (es == null || !es.IsPointerOverGameObject()))
        {
            yaw += Input.GetAxis("Mouse X") * 4f;
            pitch -= Input.GetAxis("Mouse Y") * 4f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
        float wheel = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(wheel) > 0.0001f)
        {
            distance -= wheel * 4f;
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
        }
        Apply();
    }

    void Apply()
    {
        if (target == null) return;
        // 球面座標でカメラ位置を決める (pitch=仰角、yaw=方位)。初期は先手側(+z)の斜め上。
        float pr = pitch * Mathf.Deg2Rad;
        float yr = yaw * Mathf.Deg2Rad;
        Vector3 offset = new Vector3(Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), Mathf.Cos(yr) * Mathf.Cos(pr)) * distance;
        transform.position = target.position + offset;
        transform.LookAt(target.position);
    }

    public void ResetView()
    {
        yaw = 0f; pitch = 52f; distance = 13.5f;
        Apply();
    }
}
