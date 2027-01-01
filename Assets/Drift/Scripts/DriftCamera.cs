using UnityEngine;
using UnityEngine.InputSystem;

// Chase, hood and first person views. C cycles between them.
public class DriftCamera : MonoBehaviour
{
    public enum View { Chase, Hood, Driver }

    public Rigidbody target;

    [Header("Chase")]
    public float distance = 6f;
    public float height = 2.2f, lookHeight = 0.6f, turnSpeed = 4f;
    [Range(0f, 1f)] public float velocityBias = 0.55f;

    [Header("Hood and first person (car local position)")]
    public Vector3 hoodPosition = new Vector3(0f, 0.62f, 0.75f);
    public Vector3 driverPosition = new Vector3(0f, 0.82f, -0.2f);
    public Transform driverAnchor;
    public float hoodFov = 68f, driverFov = 82f;

    public View view;

    Camera lens;
    float yaw, chaseFov, chaseNear;

    void Awake()
    {
        lens = GetComponent<Camera>();
        chaseFov = lens.fieldOfView;
        chaseNear = lens.nearClipPlane;
        lens.nearClipPlane = 0.025f;
        if (!driverAnchor)
            foreach (var t in target.GetComponentsInChildren<Transform>(true))
                if (t.name == "Steering_Wheel") { driverAnchor = t; break; }
        view = (View)Mathf.Clamp(PlayerPrefs.GetInt("drift.view", 0), 0, 2);
    }

    void Start() => Snap();

    public void Snap() => yaw = target.transform.eulerAngles.y;

    // Menus, photo mode and walking use the normal lens.
    void OnDisable()
    {
        if (lens) lens.nearClipPlane = chaseNear;
    }

    void LateUpdate()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.cKey.wasPressedThisFrame && Time.timeScale > 0f && !PhoneSystem.IsOpen)
        {
            view = (View)(((int)view + 1) % 3);
            PlayerPrefs.SetInt("drift.view", (int)view);
            Snap();
        }
        Place();
    }

    public void Place()
    {
        var car = target.transform;
        lens.fieldOfView = view == View.Hood ? hoodFov : view == View.Driver ? driverFov : chaseFov;
        lens.nearClipPlane = view == View.Chase ? chaseNear : 0.025f;

        if (view == View.Driver && driverAnchor)
        {
            Vector3 eye = driverAnchor.position - car.forward * 0.56f + car.up * 0.28f;
            transform.SetPositionAndRotation(eye, Quaternion.LookRotation(car.forward + car.up * 0.015f, car.up));
            return;
        }
        if (view != View.Chase)
        {
            transform.SetPositionAndRotation(car.TransformPoint(view == View.Hood ? hoodPosition : driverPosition), car.rotation);
            return;
        }

        float wanted = car.eulerAngles.y;
        Vector3 v = target.linearVelocity; v.y = 0;
        if (v.magnitude > 4f && Vector3.Dot(v, car.forward) > 0)
            wanted = Mathf.LerpAngle(wanted, Quaternion.LookRotation(v).eulerAngles.y, velocityBias);
        yaw = Mathf.LerpAngle(yaw, wanted, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
        Vector3 p = car.position;
        transform.position = p + Quaternion.Euler(0, yaw, 0) * new Vector3(0, height, -distance);
        transform.LookAt(p + Vector3.up * lookHeight);
    }
}
