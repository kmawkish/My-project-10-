using UnityEngine;
using UnityEngine.UI;

// Medal count and best score shown at the top of the main menu.
public class MenuStats : MonoBehaviour
{
    public Text medals, best;

    void OnEnable()
    {
        float top = 0;
        for (int i = 0; i < 4; i++) top = Mathf.Max(top, DriftRun.Best(i));
        medals.text = "MEDALS  <color=#FF8A1F>" + DriftRun.TotalMedals + "</color>/12";
        best.text = "BEST  <color=#FF8A1F>" + Mathf.RoundToInt(top).ToString("N0") + "</color>";
    }
}
