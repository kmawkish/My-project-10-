using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Living in the new garage: sleep in the bed, change in the closet and place furniture.
// Furniture: B (d-pad down) to start or stop, scroll (d-pad left/right) to pick,
// left click (X) to place, right click (B button) to remove, G (right stick press) to turn.
[DefaultExecutionOrder(100)]
public class GarageHome : MonoBehaviour
{
    public DriftGarageHub hub;
    public DayNightWeather dayNight;
    [Tooltip("Furniture materials are copied from this one.")]
    public Material baseMaterial;

    struct Part { public Vector3 p, s; public int c; public Part(float x, float y, float z, float sx, float sy, float sz, int colour) { p = new Vector3(x, y, z); s = new Vector3(sx, sy, sz); c = colour; } }
    class Item { public string name; public Part[] parts; }

    static readonly Color[] Colours = {
        new Color(0.35f, 0.18f, 0.09f), new Color(0.46f, 0.28f, 0.15f), new Color(0.08f, 0.08f, 0.09f),
        new Color(0.75f, 0.73f, 0.68f), new Color(0.16f, 0.34f, 0.16f), new Color(0.12f, 0.2f, 0.34f) };

    static readonly Item[] Catalog = {
        new Item { name = "Sofa", parts = new[] { new Part(0,.25f,0,2.2f,.3f,.9f,0), new Part(0,.65f,.35f,2.2f,.6f,.2f,0), new Part(-1,.5f,-.05f,.2f,.4f,.8f,0), new Part(1,.5f,-.05f,.2f,.4f,.8f,0), new Part(0,.05f,0,2f,.1f,.7f,2) } },
        new Item { name = "Armchair", parts = new[] { new Part(0,.25f,0,1,.3f,.9f,0), new Part(0,.65f,.35f,1,.6f,.2f,0), new Part(-.42f,.5f,-.05f,.16f,.4f,.8f,0), new Part(.42f,.5f,-.05f,.16f,.4f,.8f,0), new Part(0,.05f,0,.8f,.1f,.7f,2) } },
        new Item { name = "Coffee table", parts = new[] { new Part(0,.42f,0,1.1f,.07f,.65f,1), new Part(0,.2f,0,.9f,.38f,.08f,2), new Part(0,.02f,0,.8f,.04f,.5f,2) } },
        new Item { name = "Dining table", parts = new[] { new Part(0,.76f,0,1.6f,.08f,.9f,1), new Part(-.7f,.36f,-.35f,.08f,.72f,.08f,2), new Part(.7f,.36f,-.35f,.08f,.72f,.08f,2), new Part(-.7f,.36f,.35f,.08f,.72f,.08f,2), new Part(.7f,.36f,.35f,.08f,.72f,.08f,2) } },
        new Item { name = "Chair", parts = new[] { new Part(0,.46f,0,.5f,.07f,.5f,1), new Part(0,.75f,.22f,.5f,.55f,.06f,1), new Part(-.2f,.22f,-.2f,.06f,.44f,.06f,2), new Part(.2f,.22f,-.2f,.06f,.44f,.06f,2), new Part(-.2f,.22f,.2f,.06f,.44f,.06f,2), new Part(.2f,.22f,.2f,.06f,.44f,.06f,2) } },
        new Item { name = "Rug", parts = new[] { new Part(0,.01f,0,2.6f,.02f,1.8f,3), new Part(0,.022f,0,2.1f,.005f,1.3f,5) } },
        new Item { name = "TV stand", parts = new[] { new Part(0,.25f,0,1.8f,.5f,.45f,1), new Part(0,.55f,0,.4f,.1f,.25f,2), new Part(0,1.05f,0,1.5f,.9f,.07f,2) } },
        new Item { name = "Shelf", parts = new[] { new Part(-.58f,.9f,0,.06f,1.8f,.35f,2), new Part(.58f,.9f,0,.06f,1.8f,.35f,2), new Part(0,.15f,0,1.2f,.05f,.35f,1), new Part(0,.7f,0,1.2f,.05f,.35f,1), new Part(0,1.25f,0,1.2f,.05f,.35f,1), new Part(0,1.78f,0,1.2f,.05f,.35f,1) } },
        new Item { name = "Plant", parts = new[] { new Part(0,.2f,0,.4f,.4f,.4f,3), new Part(0,.65f,0,.55f,.5f,.55f,4), new Part(0,1.05f,0,.35f,.35f,.35f,4) } },
        new Item { name = "Floor lamp", parts = new[] { new Part(0,.03f,0,.4f,.06f,.4f,2), new Part(0,.8f,0,.05f,1.55f,.05f,2), new Part(0,1.65f,0,.4f,.3f,.4f,3) } } };

