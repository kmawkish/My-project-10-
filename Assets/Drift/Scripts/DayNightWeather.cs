using UnityEngine;
using UnityEngine.Rendering;

// Day/night cycle with changing weather. Indoors (menu showroom and garage) keeps the original lighting.
public class DayNightWeather : MonoBehaviour
{
    public enum Weather { Auto, Clear, Cloudy, Rain }

    public Light sun;
    public RainOnLens lens;
    public Material rainMaterial;
    public Material skyMaterial;
    public Renderer asphalt;

    [Header("Time")]
    [Range(0, 24)] public float timeOfDay = 14f;
    public float minutesPerDay = 10f;

    [Header("Weather")]
    public Weather weather = Weather.Auto;
    public float changeSeconds = 8f;

    Weather current = Weather.Clear;
    float timer, clouds, rain;
    ParticleSystem streaks;
    Material sky, wet;

    // Lighting as the scene was authored, restored indoors.
    Quaternion sunRotation;
    Color sunColour, skyColour, equator, ground, fogColour;
    float sunIntensity, ambientIntensity, reflections, fogDensity;
    AmbientMode ambientMode;
    Material originalSky;
    FogMode fogMode;
    bool fog;

    public string Condition => rain > 0.3f ? "Rain" : clouds > 0.3f ? "Cloudy" : "Clear";

    static readonly int SeaDim = Shader.PropertyToID("_SeaDim");

    void Start()
    {
        sunRotation = sun.transform.rotation;
        sunColour = sun.color;
        sunIntensity = sun.intensity;
        ambientMode = RenderSettings.ambientMode;
        skyColour = RenderSettings.ambientSkyColor;
        equator = RenderSettings.ambientEquatorColor;
        ground = RenderSettings.ambientGroundColor;
        ambientIntensity = RenderSettings.ambientIntensity;
        reflections = RenderSettings.reflectionIntensity;
        fog = RenderSettings.fog;
        fogColour = RenderSettings.fogColor;
        fogDensity = RenderSettings.fogDensity;
        fogMode = RenderSettings.fogMode;
        originalSky = RenderSettings.skybox;
        if (skyMaterial) sky = new Material(skyMaterial);
        if (asphalt) wet = asphalt.material;
        streaks = MakeRain();
        timer = Random.Range(45f, 90f);
    }

    ParticleSystem MakeRain()
    {
        var go = new GameObject("Rain");
        go.transform.SetParent(transform, false);
        var p = go.AddComponent<ParticleSystem>();
        p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = p.main;
        main.startSpeed = 0f;
        main.startLifetime = 0.9f;
        main.startSize = 0.025f;
        main.maxParticles = 3500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = p.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(36f, 1f, 36f);
        var fall = p.velocityOverLifetime;
        fall.enabled = true;
        fall.space = ParticleSystemSimulationSpace.World;
        fall.x = new ParticleSystem.MinMaxCurve(1.5f, 1.5f);
        fall.y = new ParticleSystem.MinMaxCurve(-20f, -17f);
        fall.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var emission = p.emission;
        emission.rateOverTime = 0f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = rainMaterial;
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1f;
        r.shadowCastingMode = ShadowCastingMode.Off;
        p.Play();
        return p;
    }

    void Update()
    {
        var cam = Camera.main;
        if (!cam) return;
        float dt = Time.deltaTime;
        timeOfDay = Mathf.Repeat(timeOfDay + dt * 24f / Mathf.Max(0.1f, minutesPerDay * 60f), 24f);

        if (weather != Weather.Auto) current = weather;
        else if ((timer -= dt) <= 0f)
        {
            // Clouds always roll in before rain and linger after it.
            if (current == Weather.Cloudy) current = Random.value < 0.6f ? Weather.Rain : Weather.Clear;
            else current = Weather.Cloudy;
            timer = current == Weather.Clear ? Random.Range(60f, 150f) : current == Weather.Rain ? Random.Range(45f, 100f) : Random.Range(20f, 45f);
        }
        float step = dt / Mathf.Max(0.1f, changeSeconds);
        clouds = Mathf.MoveTowards(clouds, current == Weather.Clear ? 0f : current == Weather.Cloudy ? 0.65f : 1f, step);
        rain = Mathf.MoveTowards(rain, current == Weather.Rain && clouds > 0.7f ? 1f : 0f, step);

        var at = cam.transform.position;
        bool outdoors = Mathf.Abs(at.x) < 250f && at.y < 100f;

        var emission = streaks.emission;
        emission.rateOverTime = outdoors ? 3200f * rain : 0f;
        streaks.transform.position = at + Vector3.up * 11f + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 9f;
        if (lens)
        {
            // Looking up catches more water than looking down.
            lens.amount = outdoors ? rain * Mathf.Lerp(0.6f, 1.3f, Mathf.InverseLerp(-0.5f, 0.6f, cam.transform.forward.y)) : 0f;
        }
        if (wet) wet.SetFloat("_Smoothness", Mathf.Lerp(0.12f, 0.62f, rain));

        if (outdoors) Outdoors();
        else Indoors();
    }

