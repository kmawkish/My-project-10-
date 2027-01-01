using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Hover and selection feedback: the button grows, steps forward and lights up its glow.
public class MenuGlow : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler
{
    public Graphic glow;            // optional halo behind the button
    public float grow = 0.07f;
    public float lift = 0f;         // canvas units towards the viewer

    Vector3 scale;
    float depth, amount;
    bool selected;

    void Awake()
    {
        scale = transform.localScale;
        depth = transform.localPosition.z;
    }

    // Hovering selects, so mouse and controller never highlight two buttons at once.
    public void OnPointerEnter(PointerEventData data)
    {
        var button = GetComponent<Selectable>();
        if (EventSystem.current && (!button || button.IsInteractable())) EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnSelect(BaseEventData data) => selected = true;
    public void OnDeselect(BaseEventData data) => selected = false;

    void OnEnable()
    {
        selected = EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
        amount = 0f;
    }

    void Update()
    {
        // Menus pause the game, so this runs on unscaled time.
        amount = Mathf.Lerp(amount, selected ? 1f : 0f, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
        transform.localScale = scale * (1f + grow * amount);
        if (lift != 0f)
        {
            var p = transform.localPosition;
            p.z = depth - lift * amount;
            transform.localPosition = p;
        }
        if (glow)
        {
            var c = glow.color;
            c.a = amount * (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f));
            glow.color = c;
        }
    }
}
