using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

// Main menu with showroom, tracks, garage, setup, settings, results, replay and photo mode.
// All UI and showroom objects are ordinary scene objects you can edit.
public class DriftMenu : MonoBehaviour
{
    enum View { Driving, Main, Tracks, Garage, Setup, Settings, Results, Replay, Photo, Driver, Hub }

    [Header("Game")]
    public DriftCar car;
    public DriftCamera cam;
    public DriftInput input;
    public DriftOnFoot onFoot;
    public DriftRun run;
    public DriftGarageHub hub;

    bool inHub;
    public bool InHubView => view == View.Hub;

    void EnterHub()
    {
        run.Abort();
        hub.Enter();
        Show(View.Hub);
    }

    public void OpenHubCustomise() => Show(View.Garage);

    // The closet in the new garage opens the same driver screen as the main menu.
    public void OpenHubDriver() { yaw = 270f; Show(View.Driver); }

    public bool PhoneAllowed => view == View.Driving || (view == View.Hub && !hub.ShopOpen);

    // The phone's Time Trial app.
    public void PhoneStartTrial()
    {
        // Leave the garage first, or it would move the car back after we place it.
        if (view == View.Hub) Show(View.Driving);
        StartRun(0);
        cam.Snap();
    }

    // Gets in the car in the garage and puts it on the first track's start.
    public void DriveOut()
    {
        Show(View.Driving);
        car.Teleport(spawns[0].position, spawns[0].rotation);
        cam.Snap();
    }

    [Header("Screens")]
    public GameObject drivingHud;
    public GameObject mainPanel, tracksPanel, garagePanel, settingsPanel;
    public GameObject setupPanel, resultsPanel, replayPanel, photoPanel;
    public Button driveButton, tracksButton, garageButton, settingsButton, quitButton;
    public Button tracksBack, garageBack, settingsBack, mainMenuButton;
    public Button setupButton, setupBack, retryButton, replayButton, freeButton, resultsMenuButton;
    public Button replayStop, photoButton, captureButton, photoBack;
    public Button tuningButton;

    [Header("Driver")]
    public GameObject driverPanel;
    public Button driverButton, driverBack;
    public Transform driverDummy;
    public Text resultsText;

    [Header("Tracks")]
    public Button[] trackButtons;
    public Text[] trackRecords;
    public Transform[] spawns;

    // 0 lock, 1 front grip, 2 rear grip, 3 torque, 4 countersteer, 5 spin assist, 6 camera, 7 volume, 8 camber,
    // 9 ride height, 10 springs, 11 anti-roll, 12 brake bias, 13 handbrake, 14 final drive, 15 front toe, 16 rear toe, 17 tyres
    [Header("Sliders")]
    public Slider[] sliders = new Slider[18];
    public Text[] values = new Text[18];
    public Button gearboxButton, wheelButton, garageReset, settingsReset, setupReset;
    public Text gearboxLabel;

    [Header("Paint and rims (cost = medals needed)")]
    public Material paint;
    public Button[] swatches;
    public Color[] colours;
    public int[] paintCost = { 0, 0, 0, 0, 2, 4, 6, 8 };
    public Text[] paintLocks;
    public Material rim;
    public Button rimButton;
    public Text rimLabel;
    public string[] rimNames = { "Silver", "Gold", "Black", "Red" };
    public Color[] rimColours;
    public int[] rimCost = { 0, 3, 5, 10 };

    [Header("Engine upgrade")]
    public int engineCost = 9;
    public float stockTorqueLimit = 700f, upgradedTorqueLimit = 850f;

    [Header("Showroom")]
    public Transform showroom;
    public Transform turntable;
    public Transform showroomCar;
    public float autoSpin = 18f;
    public float menuShift = 1.7f; // moves the car right of the main menu tiles

    float[] defaults;
    Material runtimePaint, runtimeRim;
    View view, settingsReturn, setupReturn = View.Garage;
    Camera lens;
    float gameFov, yaw = 270f, pitch = 9f, zoom = 7.5f, idle;
    int rimIndex;
    bool dragging, capturing;