    void Outdoors()
    {
        // 6:00 sunrise, 12:00 overhead, 18:00 sunset.
        float height = Mathf.Sin((timeOfDay - 6f) / 24f * Mathf.PI * 2f);
        float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, 0.25f, height));
        float dusk = Mathf.Clamp01(1f - Mathf.Abs(height) * 3.2f) * (1f - clouds);
        float overcast = 1f - clouds * 0.6f;

        // At night the same light becomes the moon.
        float angle = (timeOfDay - 6f) * 15f;
        if (height < 0f) angle -= 180f;
        sun.transform.rotation = Quaternion.Euler(Mathf.Clamp(angle > 90f ? 180f - angle : angle, 6f, 80f), angle > 90f ? 140f : -40f, 0f);
        var daylight = Color.Lerp(new Color(1f, 0.96f, 0.88f), new Color(1f, 0.55f, 0.28f), dusk);
        sun.color = Color.Lerp(new Color(0.55f, 0.68f, 1f), daylight, day);
        sun.intensity = Mathf.Lerp(0.3f, sunIntensity, day) * (1f - clouds * 0.45f);

        RenderSettings.ambientMode = AmbientMode.Trilight;
        var top = Color.Lerp(new Color(0.09f, 0.12f, 0.22f), new Color(0.55f, 0.66f, 0.82f), day) * Mathf.Lerp(1f, 1.1f, clouds);
        var side = Color.Lerp(new Color(0.08f, 0.1f, 0.17f), new Color(0.5f, 0.52f, 0.55f), day);
        side = Color.Lerp(side, new Color(0.6f, 0.36f, 0.27f), dusk * 0.6f);
        RenderSettings.ambientSkyColor = top;
        RenderSettings.ambientEquatorColor = side;
        RenderSettings.ambientGroundColor = side * 0.55f;
        RenderSettings.reflectionIntensity = Mathf.Lerp(0.15f, 1f, day) * overcast;

        if (sky)
        {
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            var zenith = Color.Lerp(new Color(0.015f, 0.025f, 0.07f), new Color(0.24f, 0.44f, 0.76f), day);
            var horizon = Color.Lerp(new Color(0.05f, 0.07f, 0.14f), new Color(0.68f, 0.77f, 0.86f), day);
            sky.SetColor("_Top", zenith);
            sky.SetColor("_Horizon", Color.Lerp(horizon, new Color(0.95f, 0.52f, 0.3f), dusk));
            sky.SetColor("_CloudColor", Color.Lerp(new Color(0.06f, 0.07f, 0.11f), Color.Lerp(new Color(0.93f, 0.94f, 0.96f), new Color(0.45f, 0.48f, 0.53f), rain), day));
            sky.SetColor("_SunColor", sun.color);
            sky.SetVector("_SunDirection", -sun.transform.forward);
            sky.SetFloat("_Clouds", Mathf.Lerp(0.2f, 1f, clouds));
            sky.SetFloat("_Stars", 1f - day);
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        var haze = Color.Lerp(new Color(0.04f, 0.055f, 0.1f), new Color(0.66f, 0.72f, 0.78f), day) * Mathf.Lerp(1f, 0.75f, clouds);
        haze.a = 1f;
        RenderSettings.fogColor = Color.Lerp(haze, new Color(0.8f, 0.45f, 0.3f), dusk * 0.5f);
        RenderSettings.fogDensity = Mathf.Lerp(0.001f, 0.0048f, clouds * 0.3f + rain * 0.7f);

        // The sea shader is unlit, so it is dimmed by hand.
        float light = Mathf.Lerp(0.2f, 1f, day) * Mathf.Lerp(1f, 0.75f, clouds);
        Shader.SetGlobalVector(SeaDim, new Vector4(1f - light, 1f - light, 1f - Mathf.Min(1f, light * 1.15f), 0f));
    }

    void Indoors()
    {
        sun.transform.rotation = sunRotation;
        sun.color = sunColour;
        sun.intensity = sunIntensity;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.ambientSkyColor = skyColour;
        RenderSettings.ambientEquatorColor = equator;
        RenderSettings.ambientGroundColor = ground;
        RenderSettings.ambientIntensity = ambientIntensity;
        RenderSettings.reflectionIntensity = reflections;
        RenderSettings.skybox = originalSky;
        RenderSettings.fog = fog;
        RenderSettings.fogColor = fogColour;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogMode = fogMode;
        Shader.SetGlobalVector(SeaDim, Vector4.zero);
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(SeaDim, Vector4.zero);
        if (sky) RenderSettings.skybox = originalSky;
    }
}
