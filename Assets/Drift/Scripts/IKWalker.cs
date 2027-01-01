using UnityEngine;

// Procedural walking with no animation clips: feet plant on the ground and stay there,
// step ahead of the body, and two-bone IK bends the legs and arms to reach them.
[DefaultExecutionOrder(600)]
public class IKWalker : MonoBehaviour
{
    [System.NonSerialized] public Transform rightHandTarget; // set while holding the phone

    [Header("Steps")]
    public float walkStride = 1.5f;     // metres per two steps at a stroll
    public float runStride = 2.7f;      // metres per two steps at full speed
    public float stepHeight = 0.16f;
    public float runStepHeight = 0.32f;

    [Header("Body")]
    public float lean = 10f;
    public float armReach = 0.34f;

    [Header("Blending")]
    public float startBlendSeconds = 0.35f; // how long a first step takes to grow into a full one
    public float maxDip = 0.09f;            // the hips never drop further than this
    public float maxTrail = 0.4f;           // a planted foot is never left further than this from the body

    class Foot
    {
        public Transform hip, knee, mesh;
        public Vector3 ankleLocal, meshOffset, home, position, from;
        public Quaternion hipRest, kneeRest, meshRest;
        public float yaw, fromYaw, step = 1f, startU;
        public bool swinging;
    }

    class Arm
    {
        public Transform shoulder, elbow, hand;
        public Quaternion shoulderRest, elbowRest;
    }

    readonly Foot[] feet = new Foot[2];
    readonly Arm[] arms = new Arm[2];
    readonly RaycastHit[] hits = new RaycastHit[8];
    CharacterController body;
    Transform hips, spine;
    Vector3 hipsRest;
    Quaternion spineRest;
    float phase, smoothSpeed, drop, gait, armSwing;
    bool ready, replant, walking;

