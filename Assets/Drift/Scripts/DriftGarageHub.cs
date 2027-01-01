using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

// The walkable garage: parks the car inside, lets you walk around, sit in the car, buy upgrades and drive out.
// Build the scene objects with DriftTrack > Build Walkable Garage. Everything it makes can be edited by hand.
public class DriftGarageHub : MonoBehaviour
{
    [Header("Game")]
    public DriftMenu menu;
    public DriftOnFoot onFoot;
    public DriftCar car;
    public Camera lens;

    [Header("Places")]
    public Transform carSpot;
    public Transform playerSpawn;
    public Transform laptop, paintAnchor;
    public float laptopReach = 2.2f, paintReach = 2f, carRange = 3f, lookAngle = 50f;

    [Header("Garage upgrades (order: clean up, tools, storage, signs, lights)")]
    public GameObject messGroup;
    public GameObject toolsGroup, storageGroup, signsGroup, lightsGroup;
    public GameObject desk;
    public Transform deskSpot, benchSpot;
    public Collider[] propColliders;
    public Light[] lamps;
    public float dimLight = 0.7f, brightLight = 1.8f;
    public Button[] garageButtons = new Button[5];
    public Button paintButton;
    public int[] garagePrices = { 500, 1500, 2000, 800, 1200 };

    [Header("Tuning (slider numbers match the ones on DriftMenu)")]
    public GameObject tunePanel;
    public GameObject[] tunePages = new GameObject[2];
    public Slider[] tuneSliders = new Slider[18];
    public Text[] tuneValues = new Text[18];
    public Button[] tuneSwatches;
    public Button tuneRim, tuneGearbox, tunePage, tuneReset, tuneBack;
    float orbit;

    [Header("Door (panels are listed bottom to top)")]
    public Transform doorFrame;
    public Transform[] doorPanels = new Transform[5];
    public float doorTime = 1.6f;

    [Header("Second garage (bought from the laptop)")]
    public GameObject newGarage;
    public GameObject[] oldGarageParts;
    public Transform newSpawn, newDoorFrame, newDeskSpot, newLaptopSpot;
    public Transform[] newDoorPanels = new Transform[5];
    public Button newGarageButton;
    public int newGaragePrice = 5000;

    bool NewOwned => newGarage && PlayerPrefs.GetInt("drift.garage2", 0) == 1;
    // The new garage has taller doors, so its track is the old one scaled up.
    float DoorScale => NewOwned ? 0.72f / PanelHeight : 1f;

    [Header("Screen")]
    public RectTransform dot;
    public CarLids lids;

    [Header("Shop (order: engine, tyres, brakes, steering, weight)")]
    public GameObject shopPanel;
    public Button[] upgradeButtons = new Button[5];
    public Button closeButton;
    public Text cashText, placeText;
    public int[] prices = { 1000, 2500, 5000 };
    public int startingCash = 2000;

    // Door track, measured in the door frame: z goes into the garage, y is height above the floor.
    public const float PanelHeight = 0.53f, DoorTravel = 3.05f, TrackZ = 0.02f, Upright = 2.47f, Bend = 0.4f;

    enum Target { None, Laptop, Paint, Car }

    static readonly string[] GarageNames = { "Clean up", "Tools and bench", "Cabinets and storage", "Signs and banners", "Better lights" };

    static bool Owned(int i) => PlayerPrefs.GetInt("drift.garage." + i, 0) == 1;

    static readonly string[] Names = { "Engine", "Tyres", "Brakes", "Steering kit", "Weight loss" };

    bool Tuning => tunePanel && tunePanel.activeSelf;

    // True while either the laptop or the tuning panel is up.
    public bool ShopOpen => (shopPanel && shopPanel.activeSelf) || Tuning;

    DriftScore score;
    Rigidbody body;
    Canvas canvas;
    Target target;
    Vector3 oldPosition, walkPosition, dotPoint;
    Quaternion oldRotation;
    float walkYaw, lastTotal, settle, oldNear, door;
    bool inside, sitting, leaving;

