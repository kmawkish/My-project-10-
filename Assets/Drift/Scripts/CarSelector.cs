using UnityEngine;
using UnityEngine.UI;

// Swaps between the car bodies. Handling is shared; looks and stickers are separate.
public class CarSelector : MonoBehaviour
{
    [System.Serializable]
    public class Car
    {
        public string name;
        public GameObject body, showroomBody;
        public Transform[] hubs = new Transform[4];
        public Transform[] spins = new Transform[4];
        public Transform steeringWheel, shifter;
        public string liveryFile;
    }

    public Car[] cars;
    public WheelSuspensionSync wheels;
    public CockpitHands hands;
    public DriftCamera cameraRig;
    public CarLivery livery;
    public Button button;
    public Text label;

    public int Current { get; private set; }
    Quaternion[][] hubRest, spinRest;

    void Start()
    {
        // Remember every wheel's original pose before anything turns it.
        hubRest = new Quaternion[cars.Length][];
        spinRest = new Quaternion[cars.Length][];
        for (int c = 0; c < cars.Length; c++)
        {
            hubRest[c] = new Quaternion[4];
            spinRest[c] = new Quaternion[4];
            for (int i = 0; i < 4; i++)
            {
                hubRest[c][i] = cars[c].hubs[i].localRotation;
                spinRest[c][i] = cars[c].spins[i].localRotation;
            }
        }
        if (button) button.onClick.AddListener(() => Select((Current + 1) % cars.Length));
        Select(PlayerPrefs.GetInt("drift.car", 0));
    }

    public void Select(int index)
    {
        Current = Mathf.Clamp(index, 0, cars.Length - 1);
        for (int c = 0; c < cars.Length; c++)
        {
            cars[c].body.SetActive(c == Current);
            if (cars[c].showroomBody) cars[c].showroomBody.SetActive(c == Current);
        }

        var car = cars[Current];
        var corners = new[] { wheels.frontLeft, wheels.frontRight, wheels.rearLeft, wheels.rearRight };
        for (int i = 0; i < 4; i++)
        {
            car.hubs[i].localRotation = hubRest[Current][i];
            car.spins[i].localRotation = spinRest[Current][i];
            wheels.SetCorner(i, corners[i].collider, car.hubs[i], car.spins[i]);
        }
        hands.Use(car.steeringWheel, car.shifter);
        cameraRig.driverAnchor = car.steeringWheel;
        livery.Use(car.body.transform, car.showroomBody ? car.showroomBody.transform : null, car.liveryFile);
        if (label) label.text = "CAR: " + car.name;
        PlayerPrefs.SetInt("drift.car", Current);
    }
}
