using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The phone's Camera app: a live viewfinder, selfie flip and a shutter that saves photos.
[DefaultExecutionOrder(550)]
public class PhoneCamera : MonoBehaviour
{
    public PhoneSystem phone;
    public PhoneSocial social;
    public GameObject page;
    public RawImage view;
    public Image flash;
    public Text caption;
    public Button app, shutter, flip, back;

    Camera lens;
    RenderTexture target;
    Renderer[] head;
    float yaw, pitch, baseYaw, flashTime;
    bool selfie, headShown, wasActive;

    public static string Folder => Path.Combine(Application.persistentDataPath, "photos");

    bool Active => PhoneSystem.IsOpen && page.activeInHierarchy;

    void Awake()
    {
        target = new RenderTexture(396, 528, 24);
        var go = new GameObject("PhotoCamera");
        go.transform.SetParent(transform, false);
        lens = go.AddComponent<Camera>();
        lens.targetTexture = target;
        lens.farClipPlane = 600f;
        lens.enabled = false;
        view.texture = target;
        app.onClick.AddListener(() => { phone.Page(page, shutter); selfie = false; yaw = pitch = 0f; });
        back.onClick.AddListener(phone.Home);
        flip.onClick.AddListener(() => { selfie = !selfie; yaw = pitch = 0f; });
        shutter.onClick.AddListener(Take);
    }

    void OnDestroy()
    {
        if (target) target.Release();
    }

    void Aim(float x, float y)
    {
        yaw += x;
        pitch = Mathf.Clamp(pitch - y, -45f, 45f);
    }

    void LateUpdate()
    {
        bool active = Active;
        lens.enabled = active;
        if (active && !wasActive) baseYaw = Camera.main.transform.eulerAngles.y;
        wasActive = active;

        bool onFoot = phone.onFoot.player.gameObject.activeInHierarchy && phone.input.OnFoot;
        ShowHead(active && selfie && onFoot);
        flashTime = Mathf.Max(0f, flashTime - Time.unscaledDeltaTime * 4f);
        flash.color = new Color(1f, 1f, 1f, flashTime);
        if (!active) return;

        // Drag on the viewfinder to aim.
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && RectTransformUtility.RectangleContainsScreenPoint(view.rectTransform, mouse.position.ReadValue(), Camera.main))
        {
            var delta = mouse.delta.ReadValue();
            Aim(delta.x * 0.18f, delta.y * 0.14f);
        }

        var pad = Gamepad.current;
        if (pad != null)
        {
            var stick = pad.rightStick.ReadValue();
            if (stick.magnitude > 0.2f) Aim(stick.x * 90f * Time.unscaledDeltaTime, stick.y * 70f * Time.unscaledDeltaTime);
        }

        var body = onFoot ? phone.onFoot.player.transform : phone.car.transform;
        var turn = Quaternion.Euler(pitch, baseYaw + yaw, 0f);
        if (selfie)
        {
            var subject = body.position + Vector3.up * (onFoot ? 0.35f : 0.8f);
            float reach = onFoot ? 2.4f : 6.5f;
            var away = turn * Vector3.forward;
            var from = subject + away * reach + Vector3.up * (onFoot ? 0.2f : 0.9f);
            lens.transform.position = from;
            lens.transform.rotation = Quaternion.LookRotation(subject - from);
            lens.fieldOfView = 55f;
            lens.nearClipPlane = 0.1f;
        }
        else
        {
            lens.transform.SetPositionAndRotation(body.position + Vector3.up * (onFoot ? 0.7f : 1.75f), turn);
            lens.fieldOfView = 62f;
            // Far enough that the phone in your hand and your own head are left out.
            lens.nearClipPlane = 0.5f;
        }
        caption.text = selfie ? "Selfie  -  drag to turn" : "Drag to aim";
    }

    // First person hides the head; a selfie needs it back.
    void ShowHead(bool show)
    {
        if (!show && !headShown) return;
        if (head == null)
            head = System.Array.FindAll(phone.onFoot.player.GetComponentsInChildren<Renderer>(true), r => IsHead(r.transform));
        foreach (var r in head)
            r.shadowCastingMode = show ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        headShown = show;
    }

    static bool IsHead(Transform t)
    {
        for (; t; t = t.parent)
            if (t.name == "Head" || t.name == "Neck") return true;
        return false;
    }

    void Take()
    {
        var old = RenderTexture.active;
        RenderTexture.active = target;
        var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        picture.Apply();
        RenderTexture.active = old;

        var info = Judge();
        Directory.CreateDirectory(Folder);
        info.file = "photo_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
        File.WriteAllBytes(Path.Combine(Folder, info.file), picture.EncodeToPNG());
        Destroy(picture);
        flashTime = 1f;
        social.Added(info);
    }

    // What the photo is worth depends on what's actually in it.
    PhoneSocial.Photo Judge()
    {
        var info = new PhoneSocial.Photo();
        var at = phone.car.transform.position + Vector3.up * 0.6f;
        var seen = lens.WorldToViewportPoint(at);
        bool framed = seen.z > 1f && seen.z < 30f && seen.x > 0.1f && seen.x < 0.9f && seen.y > 0.1f && seen.y < 0.9f;
        if (framed && Physics.Linecast(lens.transform.position, at, out var hit, ~0, QueryTriggerInteraction.Ignore))
            framed = hit.transform.IsChildOf(phone.car.transform);
        info.car = framed;
        info.selfie = selfie && phone.input.OnFoot;
        float hour = phone.sky ? phone.sky.timeOfDay : 12f;
        info.night = hour < 6f || hour >= 19f;
        info.golden = (hour >= 6f && hour < 8f) || (hour >= 17f && hour < 19f);
        info.rain = phone.sky && phone.sky.Condition == "Rain";
        info.x = lens.transform.position.x;
        info.z = lens.transform.position.z;

        float stars = 1f;
        if (info.car) stars += 1.5f;
        if (info.car && Vector2.Distance(seen, new Vector2(0.5f, 0.45f)) < 0.2f) stars += 0.5f;
        if (info.car && info.selfie) stars += 0.5f;
        if (info.golden) stars += 1f;
        if (info.rain) stars += 0.75f;
        if (info.night) stars += 0.25f;
        info.stars = Mathf.Min(5f, stars);
        return info;
    }
}
