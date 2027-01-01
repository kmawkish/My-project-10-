using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Tabs, setup presets, save slots and the sticker editor on the garage tuning panel.
public class GarageTuneExtras : MonoBehaviour
{
    public DriftGarageHub hub;
    public DriftMenu menu;
    public CarLivery livery;
    public GameObject[] pages;          // basics, setup, presets, stickers
    public Button[] tabs;
    public GameObject resetButton;

    [Header("Presets and slots")]
    public Button[] presets;            // stock, drift, grip, stance
    public Button[] saveSlots, loadSlots;
    public Text status;

    [Header("Stickers")]
    public RawImage preview;
    public Text imageName, selectedText, hint;
    public Button previousImage, nextImage, openFolder, refresh;
    public Button previousSticker, nextSticker, deselect, mirror, delete, deleteAll;
    public Slider size, stretch, rotation;
    public Button[] colours;

    // Setup values only: camera, volume and the grip upgrades are left alone.
    static readonly int[] SetupSliders = { 0, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 };

    readonly CarLivery.Sticker brush = new CarLivery.Sticker { mirror = true };
    List<string> images;
    int image, selected = -1, page;
    Vector2 pressedAt;
    bool pressed, dirty;
    float confirmClear;

    void Awake()
    {
        for (int i = 0; i < tabs.Length; i++) { int n = i; tabs[i].onClick.AddListener(() => Show(n)); }
        for (int i = 0; i < presets.Length; i++) { int n = i; presets[i].onClick.AddListener(() => Preset(n)); }
        for (int i = 0; i < saveSlots.Length; i++) { int n = i; saveSlots[i].onClick.AddListener(() => SaveSlot(n)); }
        for (int i = 0; i < loadSlots.Length; i++) { int n = i; loadSlots[i].onClick.AddListener(() => LoadSlot(n)); }
        previousImage.onClick.AddListener(() => Cycle(-1));
        nextImage.onClick.AddListener(() => Cycle(1));
        openFolder.onClick.AddListener(() => Application.OpenURL(new System.Uri(CarLivery.Folder).AbsoluteUri));
        refresh.onClick.AddListener(() => { livery.ForgetImages(); images = livery.Images(); Cycle(0); });
        previousSticker.onClick.AddListener(() => Select(selected <= 0 ? livery.stickers.Count - 1 : selected - 1));
        nextSticker.onClick.AddListener(() => Select(livery.stickers.Count == 0 ? -1 : (selected + 1) % livery.stickers.Count));
        deselect.onClick.AddListener(() => Select(-1));
        mirror.onClick.AddListener(() => { Current.mirror = !Current.mirror; Changed(); ShowSticker(); });
        delete.onClick.AddListener(() => { livery.Remove(selected); Select(livery.stickers.Count - 1); });
        deleteAll.onClick.AddListener(DeleteAll);
        size.onValueChanged.AddListener(v => { Current.size = v; Changed(); });
        stretch.onValueChanged.AddListener(v => { Current.stretch = v; Changed(); });
        rotation.onValueChanged.AddListener(v => { Current.angle = v; Changed(); });
        foreach (var button in colours)
        {
            var colour = button.targetGraphic.color;
            button.onClick.AddListener(() => { Current.colour = colour; Changed(); ShowSticker(); });
        }
    }

    // The sticker being edited, or the settings for the next one.
    CarLivery.Sticker Current => selected >= 0 && selected < livery.stickers.Count ? livery.stickers[selected] : brush;

    void OnEnable() => Show(0);

    void OnDisable()
    {
        if (dirty && livery) { livery.Save(); dirty = false; }
        pressed = false;
    }

    void Show(int index)
    {
        page = index;
        for (int i = 0; i < pages.Length; i++) pages[i].SetActive(i == index);
        for (int i = 0; i < tabs.Length; i++) tabs[i].targetGraphic.color = i == index ? new Color(1f, 0.54f, 0.12f) : new Color(0.25f, 0.27f, 0.32f);
        resetButton.SetActive(index < 2);
        if (status) status.text = "";
        if (index == 3)
        {
            images = livery.Images();
            if (brush.image == null) brush.image = images[0];
            selected = -1;
            ShowSticker();
        }
    }

    void Cycle(int step)
    {
        image = (image + step + images.Count) % images.Count;
        Current.image = images[image];
        Changed();
        ShowSticker();
    }

    void Select(int index)
    {
        selected = index;
        if (selected >= 0) image = Mathf.Max(0, images.IndexOf(Current.image));
        ShowSticker();
    }

    void Changed()
    {
        if (selected < 0) return;
        livery.Rebuild(selected);
        dirty = true;
    }