    [System.Serializable] class Placed { public int item; public Vector3 pos; public float yaw; }
    [System.Serializable] class Save { public List<Placed> list = new List<Placed>(); }

    readonly List<GameObject> objects = new List<GameObject>();
    Material[] mats;
    Material good, bad;
    Save save = new Save();
    Transform sleepSpot, changeSpot, ghost;
    Text prompt;
    Image fade;
    GameObject overlay;
    bool building, busy, canPlace;
    int item;
    float turn, noteTime;
    string note = "";

    void Start()
    {
        if (!hub || !hub.newGarage) { enabled = false; return; }
        foreach (var t in hub.newGarage.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "SleepSpot") sleepSpot = t;
            if (t.name == "ChangeSpot") changeSpot = t;
        }
        mats = new Material[Colours.Length];
        for (int i = 0; i < mats.Length; i++) mats[i] = Tinted(Colours[i]);
        good = Tinted(new Color(.2f, .9f, .4f));
        bad = Tinted(new Color(.95f, .2f, .15f));

        var saved = PlayerPrefs.GetString("drift.furniture", "");
        if (saved != "") save = JsonUtility.FromJson<Save>(saved);
        foreach (var p in save.list) objects.Add(Spawn(p));
        MakeOverlay();
    }

    Material Tinted(Color colour)
    {
        var m = new Material(baseMaterial) { color = colour };
        m.mainTexture = null;
        return m;
    }

    void MakeOverlay()
    {
        overlay = new GameObject("GarageHomeUI", typeof(Canvas), typeof(CanvasScaler));
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        fade = new GameObject("Fade", typeof(Image)).GetComponent<Image>();
        fade.transform.SetParent(overlay.transform, false);
        fade.rectTransform.anchorMin = Vector2.zero;
        fade.rectTransform.anchorMax = Vector2.one;
        fade.rectTransform.sizeDelta = Vector2.zero;
        fade.color = Color.clear;
        fade.raycastTarget = false;

        prompt = new GameObject("Prompt", typeof(Text), typeof(Outline)).GetComponent<Text>();
        prompt.transform.SetParent(overlay.transform, false);
        prompt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        prompt.fontSize = 30;
        prompt.alignment = TextAnchor.MiddleCenter;
        prompt.raycastTarget = false;
        prompt.rectTransform.anchorMin = prompt.rectTransform.anchorMax = new Vector2(.5f, 0f);
        prompt.rectTransform.anchoredPosition = new Vector2(0, 150);
        prompt.rectTransform.sizeDelta = new Vector2(1600, 120);
    }

    bool Available => hub.newGarage.activeInHierarchy && hub.menu.InHubView && hub.onFoot.input.OnFoot
        && hub.onFoot.firstPerson && !hub.onFoot.seated && !hub.ShopOpen && !PhoneSystem.IsOpen && Time.timeScale > 0f;

    void Update()
    {
        if (busy) return;
        if (!Available || hub.onFoot.frozen)
        {
            StopBuilding();
            prompt.text = "";
            return;
        }
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        if ((kb != null && kb.bKey.wasPressedThisFrame) || (pad != null && pad.dpad.down.wasPressedThisFrame))
        {
            if (building) StopBuilding();
            else { building = true; MakeGhost(); }
        }
        noteTime -= Time.deltaTime;
        if (building) { Build(kb, pad); return; }

        prompt.text = noteTime > 0f ? note : "";
        // The laptop and car keep priority over the bed and closet.
        if (hub.placeText.text != "") return;
        bool use = (kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame);
        if (Near(sleepSpot, 2.2f))
        {
            prompt.text = "E  Sleep until morning";
            if (use) StartCoroutine(Fade(() =>
            {
                if (dayNight) dayNight.timeOfDay = 7f;
                Note("Good morning");
            }));
        }
        else if (Near(changeSpot, 1.4f))
        {
            prompt.text = "E  Customise your driver";
            if (use) { prompt.text = ""; hub.menu.OpenHubDriver(); }
        }
        else if (noteTime <= 0f) prompt.text = "B  Place furniture";
    }

    void Note(string text) { note = text; noteTime = 2f; }

    bool Near(Transform spot, float reach)
    {
        if (!spot) return false;
        Vector3 d = spot.position - hub.onFoot.player.transform.position;
        return Mathf.Abs(d.y) < 1.6f && new Vector2(d.x, d.z).magnitude < reach;
    }

    IEnumerator Fade(System.Action middle)
    {
        busy = true;
        hub.onFoot.frozen = true;
        prompt.text = "";
        for (float t = 0; t < 1f; t += Time.deltaTime * 2f) { fade.color = new Color(0, 0, 0, t); yield return null; }
        fade.color = Color.black;
        middle();
        yield return new WaitForSeconds(0.6f);
        for (float t = 1f; t > 0f; t -= Time.deltaTime * 2f) { fade.color = new Color(0, 0, 0, t); yield return null; }
        fade.color = Color.clear;
        hub.onFoot.frozen = false;
        busy = false;
    }

    GameObject Make(int index, string name)
    {
        var root = new GameObject(name);
        root.transform.SetParent(hub.newGarage.transform, false);
        foreach (var part in Catalog[index].parts)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(root.transform, false);
            cube.transform.localPosition = part.p;
            cube.transform.localScale = part.s;
            cube.GetComponent<Renderer>().sharedMaterial = mats[part.c];
        }
        return root;
    }

    GameObject Spawn(Placed p)
    {
        var o = Make(p.item, Catalog[p.item].name);
        o.transform.localPosition = p.pos;
        o.transform.rotation = Quaternion.Euler(0, p.yaw, 0);
        return o;
    }

    void MakeGhost()
    {
        if (ghost) Destroy(ghost.gameObject);
        ghost = Make(item, "Preview").transform;
        foreach (var c in ghost.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); }
    }

    void StopBuilding()
    {
        building = false;
        if (ghost) Destroy(ghost.gameObject);
    }

    void Build(Keyboard kb, Gamepad pad)
    {
        var mouse = Mouse.current;
        float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
        int step = scroll > 0f ? 1 : scroll < 0f ? -1 : 0;
        if (pad != null && pad.dpad.right.wasPressedThisFrame) step = 1;
        if (pad != null && pad.dpad.left.wasPressedThisFrame) step = -1;
        if (step != 0) { item = (item + step + Catalog.Length) % Catalog.Length; MakeGhost(); }
        if ((kb != null && kb.gKey.wasPressedThisFrame) || (pad != null && pad.rightStickButton.wasPressedThisFrame)) turn += 45f;

        prompt.text = Catalog[item].name + "\nScroll: pick   G: turn   Left click: place   Right click: remove   B: done";

        var eye = hub.lens.transform;
        RaycastHit best = default;
        float near = 7f;
        foreach (var hit in Physics.RaycastAll(eye.position, eye.forward, near, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= near || hit.collider.transform.IsChildOf(hub.onFoot.player.transform)) continue;
            near = hit.distance;
            best = hit;
        }

        if ((mouse != null && mouse.rightButton.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
        {
            int i = best.collider ? objects.IndexOf(best.collider.transform.parent ? best.collider.transform.parent.gameObject : null) : -1;
            if (i >= 0)
            {
                Destroy(objects[i]);
                objects.RemoveAt(i);
                save.list.RemoveAt(i);
                Store();
            }
        }

        // Furniture only goes on floors inside the garage, including the loft.
        bool onFloor = best.collider && best.normal.y > 0.7f && best.collider.transform.IsChildOf(hub.newGarage.transform)
            && (best.collider.name.StartsWith("Floor") || best.collider.name.StartsWith("LoftFloor")
                || (best.collider.transform.parent && best.collider.transform.parent.name == "Rug"));
        ghost.gameObject.SetActive(onFloor);
        if (!onFloor) return;
        ghost.position = best.point;
        ghost.rotation = Quaternion.Euler(0, turn, 0);
        canPlace = Fits();
        foreach (var r in ghost.GetComponentsInChildren<Renderer>()) r.sharedMaterial = canPlace ? good : bad;

        bool place = (mouse != null && mouse.leftButton.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame);
        if (!place || !canPlace) return;
        var p = new Placed { item = item, pos = ghost.localPosition, yaw = turn };
        save.list.Add(p);
        objects.Add(Spawn(p));
        Store();
    }

    // Nothing solid may overlap the new piece. Rugs and the floor itself don't count.
    bool Fits()
    {
        if (Catalog[item].name == "Rug") return true;
        foreach (var part in Catalog[item].parts)
        {
            Vector3 half = part.s * 0.48f;
            foreach (var c in Physics.OverlapBox(ghost.TransformPoint(part.p + Vector3.up * 0.03f), half, ghost.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.name.StartsWith("Floor") || c.name.StartsWith("LoftFloor") || c.name.StartsWith("LoftDeck") || c.name.StartsWith("LoftBeam")) continue;
                if (c.transform.parent && c.transform.parent.name == "Rug") continue;
                return false;
            }
        }
        return true;
    }

    void Store()
    {
        PlayerPrefs.SetString("drift.furniture", JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    void OnDestroy()
    {
        if (overlay) Destroy(overlay);
    }
}
