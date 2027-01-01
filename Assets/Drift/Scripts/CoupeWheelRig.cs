using UnityEngine;

// Add to Coupe_Root. Visual tuning only (no physics).
public class CoupeWheelRig : MonoBehaviour
{
    [Header("Degrees (negative camber = top of tyre tilts inward)")]
    [Range(-10, 5)] public float frontCamber = -2f;
    [Range(-10, 5)] public float rearCamber = -1.5f;
    [Range(-5, 5)] public float frontToe;
    [Range(-5, 5)] public float rearToe;
    [Range(-35, 35)] public float steer;

    [Header("Metres")]
    [Range(-0.03f, 0.08f)] public float frontTrackOffset; // per wheel, + is outward
    [Range(-0.03f, 0.08f)] public float rearTrackOffset;
    [Range(-0.05f, 0.05f)] public float rideHeight;

    [Header("Animation")]
    public float speed; // metres per second
    [Range(0, 60)] public float hoodOpen;
    [Range(0, 70)] public float trunkOpen;
    [Header("Cabin")]
    public float steeringRatio = 10f; // wheel degrees per degree of road-wheel steer
    [Range(0, 1)] public float handbrake;
    public float handbrakeAngle = 25f;
    [Range(-12, 12)] public float shifterPitch;
    [Range(-12, 12)] public float shifterRoll;
    const float Radius = 0.31f;

    class Part { public Transform t; public Vector3 pos; public Quaternion rot; }
    Part[] wheels, knuckles, tires, rims, shell, lids, controls;
    float spin;

    static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

    void Awake() => Initialize();

    public void Initialize()
    {
        if (wheels != null) return;
        wheels = Corner("Wheel_");
        knuckles = Corner("Knuckle_");
        tires = Corner("Tire_");
        rims = Corner("Rim_");
        shell = Cache("Body_Main", "Glass", "Interior", "Bumper_Front", "Bumper_Rear", "Hood", "Trunk",
                      "Steering_Wheel", "Shifter", "Handbrake", "License_Plate", "Exhaust_Tip");
        lids = Cache("Hood", "Trunk");
        controls = Cache("Steering_Wheel", "Shifter", "Handbrake");
    }

    Part[] Corner(string prefix) => Cache(System.Array.ConvertAll(Corners, c => prefix + c));

    Part[] Cache(params string[] names)
    {
        var all = GetComponentsInChildren<Transform>(true);
        var parts = new Part[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            var t = System.Array.Find(all, x => x.name == names[i]);
            if (t == null) { Debug.LogError("Missing part: " + names[i], this); enabled = false; continue; }
            parts[i] = new Part { t = t, pos = t.localPosition, rot = t.localRotation };
        }
        return parts;
    }

    public Transform WheelAnchor(int index)
    {
        Initialize();
        return wheels != null && index >= 0 && index < wheels.Length ? wheels[index]?.t : null;
    }

    // For in-game UI sliders
    public void SetFrontCamber(float v) => frontCamber = v;
    public void SetRearCamber(float v) => rearCamber = v;
    public void SetRideHeight(float v) => rideHeight = v;

    public void SetHandbrake(float v) => handbrake = Mathf.Clamp01(v);

    void LateUpdate()
    {
        spin = Mathf.Repeat(spin + speed / Radius * Mathf.Rad2Deg * Time.deltaTime, 360f);
        var roll = Quaternion.AngleAxis(spin, Vector3.right);

        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            var w = wheels[i];
            float side = Mathf.Sign(w.pos.x); // +1 right, -1 left
            float camber = front ? frontCamber : rearCamber;
            float yaw = -side * (front ? frontToe : rearToe) + (front ? steer : 0f);

            w.t.localPosition = w.pos + Vector3.right * side * (front ? frontTrackOffset : rearTrackOffset);
            // FBX keeps Blender axes below the model root: local Z is up, local Y is fore/aft.
            knuckles[i].t.localRotation = Quaternion.AngleAxis(yaw, Vector3.forward)
                                        * Quaternion.AngleAxis(-side * camber, Vector3.up)
                                        * knuckles[i].rot;
            tires[i].t.localRotation = roll * tires[i].rot;
            rims[i].t.localRotation = roll * rims[i].rot;
        }

        foreach (var p in shell) p.t.localPosition = p.pos + Vector3.up * rideHeight;

        // steering wheel turns on its own tilted local Y axis
        controls[0].t.localRotation = controls[0].rot * Quaternion.AngleAxis(steer * steeringRatio, Vector3.forward);
        controls[1].t.localRotation = Quaternion.Euler(shifterPitch, 0f, shifterRoll) * controls[1].rot;
        controls[2].t.localRotation = Quaternion.AngleAxis(-handbrake * handbrakeAngle, Vector3.right) * controls[2].rot;

        // hood hinges at its rear edge, trunk at its front edge
        lids[0].t.localRotation = Quaternion.AngleAxis(-hoodOpen, Vector3.right) * lids[0].rot;
        lids[1].t.localRotation = Quaternion.AngleAxis(trunkOpen, Vector3.right) * lids[1].rot;
    }
}
