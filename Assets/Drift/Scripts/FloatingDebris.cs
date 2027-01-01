using UnityEngine;

// Bobs every piece under this object at once, each at its own point in the swell.
public class FloatingDebris : MonoBehaviour
{
    public float rise = 0.2f;
    public float period = 5f;
    public float rock = 3f;

    Vector3[] positions;
    Quaternion[] rotations;

    void Start()
    {
        positions = new Vector3[transform.childCount];
        rotations = new Quaternion[transform.childCount];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = transform.GetChild(i).localPosition;
            rotations[i] = transform.GetChild(i).localRotation;
        }
    }

    void Update()
    {
        for (int i = 0; i < positions.Length; i++)
        {
            // Golden-ratio offsets and slightly different speeds stop pieces lining up.
            float speed = Mathf.PI * 2f / period * (1f + (i % 3) * 0.12f);
            float phase = Time.time * speed + i * 0.618f * Mathf.PI * 2f;
            float wave = Mathf.Sin(phase);
            var piece = transform.GetChild(i);
            piece.localPosition = positions[i] + Vector3.up * (wave * rise);
            piece.localRotation = rotations[i] * Quaternion.Euler(Mathf.Cos(phase) * rock, 0, wave * rock * 0.5f);
        }
    }
}
