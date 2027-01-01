using UnityEngine;

// Lets HUD layers trail the car's movement. Higher depth moves further.
public class HudParallax : MonoBehaviour
{
    [System.Serializable]
    public class Layer
    {
        public RectTransform rect;
        public float depth = 1f;
        [System.NonSerialized] public Vector2 home;
    }

    public Rigidbody target;
    public Layer[] layers;
    public float turnShift = 22f, sideShift = 1.6f, accelerationShift = 1.4f, maxShift = 36f, smoothTime = 0.14f;

    Vector2 offset, velocity, applied;
    Vector3 lastVelocity, acceleration;

    void Awake()
    {
        foreach (var l in layers) l.home = l.rect.anchoredPosition;
    }

    void OnEnable()
    {
        offset = velocity = Vector2.zero;
        applied = Vector2.positiveInfinity; // place the layers on the first frame
        acceleration = Vector3.zero;
        if (target) lastVelocity = target.linearVelocity;
    }

    void FixedUpdate()
    {
        var v = target.linearVelocity;
        var a = Vector3.ClampMagnitude((v - lastVelocity) / Time.fixedDeltaTime, 20f);
        lastVelocity = v;
        acceleration = Vector3.Lerp(acceleration, a, 0.15f);
    }

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f) return;
        var local = target.transform.InverseTransformDirection(acceleration);
        float yaw = target.angularVelocity.y;
        var wanted = new Vector2(-yaw * turnShift - local.x * sideShift, -local.z * accelerationShift);
        wanted = Vector2.ClampMagnitude(wanted, maxShift);
        offset = Vector2.SmoothDamp(offset, wanted, ref velocity, smoothTime);
        // Skip movements too small to see.
        if ((offset - applied).sqrMagnitude < 0.01f) return;
        applied = offset;
        foreach (var l in layers) l.rect.anchoredPosition = l.home + offset * l.depth;
    }
}