    void Start()
    {
        lens = cam.GetComponent<Camera>();
        gameFov = lens.fieldOfView;

        defaults = new float[sliders.Length];
        sliders[3].maxValue = DriftRun.TotalMedals >= engineCost ? upgradedTorqueLimit : stockTorqueLimit;
        for (int i = 0; i < sliders.Length; i++)
        {
            int n = i;
            defaults[i] = Get(i);
            sliders[i].SetValueWithoutNotify(PlayerPrefs.GetFloat("drift.tune." + i, defaults[i]));
            Set(i, sliders[i].value);
            sliders[i].onValueChanged.AddListener(x => { Set(n, x); PlayerPrefs.SetFloat("drift.tune." + n, x); });
        }

        // Runtime copies so the material assets are left alone.
        runtimePaint = Copy(paint);
        runtimeRim = Copy(rim);
        SetPaint(PlayerPrefs.GetInt("drift.paint", 0));
        SetRim(PlayerPrefs.GetInt("drift.rim", 0));
        for (int i = 0; i < swatches.Length; i++)
        {
            int n = i;
            swatches[i].onClick.AddListener(() => SetPaint(n));
        }
        rimButton.onClick.AddListener(NextRim);

        car.automatic = PlayerPrefs.GetInt("drift.auto", 1) == 1;
        gearboxButton.onClick.AddListener(() =>
        {
            car.automatic = !car.automatic;
            PlayerPrefs.SetInt("drift.auto", car.automatic ? 1 : 0);
        });

        for (int i = 0; i < trackButtons.Length; i++)
        {
            int n = i;
            trackButtons[i].onClick.AddListener(() => StartRun(n));
        }

        driveButton.onClick.AddListener(() => Show(View.Driving));
        tracksButton.onClick.AddListener(() => Show(View.Tracks));
        garageButton.onClick.AddListener(() => { if (hub) EnterHub(); else Show(View.Garage); });
        settingsButton.onClick.AddListener(OpenSettings);
        quitButton.onClick.AddListener(Quit);
        tracksBack.onClick.AddListener(() => Show(View.Main));
        garageBack.onClick.AddListener(() => Show(inHub ? View.Hub : View.Main));
        setupButton.onClick.AddListener(() => { setupReturn = View.Garage; Show(View.Setup); });
        if (tuningButton) tuningButton.onClick.AddListener(() => { setupReturn = View.Main; Show(View.Setup); });
        setupBack.onClick.AddListener(() => Show(setupReturn));
        settingsBack.onClick.AddListener(() => Show(settingsReturn));
        mainMenuButton.onClick.AddListener(() => Show(View.Main));
        wheelButton.onClick.AddListener(() => { Show(View.Driving); input.BeginCalibration(); });
        garageReset.onClick.AddListener(() => { ResetSliders(0, 4); ResetSliders(8, 9); SetPaint(0); SetRim(0); });
        setupReset.onClick.AddListener(() => ResetSliders(9, sliders.Length));
        settingsReset.onClick.AddListener(() => ResetSliders(4, 8));

        retryButton.onClick.AddListener(() => StartRun(run.Track));
        replayButton.onClick.AddListener(() => { run.StartReplay(); Show(View.Replay); });
        driverButton.onClick.AddListener(() => { yaw = 270f; Show(View.Driver); });
        driverBack.onClick.AddListener(() => Show(inHub ? View.Hub : View.Main));
        replayStop.onClick.AddListener(() => { run.StopReplay(); Show(View.Results); });
        freeButton.onClick.AddListener(() => { run.Abort(); Show(View.Driving); });
        resultsMenuButton.onClick.AddListener(() => Show(View.Main));
        photoButton.onClick.AddListener(() => Show(View.Photo));
        photoBack.onClick.AddListener(() => Show(View.Settings));
        captureButton.onClick.AddListener(() => StartCoroutine(Capture()));
        run.Finished += () => Show(View.Results);

        Show(View.Main);
    }

    void StartRun(int track)
    {
        if (track < 0) return;
        onFoot.Enter();
        run.Abort();
        car.Teleport(spawns[track].position, spawns[track].rotation);
        run.Begin(track);
        Show(View.Driving);
    }

