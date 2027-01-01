using UnityEngine;
using UnityEngine.InputSystem;

// The main menu as a glass panel standing in the showroom. The camera sways with the mouse and
// the panel's layers sit at different depths, which gives the parallax.
[DefaultExecutionOrder(200)]
public class WorldMenu : MonoBehaviour
{
    [Header("Placement")]
    public float distance = 2.7f;
    [Range(0f, 1f)] public float screenX = 0.73f, screenY = 0.5f;
    [Range(0.3f, 1f)] public float screenHeight = 0.86f;
    public float turn = 16f;                // degrees the panel is angled

    [Header("Parallax")]
    public float cameraSway = 0.22f;        // metres the camera drifts
    public float layerShift = 22f;          // canvas units the front layer slides
    public RectTransform[] layers;          // back to front
    public float[] layerDepth;              // 0 = fixed, 1 = moves the most

    Vector2 look;
    Vector2[] rest;
    Vector3 basePosition, swayed;
    Quaternion baseRotation;
    bool applied;

    void Awake()
    {
        if (layers == null) layers = new RectTransform[0];
        rest = new Vector2[layers.Length];
        for (int i = 0; i < layers.Length; i++) rest[i] = layers[i].anchoredPosition;
    }

    void OnEnable()
    {
        applied = false;
        var canvas = GetComponent<Canvas>();
        if (canvas) canvas.worldCamera = Camera.main;
        LateUpdate();
    }

    // Put the camera back where the menu had it before the next screen takes over.
    void OnDisable()
    {
        var cam = Camera.main;
        if (applied && cam && (cam.transform.position - swayed).sqrMagnitude < 0.0001f)
            cam.transform.SetPositionAndRotation(basePosition, baseRotation);
        applied = false;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (!cam) return;
        // If nothing moved the camera since last frame, don't add the sway on top of itself.
        if (!applied || (cam.transform.position - swayed).sqrMagnitude > 0.000001f)
        {
            basePosition = cam.transform.position;
            baseRotation = cam.transform.rotation;
        }

        var target = Vector2.zero;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            var p = mouse.position.ReadValue();
            target = new Vector2(Mathf.Clamp(p.x / Screen.width * 2f - 1f, -1f, 1f), Mathf.Clamp(p.y / Screen.height * 2f - 1f, -1f, 1f));
        }
        var pad = Gamepad.current;
        if (pad != null && pad.rightStick.ReadValue().magnitude > 0.2f) target = pad.rightStick.ReadValue();
        // A slow idle drift keeps the depth visible when nothing is moving.
        target += new Vector2(Mathf.Sin(Time.unscaledTime * 0.45f), Mathf.Sin(Time.unscaledTime * 0.6f)) * 0.12f;
        look = Vector2.Lerp(look, target, 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime));

        // Away from the showroom the panel sits close so walls can't cover it, and the camera stays still.
        bool showroom = Mathf.Abs(basePosition.x) > 250f && basePosition.y < 100f;
        float reach = showroom ? distance : 0.45f;
        float sway = showroom ? cameraSway : 0f;

        // The panel is fixed to where the camera would be without the sway.
        float halfHeight = reach * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        var local = new Vector3((screenX - 0.5f) * 2f * halfHeight * cam.aspect, (screenY - 0.5f) * 2f * halfHeight, reach);
        var rect = (RectTransform)transform;
        rect.SetPositionAndRotation(basePosition + baseRotation * local, baseRotation * Quaternion.Euler(0f, turn, 0f));
        rect.localScale = Vector3.one * (screenHeight * 2f * halfHeight / rect.rect.height);

        var focus = basePosition + baseRotation * new Vector3(0f, 0f, reach * 1.6f);
        swayed = basePosition + baseRotation * new Vector3(look.x * sway, look.y * sway * 0.5f, 0f);
        cam.transform.SetPositionAndRotation(swayed, Quaternion.LookRotation(focus - swayed, baseRotation * Vector3.up));
        applied = true;

        for (int i = 0; i < layers.Length; i++)
            layers[i].anchoredPosition = rest[i] - look * (layerShift * layerDepth[i]);
    }
}
