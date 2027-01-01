using UnityEngine;

/// <summary>
/// Uses WheelCollider poses for suspension and steering while a child carries wheel spin.
/// Put this on the car root. For each corner, assign the matching WheelCollider,
/// the non-spinning Knuckle/VisualHub, and its VisualSpin child containing rim and tire.
/// </summary>
[DisallowMultipleComponent]
public sealed class WheelSuspensionSync : MonoBehaviour
{
    [System.Serializable]
    public sealed class WheelCorner
    {
        public WheelCollider collider;
        public Transform visualHub;
        public Transform visualSpin;
    }

    [Header("Wheel corners: FL, FR, RL, RR")]
    public WheelCorner frontLeft = new WheelCorner();
    public WheelCorner frontRight = new WheelCorner();
    public WheelCorner rearLeft = new WheelCorner();
    public WheelCorner rearRight = new WheelCorner();

    [Header("Visual adjustments")]
    [Tooltip("Offsets the wheel pose along the car's up axis, in metres.")]
    public float rideHeightOffset;
    [Tooltip("Camber in degrees. Negative tilts the tops inward and the bottoms outward.")]
    public float wheelCamberAngle;
    [Min(0.01f)] public float tireRadius = 0.31f;
    public Rigidbody vehicleBody;

    [Header("Imported model local axes")]
    [Tooltip("These defaults match the coupe FBX: axle X, steering Z, camber Y.")]
    public Vector3 spinAxis = Vector3.right;
    public Vector3 steerAxis = Vector3.forward;
    public Vector3 camberAxis = Vector3.up;

    readonly WheelCorner[] corners = new WheelCorner[4];
    readonly Quaternion[] hubBase = new Quaternion[4];
    readonly Quaternion[] spinBase = new Quaternion[4];
    readonly float[] spinDegrees = new float[4];
    bool cached;

    DriftCar driveModel;

    void Awake()
    {
        driveModel = GetComponent<DriftCar>();
        CacheCorners();
    }

    void OnValidate()
    {
        if (tireRadius < 0.01f) tireRadius = 0.01f;
    }

    void CacheCorners()
    {
        if (cached) return;
        corners[0] = frontLeft;
        corners[1] = frontRight;
        corners[2] = rearLeft;
        corners[3] = rearRight;

        for (int i = 0; i < corners.Length; i++)
        {
            WheelCorner corner = corners[i];
            if (corner == null) continue;
            if (corner.visualHub) hubBase[i] = corner.visualHub.localRotation;
            if (corner.visualSpin) spinBase[i] = corner.visualSpin.localRotation;
        }
        cached = true;
    }

    void LateUpdate()
    {
        CacheCorners();
        for (int i = 0; i < corners.Length; i++) SyncCorner(i, corners[i]);
    }

    void SyncCorner(int index, WheelCorner corner)
    {
        if (corner == null || !corner.collider || !corner.visualHub || !corner.visualSpin)
            return;

        // GetWorldPose supplies the suspension-adjusted wheel center. Its rotation also
        // contains spin, so steering/camber are applied to the hub and spin to its child.
        Vector3 wheelPosition;
        if (corner.collider.enabled) corner.collider.GetWorldPose(out wheelPosition, out _);
        else wheelPosition = corner.collider.transform.position;
        corner.visualHub.position = wheelPosition + transform.up * rideHeightOffset;

        float side = Mathf.Sign(transform.InverseTransformPoint(corner.collider.transform.position).x);
        if (Mathf.Approximately(side, 0f)) side = index % 2 == 0 ? -1f : 1f;
        float camber = side * wheelCamberAngle;
        Quaternion steer = Quaternion.AngleAxis(corner.collider.steerAngle, steerAxis);
        Quaternion tilt = Quaternion.AngleAxis(camber, camberAxis);
        corner.visualHub.localRotation = hubBase[index] * steer * tilt;

        if (driveModel != null && !corner.collider.enabled)
            spinDegrees[index] = Mathf.Repeat(spinDegrees[index] + driveModel.WheelAngularSpeed(index) * Mathf.Rad2Deg * Time.deltaTime, 360f);
        else
        {
            float rpm = corner.collider.rpm;
        if (Mathf.Abs(rpm) < 0.5f && vehicleBody)
        {
            Vector3 forward = vehicleBody.transform.forward;
            forward = Quaternion.AngleAxis(corner.collider.steerAngle, vehicleBody.transform.up) * forward;
            float speed = Vector3.Dot(vehicleBody.GetPointVelocity(wheelPosition), forward);
            rpm = speed / (2f * Mathf.PI * tireRadius) * 60f;
        }
        spinDegrees[index] = Mathf.Repeat(spinDegrees[index] + rpm * 6f * Time.deltaTime, 360f);
        }
        corner.visualSpin.localRotation = spinBase[index] * Quaternion.AngleAxis(spinDegrees[index], spinAxis);
    }

    public void SetWheelPose(int index, Vector3 worldCenter, float steerAngle)
    {
        CacheCorners();
        if (index < 0 || index >= corners.Length || corners[index] == null || !corners[index].collider) return;
        corners[index].collider.transform.position = worldCenter;
        corners[index].collider.steerAngle = steerAngle;
    }

    public void SetCorner(int index, WheelCollider wheelCollider, Transform visualHub, Transform visualSpin)
    {
        CacheCorners();
        if (index < 0 || index >= corners.Length) return;
        WheelCorner corner = corners[index];
        corner.collider = wheelCollider;
        corner.visualHub = visualHub;
        corner.visualSpin = visualSpin;
        hubBase[index] = visualHub ? visualHub.localRotation : Quaternion.identity;
        spinBase[index] = visualSpin ? visualSpin.localRotation : Quaternion.identity;
    }
}
