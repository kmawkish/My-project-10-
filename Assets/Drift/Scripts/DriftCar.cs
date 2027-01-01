using UnityEngine;

// Raycast-suspension car with simulated wheel spin, clutch and locked rear diff.
// Wheel order: front left, front right, rear left, rear right.
[RequireComponent(typeof(Rigidbody), typeof(DriftInput))]
public class DriftCar : MonoBehaviour
{
    [Header("Wheels")]
    public Transform[] mounts = new Transform[4];
    public Transform[] visuals = new Transform[4];
    public TrailRenderer[] skidTrails = new TrailRenderer[2];
    public float wheelRadius = 0.33f;

    [Header("Suspension")]
    public float restLength = 0.35f;
    [Header("Body settling")]
    public float vehicleMass = 1100f;
    public float linearDamping = 0.45f;
    [Range(0.1f, 1f), Tooltip("Momentum retained while drifting. Lower values reduce damping only during a slide.")]
    public float driftDampingMultiplier = 0.35f;
    public float angularDamping = 0.6f;
    [Range(0.01f, 0.2f)] public float stopSpeed = 0.08f;
    [Min(0.1f), Tooltip("When grounded with all pedals released, hold the car still below this speed.")]
    public float parkingHoldSpeed = 0.65f;
    public float spring = 35000f;
    public float damper = 4000f;
    public float antiRoll = 9000f;

    [Header("Tyres")]
    public float frontGrip = 1.3f;
    public float rearGrip = 1.05f;
    [Range(-20f, 20f)] public float camber = 0f;
    public float peakSlipAngle = 8f;
    public float tyrePressure = 30f;
    public float frontToe, rearToe;
    public float peakSlipRatio = 0.1f;
    [Range(0.5f, 1f)] public float slideGrip = 0.82f;
    

    [Header("Engine and gearbox")]
    public float peakTorque = 430f;
    public float idleRpm = 1000f;
    public float redline = 7500f;
    public float engineInertia = 0.18f;
    public float clutchCapacity = 750f;
    public float[] gears = { 3.3f, 2.2f, 1.6f, 1.25f, 1.0f };
    public float reverseGear = 3.2f;
    public float finalDrive = 3.9f;
    public bool automatic = true;

    [Header("Speed limiter")]
    [Min(1f)] public float topSpeedKmh = 150f;

    [Header("Brakes and steering")]
    public float brakeTorque = 3600f;
    public float handbrakeTorque = 4500f;
    [Range(0.45f, 0.75f)] public float brakeBias = 0.64f;
    public float maxSteerAngle = 52f;
    [Range(0f, 1f)] public float counterSteerAssist = 0.7f;

    [Header("Spin assist (keyboard and controller only)")]
    public float assistAngle = 40f;
    public float spinAssist = 450f;

    // Set by garage upgrades.
    [System.NonSerialized] public float powerBoost = 1f, gripBoost = 1f, brakeBoost = 1f, steerBonus, speedBonus;

    public float Rpm => engineW * 9.5493f;
    public float SpeedKmh => body.linearVelocity.magnitude * 3.6f;
    public int Gear => gear;
    public float DriftAngle { get; private set; }
    public bool Grounded { get; private set; }
    public float RearSlip { get; private set; }
    public bool SpunOut { get; private set; }

    // Replays drive the visuals directly while physics is off.
    [System.NonSerialized] public bool Replaying;
    public float SteerAngle => steerAngle;
    public float WheelSpeed => rearW;
    public float WheelAngularSpeed(int index) => index < 2 ? frontW[Mathf.Clamp(index, 0, 1)] : rearW;
    public void Pose(float steer, float spin, float slip, float rpm)
    {
        steerAngle = steer; rearW = frontW[0] = frontW[1] = spin; RearSlip = slip; engineW = rpm / 9.5493f;
        for (int i = 0; i < 2; i++)
        {
            var m = mounts[i + 2];
            skidTrails[i].emitting = slip > 0.25f;
            skidTrails[i].transform.position = m.position - transform.up * (restLength - comp[i + 2] + wheelRadius - 0.02f);
        }
    }

