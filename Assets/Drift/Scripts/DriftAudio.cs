using UnityEngine;

// Engine and tyre sounds are synthesised at startup, so no audio files are needed.
[RequireComponent(typeof(DriftCar))]
public class DriftAudio : MonoBehaviour
{
    [Range(0f, 1f)] public float engineVolume = 0.35f;
    [Range(0f, 1f)] public float tyreVolume = 0.3f;

    const int Rate = 44100;
    DriftCar car;
    DriftInput input;
    AudioSource engine, tyres;

    void Start()
    {
        car = GetComponent<DriftCar>();
        input = GetComponent<DriftInput>();
        engine = Loop(EngineClip());
        tyres = Loop(TyreClip());
    }

    AudioSource Loop(AudioClip clip)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.volume = 0; s.Play();
        return s;
    }

    // One second at a 100 Hz firing frequency, which is 3000 rpm on a four cylinder.
    static AudioClip EngineClip()
    {
        var d = new float[Rate];
        var rng = new System.Random(1);
        float noise = 0;
        for (int i = 0; i < Rate; i++)
        {
            float p = 2f * Mathf.PI * 100f * i / Rate;
            noise = Mathf.Lerp(noise, (float)rng.NextDouble() * 2f - 1f, 0.08f);
            float v = Mathf.Sin(p * 0.5f) * 0.35f + Mathf.Sin(p) * 0.5f + Mathf.Sin(p * 2f + 0.6f) * 0.28f
                    + Mathf.Sin(p * 3f) * 0.16f + Mathf.Sin(p * 5f) * 0.07f
                    + noise * (0.35f + 0.35f * Mathf.Max(0, Mathf.Sin(p)));
            d[i] = (float)System.Math.Tanh(v * 1.3f) * 0.6f;
        }
        var c = AudioClip.Create("engine", Rate, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }

    // Noise through two resonant filters, crossfaded at the ends so it loops cleanly.
    static AudioClip TyreClip()
    {
        int n = Rate, fade = Rate / 10;
        var raw = new float[n + fade];
        var rng = new System.Random(2);
        float a1 = 0, a2 = 0, b1 = 0, b2 = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            float x = (float)rng.NextDouble() * 2f - 1f;
            float ya = 2f * 0.995f * Mathf.Cos(2f * Mathf.PI * 850f / Rate) * a1 - 0.990025f * a2 + x;
            float yb = 2f * 0.99f * Mathf.Cos(2f * Mathf.PI * 1350f / Rate) * b1 - 0.9801f * b2 + x;
            a2 = a1; a1 = ya; b2 = b1; b1 = yb;
            raw[i] = ya * 0.012f + yb * 0.008f;
        }
        var d = new float[n];
        System.Array.Copy(raw, d, n);
        for (int i = 0; i < fade; i++) d[i] = Mathf.Lerp(raw[n + i], raw[i], (float)i / fade);
        float peak = 0.0001f;
        foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < n; i++) d[i] *= 0.7f / peak;
        var c = AudioClip.Create("tyres", n, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }

    void Update()
    {
        engine.pitch = Mathf.Clamp(car.Rpm / 3000f, 0.3f, 2.7f);
        engine.volume = engineVolume * (0.55f + 0.45f * input.Throttle);
        float slip = car.Grounded ? car.RearSlip : 0;
        tyres.volume = Mathf.MoveTowards(tyres.volume, slip * tyreVolume, 3f * Time.deltaTime);
        tyres.pitch = 0.85f + slip * 0.3f;
    }
}
