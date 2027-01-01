using UnityEngine;
using UnityEngine.UI;

// Tachometer, pedal bars and drift angle bar. The UI objects are ordinary scene objects. Move and restyle them freely.
public class DriftHUD : MonoBehaviour
{
    public DriftCar car;
    public DriftScore score;
    public DriftInput input;

    [Header("Dial")]
    public Text speedText;
    public Text gearText, odometerText;
    public Image rpmArc, handbrakeRing, handbrakeMark;

    [Header("Pedals: clutch, brake, handbrake, throttle")]
    public RectTransform steerMark;
    public RectTransform[] pedalFills = new RectTransform[4];

    [Header("Drift angle")]
    public Text angleText;
    public RectTransform anglePointer;
    public float pointerRange = 180f, pointerMaxAngle = 90f;

    [Header("Other")]
    public Text chainText;
    public Text promptText;

    // Degrees of the dial per 1000 rpm.
    const float DegreesPerThousand = 22.4f;
    const float SteerRange = 26f;
    float shownAngle;
    // Last values shown, so strings are only built when something changes.
    int lastGear = int.MinValue, lastSpeed = int.MinValue, lastTotal = int.MinValue, lastAngle = int.MinValue, lastChain = int.MinValue, lastMultiplier;

    void Update()
    {
        int gear = car.Gear;
        if (gear != lastGear) { lastGear = gear; gearText.text = gear < 0 ? "R" : gear.ToString(); }
        int speed = Mathf.RoundToInt(car.SpeedKmh);
        if (speed != lastSpeed) { lastSpeed = speed; speedText.text = Padded(speed, 3); }
        int total = Mathf.RoundToInt(score.Total);
        if (total != lastTotal) { lastTotal = total; odometerText.text = Padded(total, 7); }
        rpmArc.fillAmount = Mathf.Clamp(car.Rpm / 1000f, 0f, 10f) * DegreesPerThousand / 360f;

        var warning = input.Handbrake > 0.5f ? new Color(1f, 0.2f, 0.15f) : new Color(1f, 1f, 1f, 0.3f);
        handbrakeRing.color = handbrakeMark.color = warning;

        steerMark.anchoredPosition = new Vector2(input.Steer * SteerRange, steerMark.anchoredPosition.y);
        Pedal(0, input.Clutch);
        Pedal(1, input.Brake);
        Pedal(2, input.Handbrake);
        Pedal(3, input.Throttle);

        float angle = car.DriftAngle;
        shownAngle = Mathf.Lerp(shownAngle, angle, 1f - Mathf.Exp(-14f * Time.deltaTime));
        int degrees = Mathf.RoundToInt(Mathf.Abs(shownAngle));
        if (degrees != lastAngle) { lastAngle = degrees; angleText.text = degrees + "°"; }
        angleText.color = Mathf.Abs(shownAngle) > 70f ? new Color(1f, 0.3f, 0.2f) : Color.white;
        anglePointer.anchoredPosition = new Vector2(Mathf.Clamp(shownAngle / pointerMaxAngle, -1f, 1f) * pointerRange, anglePointer.anchoredPosition.y);

        int chain = score.Chain > 0 ? Mathf.RoundToInt(score.Chain) : -1;
        int multiplier = score.Multiplier;
        if (chain != lastChain || multiplier != lastMultiplier)
        {
            lastChain = chain; lastMultiplier = multiplier;
            chainText.text = chain >= 0 ? chain + "  x" + multiplier : "";
        }
        promptText.text = input.Prompt;
    }

    void Pedal(int i, float value) => pedalFills[i].anchorMax = new Vector2(1f, Mathf.Clamp01(value));

    // Leading zeros are shown dimmed.
    static string Padded(int value, int digits)
    {
        string number = value.ToString();
        if (number.Length >= digits) return number;
        return "<color=#FFFFFF55>" + new string('0', digits - number.Length) + "</color>" + number;
    }
}
