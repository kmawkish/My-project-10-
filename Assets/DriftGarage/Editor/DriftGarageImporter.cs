using UnityEditor;
using UnityEngine;

// Sets up colliders and lights every time DriftGarage.fbx is imported.
public class DriftGarageImporter : AssetPostprocessor
{
    void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.EndsWith("DriftGarage.fbx")) return;

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.StartsWith("COL_"))
            {
                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                BoxCollider box = t.gameObject.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size;
                Object.DestroyImmediate(t.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(mf);
            }
            else if (t.name.StartsWith("LIGHT_"))
            {
                Light light = t.gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.95f, 0.85f);
                light.range = 6f;
                light.intensity = 1.5f;
            }
        }
    }
}
