using UnityEngine;
using UnityEngine.Rendering;

// First person arms. The hands grip the rim, pass the wheel hand over hand on big
// turns, and the right hand moves to the shifter for manual gear changes.
[DisallowMultipleComponent]
[DefaultExecutionOrder(60)]
public class CockpitHands : MonoBehaviour
{
    public DriftCamera cameraRig;
    public Transform steeringWheel;
    public Material characterMaterial;

    [Header("Wheel")]
    [Tooltip("Steering wheel degrees at full lock.")]
    public float wheelLock = 450f;
    [Tooltip("Fastest the wheel is shown turning, in degrees per second.")]
    public float wheelSpeed = 900f;
    public float rimRadius = 0.17f;

    [Header("Hands")]
    public float regripTime = 0.13f;
    public float regripLift = 0.06f;
    public Color gloveColour = new Color(1f, 0.54f, 0.12f);

    [Header("Arms (metres, car local)")]
    public float upperLength = 0.32f;
    public float forearmLength = 0.31f;
    [Tooltip("Right shoulder relative to the wheel centre. The left one is mirrored.")]
    public Vector3 shoulderOffset = new Vector3(0.2f, 0.05f, -0.55f);

    class Arm
    {
        public float side, home, angle, from, to, t = 1f;
        public Transform upper, forearm, elbow, hand;
    }

    DriftCar car;
    DriftInput input;
    DriftOnFoot onFoot;
    Transform armsRoot, shifter;
    Quaternion wheelRest;
    Arm left, right;
    Material glove;
    float wheel, shiftTimer, shiftBlend;
    int lastGear;

    void Awake()
    {
        car = GetComponent<DriftCar>();
        input = GetComponent<DriftInput>();
        onFoot = FindAnyObjectByType<DriftOnFoot>();
        if (!cameraRig) cameraRig = FindAnyObjectByType<DriftCamera>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (!steeringWheel && t.name == "Steering_Wheel") steeringWheel = t;
            if (t.name == "Shifter") shifter = t;
        }
        if (!car || !steeringWheel) { enabled = false; return; }

