using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CoupeSceneInstaller
{
    [MenuItem("DriftTrack/Install Coupe Model")]
    static void Install()
    {
        const string assetPath = "Assets/Coupe_v15_Unity.fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        var car = Object.FindAnyObjectByType<DriftCar>();
        var menu = Object.FindAnyObjectByType<DriftMenu>();
        if (!asset || !car || !menu || !menu.showroomCar)
        {
            Debug.LogError("Coupe install needs Assets/Coupe_v15_Unity.fbx and the active DriftTrack scene.");
            return;
        }

        if (PrefabUtility.IsPartOfPrefabInstance(car.gameObject))
            PrefabUtility.UnpackPrefabInstance(car.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        RemoveInstalled(car.transform, "CoupeVisual");
        var road = (GameObject)PrefabUtility.InstantiatePrefab(asset, car.gameObject.scene);
        road.name = "CoupeVisual";
        road.transform.SetParent(car.transform, false);
        road.transform.localPosition = new Vector3(0f, -0.62f, 0f);
        road.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        road.transform.localScale = Vector3.one;
          // Hide the previous primitive body and wheels; CoupeVisual is the active model.
          string[] legacyVisualNames = { "Body", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
          foreach (string legacyName in legacyVisualNames)
          {
              var legacy = car.transform.Find(legacyName);
              if (!legacy) continue;
              foreach (var renderer in legacy.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
          }
        PrefabUtility.UnpackPrefabInstance(road, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var rig = road.GetComponent<CoupeWheelRig>();
        if (rig) Object.DestroyImmediate(rig);
        var sync = car.GetComponent<WheelSuspensionSync>() ?? car.gameObject.AddComponent<WheelSuspensionSync>();
        sync.vehicleBody = car.GetComponent<Rigidbody>();
        sync.tireRadius = car.wheelRadius;
        string[] corners = { "FL", "FR", "RL", "RR" };
        for (int i = 0; i < corners.Length; i++)
        {
            string suffix = corners[i];
            var hub = FindPart(road.transform, "Knuckle_" + suffix);
            var tire = FindPart(road.transform, "Tire_" + suffix);
            var rim = FindPart(road.transform, "Rim_" + suffix);
            var wheelRoot = FindPart(road.transform, "Wheel_" + suffix);
            var mount = car.mounts[i];
            if (!hub || !tire || !rim || !wheelRoot || !mount) continue;
            mount.position = wheelRoot.position + car.transform.up * Mathf.Max(0f, car.restLength - 0.08f);

            var spin = hub.Find("VisualSpin_" + suffix);
            if (!spin)
            {
                var spinObject = new GameObject("VisualSpin_" + suffix);
                spin = spinObject.transform;
                spin.SetParent(hub, false);
            }
            tire.SetParent(spin, true);
            rim.SetParent(spin, true);

            var colliderObject = car.transform.Find("WheelCollider_" + suffix);
            if (colliderObject && !colliderObject.GetComponent<WheelCollider>())
                Object.DestroyImmediate(colliderObject.gameObject);
            colliderObject = car.transform.Find("WheelCollider_" + suffix);
            WheelCollider wheelCollider;
            if (!colliderObject)
            {
                var colliderGameObject = new GameObject("WheelCollider_" + suffix);
                wheelCollider = colliderGameObject.AddComponent<WheelCollider>();
                colliderObject = colliderGameObject.transform;
                colliderObject.SetParent(car.transform, false);
            }
            else wheelCollider = colliderObject.GetComponent<WheelCollider>();
            if (!wheelCollider) continue;
            colliderObject.position = wheelRoot.position;
            colliderObject.rotation = car.transform.rotation;
            wheelCollider.radius = car.wheelRadius;
            wheelCollider.center = Vector3.zero;
            wheelCollider.suspensionDistance = 0f;
            wheelCollider.suspensionSpring = new JointSpring { spring = 0f, damper = 0f, targetPosition = 0.5f };
            var forwardFriction = wheelCollider.forwardFriction;
            forwardFriction.stiffness = 0f;
            wheelCollider.forwardFriction = forwardFriction;
            var sidewaysFriction = wheelCollider.sidewaysFriction;
            sidewaysFriction.stiffness = 0f;
            wheelCollider.sidewaysFriction = sidewaysFriction;
            sync.SetCorner(i, wheelCollider, hub, spin);
        }

        DisablePlaceholder(car.transform, road.transform);
        var showroom = menu.showroomCar;
        foreach (Transform child in showroom) child.gameObject.SetActive(false);
        RemoveInstalled(showroom, "CoupeShowroomVisual");
        var preview = (GameObject)PrefabUtility.InstantiatePrefab(asset, showroom.gameObject.scene);
        preview.name = "CoupeShowroomVisual";
        preview.transform.SetParent(showroom, false);
        preview.transform.localPosition = new Vector3(0f, -0.62f, 0f);
        preview.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        preview.transform.localScale = Vector3.one;
        (preview.GetComponent<CoupeWheelRig>() ?? preview.AddComponent<CoupeWheelRig>()).Initialize();

        car.wheelRadius = 0.31f;
        DisableUiStripes(SceneManager.GetActiveScene());
        EditorUtility.SetDirty(car);
        EditorUtility.SetDirty(menu);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("Coupe installed for driving and showroom. Existing garage controls now apply to its paint, rims, camber, toe, and ride height.");
    }

    static Transform FindPart(Transform root, string partName)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == partName) return child;
        return null;
    }

    static void RemoveInstalled(Transform parent, string name)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            bool installed = child.name == name;
            bool staleCoupe = name == "CoupeVisual" && child.name.StartsWith("Coupe");
            if (installed || staleCoupe) Object.DestroyImmediate(child.gameObject);
        }
    }

    static void DisableUiStripes(Scene scene)
    {
        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
            if (go.scene == scene && go.layer == 5 && go.name == "Stripe") go.SetActive(false);
    }

    static void DisablePlaceholder(Transform parent, Transform coupe)
    {
        foreach (Transform child in parent)
        {
            if (child == coupe) continue;
            if (child.name == "Body" || child.name.StartsWith("Wheel_")) child.gameObject.SetActive(false);
        }
    }
}
