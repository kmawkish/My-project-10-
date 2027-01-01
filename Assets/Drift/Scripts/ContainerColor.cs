using System.Collections.Generic;
using UnityEngine;

// Pick the paint colour of a shipping container in the Inspector. Each container keeps its own.
[ExecuteAlways]
public class ContainerColor : MonoBehaviour
{
    public Color color = new Color32(30, 58, 112, 255);

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly Color32 Factory = new Color32(30, 58, 112, 255);
    // Containers of the same colour share one material, so the GPU can draw them together.
    static readonly Dictionary<(Material, Color32), Material> shared = new Dictionary<(Material, Color32), Material>();

    void Awake()
    {
        if (!Application.isPlaying) return;
        Color32 key = color;
        bool repaint = key.r != Factory.r || key.g != Factory.g || key.b != Factory.b;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!IsPaint(materials[i])) continue;
                r.SetPropertyBlock(null, i);
                if (!repaint) continue;
                if (!shared.TryGetValue((materials[i], key), out var copy) || !copy)
                {
                    copy = new Material(materials[i]);
                    copy.SetColor(BaseColor, Tint(materials[i]));
                    shared[(materials[i], key)] = copy;
                }
                materials[i] = copy;
            }
            r.sharedMaterials = materials;
        }
    }

    // In the editor a property block previews the colour without creating materials in the scene.
    void OnEnable() => Preview();
    void OnValidate() => Preview();

    void Preview()
    {
        if (Application.isPlaying) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!IsPaint(materials[i])) continue;
                block.SetColor(BaseColor, Tint(materials[i]));
                r.SetPropertyBlock(block, i);
            }
        }
    }

    static bool IsPaint(Material m) => m && m.name.StartsWith("SC_Blue");

    // The repainted patches stay a shade brighter than the rest.
    Color Tint(Material m)
    {
        var c = m.name == "SC_BluePatch" ? color * 1.18f : color;
        c.a = 1;
        return c;
    }
}
