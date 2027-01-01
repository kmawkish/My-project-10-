using System;
using UnityEngine;

[RequireComponent(typeof(DriftCar))]
public class DriftScore : MonoBehaviour
{
    public float minSpeed = 25f, minAngle = 12f, maxAngle = 110f, chainGrace = 1.5f;

    [Header("Moves")]
    public float transitionPoints = 200f;
    public float wallTapPoints = 150f, bigAnglePoints = 100f, longDriftPoints = 300f;
    public float bigAngle = 60f, longDriftSeconds = 5f;
    public float crashSpeed = 5f; // speed into a wall (m/s) that ruins the drift

    public float Total { get; private set; }
    public float Chain { get; private set; }
    public int Multiplier => Mathf.Min(5, 1 + (int)(chainTime / 4f));

    // Name of the move, its points (lost points when failed) and whether it failed.
    public event Action<string, float, bool> Move;

    DriftCar car;
    float chainTime, idle, sinceDrift = 10f, held, bigTime, sinceTap = 10f;
    int side;
    bool bigDone;

    void Awake() => car = GetComponent<DriftCar>();

    // Bonuses join the current chain, so a spin loses them too.
    public void AddBonus(float points) { Chain += points; idle = 0; }
    public void AddMove(string name, float points)
    {
        AddBonus(points);
        Move?.Invoke(name, points, false);
    }
    public void Bank() { Total += Chain; Chain = chainTime = 0; }
    public void Clear() { Total = 0; Drop(); }

    void Drop()
    {
        Chain = chainTime = held = bigTime = 0;
        side = 0; bigDone = false;
    }

    void Fail(string name)
    {
        float lost = Chain;
        Drop();
        if (lost > 1f) Move?.Invoke(name, lost, true);
    }

    void FixedUpdate()
    {
        if (car.Replaying) return;
        float dt = Time.fixedDeltaTime;
        sinceTap += dt;
        if (car.SpunOut) { Fail("FAILED DRIFT"); return; }

        float a = Mathf.Abs(car.DriftAngle);
        if (car.Grounded && car.SpeedKmh > minSpeed && a > minAngle && a < maxAngle)
        {
            // Swinging from one side to the other without stopping.
            int now = car.DriftAngle > 0 ? 1 : -1;
            if (a > minAngle + 5f)
            {
                if (side != 0 && now != side && sinceDrift < 1.2f)
                {
                    bigDone = false;
                    AddMove("TRANSITION", transitionPoints);
                }
                side = now;
                sinceDrift = 0;
            }

            idle = 0;
            chainTime += dt;
            Chain += car.SpeedKmh * a * 0.02f * Multiplier * dt;

            bigTime = a > bigAngle ? bigTime + dt : 0;
            if (!bigDone && bigTime > 0.5f) { bigDone = true; AddMove("BIG ANGLE", bigAnglePoints); }
            if ((held += dt) >= longDriftSeconds) { held = 0; AddMove("LONG DRIFT", longDriftPoints); }
        }
        else
        {
            held = bigTime = 0;
            if (Chain > 0 && (idle += dt) > chainGrace)
            {
                Total += Chain;
                Drop();
            }
        }
        sinceDrift += dt;
    }

    void OnCollisionEnter(Collision c)
    {
        if (car.Replaying || c.gameObject.name == "Cone") return;
        Vector3 normal = c.GetContact(0).normal;
        if (Mathf.Abs(normal.y) > 0.5f) return; // the ground

        // Only the speed into the wall counts, so sliding along it is fine.
        float impact = Mathf.Abs(Vector3.Dot(c.relativeVelocity, normal));
        if (impact > crashSpeed) Fail("CRASH");
        else if (Chain > 0 && sinceDrift < 0.5f && sinceTap > 1f)
        {
            sinceTap = 0;
            AddMove("WALL TAP", wallTapPoints);
        }
    }
}
