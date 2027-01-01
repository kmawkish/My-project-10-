using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The player's phone: Tab or D-pad up takes it out. The screen is a normal world-space canvas
// under Phone/Device/Screen, so its layout can be edited by hand in the scene.
[DefaultExecutionOrder(500)]
public class PhoneSystem : MonoBehaviour
{
    static PhoneSystem instance;
    public static bool IsOpen => instance && instance.open;
    // True on the frame the phone closes too, so Esc doesn't also open the settings menu.
    public static bool SwallowsBack => instance && (instance.open || instance.closedFrame == Time.frameCount);

    [Header("Game")]
    public DriftMenu menu;
    public DriftInput input;
    public DriftOnFoot onFoot;
    public DriftRun run;
    public DriftCar car;
    public DriftGarageHub hub;
    public DayNightWeather sky;
    public IKWalker walker;

    [Header("Device")]
    public Transform device;
    public Transform grip;              // where the right hand goes
    [Range(0.3f, 0.95f)] public float screenFill = 0.74f;
    public float distance = 0.2f;

    [Header("Pages")]
    public GameObject homePage;
    public GameObject trialPage, weatherPage, bankPage;
    public GameObject[] morePages;      // camera and social screens
    public GameObject centredPage;      // brought to the middle, larger, for the viewfinder
    public Button trialApp, weatherApp, bankApp, trialBack, weatherBack, bankBack, startTrial;

    [Header("Labels")]
    public Text clock;
    public Text status, trialBest, trialMedal, trialLast, weatherNow, weatherTime, weatherDetail, bankCash, bankEarned, bankMedals;

    const float ModelHeight = 0.1477f;
    bool open, lockedBefore, openedOnFoot;
    DriftCamera.View viewBefore;
    int closedFrame = -1, cashAtStart = int.MinValue;
    float shown, refresh, nearBefore, centred;

    int Cash => PlayerPrefs.GetInt("drift.cash", hub ? hub.startingCash : 0);

    void Awake()
    {
        instance = this;
        trialApp.onClick.AddListener(() => Page(trialPage, startTrial));
        weatherApp.onClick.AddListener(() => Page(weatherPage, weatherBack));
        bankApp.onClick.AddListener(() => Page(bankPage, bankBack));
        trialBack.onClick.AddListener(Home);
        weatherBack.onClick.AddListener(Home);
        bankBack.onClick.AddListener(Home);
        startTrial.onClick.AddListener(() => { Close(); menu.PhoneStartTrial(); });
        var canvas = device.GetComponentInChildren<Canvas>(true);
        if (canvas) canvas.worldCamera = Camera.main;
        device.gameObject.SetActive(false);
    }

    bool CanUse => menu.PhoneAllowed
        && (run.Current == DriftRun.State.Free || run.Current == DriftRun.State.Finished)
        && (input.OnFoot || car.SpeedKmh < 8f);

    void Update()
    {
        if (cashAtStart == int.MinValue) cashAtStart = Cash;
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        bool toggle = (kb != null && kb.tabKey.wasPressedThisFrame) || (pad != null && pad.dpad.up.wasPressedThisFrame);
        bool back = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
            || (pad != null && pad.buttonEast.wasPressedThisFrame);

        if (open)
        {
            if (toggle || !CanUse) Close();
            else if (back) { if (homePage.activeSelf) Close(); else Home(); }
        }
        else if (toggle && CanUse) Open();

        if (open && (refresh -= Time.unscaledDeltaTime) <= 0f) { refresh = 0.25f; Refresh(); }
    }

    void Open()
    {
        open = true;
        openedOnFoot = input.OnFoot;
        // Hold the car still while you're looking at the screen.
        if (!openedOnFoot)
        {
            lockedBefore = input.Locked; input.Locked = true;
            viewBefore = menu.cam.view; menu.cam.view = DriftCamera.View.Driver; menu.cam.Place();
        }
        nearBefore = Camera.main.nearClipPlane;
        device.gameObject.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Home();
        Refresh();
    }

