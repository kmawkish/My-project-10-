using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Stickers cut from the car's own body triangles, so they follow its curves.
public class CarLivery : MonoBehaviour
{
    [System.Serializable]
    public class Sticker
    {
        public string image;                 // shape name, or a file name in the Stickers folder
        public Vector3 position, normal;     // car space
        public float size = 0.45f, stretch = 1f, angle;
        public Color colour = Color.white;
        public bool mirror;
    }

    [System.Serializable] class Saved { public List<Sticker> stickers = new List<Sticker>(); }

    class Part { public Transform t; public Vector3[] vertices; public int[] triangles; }

    public Material stickerMaterial;
    public int limit = 40;
    public static readonly string[] Shapes = { "Circle", "Square", "Triangle", "Star", "Ring", "Hexagon", "Stripe", "Twin stripes", "Chevron", "Heart", "Checker" };
    static readonly string[] PartNames = { "Body_Main", "Bumper_Front", "Bumper_Rear", "Hood", "Trunk", "Kit_Fenders" };

    public readonly List<Sticker> stickers = new List<Sticker>();
    readonly List<List<GameObject>> built = new List<List<GameObject>>();
    readonly List<Part> parts = new List<Part>();
    readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

    public static string Folder => Path.Combine(Application.persistentDataPath, "Stickers");
    string fileName = "livery.json";
    string SaveFile => Path.Combine(Application.persistentDataPath, fileName);
    Transform showroom;
    readonly List<GameObject> shown = new List<GameObject>();

    void Awake() => Directory.CreateDirectory(Folder);

    // Switches to another car body. Each car keeps its own stickers.
    public void Use(Transform body, Transform showroomBody, string file)
    {
        for (int i = 0; i < built.Count; i++) Clear(i);
        stickers.Clear();
        built.Clear();
        parts.Clear();
        fileName = file;
        showroom = showroomBody;
        foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
            if (System.Array.IndexOf(PartNames, filter.name) >= 0 && filter.sharedMesh && filter.sharedMesh.isReadable)
                parts.Add(new Part { t = filter.transform, vertices = filter.sharedMesh.vertices, triangles = filter.sharedMesh.triangles });
        if (File.Exists(SaveFile))
            try
            {
                var saved = JsonUtility.FromJson<Saved>(File.ReadAllText(SaveFile));
                foreach (var s in saved.stickers) { stickers.Add(s); built.Add(new List<GameObject>()); Rebuild(stickers.Count - 1); }
            }
            catch (System.Exception e) { Debug.LogWarning("Could not load the livery: " + e.Message); }
        CopyToShowroom();
    }

    public void Save()
    {
        File.WriteAllText(SaveFile, JsonUtility.ToJson(new Saved { stickers = stickers }));
        CopyToShowroom();
    }

    // The menu shows a second copy of the car, which gets the same stickers.
    void CopyToShowroom()
    {
        foreach (var go in shown) if (go) Destroy(go);
        shown.Clear();
        if (!showroom) return;
        var targets = showroom.GetComponentsInChildren<MeshFilter>(true);
        foreach (var group in built)
            foreach (var sticker in group)
            {
                if (!sticker) continue;
                string partName = sticker.transform.parent.name;
                var target = System.Array.Find(targets, f => f.name == partName);
                if (target) shown.Add(Instantiate(sticker, target.transform, false));
            }
    }