    void ShowSticker()
    {
        var s = Current;
        preview.texture = livery.Image(s.image);
        preview.color = s.colour;
        var tex = preview.texture;
        preview.rectTransform.localScale = new Vector3(1f, tex ? Mathf.Min(1f, (float)tex.height / tex.width) : 1f, 1f);
        imageName.text = System.IO.Path.GetFileNameWithoutExtension(s.image);
        size.SetValueWithoutNotify(s.size);
        stretch.SetValueWithoutNotify(s.stretch);
        rotation.SetValueWithoutNotify(s.angle);
        mirror.GetComponentInChildren<Text>(true).text = s.mirror ? "BOTH SIDES: ON" : "BOTH SIDES: OFF";
        selectedText.text = selected < 0 ? "New sticker (" + livery.stickers.Count + " / " + livery.limit + ")" : "Sticker " + (selected + 1) + " / " + livery.stickers.Count;
        hint.text = selected < 0 ? "Click the car to place it" : "Right drag on the car to move it";
        delete.interactable = selected >= 0;
    }

    void DeleteAll()
    {
        // Two presses, so one slip does not wipe the livery.
        if (Time.unscaledTime > confirmClear) { confirmClear = Time.unscaledTime + 3f; hint.text = "Press Delete all again to confirm"; return; }
        confirmClear = 0f;
        livery.RemoveAll();
        Select(-1);
    }

    void Update()
    {
        var events = EventSystem.current;
        if (Gamepad.current != null && events && events.currentSelectedGameObject && !events.currentSelectedGameObject.activeInHierarchy)
            events.SetSelectedGameObject(tabs[page].gameObject);

        var mouse = Mouse.current;
        if (mouse == null) return;
        if (dirty && !mouse.leftButton.isPressed && !mouse.rightButton.isPressed) { livery.Save(); dirty = false; }
        if (page != 3) return;

        bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
        Vector2 at = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame) { pressed = !overUI; pressedAt = at; }
        // A click places a sticker; a drag turns the camera.
        if (mouse.leftButton.wasReleasedThisFrame && pressed)
        {
            pressed = false;
            if ((at - pressedAt).sqrMagnitude < 36f) Place(at);
        }
        if (mouse.rightButton.isPressed && !overUI && selected >= 0 && mouse.delta.ReadValue().sqrMagnitude > 0f
            && livery.Raycast(hub.lens.ScreenPointToRay(at), out var p, out var n))
        {
            Current.position = p;
            Current.normal = n;
            Changed();
        }
    }

    void Place(Vector2 screen)
    {
        if (!livery.Raycast(hub.lens.ScreenPointToRay(screen), out var position, out var normal)) return;
        var from = Current;
        var s = new CarLivery.Sticker { image = from.image, size = from.size, stretch = from.stretch, angle = from.angle, colour = from.colour, mirror = from.mirror, position = position, normal = normal };
        int index = livery.Add(s);
        if (index < 0) { hint.text = "Sticker limit reached"; return; }
        livery.Save();
        Select(index);
    }

    // Values are fractions of each slider's range, except camber, which is in degrees.
    void Preset(int index)
    {
        if (index == 0) { menu.setupReset.onClick.Invoke(); menu.sliders[8].value = 0f; menu.sliders[9].value = (menu.sliders[9].minValue + menu.sliders[9].maxValue) * 0.5f; }
        else if (index == 1) Apply(-4f, (0, 1f), (10, 0.6f), (11, 0.65f), (13, 0.9f), (9, 0.4f));
        else if (index == 2) Apply(-3f, (0, 0.5f), (10, 0.75f), (11, 0.6f), (13, 0.4f), (9, 0.3f));
        else Apply(-14f, (9, 0.05f), (10, 0.85f));
        Refresh(new[] { "Stock setup applied", "Drift setup applied", "Grip setup applied", "Stance setup applied" }[index]);
    }

    void Apply(float camber, params (int slider, float amount)[] values)
    {
        menu.sliders[8].value = camber;
        foreach (var v in values)
        {
            var s = menu.sliders[v.slider];
            s.value = Mathf.Lerp(s.minValue, s.maxValue, v.amount);
        }
    }

    void SaveSlot(int slot)
    {
        foreach (int i in SetupSliders) PlayerPrefs.SetFloat("drift.slot." + slot + "." + i, menu.sliders[i].value);
        PlayerPrefs.Save();
        if (status) status.text = "Saved to slot " + (slot + 1);
    }

    void LoadSlot(int slot)
    {
        if (!PlayerPrefs.HasKey("drift.slot." + slot + ".8")) { status.text = "Slot " + (slot + 1) + " is empty"; return; }
        foreach (int i in SetupSliders) menu.sliders[i].value = PlayerPrefs.GetFloat("drift.slot." + slot + "." + i, menu.sliders[i].value);
        Refresh("Loaded slot " + (slot + 1));
    }

    void Refresh(string message)
    {
        hub.SendMessage("SyncTuning");
        hub.SendMessage("Unfreeze");
        status.text = message;
    }
}