    int Cash
    {
        get => PlayerPrefs.GetInt("drift.cash", startingCash);
        set => PlayerPrefs.SetInt("drift.cash", value);
    }

    static int Level(int i) => PlayerPrefs.GetInt("drift.upgrade." + i, 0);

    // A point on the door track, s metres up from the floor.
    public static Vector3 TrackPoint(float s)
    {
        if (s <= Upright) return new Vector3(0f, s, TrackZ);
        float arc = Bend * Mathf.PI * 0.5f;
        if (s <= Upright + arc)
        {
            float a = (s - Upright) / Bend;
            return new Vector3(0f, Upright + Bend * Mathf.Sin(a), TrackZ + Bend * (1f - Mathf.Cos(a)));
        }
        return new Vector3(0f, Upright + Bend, TrackZ + Bend + (s - Upright - arc));
    }

    // 0 is closed, 1 is rolled up under the ceiling.
    public void PoseDoor(float open)
    {
        float offset = Mathf.SmoothStep(0f, 1f, open) * DoorTravel;
        for (int i = 0; i < doorPanels.Length; i++)
        {
            Vector3 a = TrackPoint(i * PanelHeight + offset) * DoorScale, b = TrackPoint((i + 1) * PanelHeight + offset) * DoorScale;
            Vector3 up = (b - a).normalized;
            doorPanels[i].SetPositionAndRotation(doorFrame.TransformPoint((a + b) * 0.5f),
                doorFrame.rotation * Quaternion.FromToRotation(Vector3.up, up));
        }
    }

    void Start()
    {
        score = car.GetComponent<DriftScore>();
        body = car.GetComponent<Rigidbody>();
        canvas = dot.GetComponentInParent<Canvas>(true);
        for (int i = 0; i < upgradeButtons.Length; i++)
        {
            int n = i;
            upgradeButtons[i].onClick.AddListener(() => Buy(n));
        }
        for (int i = 0; i < garageButtons.Length; i++)
        {
            int n = i;
            garageButtons[i].onClick.AddListener(() => BuyGarage(n));
        }
        paintButton.onClick.AddListener(OpenTune);
        if (newGarageButton) newGarageButton.onClick.AddListener(BuyNewGarage);
        HookTuning();
        closeButton.onClick.AddListener(CloseShop);
        ApplyGarage();
        onFoot.onExitKey = ExitKey;
        shopPanel.SetActive(false);
        tunePanel.SetActive(false);
        dot.gameObject.SetActive(false);
        placeText.text = "";
        ApplyUpgrades();
    }

    // Called by the menu when Garage is picked.
    public void Enter()
    {
        if (inside) return;
        inside = true;
        sitting = leaving = false;
        door = 0f;
        PoseDoor(door);
        oldPosition = car.transform.position;
        oldRotation = car.transform.rotation;
        oldNear = lens.nearClipPlane;
        body.constraints = RigidbodyConstraints.None;
        car.Teleport(carSpot.position, carSpot.rotation);
        settle = 0f;
        walkPosition = playerSpawn.position + Vector3.up * 0.95f;
        walkYaw = playerSpawn.eulerAngles.y;
    }

    // Puts the player back on their feet, for example after the paint screen.
    public void Resume()
    {
        onFoot.firstPerson = true;
        onFoot.frozen = false;
        onFoot.Place(walkPosition, walkYaw);
        lens.nearClipPlane = 0.08f;
        ShowPlayer(true);
        shopPanel.SetActive(false);
        tunePanel.SetActive(false);
        lens.ResetProjectionMatrix();
        if (sitting) GetIn();
    }

    public void Leave()
    {
        if (!inside) return;
        inside = sitting = leaving = false;
        onFoot.seated = false;
        shopPanel.SetActive(false);
        tunePanel.SetActive(false);
        lens.ResetProjectionMatrix();
        dot.gameObject.SetActive(false);
        placeText.text = "";
        onFoot.frozen = false;
        onFoot.firstPerson = false;
        ShowPlayer(true);
        onFoot.Enter();
        onFoot.player.gameObject.SetActive(false);
        lens.nearClipPlane = oldNear;
        body.constraints = RigidbodyConstraints.None;
        car.Teleport(oldPosition, oldRotation);
    }

