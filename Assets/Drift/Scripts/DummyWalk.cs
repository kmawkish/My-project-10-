using UnityEngine;

// Swings the dummy's arms and legs to match how fast the player is moving.
public class DummyWalk : MonoBehaviour
{
    public CharacterController body;
    public Transform hipLeft, hipRight, kneeLeft, kneeRight, shoulderLeft, shoulderRight;
    public float legSwing = 38f, armSwing = 30f, stride = 2.6f;

    float phase, amount;

    void LateUpdate()
    {
        var v = body.velocity; v.y = 0;
        float speed = v.magnitude;
        amount = Mathf.MoveTowards(amount, Mathf.Clamp01(speed / 4f), 5f * Time.deltaTime);
        phase += speed * stride * Time.deltaTime;
        float s = Mathf.Sin(phase) * amount;

        hipLeft.localRotation = Quaternion.Euler(s * legSwing, 0, 0);
        hipRight.localRotation = Quaternion.Euler(-s * legSwing, 0, 0);
        kneeLeft.localRotation = Quaternion.Euler(Mathf.Max(0, -Mathf.Cos(phase)) * 55f * amount, 0, 0);
        kneeRight.localRotation = Quaternion.Euler(Mathf.Max(0, Mathf.Cos(phase)) * 55f * amount, 0, 0);
        shoulderLeft.localRotation = Quaternion.Euler(-s * armSwing, 0, -6f);
        shoulderRight.localRotation = Quaternion.Euler(s * armSwing, 0, 6f);
    }
}
