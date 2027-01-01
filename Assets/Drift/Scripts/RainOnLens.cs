using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// Water droplets on the camera. Each one is a real bead-shaped mesh held just in front of the lens.
// The drops live in a fixed pool, so nothing is created or destroyed while it rains.
public class RainOnLens : MonoBehaviour
{
    public Material dropMaterial;
    [Range(0, 1)] public float amount;          // set by the weather
    public float dropsPerSecond = 22f;
    public float smallestSize = 0.008f;         // fraction of screen height
    public float biggestSize = 0.038f;

    struct Drop
    {
        public Vector2 at, speed;               // viewport position
        public float size, age, life, stretch, trail, roll;
        public int shape;
        public bool alive, runner;
    }

    const int Max = 160;
    const float Distance = 0.5f;
    readonly Drop[] drops = new Drop[Max];
    readonly Mesh[] shapes = new Mesh[5];
    DropPass pass;
    float spawn;
    Vector3 lastCamera;

    void OnEnable()
    {
        for (int i = 0; i < shapes.Length; i++) shapes[i] = Bead(i);
        pass = new DropPass(this) { renderPassEvent = RenderPassEvent.AfterRenderingTransparents, requiresIntermediateTexture = true };
        RenderPipelineManager.beginCameraRendering += Queue;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Queue;
        foreach (var m in shapes) Destroy(m);
        System.Array.Clear(drops, 0, drops.Length);
    }

