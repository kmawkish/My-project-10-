using UnityEngine;

// The particle systems are ordinary child objects. Edit their look in the Inspector.
[RequireComponent(typeof(DriftCar))]
public class DriftSmoke : MonoBehaviour
{
    public ParticleSystem[] smoke = new ParticleSystem[2];
    public float maxRate = 45f;

    [Header("Wall scrape sparks")]
    [Min(0f)] public float scrapeMinSpeed = 2f;
    [Min(0.01f)] public float scrapeInterval = 0.055f;
    [Min(1)] public int sparksPerBurst = 5;

    DriftCar car;
    Rigidbody body;
    ParticleSystem scrapeSparks;
    float nextScrapeTime;

    void Awake()
    {
        car = GetComponent<DriftCar>();
        body = GetComponent<Rigidbody>();
        CreateScrapeSystem();
    }

    void Update()
    {
        if (car == null || smoke == null) return;
        float rate = car.Grounded && car.RearSlip > 0.1f ? car.RearSlip * maxRate : 0f;
        foreach (var s in smoke)
        {
            if (s == null) continue;
            var e = s.emission;
            e.rateOverTime = rate;
        }
    }

    void OnCollisionStay(Collision collision)
    {
        if (scrapeSparks == null || body == null || collision == null || Time.time < nextScrapeTime) return;

        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            // Ignore floors and ceilings; wall contacts have a mostly horizontal normal.
            if (Mathf.Abs(Vector3.Dot(contact.normal, Vector3.up)) > 0.45f) continue;

            Vector3 relativeVelocity = body.GetPointVelocity(contact.point);
            if (collision.rigidbody != null)
                relativeVelocity -= collision.rigidbody.GetPointVelocity(contact.point);

            Vector3 alongWall = Vector3.ProjectOnPlane(relativeVelocity, contact.normal);
            float speed = alongWall.magnitude;
            if (speed < scrapeMinSpeed) continue;

            EmitScrape(contact.point, contact.normal, alongWall, speed);
            nextScrapeTime = Time.time + scrapeInterval;
            return;
        }
    }

    void EmitScrape(Vector3 point, Vector3 normal, Vector3 alongWall, float speed)
    {
        Vector3 travel = alongWall.normalized;
        for (int i = 0; i < sparksPerBurst; i++)
        {
            Vector3 scatter = Random.insideUnitSphere * 0.16f;
            Vector3 velocity = -travel * Random.Range(1.5f, 4f)
                             + Vector3.up * Random.Range(1.2f, 3.8f)
                             + normal * Random.Range(0.5f, 2f)
                             + scatter * Mathf.Clamp(speed * 0.12f, 0.2f, 1.2f);

            var emit = new ParticleSystem.EmitParams
            {
                position = point + normal * 0.035f + scatter * 0.08f,
                velocity = velocity,
                startLifetime = Random.Range(0.22f, 0.48f),
                startSize = Random.Range(0.035f, 0.075f),
                startColor = Color.Lerp(new Color(1f, 0.25f, 0.025f), new Color(1f, 0.9f, 0.25f), Random.value)
            };
            scrapeSparks.Emit(emit, 1);
        }
    }

    void CreateScrapeSystem()
    {
        var sparkObject = new GameObject("Wall Scrape Sparks");
        sparkObject.transform.SetParent(transform, false);
        scrapeSparks = sparkObject.AddComponent<ParticleSystem>();

        var main = scrapeSparks.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 128;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
        main.startColor = new Color(1f, 0.55f, 0.08f);
        main.gravityModifier = 0.7f;

        var emission = scrapeSparks.emission;
        emission.enabled = false;
        var shape = scrapeSparks.shape;
        shape.enabled = false;

        var color = scrapeSparks.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] {
                new GradientColorKey(new Color(1f, 0.9f, 0.3f), 0f),
                new GradientColorKey(new Color(1f, 0.26f, 0.025f), 0.55f),
                new GradientColorKey(new Color(0.22f, 0.08f, 0.025f), 1f)
            },
            new[] {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.9f, 0.5f),
                new GradientAlphaKey(0f, 1f)
            });
        color.color = new ParticleSystem.MinMaxGradient(gradient);

        var size = scrapeSparks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.35f, 0.8f), new Keyframe(1f, 0f)));

        var renderer = scrapeSparks.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader != null)
        {
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            renderer.material = material;
        }
        else if (smoke != null && smoke.Length > 0 && smoke[0] != null)
        {
            renderer.sharedMaterial = smoke[0].GetComponent<ParticleSystemRenderer>()?.sharedMaterial;
        }
    }
}
