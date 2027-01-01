using UnityEngine;
using UnityEngine.InputSystem;

// Get out of the car (F / Triangle / Y), walk around and get back in.
public class DriftOnFoot : MonoBehaviour
{
    public DriftCar car;
    public DriftInput input;
    public DriftCamera followCam;
    public CharacterController player;
    public GameObject drivingHud;

    public float walkSpeed = 4f, runSpeed = 7.5f, jumpHeight = 1f;
    public float maxExitSpeed = 8f, enterRange = 3.5f;
    public float cameraDistance = 4.5f, mouseSensitivity = 0.12f, stickSpeed = 150f;

    float yaw, pitch, fall;

    [Header("First person on foot (C changes view)")]
    public float footFov = 75f;

    // The player's own choice. The garage forces first person separately.
    bool footFirstPerson, bodyHidden;
    float normalFov, normalNear;
    Camera lens;
    Renderer[] bodyRenderers;
    UnityEngine.Rendering.ShadowCastingMode[] bodyShadows;
    bool FirstPersonView => firstPerson || footFirstPerson || PhoneSystem.IsOpen;

    void Awake()
    {
        lens = followCam.GetComponent<Camera>();
        normalFov = lens.fieldOfView;
        normalNear = lens.nearClipPlane;
        footFirstPerson = PlayerPrefs.GetInt("drift.footView", 0) == 1;
    }

    public float eyeForward = 0.16f;

    // In first person only the head is hidden (it keeps its shadow), so you can look down at yourself.
    static bool IsHead(Transform t, Transform stop)
    {
        for (; t && t != stop; t = t.parent)
            if (t.name == "Head" || t.name == "Neck") return true;
        return false;
    }
    void HideBody(bool hide)
    {
        if (hide == bodyHidden) return;
        bodyHidden = hide;
        if (hide)
        {
            bodyRenderers = System.Array.FindAll(player.GetComponentsInChildren<Renderer>(true), r => IsHead(r.transform, player.transform));
            bodyShadows = new UnityEngine.Rendering.ShadowCastingMode[bodyRenderers.Length];
        }
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            if (!bodyRenderers[i]) continue;
            if (hide)
            {
                bodyShadows[i] = bodyRenderers[i].shadowCastingMode;
                bodyRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            else bodyRenderers[i].shadowCastingMode = bodyShadows[i];
        }
    }

    // Used by the walkable garage.
    [System.NonSerialized] public bool firstPerson, frozen, seated;
    [System.NonSerialized] public Vector3 seatEye;

    // Sits in the parked car: the camera moves to the seat and you can still look around.
    public void Sit(Vector3 eye, float facing)
    {
        seated = true;
        seatEye = eye;
        player.gameObject.SetActive(false);
        yaw = facing; pitch = 5f;
        PlaceCamera();
    }
    public System.Action onExitKey;
    public float eyeHeight = 0.7f;
    public float garageJumpHeight = 0.3f;
    public float Yaw => yaw;

    public void Place(Vector3 position, float facing)
    {
        player.enabled = false;
        player.transform.SetPositionAndRotation(position, Quaternion.Euler(0, facing, 0));
        player.gameObject.SetActive(true);
        player.enabled = true;
        input.OnFoot = true;
        seated = false;
        followCam.enabled = false;
        yaw = facing; pitch = 5f; fall = 0f;
        PlaceCamera();
    }

    void Update()
    {
        bool pressed = input.TakeExit() && !PhoneSystem.IsOpen;
        bool paused = Time.timeScale <= 0f;
        if (input.OnFoot) Cursor.lockState = paused || frozen || PhoneSystem.IsOpen ? CursorLockMode.None : CursorLockMode.Locked;
        if (paused) return;

        if (!input.OnFoot)
        {
            HideBody(false);
            if (pressed && !input.Locked && car.SpeedKmh < maxExitSpeed) Exit();
            return;
        }
        if (firstPerson)
        {
            HideBody(true);
            // In the garage the hub decides what the exit key does.
            if (pressed) onExitKey?.Invoke();
            if (input.OnFoot && !frozen && !seated) Walk(Time.deltaTime);
            return;
        }
        if (pressed && Vector3.Distance(player.transform.position, car.transform.position) < enterRange) { Enter(); return; }
        if (player.transform.position.y < -10f) { Enter(); return; }
        var keys = Keyboard.current;
        if (keys != null && keys.cKey.wasPressedThisFrame)
        {
            footFirstPerson = !footFirstPerson;
            PlayerPrefs.SetInt("drift.footView", footFirstPerson ? 1 : 0);
            pitch = footFirstPerson ? 0f : 18f;
            PlaceCamera();
        }
        HideBody(FirstPersonView);
        Walk(Time.deltaTime);
    }