    void Close()
    {
        if (!open) return;
        open = false;
        closedFrame = Time.frameCount;
        if (!openedOnFoot) { input.Locked = lockedBefore; menu.cam.view = viewBefore; }
        if (walker) walker.rightHandTarget = null;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }

    public void Home() => Page(homePage, trialApp);

    public void Page(GameObject page, Selectable first)
    {
        if (morePages != null) foreach (var p in morePages) p.SetActive(p == page);
        homePage.SetActive(page == homePage);
        trialPage.SetActive(page == trialPage);
        weatherPage.SetActive(page == weatherPage);
        bankPage.SetActive(page == bankPage);
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(first.gameObject);
        Refresh();
    }

    void Refresh()
    {
        float hour = sky ? sky.timeOfDay : 12f;
        string time = Mathf.FloorToInt(hour).ToString("00") + ":" + Mathf.FloorToInt(Mathf.Repeat(hour, 1f) * 60f).ToString("00");
        string condition = sky ? sky.Condition : "Clear";
        clock.text = time;
        status.text = condition;

        float best = DriftRun.Best(0);
        int medal = DriftRun.Medal(0);
        trialBest.text = best > 0 ? Mathf.RoundToInt(best).ToString("N0") : "--";
        trialMedal.text = medal == 3 ? "Gold" : medal == 2 ? "Silver" : medal == 1 ? "Bronze" : "No medal yet";
        trialLast.text = run.LastScore > 0 ? "Last run  " + Mathf.RoundToInt(run.LastScore).ToString("N0") : "Sea Platform";

        weatherNow.text = condition;
        weatherTime.text = time;
        weatherDetail.text = (hour < 6f || hour >= 18f ? "Night" : "Day")
            + (condition == "Rain" ? "\nWet surface, rain on the lens" : condition == "Cloudy" ? "\nClouds building" : "\nDry and clear");

        int earned = Cash - cashAtStart;
        bankCash.text = "$" + Cash.ToString("N0");
        bankEarned.text = "This session  " + (earned < 0 ? "-$" : "+$") + Mathf.Abs(earned).ToString("N0");
        bankMedals.text = "Medals  " + DriftRun.TotalMedals;
    }

    // Runs after the game camera has moved, and before the IK places the hand.
    void LateUpdate()
    {
        shown = Mathf.MoveTowards(shown, open ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        var cam = Camera.main;
        if (!cam || !device.gameObject.activeSelf) return;
        if (!open && shown <= 0f)
        {
            device.gameObject.SetActive(false);
            cam.nearClipPlane = nearBefore;
            return;
        }
        cam.nearClipPlane = 0.03f;

        centred = Mathf.MoveTowards(centred, centredPage && centredPage.activeSelf ? 1f : 0f, Time.unscaledDeltaTime * 5f);
        float height = Mathf.Lerp(screenFill, 0.92f, centred) * 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float ease = Mathf.SmoothStep(0, 1, shown);
        var at = cam.ViewportToWorldPoint(new Vector3(Mathf.Lerp(0.7f, 0.5f, centred), Mathf.Lerp(-0.45f, 0.48f, ease), distance));
        device.SetPositionAndRotation(at, cam.transform.rotation * Quaternion.Euler(0, 7f, Mathf.Lerp(12f, 0f, ease)));
        device.localScale = Vector3.one * (height / ModelHeight);

        if (walker && onFoot.player.gameObject.activeInHierarchy && open)
        {
            var body = onFoot.player.transform;
            // First person holds the real phone. From behind, the character raises a hand as if holding it.
            bool near = Vector3.Distance(cam.transform.position, body.position) < 1.4f;
            grip.position = near
                ? device.position - device.up * height * 0.7f + device.right * height * 0.22f + device.forward * height * 0.2f
                : body.position + body.up * 0.2f + body.forward * 0.34f + body.right * 0.14f;
            walker.rightHandTarget = grip;
        }
    }

    void OnDisable()
    {
        Close();
        if (instance == this) instance = null;
    }
}