    public void Teleport(Vector3 position, Quaternion rotation)
    {
        var rb = GetComponent<Rigidbody>();
        rb.linearVelocity = rb.angularVelocity = Vector3.zero;
        rb.position = position; rb.rotation = rotation;
        spawnPosition = position; spawnRotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        rearW = frontW[0] = frontW[1] = 0;
        gear = 1;
        foreach (var t in skidTrails) { t.emitting = false; t.Clear(); }
    }

    const int Substeps = 20;
    const float FrontInertia = 1.5f, RearInertia = 2.6f;

    Rigidbody body;
    DriftInput input;
    CoupeWheelRig coupeRig;
    WheelSuspensionSync wheelSync;
    float engineW, rearW, shiftTimer, steerAngle;
    readonly float[] frontW = new float[2];
    int gear = 1;

    readonly bool[] hit = new bool[4];
    readonly RaycastHit[] hits = new RaycastHit[4];
    readonly float[] load = new float[4], comp = new float[4], vx = new float[4], vy = new float[4];
    readonly Vector3[] fwd = new Vector3[4], side = new Vector3[4];
    readonly float[] fxSum = new float[4], fySum = new float[4], spinAngle = new float[4];

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        input = GetComponent<DriftInput>();
        coupeRig = GetComponentInChildren<CoupeWheelRig>(true);
        wheelSync = GetComponent<WheelSuspensionSync>();
        // Raycast suspension owns contact forces; active WheelColliders would simulate a second set of wheel forces.
        foreach (var wheelCollider in GetComponentsInChildren<WheelCollider>(true)) wheelCollider.enabled = false;
        body.mass = vehicleMass;
        body.linearDamping = linearDamping;
        body.angularDamping = angularDamping;
        body.centerOfMass = new Vector3(0f, -0.12f, 0.05f);
        body.interpolation = RigidbodyInterpolation.Interpolate;
        engineW = idleRpm / 9.5493f;
        spawnPosition = transform.position; spawnRotation = transform.rotation;
    }

    Vector3 spawnPosition;
    Quaternion spawnRotation;

    void Update()
    {
        // Drove off the edge: go back to the last spawn point.
        if (transform.position.y < -10f) Teleport(spawnPosition, spawnRotation);

        bool live = Time.timeScale > 0f;
        if (input.TakeToggleAuto() && live) automatic = !automatic;
        if (input.TakeReset() && live && !Replaying) ResetUpright();
        if (input.TakeShiftUp() && live) Shift(gear + 1);
        if (input.TakeShiftDown() && live) Shift(gear - 1);

        for (int i = 0; i < 4; i++)
        {
            float w = i < 2 ? frontW[i] : rearW;
            spinAngle[i] = (spinAngle[i] + w * Mathf.Rad2Deg * Time.deltaTime) % 360f;
            if (coupeRig == null && visuals[i] != null)
            {
                visuals[i].position = mounts[i].position - transform.up * (restLength - comp[i]);
                visuals[i].rotation = transform.rotation * Quaternion.Euler(0, (i < 2 ? steerAngle : 0) + Toe(i), 0) * Quaternion.Euler(0, 0, i % 2 == 0 ? camber : -camber) * Quaternion.Euler(spinAngle[i], 0, 0);
            }
        }
        if (wheelSync != null)
        {
            wheelSync.wheelCamberAngle = camber;
            for (int i = 0; i < 4; i++)
            {
                Vector3 wheelCenter = mounts[i].position - transform.up * (restLength - comp[i]);
                wheelSync.SetWheelPose(i, wheelCenter, (i < 2 ? steerAngle : 0f) + Toe(i));
            }
        }
        if (coupeRig != null)
        {
            coupeRig.speed = rearW * wheelRadius;
            coupeRig.steer = steerAngle;
            coupeRig.frontCamber = camber;
            coupeRig.rearCamber = camber;
            coupeRig.frontToe = frontToe;
            coupeRig.rearToe = rearToe;
        }
    }

    // Positive toe points both wheels of an axle inward.
    float Toe(int i) => (i % 2 == 0 ? 1f : -1f) * (i < 2 ? frontToe : rearToe);

    void ResetUpright()
    {
        var yaw = Quaternion.Euler(0, transform.eulerAngles.y, 0);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position += Vector3.up * 1f;
        body.rotation = yaw;
        rearW = frontW[0] = frontW[1] = 0;
        gear = 1;
        foreach (var t in skidTrails) t.Clear();
    }

    void Shift(int target)
    {
        target = Mathf.Clamp(target, -1, gears.Length);
        if (target == 0) target = gear > 0 ? -1 : 1;
        if (target == gear) return;
        if (target < 0 && Vector3.Dot(body.linearVelocity, transform.forward) > 3f) return;
        gear = target;
        shiftTimer = 0.15f;
    }

    float Ratio => (gear < 0 ? -reverseGear : gears[gear - 1]) * finalDrive;

    // Grip against normalised combined slip: rises to 1, then falls to slideGrip.
    float Curve(float s) => s < 1f ? Mathf.Sin(s * Mathf.PI * 0.5f) : Mathf.Lerp(1f, slideGrip, (s - 1f) / 2f);

    void Tyre(int i, float omega, out float fx, out float fy)
    {
        float denom = Mathf.Max(Mathf.Abs(vx[i]), 5f);
        float sx = (omega * wheelRadius - vx[i]) / denom / peakSlipRatio;
        float over = tyrePressure - 30f;
        float sy = Mathf.Atan2(vy[i], denom) * Mathf.Rad2Deg / (peakSlipAngle - over * 0.2f);
        float s = Mathf.Sqrt(sx * sx + sy * sy);
        if (s < 1e-4f) { fx = fy = 0; return; }
        float f = load[i] * (i < 2 ? frontGrip : rearGrip) * gripBoost * Curve(s) * (1f - Mathf.Abs(over) * 0.004f);
        // Camber: more side grip (best near -5 degrees), a little less drive and braking grip.
        float lean = Mathf.Clamp((camber + 5f) / 5f, -2f, 2f);
        fx = f * sx / s * (1f - Mathf.Abs(camber) * 0.006f);
        fy = -f * sy / s * (1f + 0.08f * (1f - lean * lean));
    }

    void FixedUpdate()
    {
        if (Replaying) return;
        float dt = Time.fixedDeltaTime;
        Vector3 vel = body.linearVelocity;
        Vector3 local = transform.InverseTransformDirection(vel);
        float flatSpeed = new Vector2(local.x, local.z).magnitude;
        DriftAngle = flatSpeed > 3f && local.z > -2f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;
        float driftBlend = Mathf.InverseLerp(8f, 25f, Mathf.Abs(DriftAngle));
        float dragScale = Mathf.Lerp(1f, driftDampingMultiplier, driftBlend);
        body.linearDamping = linearDamping * dragScale;

        SpunOut = flatSpeed > 5f && Mathf.Abs(Mathf.Atan2(local.x, local.z)) * Mathf.Rad2Deg > 100f;

        // Steering, with optional countersteer toward the direction of travel.
        float steerLimit = maxSteerAngle + steerBonus;
        float target = input.Steer * steerLimit;
        if (!input.UsingWheel && local.z > 3f)
            target += DriftAngle * counterSteerAssist;
        target = Mathf.Clamp(target, -steerLimit, steerLimit);
        steerAngle = input.UsingWheel ? target : Mathf.MoveTowards(steerAngle, target, 220f * dt);

        // Suspension
        for (int i = 0; i < 4; i++)
        {
            var m = mounts[i];
            hit[i] = Physics.Raycast(m.position, -transform.up, out hits[i], restLength + wheelRadius, ~0, QueryTriggerInteraction.Ignore);
            float prev = comp[i];
            comp[i] = hit[i] ? Mathf.Clamp(restLength - (hits[i].distance - wheelRadius), 0, restLength) : 0;
            load[i] = hit[i] ? Mathf.Max(0, spring * comp[i] + damper * (comp[i] - prev) / dt) : 0;
        }
        for (int a = 0; a < 4; a += 2)
        {
            float roll = (comp[a] - comp[a + 1]) * antiRoll;
            if (hit[a]) load[a] = Mathf.Max(0, load[a] + roll);
            if (hit[a + 1]) load[a + 1] = Mathf.Max(0, load[a + 1] - roll);
        }
        Grounded = hit[0] || hit[1] || hit[2] || hit[3];

        for (int i = 0; i < 4; i++)
        {
            fxSum[i] = fySum[i] = 0;
            if (!hit[i]) continue;
            var rot = transform.rotation * Quaternion.Euler(0, (i < 2 ? steerAngle : 0) + Toe(i), 0);
            fwd[i] = Vector3.ProjectOnPlane(rot * Vector3.forward, hits[i].normal).normalized;
            side[i] = Vector3.Cross(hits[i].normal, fwd[i]);
            Vector3 v = body.GetPointVelocity(hits[i].point);
            vx[i] = Vector3.Dot(v, fwd[i]);
            vy[i] = Vector3.Dot(v, side[i]);
        }

        // Pedals. In automatic, holding brake at a standstill selects reverse.
        float throttle = input.Throttle, brake = input.Brake;
        if (automatic)
        {
            if (gear > 0 && brake > 0.3f && throttle < 0.1f && local.z < 0.8f) Shift(-1);
            else if (gear < 0 && throttle > 0.3f && local.z > -0.8f) Shift(1);
            if (gear < 0) { float t = throttle; throttle = brake; brake = t; }
            else if (shiftTimer <= 0)
            {
                if (throttle > 0.15f && flatSpeed > 8f && Rpm > 6000f && gear < gears.Length) Shift(gear + 1);
                else if (Rpm < 2800f && gear > 1) Shift(gear - 1);
            }
        }
        shiftTimer -= dt;

        float bite = Mathf.Clamp01((Rpm - 1200f) / 1800f);
        if (flatSpeed > 8f) bite = 1f;
        float engage = bite * (1f - input.Clutch);
        if (shiftTimer > 0 || input.Handbrake > 0.5f) engage = 0;

        float h = dt / Substeps;
        float ratio = Ratio;
        for (int s = 0; s < Substeps; s++)
        {
            float rpm = Rpm;
            float curve = Mathf.Lerp(0.65f, 1f, Mathf.Sin(Mathf.Clamp01(rpm / redline) * Mathf.PI * 0.75f));
            float engine = rpm < redline ? throttle * peakTorque * powerBoost * curve : 0;
            engine -= (1f - throttle) * (15f + rpm * 0.008f);

            engineW += engine / engineInertia * h;
            float sync = (engineW - rearW * ratio) / (h * (1f / engineInertia + ratio * ratio / RearInertia));
            float clutch = Mathf.Clamp(sync, -clutchCapacity * powerBoost * engage, clutchCapacity * powerBoost * engage);
            engineW -= clutch / engineInertia * h;
            engineW = Mathf.Max(engineW, idleRpm / 9.5493f);

            float rearTorque = clutch * ratio;
            for (int i = 0; i < 4; i++)
            {
                float w = i < 2 ? frontW[i] : rearW;
                float fx = 0, fy = 0;
                if (hit[i]) Tyre(i, w, out fx, out fy);
                fxSum[i] += fx; fySum[i] += fy;
                if (i < 2)
                {
                    frontW[i] -= fx * wheelRadius / FrontInertia * h;
                    frontW[i] = Mathf.MoveTowards(frontW[i], 0, brake * brakeTorque * brakeBoost * brakeBias * 0.5f / FrontInertia * h);
                }
                else rearTorque -= fx * wheelRadius;
            }
            rearW += rearTorque / RearInertia * h;
            rearW = Mathf.MoveTowards(rearW, 0, (brake * brakeTorque * brakeBoost * (1f - brakeBias) + input.Handbrake * handbrakeTorque) / RearInertia * h);
        }

        for (int i = 0; i < 4; i++)
        {
            if (!hit[i]) continue;
            body.AddForceAtPosition(transform.up * load[i], mounts[i].position);

            // Front tyres supply steering and braking force. Rear lateral force remains
            // slip-based, while rear drive force is applied below from available grip.
            Vector3 f = (side[i] * fySum[i] + (i < 2 ? fwd[i] * fxSum[i] : Vector3.zero)) / Substeps;
            body.AddForceAtPosition(f, hits[i].point + transform.up * 0.25f);
        }

        float rearLoad = (hit[2] ? load[2] : 0f) + (hit[3] ? load[3] : 0f);
        if (rearLoad > 0f)
        {
            float staticRearLoad = body.mass * Mathf.Abs(Physics.gravity.y) * 0.75f;
            float tractionLimit = Mathf.Max(rearLoad, staticRearLoad) * rearGrip * gripBoost;
            float driveForce = throttle * peakTorque * powerBoost * Mathf.Abs(Ratio) / wheelRadius * Mathf.Sign(Ratio);
            float speedLimit = (topSpeedKmh + speedBonus) / 3.6f;
            float forwardSpeed = Vector3.Dot(body.linearVelocity, transform.forward);
            if (topSpeedKmh > 0f && forwardSpeed >= speedLimit) driveForce = 0f;
            float brakeForce = (brake * brakeTorque * brakeBoost * (1f - brakeBias) + input.Handbrake * handbrakeTorque) / wheelRadius;
            // Brakes oppose motion and never push harder than it takes to stop.
            float brakeApplied = Mathf.Abs(local.z) > 0.02f
                ? -Mathf.Sign(local.z) * Mathf.Min(brakeForce, body.mass * Mathf.Abs(local.z) / dt)
                : -Mathf.Sign(driveForce) * Mathf.Min(brakeForce, Mathf.Abs(driveForce));
            float longitudinalForce = Mathf.Clamp(driveForce + brakeApplied, -tractionLimit, tractionLimit);
            body.AddForce(transform.forward * longitudinalForce, ForceMode.Force);
        }
        body.AddForce(-vel * vel.magnitude * 0.45f * dragScale);

        float over = Mathf.Abs(DriftAngle) - assistAngle;
        if (!input.UsingWheel && Grounded && over > 0f && input.Handbrake < 0.5f)
        {
            float dir = Mathf.Sign(DriftAngle);
            float yaw = body.angularVelocity.y;
            float damping = yaw * dir < 0f ? -yaw * spinAssist * 6.7f : 0f;
            body.AddTorque(Vector3.up * (dir * over * spinAssist + damping));
        }

        float slip = 0;
        for (int w = 2; w < 4; w++)
            if (hit[w]) slip = Mathf.Max(slip, (Mathf.Abs(vy[w]) - 2f) / 8f, (Mathf.Abs(rearW * wheelRadius - vx[w]) - 3f) / 10f);
        RearSlip = Mathf.Clamp01(slip);

        for (int i = 0; i < 2; i++)
        {
            int w = i + 2;
            bool slide = hit[w] && (Mathf.Abs(vy[w]) > 3f || Mathf.Abs(rearW * wheelRadius - vx[w]) > 4f);
            skidTrails[i].emitting = slide;
            if (hit[w]) skidTrails[i].transform.position = hits[w].point + hits[w].normal * 0.02f;
        }

        // Hold the car still when nobody is driving it, or when every pedal is released.
        bool unattended = input.OnFoot || input.Locked;
        bool released = input.Throttle < 0.01f && input.Brake < 0.01f && input.Handbrake < 0.01f;
        float holdBelow = input.OnFoot ? 3f : parkingHoldSpeed;
        if (Grounded && (unattended || released) && flatSpeed < holdBelow)
        {
            // Vertical motion is kept so the suspension can still settle.
            body.linearVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
            body.angularVelocity = new Vector3(body.angularVelocity.x, 0f, body.angularVelocity.z);
            rearW = frontW[0] = frontW[1] = 0f;
        }
        if (topSpeedKmh > 0f)
        {
            float maxSpeed = (topSpeedKmh + speedBonus) / 3.6f;
            float currentSpeed = body.linearVelocity.magnitude;
            if (currentSpeed > maxSpeed) body.linearVelocity = body.linearVelocity.normalized * maxSpeed;
        }
    }
}