    public List<string> Images()
    {
        var names = new List<string>(Shapes);
        Directory.CreateDirectory(Folder);
        foreach (var file in Directory.GetFiles(Folder))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") names.Add(Path.GetFileName(file));
        }
        return names;
    }

    public void ForgetImages()
    {
        foreach (var t in textures.Values) if (t) Destroy(t);
        textures.Clear();
        for (int i = 0; i < stickers.Count; i++) Rebuild(i);
    }

    public Texture2D Image(string name)
    {
        if (textures.TryGetValue(name, out var found) && found) return found;
        Texture2D tex = null;
        if (System.Array.IndexOf(Shapes, name) >= 0) tex = Draw(name);
        else
        {
            string path = Path.Combine(Folder, name);
            // Very large files would stall the game, so they are skipped.
            if (File.Exists(path) && new FileInfo(path).Length < 12000000)
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!tex.LoadImage(File.ReadAllBytes(path))) { Destroy(tex); tex = null; }
            }
        }
        if (!tex) return null;
        tex.wrapMode = TextureWrapMode.Clamp;
        textures[name] = tex;
        return tex;
    }

    public int Add(Sticker s)
    {
        if (stickers.Count >= limit) return -1;
        stickers.Add(s);
        built.Add(new List<GameObject>());
        Rebuild(stickers.Count - 1);
        return stickers.Count - 1;
    }

    public void Remove(int index)
    {
        if (index < 0 || index >= stickers.Count) return;
        Clear(index);
        stickers.RemoveAt(index);
        built.RemoveAt(index);
        Save();
    }

    public void RemoveAll()
    {
        while (stickers.Count > 0) Remove(stickers.Count - 1);
    }

    void Clear(int index)
    {
        // Showroom copies share these meshes, so they are refreshed on the next save.
        foreach (var go in built[index])
        {
            if (!go) continue;
            Destroy(go.GetComponent<MeshFilter>().sharedMesh);
            Destroy(go.GetComponent<MeshRenderer>().sharedMaterial);
            Destroy(go);
        }
        built[index].Clear();
    }

    public void Rebuild(int index)
    {
        if (index < 0 || index >= stickers.Count) return;
        Clear(index);
        var s = stickers[index];
        var tex = Image(s.image);
        if (!tex) return;
        Project(index, s, tex, s.position, s.normal, s.angle);
        if (s.mirror && Mathf.Abs(s.position.x) > 0.05f)
            Project(index, s, tex, Flip(s.position), Flip(s.normal), -s.angle);
    }

    static Vector3 Flip(Vector3 v) => new Vector3(-v.x, v.y, v.z);

    void Project(int index, Sticker s, Texture2D tex, Vector3 centre, Vector3 normal, float angle)
    {
        Vector3 n = normal.normalized;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n);
        if (up.sqrMagnitude < 0.1f) up = Vector3.ProjectOnPlane(Vector3.forward, n);
        up = Quaternion.AngleAxis(angle, n) * up.normalized;
        Vector3 right = Vector3.Cross(n, up);
        float width = s.size * s.stretch;
        float height = s.size * tex.height / Mathf.Max(1f, tex.width);
        // Later stickers sit slightly higher, so they cover earlier ones.
        float lift = 0.002f + index * 0.00012f;

        foreach (var part in parts)
        {
            Matrix4x4 toCar = transform.worldToLocalMatrix * part.t.localToWorldMatrix;
            Matrix4x4 fromCar = toCar.inverse;
            var local = new Vector3[part.vertices.Length];
            var car = new Vector3[part.vertices.Length];
            for (int i = 0; i < local.Length; i++)
            {
                car[i] = toCar.MultiplyPoint3x4(part.vertices[i]);
                Vector3 d = car[i] - centre;
                local[i] = new Vector3(Vector3.Dot(d, right) / width, Vector3.Dot(d, up) / height, Vector3.Dot(d, n));
            }

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var poly = new List<Vector3>();
            for (int i = 0; i < part.triangles.Length; i += 3)
            {
                int a = part.triangles[i], b = part.triangles[i + 1], c = part.triangles[i + 2];
                Vector3 face = Vector3.Cross(car[b] - car[a], car[c] - car[a]).normalized;
                if (Vector3.Dot(face, n) < 0.2f) continue;
                poly.Clear(); poly.Add(local[a]); poly.Add(local[b]); poly.Add(local[c]);
                Cut(poly, 0, 0.5f); Cut(poly, 1, 0.5f); Cut(poly, 2, 0.14f);
                if (poly.Count < 3) continue;
                int start = vertices.Count;
                foreach (var p in poly)
                {
                    Vector3 onCar = centre + right * (p.x * width) + up * (p.y * height) + n * p.z + face * lift;
                    vertices.Add(fromCar.MultiplyPoint3x4(onCar));
                    uvs.Add(new Vector2(p.x + 0.5f, p.y + 0.5f));
                }
                for (int k = 2; k < poly.Count; k++) { triangles.Add(start); triangles.Add(start + k - 1); triangles.Add(start + k); }
            }
            if (triangles.Count == 0) continue;

            var mesh = new Mesh { name = "Sticker" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            // The name must not start like a body part, or the paint shop would recolour it.
            var go = new GameObject("Sticker");
            go.transform.SetParent(part.t, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var look = go.AddComponent<MeshRenderer>();
            var material = new Material(stickerMaterial);
            material.SetTexture("_BaseMap", tex);
            material.SetColor("_BaseColor", s.colour);
            material.renderQueue = 3000 + index;
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            built[index].Add(go);
        }
    }

    // Trims a polygon to the part where |point[axis]| <= limit.
    static void Cut(List<Vector3> poly, int axis, float limit)
    {
        for (int sign = -1; sign <= 1; sign += 2)
        {
            if (poly.Count == 0) return;
            var input = poly.ToArray();
            poly.Clear();
            for (int i = 0; i < input.Length; i++)
            {
                Vector3 a = input[i], b = input[(i + 1) % input.Length];
                float da = limit - sign * a[axis], db = limit - sign * b[axis];
                if (da >= 0f) poly.Add(a);
                if ((da >= 0f) != (db >= 0f)) poly.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
        }
    }

    // Finds where a world ray first meets the body. Results are in car space.
    public bool Raycast(Ray ray, out Vector3 position, out Vector3 normal)
    {
        Vector3 origin = transform.InverseTransformPoint(ray.origin);
        Vector3 direction = transform.InverseTransformDirection(ray.direction).normalized;
        float best = float.MaxValue;
        position = normal = Vector3.zero;
        foreach (var part in parts)
        {
            Matrix4x4 toCar = transform.worldToLocalMatrix * part.t.localToWorldMatrix;
            for (int i = 0; i < part.triangles.Length; i += 3)
            {
                Vector3 a = toCar.MultiplyPoint3x4(part.vertices[part.triangles[i]]);
                Vector3 e1 = toCar.MultiplyPoint3x4(part.vertices[part.triangles[i + 1]]) - a;
                Vector3 e2 = toCar.MultiplyPoint3x4(part.vertices[part.triangles[i + 2]]) - a;
                Vector3 p = Vector3.Cross(direction, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                Vector3 t = origin - a;
                float u = Vector3.Dot(t, p) / det;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(t, e1);
                float v = Vector3.Dot(direction, q) / det;
                if (v < 0f || u + v > 1f) continue;
                float distance = Vector3.Dot(e2, q) / det;
                Vector3 face = Vector3.Cross(e1, e2).normalized;
                if (distance <= 0f || distance >= best || Vector3.Dot(face, direction) > 0f) continue;
                best = distance;
                position = origin + direction * distance;
                normal = face;
            }
        }
        return best < float.MaxValue;
    }

    static Texture2D Draw(string shape)
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int hits = 0;
                // Four samples per pixel keep the edges smooth.
                for (int k = 0; k < 4; k++)
                {
                    float px = (x + 0.25f + 0.5f * (k % 2)) / size * 2f - 1f;
                    float py = (y + 0.25f + 0.5f * (k / 2)) / size * 2f - 1f;
                    if (Inside(shape, px, py)) hits++;
                }
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 4));
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    static bool Inside(string shape, float x, float y)
    {
        float r = Mathf.Sqrt(x * x + y * y), ax = Mathf.Abs(x), ay = Mathf.Abs(y);
        switch (shape)
        {
            case "Circle": return r <= 0.95f;
            case "Square": return ax <= 0.9f && ay <= 0.9f;
            case "Triangle": return y >= -0.8f && ax <= (0.9f - y) * 0.55f;
            case "Ring": return r <= 0.95f && r >= 0.68f;
            case "Hexagon": return ay <= 0.82f && ax * 0.866f + ay * 0.5f <= 0.82f;
            case "Stripe": return ay <= 0.2f;
            case "Twin stripes": return ay >= 0.08f && ay <= 0.3f;
            case "Chevron": float c = y + ax * 0.8f; return ax <= 0.9f && c >= 0.05f && c <= 0.55f;
            case "Heart":
                float hx = x * 1.2f, hy = y * 1.2f + 0.15f, h = hx * hx + hy * hy - 1f;
                return h * h * h - hx * hx * hy * hy * hy <= 0f;
            case "Checker": return ax <= 0.96f && ay <= 0.48f && (Mathf.FloorToInt((x + 1f) * 4f) + Mathf.FloorToInt((y + 1f) * 4f)) % 2 == 0;
            case "Star":
                float step = Mathf.PI * 2f / 5f;
                float a = Mathf.Abs(Mathf.Repeat(Mathf.Atan2(x, y) + step / 2f, step) - step / 2f);
                Vector2 tip = new Vector2(0f, 0.97f), valley = new Vector2(Mathf.Sin(step / 2f), Mathf.Cos(step / 2f)) * 0.42f;
                Vector2 point = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                Vector2 edge = valley - tip, rel = point - tip;
                return edge.x * rel.y - edge.y * rel.x <= 0f;
        }
        return false;
    }
}