    public void Exit()
    {
        var t = car.transform;
        Vector3 flatRight = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized;
        Vector3 flatForward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        // Driver's side first, then the other side, then behind, then the roof.
        Vector3[] spots = { -flatRight * 1.8f, flatRight * 1.8f, -flatForward * 3.2f };
        Vector3 spot = t.position + Vector3.up * 2.5f;
        foreach (var offset in spots)
        {
            Vector3 from = t.position + offset + Vector3.up * 1.5f;
            if (Physics.Linecast(t.position + Vector3.up * 0.8f, t.position + offset + Vector3.up * 0.8f, out var block)
                && block.rigidbody != car.GetComponent<Rigidbody>()) continue;
            if (!Physics.Raycast(from, Vector3.down, out var ground, 5f)) continue;
            spot = ground.point + Vector3.up * 0.95f;
            break;
        }

        player.enabled = false;
        player.transform.SetPositionAndRotation(spot, Quaternion.Euler(0, t.eulerAngles.y, 0));
        player.gameObject.SetActive(true);
        player.enabled = true;

        input.OnFoot = true;
        followCam.enabled = false;
        drivingHud.SetActive(false);
        yaw = t.eulerAngles.y; pitch = 18f; fall = 0f;
        PlaceCamera();
    }

    public void Enter()
    {
        if (!input.OnFoot) return;
        input.OnFoot = false;
        HideBody(false);
        lens.nearClipPlane = normalNear;
        player.gameObject.SetActive(false);
        followCam.enabled = true;
        followCam.Snap();
        drivingHud.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
    }

    void Walk(float dt)
    {
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        Vector2 move = Vector2.zero;
        bool run = false, jump = false;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
            run = kb.leftShiftKey.isPressed;
            jump = kb.spaceKey.wasPressedThisFrame;
        }
        if (pad != null)
        {
            var stick = pad.leftStick.ReadValue();
            if (stick.magnitude > 0.15f) move = stick;
            run |= pad.leftStickButton.isPressed || pad.rightTrigger.ReadValue() > 0.5f;
            jump |= pad.buttonSouth.wasPressedThisFrame;
        }
        move = Vector2.ClampMagnitude(move, 1f);
        if (PhoneSystem.IsOpen) { move = Vector2.zero; jump = false; }

        Vector3 dir = Quaternion.Euler(0, yaw, 0) * new Vector3(move.x, 0, move.y);
        // In first person the body faces where you look.
        if (FirstPersonView) player.transform.rotation = Quaternion.Euler(0, yaw, 0);
        else if (dir.sqrMagnitude > 0.01f)
            player.transform.rotation = Quaternion.Slerp(player.transform.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-14f * dt));

        if (player.isGrounded)
        {
            fall = -2f;
            if (jump) fall = Mathf.Sqrt((firstPerson ? garageJumpHeight : jumpHeight) * -2f * Physics.gravity.y);
        }
        fall += Physics.gravity.y * dt;
        player.Move((dir * (run ? runSpeed : walkSpeed) + Vector3.up * fall) * dt);
    }

    void LateUpdate()
    {
        if (!input.OnFoot || Time.timeScale <= 0f || frozen) return;
        // The camera holds still while the phone is out.
        if (PhoneSystem.IsOpen) { PlaceCamera(); return; }
        var mouse = Mouse.current;
        if (mouse != null)
        {
            var d = mouse.delta.ReadValue() * mouseSensitivity;
            yaw += d.x; pitch -= d.y;
        }
        var pad = Gamepad.current;
        if (pad != null)
        {
            var s = pad.rightStick.ReadValue();
            if (s.magnitude > 0.15f) { yaw += s.x * stickSpeed * Time.deltaTime; pitch -= s.y * stickSpeed * 0.6f * Time.deltaTime; }
        }
        pitch = Mathf.Clamp(pitch, FirstPersonView ? -70f : -10f, FirstPersonView ? 70f : 60f);
        PlaceCamera();
    }

    void PlaceCamera()
    {
        var cam = followCam.transform;
        // The garage manages its own lens.
        if (!firstPerson)
        {
            lens.fieldOfView = FirstPersonView ? footFov : normalFov;
            lens.nearClipPlane = FirstPersonView ? 0.08f : normalNear;
        }
        if (FirstPersonView)
        {
            // Slightly ahead of the neck so the chest doesn't fill the view.
            Vector3 eye = seated ? seatEye : player.transform.position + Vector3.up * eyeHeight
                + Quaternion.Euler(0, yaw, 0) * Vector3.forward * eyeForward;
            cam.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0));
            return;
        }
        Vector3 focus = player.transform.position + Vector3.up * 0.7f;
        Vector3 back = Quaternion.Euler(pitch, yaw, 0) * Vector3.back;
        float distance = cameraDistance;
        // Pull in when a wall or the car is in the way.
        if (Physics.SphereCast(focus, 0.2f, back, out var hit, cameraDistance, ~0, QueryTriggerInteraction.Ignore))
            distance = Mathf.Max(1f, hit.distance);
        cam.position = focus + back * distance;
        cam.LookAt(focus);
    }

    void OnDisable() => Cursor.lockState = CursorLockMode.None;
}