    void Awake()
    {
        body = GetComponentInParent<CharacterController>();
        hips = Find("Hips");
        spine = Find("Spine");
        if (!body || !hips || !spine) { enabled = false; return; }
        hipsRest = hips.localPosition;
        spineRest = spine.localRotation;

        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            var f = feet[i] = new Foot { hip = Find("Hip" + side), knee = Find("Knee" + side) };
            f.mesh = f.knee ? f.knee.Find("Foot") : null;
            var a = arms[i] = new Arm { shoulder = Find("Shoulder" + side), elbow = Find("Elbow" + side) };
            a.hand = a.elbow ? a.elbow.Find("Hand") : null;
            if (!f.hip || !f.mesh || !a.shoulder || !a.hand) { enabled = false; return; }

            // The ankle sits straight under the knee; the foot block pokes out in front of it.
            f.ankleLocal = new Vector3(0, f.mesh.localPosition.y, 0);
            f.meshOffset = transform.InverseTransformVector(f.knee.TransformVector(new Vector3(0, 0, f.mesh.localPosition.z)));
            f.home = transform.InverseTransformPoint(f.knee.TransformPoint(f.ankleLocal));
            f.hipRest = f.hip.localRotation;
            f.kneeRest = f.knee.localRotation;
            f.meshRest = Quaternion.Inverse(transform.rotation) * f.mesh.rotation;
            a.shoulderRest = a.shoulder.localRotation;
            a.elbowRest = a.elbow.localRotation;
        }
        ready = true;
    }

    // Getting out of the car teleports the body, so start from a fresh stance.
    void OnEnable() => replant = true;

    Transform Find(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
        return null;
    }

    // World position the ankle wants when standing still.
    Vector3 Home(Foot f) => transform.TransformPoint(f.home);
    float AnkleHeight(Foot f) => f.home.y * transform.lossyScale.y;

    Vector3 Ground(Vector3 point, Foot f)
    {
        float floor = transform.position.y;
        float best = float.MaxValue, y = floor;
        var origin = new Vector3(point.x, floor + 0.6f, point.z);
        int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 1.4f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (hits[i].collider != body && hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; }
        point.y = y + AnkleHeight(f);
        return point;
    }

    void Plant()
    {
        foreach (var f in feet)
        {
            f.position = Ground(Home(f), f);
            f.yaw = transform.eulerAngles.y;
            f.step = 1f;
            f.swinging = false;
        }
        phase = smoothSpeed = drop = gait = armSwing = 0f;
        walking = false;
        replant = false;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!ready || dt <= 0f) return;
        if (replant || (feet[0].position - Home(feet[0])).sqrMagnitude > 4f) Plant();

        var velocity = body.velocity;
        velocity.y = 0;
        smoothSpeed = Mathf.Lerp(smoothSpeed, velocity.magnitude, 1f - Mathf.Exp(-9f * dt));
        float run = Mathf.InverseLerp(2f, 7.5f, smoothSpeed);

        bool moving = body.isGrounded && smoothSpeed > 0.25f;
        if (moving && !walking) StartWalking(velocity);
        else if (!moving && walking) StopWalking();
        walking = moving;
        gait = Mathf.MoveTowards(gait, moving ? 1f : 0f, dt / Mathf.Max(0.05f, startBlendSeconds));

        if (!body.isGrounded) Airborne(dt);
        else if (moving) Stride(velocity, run, dt);
        else Settle(dt);

        Pose(run, dt);
    }

    // Lead with whichever foot is further back, so the first step doesn't leave a leg behind.
    void StartWalking(Vector3 velocity)
    {
        var forward = velocity.normalized;
        float left = Vector3.Dot(feet[0].position - Home(feet[0]), forward);
        float right = Vector3.Dot(feet[1].position - Home(feet[1]), forward);
        phase = left <= right ? 0f : 0.5f;
        foreach (var f in feet) f.swinging = false;
    }

    // A foot caught mid-step carries on from where it is instead of snapping back.
    void StopWalking()
    {
        foreach (var f in feet)
        {
            if (!f.swinging && f.step >= 1f) continue;
            f.from = f.position;
            f.fromYaw = f.yaw;
            f.step = 0f;
            f.swinging = false;
        }
    }

    // Each foot swings for part of the cycle and stays locked to the ground for the rest.
    void Stride(Vector3 velocity, float run, float dt)
    {
        float stride = Mathf.Lerp(walkStride, runStride, run) * Mathf.Lerp(0.55f, 1f, gait);
        float swing = Mathf.Lerp(0.45f, 0.7f, Mathf.InverseLerp(1f, 5f, smoothSpeed));
        float cycle = stride / Mathf.Max(smoothSpeed, 0.25f);
        phase = Mathf.Repeat(phase + dt / cycle, 1f);

        for (int i = 0; i < 2; i++)
        {
            var f = feet[i];
            float p = Mathf.Repeat(phase + i * 0.5f, 1f);
            if (p < swing)
            {
                float u = p / swing;
                if (!f.swinging) { f.swinging = true; f.from = f.position; f.fromYaw = f.yaw; f.startU = Mathf.Min(u, 0.85f); }
                // Aim ahead so the body passes over the foot halfway through its time on the ground.
                float ahead = (1f - u) * swing * cycle + (1f - swing) * cycle * 0.5f;
                var target = Ground(Home(f) + velocity * ahead, f);
                // Progress is measured from where this swing began, even if that was partway through.
                f.step = Mathf.Clamp01((u - f.startU) / (1f - f.startU));
                float e = Mathf.SmoothStep(0, 1, f.step);
                float lift = Mathf.Lerp(stepHeight, runStepHeight, run) * Mathf.Lerp(0.5f, 1f, gait);
                f.position = Vector3.Lerp(f.from, target, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * lift);
                f.yaw = Mathf.LerpAngle(f.fromYaw, transform.eulerAngles.y, e);
            }
            else
            {
                f.swinging = false;
                f.step = 1f;
                // Ease onto the ground, and drag along if the body has moved too far ahead.
                var home = Home(f);
                var off = f.position - home;
                off.y = 0;
                var ground = Ground(home + Vector3.ClampMagnitude(off, maxTrail), f);
                ground.y = Mathf.MoveTowards(f.position.y, ground.y, 2.5f * dt);
                f.position = ground;
            }
        }
    }

    // Standing: shuffle a foot back under the body if it was left behind or the body turned.
    void Settle(float dt)
    {
        for (int i = 0; i < 2; i++)
        {
            var f = feet[i];
            if (f.step >= 1f)
            {
                var off = f.position - Home(f);
                off.y = 0;
                bool turned = Mathf.Abs(Mathf.DeltaAngle(f.yaw, transform.eulerAngles.y)) > 35f;
                if ((off.magnitude > 0.1f || turned) && feet[1 - i].step >= 1f) { f.from = f.position; f.fromYaw = f.yaw; f.step = 0f; }
                else continue;
            }
            f.step = Mathf.Min(1f, f.step + dt / 0.22f);
            float e = Mathf.SmoothStep(0, 1, f.step);
            f.position = Vector3.Lerp(f.from, Ground(Home(f), f), e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.08f);
            f.yaw = Mathf.LerpAngle(f.fromYaw, transform.eulerAngles.y, e);
            f.swinging = false;
        }
    }

    void Airborne(float dt)
    {
        for (int i = 0; i < 2; i++)
        {
            var f = feet[i];
            var tuck = Home(f) + Vector3.up * (i == 0 ? 0.28f : 0.14f) + transform.forward * (i == 0 ? 0.12f : -0.1f);
            f.position = Vector3.Lerp(f.position, tuck, 1f - Mathf.Exp(-18f * dt));
            f.yaw = transform.eulerAngles.y;
            f.step = 1f;
            f.swinging = false;
        }
    }

    void Pose(float run, float dt)
    {
        hips.localPosition = hipsRest;
        spine.localRotation = spineRest * Quaternion.Euler(lean * run, 0, 0);

        // Lower the hips just enough for both legs to reach their feet.
        float wanted = 0.03f * gait;
        foreach (var f in feet)
        {
            f.hip.localRotation = f.hipRest;
            f.knee.localRotation = f.kneeRest;
            if (!body.isGrounded) continue;
            float length = Vector3.Distance(f.hip.position, f.knee.position) + Vector3.Distance(f.knee.position, f.knee.TransformPoint(f.ankleLocal));
            var flat = f.position - f.hip.position;
            float height = -flat.y;
            flat.y = 0;
            float reach = Mathf.Sqrt(Mathf.Max(0.01f, length * length * 0.995f - flat.sqrMagnitude));
            wanted = Mathf.Max(wanted, Mathf.Min(maxDip, height - reach));
        }
        drop = Mathf.Lerp(drop, wanted, 1f - Mathf.Exp(-9f * dt));
        hips.position += Vector3.down * drop;

        foreach (var f in feet)
        {
            Solve(f.hip, f.knee, f.knee.TransformPoint(f.ankleLocal), f.position, transform.forward);
            var turn = Quaternion.Euler(0, f.yaw, 0);
            var toes = Quaternion.Euler(f.step < 1f ? Mathf.Sin(f.step * Mathf.PI * 2f) * -18f * gait : 0f, 0, 0);
            f.mesh.SetPositionAndRotation(
                f.knee.TransformPoint(f.ankleLocal) + turn * f.meshOffset,
                turn * toes * f.meshRest);
        }

        // Hands reach opposite to the feet.
        float split = transform.InverseTransformPoint(feet[1].position).z - transform.InverseTransformPoint(feet[0].position).z;
        armSwing = Mathf.Lerp(armSwing, split, 1f - Mathf.Exp(-14f * dt));
        for (int i = 0; i < 2; i++)
        {
            var a = arms[i];
            a.shoulder.localRotation = a.shoulderRest;
            a.elbow.localRotation = a.elbowRest;
            float side = i == 0 ? -1f : 1f;
            float swing = Mathf.Clamp(armSwing * -side, -1f, 1f);
            float length = Vector3.Distance(a.shoulder.position, a.elbow.position) + Vector3.Distance(a.elbow.position, a.hand.position);
            var hang = -transform.up * Mathf.Lerp(0.97f, 0.72f, run) + transform.right * side * 0.1f;
            var target = a.shoulder.position + hang * length
                + transform.forward * (swing * armReach * Mathf.Lerp(0.8f, 1.3f, run) + 0.14f * run);
            bool holding = i == 1 && rightHandTarget;
            Solve(a.shoulder, a.elbow, a.hand.position, holding ? rightHandTarget.position : target,
                holding ? transform.right - transform.up : -transform.forward);
        }
    }

    // Two-bone IK: put the joint on the side of the pole, then point the lower bone at the goal.
    static void Solve(Transform upper, Transform lower, Vector3 end, Vector3 goal, Vector3 pole)
    {
        Vector3 root = upper.position;
        float a = Vector3.Distance(root, lower.position);
        float b = Vector3.Distance(lower.position, end);
        Vector3 to = goal - root;
        float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.002f);
        Vector3 dir = to.normalized;
        float along = (a * a - b * b + d * d) / (2f * d);
        float out_ = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        Vector3 joint = root + dir * along + Vector3.ProjectOnPlane(pole, dir).normalized * out_;

        var endLocal = lower.InverseTransformPoint(end);
        upper.rotation = Quaternion.FromToRotation(lower.position - root, joint - root) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(lower.TransformPoint(endLocal) - lower.position, goal - lower.position) * lower.rotation;
    }
}