    Material Copy(Material source)
    {
        var copy = new Material(source);
        foreach (var root in new[] { car.transform, showroomCar })
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                    if (shared[i] == source) { shared[i] = copy; changed = true; }
                if (changed) r.sharedMaterials = shared;
            }
        return copy;
    }

    void ResetSliders(int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            sliders[i].value = defaults[i];
            PlayerPrefs.DeleteKey("drift.tune." + i);
        }
    }

    void SetPaint(int i)
    {
        i = Mathf.Clamp(i, 0, colours.Length - 1);
        if (DriftRun.TotalMedals < paintCost[i]) return;
        runtimePaint.SetColor("_BaseColor", colours[i]);
        ApplyNamedColor("Body", colours[i]);
        ApplyNamedColor("Kit_Fenders", colours[i]);
        ApplyNamedColor("Bumper", colours[i]);
        ApplyNamedColor("Hood", colours[i]);
        ApplyNamedColor("Trunk", colours[i]);
        PlayerPrefs.SetInt("drift.paint", i);
    }

    void SetRim(int i)
    {
        rimIndex = Mathf.Clamp(i, 0, rimColours.Length - 1);
        if (DriftRun.TotalMedals < rimCost[rimIndex]) rimIndex = 0;
        runtimeRim.SetColor("_BaseColor", rimColours[rimIndex]);
        ApplyNamedColor("Rim_", rimColours[rimIndex]);
        rimLabel.text = "Rims: " + rimNames[rimIndex];
        PlayerPrefs.SetInt("drift.rim", rimIndex);
    }

    void ApplyNamedColor(string namePrefix, Color color)
    {
        foreach (var root in new[] { car.transform, showroomCar })
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.gameObject.name.StartsWith(namePrefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var material in renderer.materials)
                {
                    // Body colours go on paint only. The KV's rims also keep their chrome and trim.
                    if (namePrefix == "Rim_" ? material.name.StartsWith("CTS_") && !material.name.StartsWith("CTS_Rim") : !material.name.Contains("Paint")) continue;
                    if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                    else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
                }
            }
    }

    // Cycles through the rims you have unlocked.
    void NextRim()
    {
        for (int step = 1; step <= rimColours.Length; step++)
        {
            int i = (rimIndex + step) % rimColours.Length;
            if (DriftRun.TotalMedals >= rimCost[i]) { SetRim(i); return; }
        }
    }

    float Get(int i)
    {
        switch (i)
        {
            case 0: return car.maxSteerAngle;
            case 1: return car.frontGrip;
            case 2: return car.rearGrip;
            case 3: return car.peakTorque;
            case 4: return car.counterSteerAssist;
            case 5: return car.spinAssist;
            case 6: return cam.distance;
            case 8: return car.camber;
            case 9: return car.restLength;
            case 10: return car.spring;
            case 11: return car.antiRoll;
            case 12: return car.brakeBias;
            case 13: return car.handbrakeTorque;
            case 14: return car.finalDrive;
            case 15: return car.frontToe;
            case 16: return car.rearToe;
            case 17: return car.tyrePressure;
            default: return AudioListener.volume;
        }
    }

    void Set(int i, float v)
    {
        switch (i)
        {
            case 0: car.maxSteerAngle = v; break;
            case 1: car.frontGrip = v; break;
            case 2: car.rearGrip = v; break;
            case 3: car.peakTorque = v; break;
            case 4: car.counterSteerAssist = v; break;
            case 5: car.spinAssist = v; break;
            case 6: cam.distance = v; break;
            case 8: SetCamber(v); break;
            case 9: car.restLength = v; break;
            case 10: car.spring = v; break;
            case 11: car.antiRoll = v; break;
            case 12: car.brakeBias = v; break;
            case 13: car.handbrakeTorque = v; break;
            case 14: car.finalDrive = v; break;
            case 15: car.frontToe = v; break;
            case 16: car.rearToe = v; break;
            case 17: car.tyrePressure = v; break;
            default: AudioListener.volume = v; break;
        }
        string format = i == 0 || i == 3 || i == 5 || i == 10 || i == 11 || i == 13 ? "F0"
            : i == 8 || i == 15 || i == 16 || i == 17 ? "F1" : "F2";
        values[i].text = v.ToString(format);
    }

    // Tilts the showroom wheels to match the car.
    void SetCamber(float v)
    {
        car.camber = v;
        foreach (Transform t in showroomCar)
            if (t.name.StartsWith("Wheel_"))
                t.localRotation = Quaternion.Euler(0, 0, t.localPosition.x < 0 ? v : -v);
    }

    void OpenSettings()
    {
        settingsReturn = view;
        Show(View.Settings);
    }

    void Show(View next)
    {
        if (next == View.Hub) inHub = true;
        else if (inHub && (next == View.Main || next == View.Driving)) { inHub = false; hub.Leave(); }
        view = next;
        bool driving = view == View.Driving;
        bool inShowroom = view == View.Main || view == View.Tracks || view == View.Garage || view == View.Setup || view == View.Driver
                          || (view == View.Settings && settingsReturn == View.Main);
        if (inShowroom) { onFoot.Enter(); run.Abort(); }
        if (view == View.Hub) hub.Resume();

        drivingHud.SetActive(driving && !input.OnFoot);
        mainPanel.SetActive(view == View.Main);
        tracksPanel.SetActive(view == View.Tracks);
        garagePanel.SetActive(view == View.Garage);
        setupPanel.SetActive(view == View.Setup);
        settingsPanel.SetActive(view == View.Settings);
        resultsPanel.SetActive(view == View.Results);
        replayPanel.SetActive(view == View.Replay);
        photoPanel.SetActive(view == View.Photo);
        driverPanel.SetActive(view == View.Driver);
        mainMenuButton.gameObject.SetActive(view == View.Settings && (settingsReturn == View.Driving || settingsReturn == View.Hub));
        photoButton.gameObject.SetActive(view == View.Settings && settingsReturn == View.Driving);
        showroom.gameObject.SetActive(inShowroom);

        bool live = driving || view == View.Replay || view == View.Hub;
        Time.timeScale = live ? 1f : 0f;
        AudioListener.pause = !live;

        // The follow camera only runs while the menus aren't placing the camera themselves.
        bool wasEnabled = cam.enabled;
        cam.enabled = !inShowroom && !input.OnFoot && view != View.Photo && view != View.Replay;
        lens.fieldOfView = inShowroom ? 40f : inHub ? 70f : gameFov;
        if (cam.enabled && !wasEnabled) cam.Snap();
        if (view == View.Photo) { yaw = car.transform.eulerAngles.y + 140f; pitch = 12f; zoom = 7f; }
        if (inShowroom || view == View.Photo) PlaceCamera();

        if (view == View.Tracks) FillRecords();
        if (view == View.Garage) FillLocks();
        if (view == View.Results) FillResults();

        Selectable first = view == View.Main ? driveButton : view == View.Tracks ? trackButtons[0]
            : view == View.Garage ? sliders[0] : view == View.Setup ? sliders[9]
            : view == View.Settings ? sliders[4] : view == View.Results ? retryButton
            : view == View.Driver ? driverBack : view == View.Replay ? replayStop : view == View.Photo ? captureButton : (Selectable)null;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(first ? first.gameObject : null);
        if (driving) PlayerPrefs.Save();
    }

    static string MedalName(int medal) => medal == 3 ? "Gold" : medal == 2 ? "Silver" : medal == 1 ? "Bronze" : "-";

    void FillRecords()
    {
        for (int i = 0; i < trackRecords.Length; i++)
            trackRecords[i].text = DriftRun.Best(i) > 0
                ? MedalName(DriftRun.Medal(i)) + "   " + Mathf.RoundToInt(DriftRun.Best(i)) : "";
    }

    void FillLocks()
    {
        int medals = DriftRun.TotalMedals;
        for (int i = 0; i < paintLocks.Length; i++)
            paintLocks[i].text = medals < paintCost[i] ? paintCost[i] + " medals" : "";
        sliders[3].maxValue = medals >= engineCost ? upgradedTorqueLimit : stockTorqueLimit;
    }

    void FillResults()
    {
        int t = run.Track;
        if (t < 0) return;
        int medal = run.LastMedal;
        string next = medal >= 3 ? "" : "\nNext medal at " + (medal == 0 ? run.bronze[t] : medal == 1 ? run.silver[t] : run.gold[t]);
        resultsText.text = Mathf.RoundToInt(run.LastScore) + "\n" + (medal > 0 ? MedalName(medal) + " medal" : "No medal")
            + next + "\nBest " + Mathf.RoundToInt(DriftRun.Best(t)) + (run.NewBest ? "  (new)" : "")
            + (run.LastUnlocked > 0 ? "\n+" + run.LastUnlocked + " medals, " + DriftRun.TotalMedals + " total" : "");
        replayButton.interactable = run.HasReplay;
    }

    System.Collections.IEnumerator Capture()
    {
        if (capturing) yield break;
        capturing = true;
        photoPanel.SetActive(false);
        yield return null;
        var folder = Path.Combine(Application.persistentDataPath, "Photos");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "drift_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
        ScreenCapture.CaptureScreenshot(file);
        Debug.Log("Photo saved to " + file);
        yield return null;
        yield return null;
        capturing = false;
        if (view == View.Photo)
        {
            photoPanel.SetActive(true);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(captureButton.gameObject);
        }
    }

    void Update()
    {
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        bool calibrating = input.Prompt.Length > 0;
        bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
        bool start = pad != null && pad.startButton.wasPressedThisFrame;
        bool back = pad != null && pad.buttonEast.wasPressedThisFrame;

        if (!calibrating && !capturing && !PhoneSystem.SwallowsBack)
        {
            if (view == View.Driving) { if (esc || start) OpenSettings(); }
            else if (view == View.Settings) { if (esc || start || back) Show(settingsReturn); }
            else if (view == View.Photo) { if (esc || back) Show(View.Settings); }
            else if (view == View.Replay) { if (esc || back) { run.StopReplay(); Show(View.Results); } }
            else if (view == View.Setup) { if (esc || back) Show(setupReturn); }
            else if (view == View.Hub)
            {
                if (hub.ShopOpen) { if (esc || start || back) hub.CloseShop(); }
                else if (esc || start) OpenSettings();
            }
            else if ((view == View.Garage || view == View.Driver) && inHub) { if (esc || back) Show(View.Hub); }
            else if (view != View.Main) { if (esc || back) Show(View.Main); }
        }

        gearboxLabel.text = car.automatic ? "Gearbox: Auto" : "Gearbox: Manual";
        if (showroom.gameObject.activeSelf || view == View.Photo) Rotate(kb, pad);
    }

    // Drag to turn and tilt, scroll to zoom. Q / E or the right stick also work.
    void Rotate(Keyboard kb, Gamepad pad)
    {
        bool photo = view == View.Photo;
        float dt = Time.unscaledDeltaTime;
        float turn = 0, tilt = 0;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame)
                dragging = !EventSystem.current || !EventSystem.current.IsPointerOverGameObject();
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging)
            {
                var d = mouse.delta.ReadValue();
                turn += d.x * (photo ? 0.3f : -0.3f);
                tilt -= d.y * 0.15f;
                idle = 0;
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0) zoom = Mathf.Clamp(zoom - Mathf.Sign(wheel) * 0.5f, photo ? 3f : 5f, photo ? 14f : 11f);
        }
        if (kb != null)
        {
            if (kb.qKey.isPressed) { turn += 90f * dt; idle = 0; }
            if (kb.eKey.isPressed) { turn -= 90f * dt; idle = 0; }
        }
        if (pad != null)
        {
            var s = pad.rightStick.ReadValue();
            if (s.magnitude > 0.2f) { turn -= s.x * 120f * dt; tilt -= s.y * 40f * dt; idle = 0; }
        }

        idle += dt;
        if (!photo && view != View.Driver && !dragging && idle > 2f) turn += autoSpin * dt;
        yaw = (yaw + turn) % 360f;
        pitch = Mathf.Clamp(pitch + tilt, 3f, 60f);
        PlaceCamera();
    }

    // The showroom turns the car; photo mode moves the camera around it.
    void PlaceCamera()
    {
        bool photo = view == View.Photo;
        if (!photo) turntable.localRotation = Quaternion.Euler(0, yaw, 0);
        Vector3 focus = photo ? car.transform.position + Vector3.up * 0.2f : turntable.position + Vector3.up * 0.05f;
        if (view == View.Main) focus += Vector3.left * menuShift;
        if (view == View.Driver)
        {
            // Close up on the driver, to the right of the panel.
            focus = driverDummy.position + Vector3.up * 1.05f + Vector3.left * 0.85f;
            lens.transform.position = focus + Quaternion.Euler(6f, 0, 0) * new Vector3(0, 0, -3.3f);
            lens.transform.LookAt(focus);
            return;
        }
        lens.transform.position = focus + Quaternion.Euler(pitch, photo ? yaw : 0, 0) * new Vector3(0, 0, -zoom);
        lens.transform.LookAt(focus);
    }

    void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnDisable() { Time.timeScale = 1f; AudioListener.pause = false; }
}