    void Queue(ScriptableRenderContext context, Camera cam)
    {
        if (!dropMaterial || cam != Camera.main) return;
        foreach (var d in drops)
            if (d.alive) { cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass); return; }
    }

    // A domed bead with a slightly lopsided outline, rounder at the bottom and pulled in at the top.
    static Mesh Bead(int seed)
    {
        const int rings = 10, around = 28;
        var v = new Vector3[rings * around + 1];
        var uv = new Vector2[v.Length];
        var tris = new int[around * 3 + (rings - 1) * around * 6];
        float offset = seed * 17.3f;
        v[0] = new Vector3(0, 0, -0.62f);
        for (int r = 1; r <= rings; r++)
            for (int a = 0; a < around; a++)
            {
                float t = r / (float)rings, angle = a * Mathf.PI * 2f / around;
                float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                float wobble = 1f + (Mathf.PerlinNoise(offset + c * 1.3f, offset + s * 1.3f) - 0.5f) * 0.42f;
                float x = c * wobble * (1f - 0.18f * Mathf.Max(0, s));
                float y = s * wobble * (s > 0 ? 1.18f : 0.94f);
                int i = 1 + (r - 1) * around + a;
                // Height of a drop held by surface tension: flat on top, steep at the rim.
                v[i] = new Vector3(x * t, y * t, -0.62f * Mathf.Sqrt(Mathf.Max(0, 1f - t * t)));
                uv[i] = new Vector2(t, 0);
            }
        int k = 0;
        for (int a = 0; a < around; a++) { tris[k++] = 0; tris[k++] = 1 + (a + 1) % around; tris[k++] = 1 + a; }
        for (int r = 0; r < rings - 1; r++)
            for (int a = 0; a < around; a++)
            {
                int i = 1 + r * around + a, j = 1 + r * around + (a + 1) % around;
                tris[k++] = i; tris[k++] = j; tris[k++] = i + around;
                tris[k++] = j; tris[k++] = j + around; tris[k++] = i + around;
            }
        var mesh = new Mesh { name = "RainBead" + seed, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = v;
        mesh.uv = uv;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        // Make sure the dome's normals point out towards the viewer.
        var n = mesh.normals;
        if (n[0].z > 0) for (int i = 0; i < n.Length; i++) n[i] = -n[i];
        mesh.normals = n;
        return mesh;
    }

    void Add(Vector2 at, float size, float life, bool runner)
    {
        for (int i = 0; i < Max; i++)
        {
            if (drops[i].alive) continue;
            drops[i] = new Drop
            {
                alive = true, runner = runner, at = at, size = size, life = life,
                shape = Random.Range(0, shapes.Length), stretch = 1f, roll = Random.Range(-12f, 12f),
                speed = runner ? new Vector2(Random.Range(-0.01f, 0.01f), -Random.Range(0.05f, 0.16f)) : Vector2.zero
            };
            return;
        }
    }

    void Update()
    {
        var cam = Camera.main;
        if (!cam) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Driving fast pushes water outwards across the lens. Camera cuts are ignored.
        float wind = Vector3.Distance(cam.transform.position, lastCamera) / dt;
        lastCamera = cam.transform.position;
        if (wind > 120f) { wind = 0f; System.Array.Clear(drops, 0, drops.Length); }
        float push = Mathf.InverseLerp(6f, 35f, wind);

        spawn += dropsPerSecond * amount * (1f + push) * dt;
        while (spawn >= 1f)
        {
            spawn -= 1f;
            float r = Random.value;
            bool runner = r > 0.9f;
            float size = Mathf.Lerp(smallestSize, biggestSize, runner ? Random.Range(0.45f, 1f) : r * r);
            Add(new Vector2(Random.value, Random.value), size, Random.Range(1.5f, 5f), runner);
        }

        for (int i = 0; i < Max; i++)
        {
            if (!drops[i].alive) continue;
            var d = drops[i];
            d.age += dt;
            var move = d.speed;
            // Runners stick and slip their way down the glass.
            if (d.runner) move *= Mathf.PerlinNoise(i * 3.1f, Time.time * 2.2f) * 2f;
            move += (d.at - new Vector2(0.5f, 0.5f)) * (push * 0.55f * Mathf.InverseLerp(smallestSize, biggestSize, d.size));
            d.at += move * dt;
            d.stretch = Mathf.Lerp(d.stretch, 1f + Mathf.Min(move.magnitude * 3f, 0.7f), 1f - Mathf.Exp(-8f * dt));
            d.roll = move.sqrMagnitude > 0.001f ? Mathf.Atan2(move.x * cam.aspect, -move.y) * Mathf.Rad2Deg : d.roll;
            bool trail = false;
            if (d.runner)
            {
                d.trail += move.magnitude * dt;
                if (d.trail > d.size * 1.6f) { d.trail = 0f; trail = true; }
            }
            if (d.age > d.life || d.at.y < -0.08f || d.at.x < -0.08f || d.at.x > 1.08f || d.at.y > 1.08f) d.alive = false;
            drops[i] = d;
            if (trail) Add(d.at + new Vector2(Random.Range(-0.003f, 0.003f), d.size * 0.9f), d.size * Random.Range(0.22f, 0.4f), Random.Range(0.6f, 1.6f), false);
        }
    }

    class DropPass : ScriptableRenderPass
    {
        class Data { public TextureHandle source; public RainOnLens rain; public Camera camera; }
        readonly RainOnLens rain;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public DropPass(RainOnLens owner) => rain = owner;

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            var screen = resources.activeColorTexture;
            var description = graph.GetTextureDesc(screen);
            description.name = "_RainSceneColor";
            description.clearBuffer = false;
            description.msaaSamples = MSAASamples.None;
            var copy = graph.CreateTexture(description);
            // The copy is taken after the water, so the drops can bend the sea too.
            graph.AddBlitPass(screen, copy, Vector2.one, Vector2.zero);

            using (var builder = graph.AddRasterRenderPass<Data>("Rain drops", out var data))
            {
                data.source = copy;
                data.rain = rain;
                data.camera = frame.Get<UniversalCameraData>().camera;
                builder.UseTexture(copy);
                builder.SetRenderAttachment(screen, 0);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((Data d, RasterGraphContext context) => Draw(d, context));
            }
        }

        void Draw(Data data, RasterGraphContext context)
        {
            var cam = data.camera;
            var t = cam.transform;
            float height = 2f * Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var owner = data.rain;
            Texture source = (RTHandle)data.source;
            foreach (var d in owner.drops)
            {
                if (!d.alive) continue;
                var position = cam.ViewportToWorldPoint(new Vector3(d.at.x, d.at.y, Distance));
                var rotation = t.rotation * Quaternion.Euler(0, 0, d.roll);
                float s = d.size * height * 0.5f;
                var scale = new Vector3(s / Mathf.Sqrt(d.stretch), s * d.stretch, s);
                float fade = Mathf.Clamp01(d.age * 14f) * Mathf.Clamp01((d.life - d.age) / (d.life * 0.35f));
                block.SetTexture("_RainSceneColor", source);
                block.SetFloat("_DropFade", fade);
                block.SetFloat("_DropSize", d.size);
                context.cmd.DrawMesh(owner.shapes[d.shape], Matrix4x4.TRS(position, rotation, scale), owner.dropMaterial, 0, 0, block);
            }
        }
    }
}