    void ShowPlayer(bool show)
    {
        foreach (var r in onFoot.player.GetComponentsInChildren<Renderer>(true)) if (r.gameObject != onFoot.player.gameObject) r.enabled = show;
    }

    void Update()
    {
        // Drift points earned anywhere become cash.
        float total = score ? score.Total : 0f;
        if (total > lastTotal) Cash += Mathf.RoundToInt(total - lastTotal);
        lastTotal = total;

        target = Target.None;
        if (!inside || !menu.InHubView)
        {
            placeText.text = "";
            return;
        }

        // Let the suspension settle, then hold the car still.
        if (settle < 2f && (settle += Time.deltaTime) >= 2f) body.constraints = RigidbodyConstraints.FreezeAll;

        var kb = Keyboard.current;
        var pad = Gamepad.current;

        if (sitting)
        {
            placeText.text = "";
            onFoot.seatEye = SeatEye();
            if (leaving)
            {
                // Roll the door up, then head out.
                door = Mathf.MoveTowards(door, 1f, Time.deltaTime / doorTime);
                PoseDoor(door);
                if (door >= 1f) menu.DriveOut();
                return;
            }
            // Enter / A opens the door and drives out.
            leaving = !PhoneSystem.IsOpen && ((kb != null && kb.enterKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame));
            return;
        }

        walkPosition = onFoot.player.transform.position;
        walkYaw = onFoot.Yaw;
        if (Tuning) ShowTuneValues();

        if (!ShopOpen) FindTarget();
        placeText.text = target == Target.Laptop ? "LAPTOP" : target == Target.Paint ? "PAINT AND TUNING"
            : target == Target.Car ? "YOUR CAR" : "";

        bool use = !PhoneSystem.IsOpen && (kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame);
        if (!use) return;
        if (ShopOpen) CloseShop();
        else if (target == Target.Laptop) OpenShop();
        else if (target == Target.Paint) OpenTune();
        else if (target == Target.Car) GetIn();
    }

    // Picks whichever thing in reach is closest to where you are looking.
    void FindTarget()
    {
        float best = lookAngle;
        Consider(Target.Laptop, laptop.position + Vector3.up * 0.1f, Flat(laptop.position) < laptopReach, ref best);
        // The tyre rack is only there once the tools are bought.
        Consider(Target.Paint, paintAnchor.position, !NewOwned && Owned(1) && Flat(paintAnchor.position) < paintReach, ref best);

        var t = car.transform;
        float side = t.InverseTransformPoint(onFoot.player.transform.position).x > 0f ? 1f : -1f;
        Consider(Target.Car, t.position + t.right * side * 0.95f + t.up * 0.15f, Flat(t.position) < carRange, ref best);
        // A hood or trunk dot takes priority.
        if (lids && lids.Aiming) target = Target.None;
    }

    void Consider(Target what, Vector3 point, bool inReach, ref float best)
    {
        if (!inReach) return;
        float angle = Vector3.Angle(lens.transform.forward, point - lens.transform.position);
        if (angle >= best) return;
        best = angle;
        target = what;
        dotPoint = point;
    }

    float Flat(Vector3 point)
    {
        Vector3 d = point - onFoot.player.transform.position;
        d.y = 0;
        return d.magnitude;
    }