        wheelRest = steeringWheel.localRotation;
        lastGear = car.Gear;
        armsRoot = new GameObject("First Person Driver IK Arms").transform;
        armsRoot.SetParent(car.transform, false);
        glove = new Material(characterMaterial);
        glove.SetColor("_BaseColor", gloveColour);
        left = CreateArm(-1f, -70f);
        right = CreateArm(1f, 70f);
    }

    // Called when the player changes car.
    public void Use(Transform newWheel, Transform newShifter)
    {
        shifter = newShifter;
        if (!newWheel || newWheel == steeringWheel) return;
        if (steeringWheel) steeringWheel.localRotation = wheelRest;
        steeringWheel = newWheel;
        wheelRest = newWheel.localRotation;
        wheel = 0f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float previous = wheel;
        float wanted = Mathf.Clamp(car.SteerAngle / Mathf.Max(1f, car.maxSteerAngle), -1f, 1f) * wheelLock;
        wheel = Mathf.MoveTowards(wheel, wanted, wheelSpeed * dt);
        steeringWheel.localRotation = wheelRest * Quaternion.AngleAxis(wheel, Vector3.forward);

        bool visible = input && input.OnFoot ? onFoot && onFoot.seated : cameraRig && cameraRig.view == DriftCamera.View.Driver;
        if (armsRoot.gameObject.activeSelf != visible) armsRoot.gameObject.SetActive(visible);

        // The right hand visits the shifter after a manual gear change.
        if (car.Gear != lastGear && !car.automatic && shifter) shiftTimer = 0.35f;
        lastGear = car.Gear;
        shiftTimer -= dt;
        shiftBlend = Mathf.MoveTowards(shiftBlend, shiftTimer > 0f ? 1f : 0f, dt / 0.12f);

        if (dt > 0f)
        {
            float turn = wheel - previous;
            Grip(left, right, turn, dt);
            Grip(right, left, turn, dt);
        }
        if (visible)
        {
            Pose(left, 0f);
            Pose(right, Mathf.SmoothStep(0f, 1f, shiftBlend));
        }
    }

    // Hand angles are measured clockwise from the top of the wheel, as the driver sees it.
    void Grip(Arm arm, Arm other, float turn, float dt)
    {
        if (arm.t < 1f)
        {
            arm.t = Mathf.Min(1f, arm.t + dt / regripTime);
            arm.angle = Mathf.Lerp(arm.from, arm.to, Mathf.SmoothStep(0f, 1f, arm.t));
            return;
        }

        // Each hand keeps to its own half, so the arms never cross. With one hand
        // on the shifter, the other is free to travel further.
        float low = arm.side < 0f ? -160f : 15f, high = arm.side < 0f ? -15f : 160f;
        if (arm == left && shiftBlend > 0f) high = 60f;

        arm.angle += turn;
        bool otherBusy = other.t < 1f;
        float target = float.NaN;
        if (arm.angle > high) target = turn > 0f ? low + 20f : high - 20f;
        else if (arm.angle < low) target = turn < 0f ? high - 20f : low + 20f;
        // Once the wheel is calm, even at full lock, return to nine and three.
        else if (Mathf.Abs(turn) < 60f * dt && Mathf.Abs(arm.angle - arm.home) > 20f) target = arm.home;

        if (float.IsNaN(target)) return;
        if (otherBusy) { arm.angle = Mathf.Clamp(arm.angle, low, high); return; } // let the rim slide through
        arm.from = Mathf.Clamp(arm.angle, low, high);
        arm.to = target;
        arm.angle = arm.from;
        arm.t = 0f;
    }

    void Pose(Arm arm, float onShifter)
    {
        Transform c = car.transform;
        // A frame in the wheel's plane that does not spin with the wheel.
        Vector3 normal = steeringWheel.forward; // toward the driver
        Vector3 across = Vector3.ProjectOnPlane(c.right, normal).normalized;
        Vector3 up = Vector3.ProjectOnPlane(c.up, normal).normalized;
        float rad = arm.angle * Mathf.Deg2Rad;
        Vector3 outward = up * Mathf.Cos(rad) + across * Mathf.Sin(rad);
        float lift = arm.t < 1f ? Mathf.Sin(arm.t * Mathf.PI) * regripLift : 0f;

        Vector3 grip = steeringWheel.position + outward * (rimRadius + lift * 0.3f) + normal * lift;
        Quaternion rotation = Quaternion.LookRotation(normal, outward);
        if (onShifter > 0f)
        {
            Vector3 knob = shifter.TransformPoint(new Vector3(0f, 0f, 0.19f));
            grip = Vector3.Lerp(grip, knob, onShifter) + c.up * (Mathf.Sin(onShifter * Mathf.PI) * 0.05f);
            rotation = Quaternion.Slerp(rotation, Quaternion.LookRotation(-c.forward, c.up), onShifter);
        }
        arm.hand.SetPositionAndRotation(grip, rotation);

        Vector3 wrist = grip + rotation * new Vector3(0f, 0.048f, 0.07f);
        Vector3 shoulder = c.InverseTransformPoint(steeringWheel.position)
            + new Vector3(shoulderOffset.x * arm.side, shoulderOffset.y, shoulderOffset.z);
        shoulder = c.TransformPoint(shoulder);

        // Shoulders lean a little into long reaches so the wrist stays attached.
        Vector3 reach = wrist - shoulder;
        float max = upperLength + forearmLength - 0.005f;
        if (reach.magnitude > max) { shoulder = wrist - reach.normalized * max; reach = wrist - shoulder; }
        float distance = Mathf.Max(reach.magnitude, Mathf.Abs(upperLength - forearmLength) + 0.005f);
        Vector3 direction = reach.normalized;
        float along = (upperLength * upperLength - forearmLength * forearmLength + distance * distance) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        // Elbows hang down and slightly out.
        Vector3 bend = Vector3.ProjectOnPlane(c.right * (arm.side * 0.7f) - c.up, direction).normalized;
        Vector3 elbow = shoulder + direction * along + bend * height;

        Segment(arm.upper, shoulder, elbow, 0.038f);
        Segment(arm.forearm, elbow, wrist, 0.026f);
        arm.elbow.position = elbow;
    }

    Arm CreateArm(float side, float home)
    {
        var arm = new Arm { side = side, home = home, angle = home };
        string prefix = side < 0f ? "Left " : "Right ";
        arm.upper = Part(PrimitiveType.Capsule, prefix + "Upper Arm", armsRoot);
        arm.forearm = Part(PrimitiveType.Capsule, prefix + "Forearm", armsRoot);
        arm.elbow = Part(PrimitiveType.Sphere, prefix + "Elbow", armsRoot);
        arm.elbow.localScale = Vector3.one * 0.066f;

        // Hand space: x along the rim, y outward from the wheel centre, z toward the driver.
        arm.hand = new GameObject(prefix + "Hand").transform;
        arm.hand.SetParent(armsRoot, false);
        Bone(arm.hand, new Vector3(0f, 0.048f, 0.07f), new Vector3(0f, 0.037f, 0.028f), 0.023f);
        var palm = Part(PrimitiveType.Sphere, "Palm", arm.hand);
        palm.localPosition = new Vector3(0f, 0.033f, 0.012f);
        palm.localScale = new Vector3(0.096f, 0.04f, 0.072f);
        for (int i = 0; i < 4; i++)
        {
            float x = (i - 1.5f) * 0.019f;
            var knuckle = new Vector3(x, 0.031f, 0f);
            var middle = new Vector3(x, 0.014f, -0.028f);
            Bone(arm.hand, knuckle, middle, 0.0115f);
            Bone(arm.hand, middle, new Vector3(x, -0.015f, -0.024f), 0.0105f);
        }
        Bone(arm.hand, new Vector3(side * 0.032f, 0.024f, 0.034f), new Vector3(side * 0.047f, 0.002f, 0.023f), 0.012f);
        Bone(arm.hand, new Vector3(side * 0.047f, 0.002f, 0.023f), new Vector3(side * 0.044f, -0.018f, 0.008f), 0.01f);
        foreach (var piece in arm.hand.GetComponentsInChildren<Renderer>()) piece.sharedMaterial = glove;
        return arm;
    }

    void OnDestroy()
    {
        if (glove) Destroy(glove);
    }

    void Bone(Transform parent, Vector3 from, Vector3 to, float radius)
    {
        var bone = Part(PrimitiveType.Capsule, "Bone", parent);
        Vector3 delta = to - from;
        bone.localPosition = (from + to) * 0.5f;
        bone.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
        bone.localScale = new Vector3(radius * 2f, delta.magnitude * 0.5f + radius * 0.7f, radius * 2f);
    }

    static void Segment(Transform segment, Vector3 start, Vector3 end, float radius)
    {
        Vector3 delta = end - start;
        segment.SetPositionAndRotation((start + end) * 0.5f, Quaternion.FromToRotation(Vector3.up, delta.normalized));
        segment.localScale = new Vector3(radius * 2f, delta.magnitude * 0.5f + radius * 0.5f, radius * 2f);
    }

    Transform Part(PrimitiveType type, string partName, Transform parent)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(parent, false);
        var hitbox = part.GetComponent<Collider>();
        hitbox.enabled = false;
        Destroy(hitbox);
        var look = part.GetComponent<Renderer>();
        look.sharedMaterial = characterMaterial;
        look.shadowCastingMode = ShadowCastingMode.Off;
        look.receiveShadows = false;
        return part.transform;
    }
}
