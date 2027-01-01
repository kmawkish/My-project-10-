using UnityEngine;
using UnityEngine.UI;

// Customises the driver dummy: body, eye and hat colours, torso style and hat.
public class DriverStyle : MonoBehaviour
{
    public Transform[] dummies;
    public Material bodyMaterial, eyeMaterial, hatMaterial;
    public Color[] bodyColours, eyeColours, hatColours;
    public Button[] bodySwatches, eyeSwatches, hatSwatches;
    public Button torsoButton, hatButton, resetButton;
    public Text torsoLabel, hatLabel;
    public string[] torsoNames = { "Chunky", "Slim", "Classic" };
    public string[] hatNames = { "None", "Cap", "Helmet" };

    Material body, eyes, hat;
    int torso, headwear;

    void Start()
    {
        // Runtime copies so the material assets are left alone.
        body = Copy(bodyMaterial);
        eyes = Copy(eyeMaterial);
        hat = Copy(hatMaterial);
        Bind(bodySwatches, "drift.dude.body", body, bodyColours);
        Bind(eyeSwatches, "drift.dude.eyes", eyes, eyeColours);
        Bind(hatSwatches, "drift.dude.hatColour", hat, hatColours);
        torsoButton.onClick.AddListener(() => SetTorso(torso + 1));
        hatButton.onClick.AddListener(() => SetHat(headwear + 1));
        resetButton.onClick.AddListener(() =>
        {
            Paint("drift.dude.body", body, bodyColours, 0);
            Paint("drift.dude.eyes", eyes, eyeColours, 0);
            Paint("drift.dude.hatColour", hat, hatColours, 0);
            SetTorso(0);
            SetHat(0);
        });
        SetTorso(PlayerPrefs.GetInt("drift.dude.torso", 0));
        SetHat(PlayerPrefs.GetInt("drift.dude.hat", 0));
    }

    void Bind(Button[] buttons, string key, Material material, Color[] colours)
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            int n = i;
            buttons[i].onClick.AddListener(() => Paint(key, material, colours, n));
        }
        Paint(key, material, colours, PlayerPrefs.GetInt(key, 0));
    }

    void Paint(string key, Material material, Color[] colours, int i)
    {
        i = Mathf.Clamp(i, 0, colours.Length - 1);
        material.SetColor("_BaseColor", colours[i]);
        PlayerPrefs.SetInt(key, i);
    }

    Material Copy(Material source)
    {
        var copy = new Material(source);
        foreach (var dummy in dummies)
            foreach (var r in dummy.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial == source) r.sharedMaterial = copy;
        return copy;
    }

    void SetTorso(int i)
    {
        torso = i % torsoNames.Length;
        Pick("Torso", torso);
        torsoLabel.text = "TORSO:  " + torsoNames[torso].ToUpper();
        PlayerPrefs.SetInt("drift.dude.torso", torso);
    }

    void SetHat(int i)
    {
        headwear = i % hatNames.Length;
        Pick("Hat", headwear);
        hatLabel.text = "HAT:  " + hatNames[headwear].ToUpper();
        PlayerPrefs.SetInt("drift.dude.hat", headwear);
    }

    // Shows the child called prefix + index and hides its siblings.
    void Pick(string prefix, int index)
    {
        foreach (var dummy in dummies)
            foreach (var t in dummy.GetComponentsInChildren<Transform>(true))
                if (t.name.Length == prefix.Length + 1 && t.name.StartsWith(prefix) && char.IsDigit(t.name[prefix.Length]))
                    t.gameObject.SetActive(t.name[prefix.Length] - '0' == index);
    }
}
