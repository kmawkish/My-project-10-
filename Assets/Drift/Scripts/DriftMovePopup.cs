using UnityEngine;
using UnityEngine.UI;

// Shows the latest drift move, for example TRANSITION 200.
public class DriftMovePopup : MonoBehaviour
{
    public DriftScore score;
    public Text label;
    public Color goodColour = Color.white;
    public Color failColour = new Color(1f, 0.25f, 0.2f);
    public float showSeconds = 1.6f, fadeSeconds = 0.35f, punch = 0.3f;

    float age = 100f, failHold;

    void Awake()
    {
        score.Move += Show;
        label.text = "";
    }

    void OnDestroy()
    {
        if (score) score.Move -= Show;
    }

    void OnDisable()
    {
        age = 100f; failHold = 0;
        label.text = "";
    }

    void Show(string move, float points, bool failed)
    {
        if (!isActiveAndEnabled || (failHold > 0 && !failed)) return;
        label.text = move + "    " + (failed ? "-" : "") + Mathf.RoundToInt(points);
        label.color = failed ? failColour : goodColour;
        failHold = failed ? 1f : 0;
        age = 0;
    }

    void Update()
    {
        failHold -= Time.deltaTime;
        if (age > showSeconds) { label.text = ""; return; }
        age += Time.deltaTime;
        var c = label.color;
        c.a = Mathf.Clamp01((showSeconds - age) / fadeSeconds);
        label.color = c;
        label.rectTransform.localScale = Vector3.one * (1f + punch * Mathf.Clamp01(1f - age / 0.15f));
    }
}
