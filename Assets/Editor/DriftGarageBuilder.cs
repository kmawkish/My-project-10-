using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// DriftTrack > Build Walkable Garage. Places the garage high above the track and wires up the shop.
// Running it again replaces what it made last time.
public static class DriftGarageBuilder
{
    const string Model = "Assets/DriftGarage/DriftGarage.fbx";
    const string GroundMaterial = "Assets/DriftGarage/GarageGround.mat";
    const string DotImage = "Assets/DriftGarage/GarageDot.png";

    [MenuItem("DriftTrack/Build Walkable Garage")]
    static void Build()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("Stop play mode first."); return; }

        // Reimport so the importer script adds the colliders and lights.
        AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceUpdate);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var menu = Object.FindAnyObjectByType<DriftMenu>(FindObjectsInactive.Include);
        if (!asset || !menu || !menu.car || !menu.onFoot || !menu.garageBack || !menu.mainPanel)
        {
            Debug.LogError("Open the DriftTrack scene first. It also needs " + Model + ".");
            return;
        }

        var scene = menu.gameObject.scene;
        var canvas = menu.mainPanel.transform.parent;
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "GarageHub") Object.DestroyImmediate(go);
        for (int i = canvas.childCount - 1; i >= 0; i--)
        {
            var child = canvas.GetChild(i);
            if (child.name == "GarageShopPanel" || child.name == "GaragePlaceText" || child.name == "GarageDot" || child.name == "GarageTunePanel")
                Object.DestroyImmediate(child.gameObject);
        }

        var root = new GameObject("GarageHub");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.transform.position = new Vector3(0f, 200f, 0f);
        var garage = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
        garage.transform.SetParent(root.transform, false);

        Transform lintel = Find(garage, "COL_Lintel"), back = Find(garage, "COL_Back"),
                  left = Find(garage, "COL_WallL"), right = Find(garage, "COL_WallR"),
                  floor = Find(garage, "COL_Floor");
        if (!floor || !lintel || !back || !left || !right || !lintel.GetComponent<BoxCollider>())
        {
            Object.DestroyImmediate(root);
            Debug.LogError("The garage has no colliders. Check that DriftGarage/Editor/DriftGarageImporter.cs compiled.");
            return;
        }

        // Stand the model upright however the file was rotated: floor to walls is up, walls to back wall is in.
        Vector3 middle = (Center(left) + Center(right)) * 0.5f;
        var facing = Quaternion.LookRotation(Center(back) - middle, middle - Center(floor));
        garage.transform.rotation = Quaternion.Inverse(facing) * garage.transform.rotation;
        garage.transform.position += root.transform.position + Vector3.up * 0.04f - Center(floor);

        Vector3 doorway = Center(lintel);
        Vector3 into = Vector3.ProjectOnPlane(Center(back) - doorway, Vector3.up).normalized;
        Vector3 side = Vector3.ProjectOnPlane(Center(right) - Center(left), Vector3.up).normalized;
        doorway.y = root.transform.position.y;
        // Same measurements as the model: x across, y from the door to the back wall, z up from the floor.
        Vector3 P(float x, float y, float z) => doorway + side * x + into * (y + 0.075f) + Vector3.up * (0.09f + z);

        var hub = root.AddComponent<DriftGarageHub>();
        hub.menu = menu;
        hub.car = menu.car;
        hub.onFoot = menu.onFoot;
        hub.lens = menu.cam.GetComponent<Camera>();
        hub.carSpot = Marker(root, "CarSpot", P(0f, 3.6f, 0.7f), -into);
        hub.playerSpawn = Marker(root, "PlayerSpawn", P(1.6f, 0.8f, 0f), into - side * 0.4f);
        hub.messGroup = Group(garage, "UPG_Cleanup");
        hub.toolsGroup = Group(garage, "UPG_Tools");
        hub.storageGroup = Group(garage, "UPG_Storage");
        hub.signsGroup = Group(garage, "UPG_Decor");
        hub.lightsGroup = Group(garage, "UPG_Lights");
        var props = new System.Collections.Generic.List<Collider>();
        foreach (var c in garage.GetComponentsInChildren<Collider>(true))
            if (c.name.StartsWith("COL_Props")) props.Add(c);
        hub.propColliders = props.ToArray();

        BuildLaptop(hub, root, garage, into,
            P(-1.3f, 7.1f, -0.01f), P(-1.3f, 7.05f, 0.75f), P(-0.65f, 6.93f, 0.965f));
        hub.paintAnchor = Marker(root, "PaintAnchor", P(-2.6f, 4.45f, 0.85f), -side);
        BuildDoor(hub, root, garage, Marker(root, "DoorFrame", P(0f, 0f, 0f), into));

        // A little extra light now that the door is shut.
        var lamp = Marker(root, "DoorLamp", P(0f, 1.2f, 2.4f), into).gameObject.AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.95f, 0.85f);
        lamp.range = 6f;
        lamp.intensity = 1.5f;
        hub.lamps = root.GetComponentsInChildren<Light>(true);

        // Keeps the player from walking out of the open door.
        var blocker = Marker(root, "DoorBlocker", P(0f, -0.1f, 1.4f), into).gameObject.AddComponent<BoxCollider>();
        blocker.size = new Vector3(3.9f, 2.9f, 0.1f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        ground.transform.SetParent(root.transform, false);
        ground.transform.localPosition = new Vector3(0f, -0.07f, 0f);
        ground.transform.localScale = new Vector3(30f, 0.1f, 30f);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterial);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.13f));
            AssetDatabase.CreateAsset(mat, GroundMaterial);
        }
        ground.GetComponent<Renderer>().sharedMaterial = mat;

        BuildShop(hub, canvas, menu);
        BuildTune(hub, canvas, menu);
        hub.dot = BuildDot(canvas);
        menu.hub = hub;

        EditorUtility.SetDirty(menu);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Walkable garage built. Press Play and pick Garage.");
    }

    static GameObject Group(GameObject garage, string name)
    {
        var t = Find(garage, name);
        if (!t) Debug.LogWarning("The garage model has no " + name + " group, so that upgrade will not show anything.");
        return t ? t.gameObject : null;
    }

    // A laptop on a folding table. It moves to the workbench once that is bought.
    static void BuildLaptop(DriftGarageHub hub, GameObject root, GameObject garage, Vector3 into,
                            Vector3 floor, Vector3 onDesk, Vector3 onBench)
    {
        Material black = Paint(garage, "G_black"), wood = Paint(garage, "G_wood"), steel = Paint(garage, "G_steel");
        const string screenPath = "Assets/DriftGarage/GarageScreen.mat";
        var screen = AssetDatabase.LoadAssetAtPath<Material>(screenPath);
        if (!screen)
        {
            screen = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            screen.SetColor("_BaseColor", new Color(0.1f, 0.35f, 0.7f));
            screen.EnableKeyword("_EMISSION");
            screen.SetColor("_EmissionColor", new Color(0.15f, 0.5f, 1f));
            AssetDatabase.CreateAsset(screen, screenPath);
        }

        var desk = Marker(root, "LaptopDesk", floor, into);
        Slab(desk, "Top", new Vector3(0f, 0.73f, 0f), new Vector3(0.9f, 0.04f, 0.5f), wood);
        foreach (float x in new[] { -0.4f, 0.4f })
            foreach (float z in new[] { -0.2f, 0.2f })
                Slab(desk, "Leg", new Vector3(x, 0.355f, z), new Vector3(0.04f, 0.71f, 0.04f), steel);
        var solid = desk.gameObject.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, 0.375f, 0f);
        solid.size = new Vector3(0.9f, 0.75f, 0.5f);

        var laptop = Marker(root, "Laptop", onDesk, into);
        Slab(laptop, "Base", Vector3.zero, new Vector3(0.36f, 0.02f, 0.25f), black);
        Slab(laptop, "Keys", new Vector3(0f, 0.012f, 0.01f), new Vector3(0.31f, 0.004f, 0.13f), steel);
        var lid = new GameObject("Lid").transform;
        lid.SetParent(laptop, false);
        lid.localPosition = new Vector3(0f, 0.01f, 0.12f);
        lid.localRotation = Quaternion.Euler(15f, 0f, 0f);
        Slab(lid, "Back", new Vector3(0f, 0.12f, 0f), new Vector3(0.36f, 0.24f, 0.014f), black);
        Slab(lid, "Screen", new Vector3(0f, 0.12f, -0.009f), new Vector3(0.33f, 0.21f, 0.002f), screen);

        hub.desk = desk.gameObject;
        hub.laptop = laptop;
        hub.deskSpot = Marker(root, "LaptopOnDesk", onDesk, into);
        hub.benchSpot = Marker(root, "LaptopOnBench", onBench, into);
    }

    // Swaps the model's always-open door for five panels that can roll up and down.
    static void BuildDoor(DriftGarageHub hub, GameObject root, GameObject garage, Transform frame)
    {
        var old = Find(garage, "Door");
        if (old)
            foreach (var r in old.GetComponents<Renderer>()) r.enabled = false;

        Material white = Paint(garage, "G_white"), trim = Paint(garage, "G_trim"), steel = Paint(garage, "G_steel");
        hub.doorFrame = frame;
        hub.doorPanels = new Transform[5];
        for (int i = 0; i < 5; i++)
        {
            var panel = new GameObject("DoorPanel" + i).transform;
            panel.SetParent(frame, false);
            Slab(panel, "Board", Vector3.zero, new Vector3(3.92f, DriftGarageHub.PanelHeight - 0.008f, 0.045f), white);
            Slab(panel, "Raised", new Vector3(0f, 0f, 0.028f), new Vector3(3.6f, 0.3f, 0.012f), trim);
            Slab(panel, "RaisedOutside", new Vector3(0f, 0f, -0.028f), new Vector3(3.6f, 0.3f, 0.012f), trim);
            if (i == 1) Slab(panel, "Handle", new Vector3(0f, 0f, 0.05f), new Vector3(0.3f, 0.05f, 0.04f), steel);
            hub.doorPanels[i] = panel;
        }
        hub.PoseDoor(0f);

        // Side tracks the panels run along.
        float length = DriftGarageHub.DoorTravel + 5 * DriftGarageHub.PanelHeight;
        foreach (float x in new[] { -1.98f, 1.98f })
            for (float s = 0f; s < length; s += 0.11f)
            {
                Vector3 a = DriftGarageHub.TrackPoint(s), b = DriftGarageHub.TrackPoint(Mathf.Min(s + 0.11f, length));
                var rail = Slab(frame, "Track", (a + b) * 0.5f + Vector3.right * x,
                    new Vector3(0.04f, (b - a).magnitude + 0.01f, 0.05f), steel);
                rail.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            }
    }

    static Transform Slab(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = size;
        if (material) go.GetComponent<Renderer>().sharedMaterial = material;
        return go.transform;
    }

    // Finds one of the model's own materials by name.
    static Material Paint(GameObject garage, string name)
    {
        foreach (var r in garage.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
                if (m && m.name == name) return m;
        return null;
    }

    static RectTransform BuildDot(Transform canvas)
    {
        if (!File.Exists(DotImage))
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(31f - d)));
                }
            File.WriteAllBytes(DotImage, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(DotImage);
            var importer = (TextureImporter)AssetImporter.GetAtPath(DotImage);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        var go = new GameObject("GarageDot", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas, false);
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(18f, 18f);
        var image = go.GetComponent<Image>();
        image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(DotImage);
        image.raycastTarget = false;
        go.SetActive(false);
        return rect;
    }

    static void BuildShop(DriftGarageHub hub, Transform canvas, DriftMenu menu)
    {
        var font = menu.resultsText ? menu.resultsText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var panel = new GameObject("GarageShopPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas, false);
        var rect = (RectTransform)panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(920f, 720f);
        panel.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.06f, 0.92f);

        Label(panel.transform, "Title", "LAPTOP", font, 38, new Vector2(0.5f, 1f), new Vector2(0f, -45f));
        Label(panel.transform, "CarHeading", "CAR", font, 30, new Vector2(0.5f, 1f), new Vector2(-230f, -155f));
        Label(panel.transform, "GarageHeading", "GARAGE", font, 30, new Vector2(0.5f, 1f), new Vector2(230f, -155f));
        hub.cashText = Label(panel.transform, "Cash", "$0", font, 30, new Vector2(0.5f, 1f), new Vector2(0f, -95f));

        hub.upgradeButtons = new Button[5];
        hub.garageButtons = new Button[5];
        for (int i = 0; i < 5; i++)
        {
            hub.upgradeButtons[i] = CloneButton(menu.garageBack, panel.transform, "Upgrade" + i, font, -220f - i * 82f);
            hub.garageButtons[i] = CloneButton(menu.garageBack, panel.transform, "Garage" + i, font, -220f - i * 82f);
            Shift(hub.upgradeButtons[i], -230f);
            Shift(hub.garageButtons[i], 230f);
        }
        hub.paintButton = CloneButton(menu.garageBack, panel.transform, "Paint", font, -650f);
        hub.paintButton.GetComponentInChildren<Text>(true).text = "PAINT AND TUNING";
        Shift(hub.paintButton, -230f);
        hub.closeButton = CloneButton(menu.garageBack, panel.transform, "Close", font, -650f);
        Shift(hub.closeButton, 230f);
        hub.closeButton.GetComponentInChildren<Text>(true).text = "BACK";
        hub.shopPanel = panel;
        panel.SetActive(false);

        hub.placeText = Label(canvas, "GaragePlaceText", "", font, 40, new Vector2(0.5f, 0f), new Vector2(0f, 110f));
        hub.placeText.raycastTarget = false;
    }

    // The tuning menu used inside the garage. It drives the same settings as the main menu.
    static void BuildTune(DriftGarageHub hub, Transform canvas, DriftMenu menu)
    {
        var font = menu.resultsText ? menu.resultsText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var panel = new GameObject("GarageTunePanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas, false);
        var rect = (RectTransform)panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-30f, 0f);
        rect.sizeDelta = new Vector2(560f, 860f);
        panel.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.06f, 0.9f);

        Label(panel.transform, "Title", "TUNING", font, 36, new Vector2(0.5f, 1f), new Vector2(0f, -35f));
        hub.tunePage = CloneButton(menu.garageBack, panel.transform, "Page", font, -95f);

        hub.tunePages = new GameObject[2];
        for (int p = 0; p < 2; p++)
        {
            var page = new GameObject(p == 0 ? "Basics" : "Setup", typeof(RectTransform));
            page.transform.SetParent(panel.transform, false);
            var r = (RectTransform)page.transform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            hub.tunePages[p] = page;
        }
        var basics = hub.tunePages[0].transform;

        hub.tuneSwatches = new Button[menu.swatches.Length];
        float step = 520f / menu.swatches.Length;
        for (int i = 0; i < menu.swatches.Length; i++)
        {
            var swatch = Object.Instantiate(menu.swatches[i].gameObject, basics);
            swatch.name = "Swatch" + i;
            var r = (RectTransform)swatch.transform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(-260f + step * (i + 0.5f), -170f);
            r.sizeDelta = new Vector2(step - 8f, step - 8f);
            r.localScale = Vector3.one;
            hub.tuneSwatches[i] = Automatic(swatch.GetComponent<Button>());
        }

        hub.tuneRim = CloneButton(menu.garageBack, basics, "Rims", font, -250f);
        hub.tuneGearbox = CloneButton(menu.garageBack, basics, "Gearbox", font, -250f);
        foreach (var b in new[] { hub.tuneRim, hub.tuneGearbox })
            ((RectTransform)b.transform).sizeDelta = new Vector2(250f, 64f);
        Shift(hub.tuneRim, -135f);
        Shift(hub.tuneGearbox, 135f);

        hub.tuneSliders = new Slider[menu.sliders.Length];
        hub.tuneValues = new Text[menu.sliders.Length];
        int[] basic = { 0, 1, 2, 3, 8, 9 };
        string[] basicNames = { "Steering lock", "Front grip", "Rear grip", "Torque", "Camber", "Ride height" };
        for (int i = 0; i < basic.Length; i++)
            Row(hub, menu, basics, basic[i], basicNames[i], font, -340f - i * 60f);
        int[] setup = { 10, 11, 12, 13, 14, 15, 16, 17 };
        string[] setupNames = { "Springs", "Anti-roll", "Brake bias", "Handbrake", "Final drive", "Front toe", "Rear toe", "Tyre pressure" };
        for (int i = 0; i < setup.Length; i++)
            Row(hub, menu, hub.tunePages[1].transform, setup[i], setupNames[i], font, -180f - i * 64f);

        hub.tuneReset = CloneButton(menu.garageBack, panel.transform, "Reset", font, -720f);
        hub.tuneReset.GetComponentInChildren<Text>(true).text = "RESET";
        hub.tuneBack = CloneButton(menu.garageBack, panel.transform, "Back", font, -805f);
        hub.tuneBack.GetComponentInChildren<Text>(true).text = "BACK";
        hub.tunePanel = panel;
        hub.tunePages[1].SetActive(false);
        panel.SetActive(false);
    }

    static void Row(DriftGarageHub hub, DriftMenu menu, Transform page, int index, string name, Font font, float y)
    {
        if (index >= menu.sliders.Length || !menu.sliders[index]) return;
        var label = Label(page, name, name, font, 24, new Vector2(0.5f, 1f), new Vector2(-175f, y));
        label.rectTransform.sizeDelta = new Vector2(180f, 40f);
        label.alignment = TextAnchor.MiddleLeft;

        var copy = Object.Instantiate(menu.sliders[index].gameObject, page);
        copy.name = name + " slider";
        copy.SetActive(true);
        var r = (RectTransform)copy.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = new Vector2(35f, y);
        r.sizeDelta = new Vector2(220f, r.rect.height > 4f ? r.rect.height : 30f);
        r.localScale = Vector3.one;
        hub.tuneSliders[index] = Automatic(copy.GetComponent<Slider>());

        var value = Label(page, name + " value", "", font, 24, new Vector2(0.5f, 1f), new Vector2(215f, y));
        value.rectTransform.sizeDelta = new Vector2(100f, 40f);
        hub.tuneValues[index] = value;
    }

    // Copies keep the original's gamepad links, which would jump back to the main menu.
    static T Automatic<T>(T control) where T : Selectable
    {
        var navigation = control.navigation;
        navigation.mode = Navigation.Mode.Automatic;
        control.navigation = navigation;
        return control;
    }

    static void Shift(Button button, float x)
    {
        var rect = (RectTransform)button.transform;
        rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
    }

    // Copies an existing menu button so the shop matches the rest of the menus.
    static Button CloneButton(Button source, Transform parent, string name, Font font, float y)
    {
        var copy = Object.Instantiate(source.gameObject, parent);
        copy.name = name;
        copy.SetActive(true);
        var rect = (RectTransform)copy.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(420f, 70f);
        rect.localScale = Vector3.one;
        var label = copy.GetComponentInChildren<Text>(true);
        if (!label) label = Label(copy.transform, "Text", name, font, 24, new Vector2(0.5f, 0.5f), Vector2.zero);
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 12;
        label.resizeTextMaxSize = 26;
        return Automatic(copy.GetComponent<Button>());
    }

    static Text Label(Transform parent, string name, string text, Font font, int size, Vector2 anchor, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(440f, 56f);
        var label = go.GetComponent<Text>();
        label.text = text;
        label.font = font;
        label.fontSize = size;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        return label;
    }

    static Transform Marker(GameObject root, string name, Vector3 position, Vector3 forward)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root.transform, false);
        t.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up).normalized));
        return t;
    }

    static Transform Find(GameObject root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    static Vector3 Center(Transform t)
    {
        var box = t.GetComponent<BoxCollider>();
        return t.TransformPoint(box ? box.center : Vector3.zero);
    }
}
