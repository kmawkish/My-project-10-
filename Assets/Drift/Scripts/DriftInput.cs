using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using System.Collections.Generic;

// Keyboard, gamepad and wheel. Press F1 in play mode to calibrate a wheel.
[DefaultExecutionOrder(-50)]
public class DriftInput : MonoBehaviour
{
    public float keyboardSteerSpeed = 2.8f;
    public float keyboardReturnSpeed = 5f;

    public float Steer { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public float Clutch { get; private set; }
    public float Handbrake { get; private set; }
    public bool UsingWheel { get; private set; }
    public string Prompt { get; private set; } = "";

    // Set while the driver is out of the car: the car is parked and ignores driving input.
    [System.NonSerialized] public bool OnFoot;

    // Set by countdowns, results and replays.
    [System.NonSerialized] public bool Locked;

    bool up, down, reset, toggle, exit;
    public bool TakeExit() { var v = exit; exit = false; return v; }
    public bool TakeShiftUp() { var v = up; up = false; return v; }
    public bool TakeShiftDown() { var v = down; down = false; return v; }
    public bool TakeReset() { var v = reset; reset = false; return v; }
    public bool TakeToggleAuto() { var v = toggle; toggle = false; return v; }

    [System.Serializable] class Bind { public string path = ""; public float rest; public float full = 1; }
    [System.Serializable] class Wheel
    {
        public bool done;
        public Bind left = new Bind(), right = new Bind(), throttle = new Bind(), brake = new Bind(),
                    clutch = new Bind(), handbrake = new Bind(), up = new Bind(), down = new Bind();
    }

    Wheel wheel = new Wheel();
    int step = -1;
    float keySteer, lastWheelSteer, lastWheelThrottle;
    bool wheelUpHeld, wheelDownHeld;
    readonly Dictionary<string, float> baseline = new Dictionary<string, float>();

    static readonly string[] Steps = {
        "Center the wheel and release all pedals", "Turn fully LEFT and hold", "Turn fully RIGHT and hold",
        "Hold THROTTLE fully", "Hold BRAKE fully", "Hold CLUTCH fully", "Hold HANDBRAKE",
        "Hold SHIFT UP paddle", "Hold SHIFT DOWN paddle" };

    // Drive the car from code (tests, AI, replays). Disable this component first.
    public void SetInputs(float steer, float throttle, float brake, float handbrake)
    {
        Steer = steer; Throttle = throttle; Brake = brake; Handbrake = handbrake;
    }

    // Some wheels report as gamepads. A calibrated one is handled as a wheel only.
    bool IsWheel(InputDevice device) =>
        wheel.done && InputSystem.FindControl(wheel.left.path)?.device == device;

    int calibrationFrame;

    public void BeginCalibration()
    {
        step = 0; wheel = new Wheel(); baseline.Clear();
        calibrationFrame = Time.frameCount;
    }

    void Awake()
    {
        var json = PlayerPrefs.GetString("drift.wheel", "");
        if (json.Length > 0) JsonUtility.FromJsonOverwrite(json, wheel);
    }

    static IEnumerable<AxisControl> Axes()
    {
        foreach (var d in InputSystem.devices)
        {
            if (!(d is Joystick || d is Gamepad)) continue;
            foreach (var c in d.allControls)
                if (c is AxisControl a && !c.synthetic) yield return a;
        }
    }

    static float Read(Bind b)
    {
        if (b.path.Length == 0) return 0;
        var c = InputSystem.FindControl(b.path) as AxisControl;
        if (c == null || c.device.lastUpdateTime <= 0) return 0;
        return Mathf.Clamp01(Mathf.InverseLerp(b.rest, b.full, c.ReadValue()));
    }

    void Update()
    {
        var kb = Keyboard.current;
        var pad = Gamepad.current;

        if (kb != null && kb.f1Key.wasPressedThisFrame) BeginCalibration();
        if (step >= 0) { Calibrate(kb); Steer = Throttle = Brake = Clutch = 0; Handbrake = 1; return; }
        Prompt = "";

        float kSteer = 0, kThr = 0, kBrk = 0, kClu = 0, kHand = 0;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kSteer -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kSteer += 1;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) kThr = 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) kBrk = 1;
            if (kb.leftShiftKey.isPressed) kClu = 1;
            if (kb.spaceKey.isPressed) kHand = 1;
            if (kb.eKey.wasPressedThisFrame) up = true;
            if (kb.qKey.wasPressedThisFrame) down = true;
            if (kb.rKey.wasPressedThisFrame) reset = true;
            if (kb.mKey.wasPressedThisFrame) toggle = true;
            if (kb.fKey.wasPressedThisFrame) exit = true;
        }
        float rate = Mathf.Abs(kSteer) > 0 ? keyboardSteerSpeed : keyboardReturnSpeed;
        keySteer = Mathf.MoveTowards(keySteer, kSteer, rate * Time.deltaTime);

        float steer = keySteer, thr = kThr, brk = kBrk, clu = kClu, hand = kHand;
        bool other = kSteer != 0 || kThr > 0 || kBrk > 0;

        if (pad != null && !IsWheel(pad))
        {
            float s = pad.leftStick.x.ReadValue();
            s = Mathf.Abs(s) < 0.08f ? 0 : Mathf.Sign(s) * Mathf.Pow(Mathf.InverseLerp(0.08f, 1f, Mathf.Abs(s)), 1.4f);
            if (s != 0) steer = s;
            float rt = pad.rightTrigger.ReadValue(), lt = pad.leftTrigger.ReadValue();
            thr = Mathf.Max(thr, rt);
            brk = Mathf.Max(brk, lt);
            if (pad.buttonSouth.isPressed) hand = 1;
            if (pad.buttonWest.isPressed) clu = 1;
            if (pad.rightShoulder.wasPressedThisFrame) up = true;
            if (pad.leftShoulder.wasPressedThisFrame) down = true;
            if (pad.buttonNorth.wasPressedThisFrame) exit = true;
            if (pad.buttonEast.wasPressedThisFrame) reset = true;
            if (pad.selectButton.wasPressedThisFrame) toggle = true;
            if (s != 0 || rt > 0.05f || lt > 0.05f) other = true;
        }

        if (other) UsingWheel = false;

        if (wheel.done)
        {
            float ws = Read(wheel.right) - Read(wheel.left);
            float wt = Read(wheel.throttle);
            if (!other && (Mathf.Abs(ws - lastWheelSteer) > 0.01f || Mathf.Abs(wt - lastWheelThrottle) > 0.05f)) UsingWheel = true;
            lastWheelSteer = ws; lastWheelThrottle = wt;
            if (UsingWheel)
            {
                steer = ws;
                thr = Mathf.Max(thr, wt);
                brk = Mathf.Max(brk, Read(wheel.brake));
                clu = Mathf.Max(clu, Read(wheel.clutch));
                hand = Mathf.Max(hand, Read(wheel.handbrake));
            }
            bool u = Read(wheel.up) > 0.5f, d = Read(wheel.down) > 0.5f;
            if (u && !wheelUpHeld) up = true;
            if (d && !wheelDownHeld) down = true;
            wheelUpHeld = u; wheelDownHeld = d;
        }

        Steer = Mathf.Clamp(steer, -1, 1);
        Throttle = thr; Brake = brk; Clutch = clu; Handbrake = hand;

        if (OnFoot || Locked)
        {
            Steer = Throttle = Brake = Clutch = 0; Handbrake = 1;
            up = down = reset = toggle = false;
        }
    }

    void Calibrate(Keyboard kb)
    {
        if (kb == null) { step = -1; return; }
        Prompt = "WHEEL SETUP " + (step + 1) + "/" + Steps.Length + "\n" + Steps[step] + "\nEnter = confirm   Backspace = skip   Esc = cancel";
        if (kb.escapeKey.wasPressedThisFrame) { step = -1; wheel = new Wheel(); Awake(); return; }
        if (Time.frameCount == calibrationFrame) return;
        bool ok = kb.enterKey.wasPressedThisFrame;
        bool skip = step >= 5 && kb.backspaceKey.wasPressedThisFrame;
        if (!ok && !skip) return;

        if (ok)
        {
            if (step == 0) { foreach (var a in Axes()) baseline[a.path] = a.ReadValue(); }
            else
            {
                AxisControl best = null; float bestDelta = 0.15f;
                foreach (var a in Axes())
                {
                    baseline.TryGetValue(a.path, out var rest);
                    float delta = Mathf.Abs(a.ReadValue() - rest);
                    if (delta > bestDelta) { bestDelta = delta; best = a; }
                }
                if (best == null) return; // nothing moved, stay on this step
                baseline.TryGetValue(best.path, out var r);
                var b = new[] { wheel.left, wheel.right, wheel.throttle, wheel.brake, wheel.clutch, wheel.handbrake, wheel.up, wheel.down }[step - 1];
                b.path = best.path; b.rest = r; b.full = best.ReadValue();
            }
        }
        step++;
        if (step >= Steps.Length)
        {
            step = -1; wheel.done = true;
            PlayerPrefs.SetString("drift.wheel", JsonUtility.ToJson(wheel));
            PlayerPrefs.Save();
        }
    }
}