    // The white circle sits on the thing you are about to use.
    void LateUpdate()
    {
        if (inside && menu.InHubView && Tuning) LookAtCar();

        Vector3 screen = target == Target.None ? Vector3.zero : lens.WorldToScreenPoint(dotPoint);
        bool show = target != Target.None && screen.z > 0f;
        dot.gameObject.SetActive(show);
        if (!show) return;
        var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)dot.parent, screen, eye, out var world))
            dot.position = world;
    }

    // F / Triangle / Y gets in the car when the circle is on it, and back out again.
    void ExitKey()
    {
        if (!inside || !menu.InHubView || ShopOpen || leaving) return;
        if (sitting) GetOut();
        else if (target == Target.Car) GetIn();
    }

    void GetIn()
    {
        sitting = true;
        target = Target.None;
        lens.nearClipPlane = 0.025f;
        onFoot.Sit(SeatEye(), car.transform.eulerAngles.y);
    }

    void GetOut()
    {
        sitting = false;
        // Step out on the side the steering wheel is on.
        var wheel = onFoot.followCam.driverAnchor;
        float side = wheel && car.transform.InverseTransformPoint(wheel.position).x > 0f ? 1f : -1f;
        Vector3 spot = car.transform.position + car.transform.right * side * 1.7f;
        spot.y = playerSpawn.position.y + 0.95f;
        walkPosition = spot;
        walkYaw = car.transform.eulerAngles.y;
        onFoot.Place(walkPosition, walkYaw);
        ShowPlayer(true);
        lens.nearClipPlane = 0.08f;
    }

    // Same eye point as the first person driving camera.
    Vector3 SeatEye()
    {
        var t = car.transform;
        var wheel = onFoot.followCam.driverAnchor;
        return wheel ? wheel.position - t.forward * 0.56f + t.up * 0.28f
                     : t.TransformPoint(onFoot.followCam.driverPosition);
    }

    void OpenShop()
    {
        shopPanel.SetActive(true);
        Fit(shopPanel, 800f);
        onFoot.frozen = true;
        Refresh();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(upgradeButtons[0].gameObject);
    }

    // Shrinks a panel on screens too short for it.
    void Fit(GameObject panel, float height)
    {
        float room = ((RectTransform)canvas.transform).rect.height - 20f;
        panel.transform.localScale = Vector3.one * Mathf.Min(1f, room / height);
    }

    void HookTuning()
    {
        for (int i = 0; i < tuneSliders.Length; i++)
        {
            if (!tuneSliders[i]) continue;
            int n = i;
            // The menu's own slider applies and saves the value.
            tuneSliders[i].onValueChanged.AddListener(v => { menu.sliders[n].value = v; Unfreeze(); });
        }
        for (int i = 0; i < tuneSwatches.Length; i++)
        {
            int n = i;
            tuneSwatches[i].onClick.AddListener(() => menu.swatches[n].onClick.Invoke());
        }
        tuneRim.onClick.AddListener(() => menu.rimButton.onClick.Invoke());
        tuneGearbox.onClick.AddListener(() => menu.gearboxButton.onClick.Invoke());
        tunePage.onClick.AddListener(() => ShowPage(tunePages[0].activeSelf ? 1 : 0));
        tuneReset.onClick.AddListener(() =>
        {
            (tunePages[0].activeSelf ? menu.garageReset : menu.setupReset).onClick.Invoke();
            SyncTuning();
            Unfreeze();
        });
        tuneBack.onClick.AddListener(CloseShop);
    }

    // Lets the suspension move so ride height and spring changes show.
    void Unfreeze()
    {
        body.constraints = RigidbodyConstraints.None;
        settle = 0f;
    }

    void OpenTune()
    {
        shopPanel.SetActive(false);
        tunePanel.SetActive(true);
        Fit(tunePanel, 860f);
        ShowPage(0);
        orbit = 145f; // front corner, seen from the door
        tuneHeight = 2.4f;
        tuneFov = 46f;
        onFoot.frozen = true;
        lens.fieldOfView = 58f;
        Unfreeze();
        SyncTuning();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(tunePage.gameObject);
    }

    void ShowPage(int page)
    {
        for (int i = 0; i < tunePages.Length; i++) tunePages[i].SetActive(i == page);
        tunePage.GetComponentInChildren<Text>(true).text = page == 0 ? "MORE SETUP" : "PAINT AND BASICS";
    }

    void SyncTuning()
    {
        menu.sliders[3].maxValue = DriftRun.TotalMedals >= menu.engineCost ? menu.upgradedTorqueLimit : menu.stockTorqueLimit;
        for (int i = 0; i < tuneSliders.Length; i++)
        {
            var s = tuneSliders[i];
            if (!s) continue;
            var source = menu.sliders[i];
            s.minValue = source.minValue;
            s.maxValue = source.maxValue;
            s.wholeNumbers = source.wholeNumbers;
            s.SetValueWithoutNotify(source.value);
        }
        for (int i = 0; i < tuneSwatches.Length; i++)
        {
            var label = tuneSwatches[i].GetComponentInChildren<Text>(true);
            if (label) label.text = DriftRun.TotalMedals < menu.paintCost[i] ? menu.paintCost[i] + " medals" : "";
        }
        ShowTuneValues();
    }

    void ShowTuneValues()
    {
        for (int i = 0; i < tuneValues.Length; i++)
            if (tuneValues[i]) tuneValues[i].text = menu.values[i].text;
        tuneRim.GetComponentInChildren<Text>(true).text = menu.rimLabel.text;
        tuneGearbox.GetComponentInChildren<Text>(true).text = menu.gearboxLabel.text;
    }

    [Header("Tuning camera (metres from the car spot)")]
    public float tuneDistance = 5.6f;
    [Tooltip("Everything this close to the car is never clipped.")]
    public float tuneClearance = 2.7f;
    float tuneHeight, tuneFov;
    readonly Vector3[] panelCorners = new Vector3[4];

    // Keeps the camera on the car while tuning. Drag or use the right stick to move
    // around and up or down, and scroll to zoom.
    void LookAtCar()
    {
        var mouse = Mouse.current;
        var pad = Gamepad.current;
        bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
        if (mouse != null && !overUI)
        {
            if (mouse.leftButton.isPressed)
            {
                Vector2 drag = mouse.delta.ReadValue();
                orbit += drag.x * 0.3f;
                tuneHeight -= drag.y * 0.006f;
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f) tuneFov -= Mathf.Sign(scroll) * 3f;
        }
        if (pad != null)
        {
            Vector2 stick = pad.rightStick.ReadValue();
            if (Mathf.Abs(stick.x) > 0.2f) orbit += stick.x * 100f * Time.deltaTime;
            if (Mathf.Abs(stick.y) > 0.2f) tuneHeight -= stick.y * 1.5f * Time.deltaTime;
        }
        tuneHeight = Mathf.Clamp(tuneHeight, 1.1f, 2.9f);
        tuneFov = Mathf.Clamp(tuneFov, 30f, 60f);

        // The car nearly fills the room, so the camera circles outside it and the near
        // clip plane cuts away whatever wall is in the way.
        float angle = orbit * Mathf.Deg2Rad;
        Vector3 centre = carSpot.position;
        float floor = centre.y - 0.75f;
        var from = new Vector3(centre.x + Mathf.Sin(angle) * tuneDistance, floor + tuneHeight, centre.z + Mathf.Cos(angle) * tuneDistance);
        Vector3 target = new Vector3(centre.x, floor + 0.6f, centre.z);
        lens.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
        lens.fieldOfView = tuneFov;
        lens.nearClipPlane = Mathf.Max(0.1f, Vector3.Distance(from, target) - tuneClearance);

        // Shifts the picture, without turning the camera, to centre the car beside the panel.
        ((RectTransform)tunePanel.transform).GetWorldCorners(panelCorners);
        var canvas = tunePanel.GetComponentInParent<Canvas>().rootCanvas;
        var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        float left = RectTransformUtility.WorldToScreenPoint(eye, panelCorners[0]).x;
        lens.ResetProjectionMatrix();
        var projection = lens.projectionMatrix;
        projection.m02 = Mathf.Clamp(1f - left / Screen.width, 0f, 0.45f);
        lens.projectionMatrix = projection;
    }

    public void CloseShop()
    {
        if (Tuning) { lens.fieldOfView = 70f; lens.nearClipPlane = 0.08f; lens.ResetProjectionMatrix(); }
        tunePanel.SetActive(false);
        shopPanel.SetActive(false);
        onFoot.frozen = false;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }

    void Buy(int i)
    {
        int level = Level(i);
        if (level >= prices.Length || Cash < prices[level]) return;
        Cash -= prices[level];
        PlayerPrefs.SetInt("drift.upgrade." + i, level + 1);
        PlayerPrefs.Save();
        ApplyUpgrades();
        Refresh();
    }

    void BuyGarage(int i)
    {
        // The mess has to go before anything new fits.
        bool locked = (i == 1 || i == 2 || i == 3) && !Owned(0);
        if (Owned(i) || locked || Cash < garagePrices[i]) return;
        Cash -= garagePrices[i];
        PlayerPrefs.SetInt("drift.garage." + i, 1);
        PlayerPrefs.Save();
        ApplyGarage();
        Refresh();
    }

    void BuyNewGarage()
    {
        if (NewOwned || Cash < newGaragePrice) return;
        Cash -= newGaragePrice;
        PlayerPrefs.SetInt("drift.garage2", 1);
        PlayerPrefs.Save();
        ApplyGarage();
        Refresh();
        CloseShop();
        // Start the player off inside the new place.
        door = 0f;
        PoseDoor(door);
        walkPosition = playerSpawn.position + Vector3.up * 0.95f;
        walkYaw = playerSpawn.eulerAngles.y;
        onFoot.Place(walkPosition, walkYaw);
        ShowPlayer(true);
        lens.nearClipPlane = 0.08f;
    }

    // Shows whatever has been bought. A new garage is bare and messy.
    void ApplyGarage()
    {
        if (messGroup) messGroup.SetActive(!Owned(0));
        if (toolsGroup) toolsGroup.SetActive(Owned(1));
        if (storageGroup) storageGroup.SetActive(Owned(2));
        if (signsGroup) signsGroup.SetActive(Owned(3));
        if (lightsGroup) lightsGroup.SetActive(Owned(4));
        foreach (var lamp in lamps) lamp.intensity = Owned(4) ? brightLight : dimLight;
        foreach (var c in propColliders) c.enabled = Owned(1) || Owned(2);

        // The laptop sits on a folding table until there is a workbench for it.
        desk.SetActive(!Owned(1));
        var spot = Owned(1) ? benchSpot : deskSpot;
        laptop.SetPositionAndRotation(spot.position, spot.rotation);

        if (newGarage) newGarage.SetActive(NewOwned);
        if (!NewOwned) return;
        foreach (var part in oldGarageParts) if (part) part.SetActive(false);
        foreach (var c in propColliders) c.enabled = false;
        doorFrame = newDoorFrame;
        doorPanels = newDoorPanels;
        playerSpawn = newSpawn;
        desk.SetActive(true);
        desk.transform.position = newDeskSpot.position;
        laptop.SetPositionAndRotation(newLaptopSpot.position, newLaptopSpot.rotation);
    }

    void Refresh()
    {
        cashText.text = "$" + Cash;
        if (newGarageButton) newGarageButton.GetComponentInChildren<Text>(true).text = "New garage with loft   " + (NewOwned ? "OWNED" : "$" + newGaragePrice);
        foreach (var b in garageButtons) b.interactable = !NewOwned;
        for (int i = 0; i < garageButtons.Length; i++)
        {
            var text = garageButtons[i].GetComponentInChildren<Text>(true);
            string state = Owned(i) ? "DONE" : (i == 1 || i == 2 || i == 3) && !Owned(0) ? "clean up first" : "$" + garagePrices[i];
            text.text = GarageNames[i] + "   " + state;
        }
        for (int i = 0; i < upgradeButtons.Length; i++)
        {
            int level = Level(i);
            var label = upgradeButtons[i].GetComponentInChildren<Text>(true);
            label.text = Names[i] + "   " + level + "/" + prices.Length + "   "
                + (level >= prices.Length ? "MAXED" : "$" + prices[level]);
        }
    }

    void ApplyUpgrades()
    {
        car.powerBoost = 1f + 0.12f * Level(0);
        car.speedBonus = 8f * Level(0);
        car.gripBoost = 1f + 0.04f * Level(1);
        car.brakeBoost = 1f + 0.12f * Level(2);
        car.steerBonus = 3f * Level(3);
        body.mass = car.vehicleMass * (1f - 0.05f * Level(4));
    }
}
