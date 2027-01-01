using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Opens the hood and trunk on the Kawden KV: H and T, or the garage buttons.
[DefaultExecutionOrder(100)]
public class CarLids : MonoBehaviour
{
    public CarSelector selector;
    public int carIndex = 1;                 // the only car with opening lids
    public Transform hood, trunk;
    public DriftRun run;
    public DriftMenu menu;
    public GameObject stickerPage;
    public Button hoodButton, trunkButton;
    public float hoodAngle = 55f, trunkAngle = 70f, speed = 110f;

    [Header("White dots on the hood and trunk")]
    public DriftGarageHub hub;
    public DriftInput input;
    public DriftOnFoot onFoot;
    public Button[] dots;                    // hood, trunk
    public Text[] dotLabels;
    public float reach = 2.4f;

    // True while the player is looking at a dot, so E does nothing else.
    public bool Aiming => aimed >= 0;
    int aimed = -1;
    Canvas canvas;

    bool hoodOpen, trunkOpen;
    float hoodNow, trunkNow;
    Quaternion hoodRest, trunkRest;
    Vector3 hoodAxis, trunkAxis;

    void Awake()
    {
        hoodRest = hood.localRotation;
        trunkRest = trunk.localRotation;
        hoodAxis = hood.InverseTransformDirection(transform.right);
        trunkAxis = trunk.InverseTransformDirection(transform.right);
        hoodButton.onClick.AddListener(() => hoodOpen = !hoodOpen);
        trunkButton.onClick.AddListener(() => trunkOpen = !trunkOpen);
        dots[0].onClick.AddListener(() => hoodOpen = !hoodOpen);
        dots[1].onClick.AddListener(() => trunkOpen = !trunkOpen);
        canvas = dots[0].GetComponentInParent<Canvas>(true).rootCanvas;
    }

    void Update()
    {
        bool mine = selector.Current == carIndex;
        if (hoodButton.gameObject.activeSelf != mine) { hoodButton.gameObject.SetActive(mine); trunkButton.gameObject.SetActive(mine); }

        // Free drive and the garage only. Timed runs and replays keep them shut.
        bool allowed = mine && (menu.InHubView || run.Current == DriftRun.State.Free);
        var kb = Keyboard.current;
        if (allowed && kb != null && Time.timeScale > 0f)
        {
            if (kb.hKey.wasPressedThisFrame) hoodOpen = !hoodOpen;
            if (kb.tKey.wasPressedThisFrame) trunkOpen = !trunkOpen;
        }
        if (!allowed) hoodOpen = trunkOpen = false;
        else if (aimed >= 0 && kb != null && kb.eKey.wasPressedThisFrame && Time.timeScale > 0f)
        {
            if (aimed == 0) hoodOpen = !hoodOpen; else trunkOpen = !trunkOpen;
        }
    }

    void LateUpdate()
    {
        // Stickers are placed on the closed body, so the lids shut at once there.
        bool snap = selector.Current != carIndex || stickerPage.activeInHierarchy;
        if (stickerPage.activeInHierarchy) hoodOpen = trunkOpen = false;
        float step = snap ? 360f : speed * Time.deltaTime;
        hoodNow = Mathf.MoveTowards(hoodNow, hoodOpen ? hoodAngle : 0f, step);
        trunkNow = Mathf.MoveTowards(trunkNow, trunkOpen ? trunkAngle : 0f, step);
        // The hood hinges at its back edge and the trunk at its front edge.
        hood.localRotation = hoodRest * Quaternion.AngleAxis(-hoodNow, hoodAxis);
        trunk.localRotation = trunkRest * Quaternion.AngleAxis(trunkNow, trunkAxis);
        PlaceDots();
    }

    // Dots show when you walk up to the car, and can be clicked in the tuning view.
    void PlaceDots()
    {
        bool tuning = menu.InHubView && hub.tunePanel.activeSelf;
        bool walking = !tuning && input.OnFoot && !(menu.InHubView && (hub.ShopOpen || onFoot.seated));
        bool show = selector.Current == carIndex && Time.timeScale > 0f && !stickerPage.activeInHierarchy
            && (tuning || (walking && run.Current == DriftRun.State.Free));
        var lens = hub.lens;
        var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        aimed = -1;
        float best = Screen.height * 0.22f;
        var screens = new Vector3[2];
        for (int i = 0; i < 2; i++)
        {
            var part = i == 0 ? hood : trunk;
            var point = part.TransformPoint(part.GetComponent<MeshFilter>().sharedMesh.bounds.center) + transform.up * 0.08f;
            screens[i] = lens.WorldToScreenPoint(point);
            bool near = tuning;
            if (walking)
            {
                Vector3 away = point - onFoot.player.transform.position;
                away.y = 0f;
                near = away.magnitude < reach;
            }
            bool visible = show && near && screens[i].z > 0f;
            dots[i].gameObject.SetActive(visible);
            if (!visible) continue;
            var rect = (RectTransform)dots[i].transform;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)rect.parent, screens[i], eye, out var world))
                rect.position = world;
            float off = Vector2.Distance(screens[i], new Vector2(Screen.width, Screen.height) * 0.5f);
            if (walking && off < best) { best = off; aimed = i; }
        }
        // In third person the camera looks at your character, so the nearest dot is used.
        if (walking && aimed < 0 && Vector3.Distance(lens.transform.position, onFoot.player.transform.position) > 1.5f)
        {
            float closest = 1.9f;
            for (int i = 0; i < 2; i++)
            {
                if (!dots[i].gameObject.activeSelf) continue;
                Vector3 away = dots[i] == dots[0] ? hood.TransformPoint(hood.GetComponent<MeshFilter>().sharedMesh.bounds.center) : trunk.TransformPoint(trunk.GetComponent<MeshFilter>().sharedMesh.bounds.center);
                away -= onFoot.player.transform.position;
                away.y = 0f;
                if (away.magnitude < closest) { closest = away.magnitude; aimed = i; }
            }
        }
        for (int i = 0; i < 2; i++)
        {
            dots[i].transform.localScale = Vector3.one * (i == aimed ? 1.5f : 1f);
            bool open = i == 0 ? hoodOpen : trunkOpen;
            dotLabels[i].text = i == aimed ? "E  " + (open ? "CLOSE " : "OPEN ") + (i == 0 ? "HOOD" : "TRUNK") : "";
        }
    }
}
