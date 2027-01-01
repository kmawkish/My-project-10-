using UnityEngine;

// A scoring marker on the track. Move, resize and recolour it freely.
// Apex markers are scored with the nose of the car, sweep markers with the tail.
public class DriftZone : MonoBehaviour
{
    public enum Kind { Apex, Sweep }

    public Kind kind;
    public float radius = 2.5f;
    public float points = 300f;
    public float cooldown = 8f;
    public LineRenderer ring;

    float ready, hitAt = -10f;
    MaterialPropertyBlock block;
    int shownState = -1; // 0 ready, 1 just hit, 2 cooling down
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public float Check(DriftCar car)
    {
        if (Time.time < ready || !car.Grounded || car.SpeedKmh < 30f) return 0;
        float angle = Mathf.Abs(car.DriftAngle);
        if (angle < 15f || angle > 100f) return 0;
        Vector3 end = car.transform.position + car.transform.forward * (kind == Kind.Apex ? 1.8f : -1.8f);
        Vector3 d = end - transform.position; d.y = 0;
        if (d.magnitude > radius) return 0;
        ready = Time.time + cooldown; hitAt = Time.time;
        return points * (0.5f + angle / 90f) * (1.3f - 0.6f * d.magnitude / radius);
    }

    public void Rearm() { ready = 0; hitAt = -10f; }

    void OnValidate()
    {
        if (!ring) return;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2 / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius);
        }
    }

    void Update()
    {
        if (!ring) return;
        int state = Time.time - hitAt < 0.5f ? 1 : Time.time < ready ? 2 : 0;
        if (state == shownState) return;
        shownState = state;
        // A ready ring uses its plain material, so it can still be batched.
        if (state == 0) { ring.SetPropertyBlock(null); return; }
        if (block == null) block = new MaterialPropertyBlock();
        block.SetColor(BaseColor, state == 1 ? Color.white : ring.sharedMaterial.GetColor(BaseColor) * 0.35f);
        ring.SetPropertyBlock(block);
    }
}
