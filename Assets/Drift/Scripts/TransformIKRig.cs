using UnityEngine;
using System;

[ExecuteAlways]
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class TransformIKRig : MonoBehaviour
{
    [Serializable]
    public sealed class Limb
    {
        [Tooltip("Shoulder for an arm, hip for a leg.")]
        public Transform upper;
        [Tooltip("Elbow for an arm, knee for a leg.")]
        public Transform lower;
        [Tooltip("Visible hand or foot at the end of the chain.")]
        public Transform endEffector;
        [Tooltip("Move this target; the limb follows.")]
        public Transform target;

        [NonSerialized] internal Vector3 bendDirectionRootLocal;
        [NonSerialized] internal bool bendCached;
    }

    [Header("Hand targets")]
    public Limb leftArm = new Limb();
    public Limb rightArm = new Limb();

    [Header("Foot targets")]
    public Limb leftLeg = new Limb();
    public Limb rightLeg = new Limb();

    [Min(0.001f)]
    [Tooltip("Small buffer keeps the math away from a completely straight singular pose.")]
    public float reachMargin = 0.01f;

    void OnEnable()
    {
        CacheBend(leftArm);
        CacheBend(rightArm);
        CacheBend(leftLeg);
        CacheBend(rightLeg);
    }

    void LateUpdate()
    {
        Solve(leftArm);
        Solve(rightArm);
        Solve(leftLeg);
        Solve(rightLeg);
    }

    void CacheBend(Limb limb)
    {
        if (!HasChain(limb)) return;
        Vector3 root = limb.upper.position;
        Vector3 goal = limb.endEffector.position;
        Vector3 direction = (goal - root).normalized;
        Vector3 bend = Vector3.ProjectOnPlane(limb.lower.position - root, direction);

        if (bend.sqrMagnitude < 0.0001f)
            bend = Vector3.ProjectOnPlane(transform.right, direction);
        if (bend.sqrMagnitude < 0.0001f)
            bend = Vector3.ProjectOnPlane(transform.forward, direction);

        limb.bendDirectionRootLocal = transform.InverseTransformDirection(bend.normalized);
        limb.bendCached = true;
    }

    void Solve(Limb limb)
    {
        if (!HasChain(limb)) return;
        if (!limb.bendCached) CacheBend(limb);

        Vector3 root = limb.upper.position;
        Vector3 goal = limb.target.position;
        float upperLength = Vector3.Distance(root, limb.lower.position);
        float lowerLength = Vector3.Distance(limb.lower.position, limb.endEffector.position);
        float totalLength = upperLength + lowerLength;
        if (upperLength < 0.001f || lowerLength < 0.001f || totalLength < 0.002f) return;

        Vector3 toGoal = goal - root;
        float distance = Mathf.Clamp(toGoal.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f, totalLength - reachMargin);
        Vector3 direction = toGoal.sqrMagnitude > 0.000001f ? toGoal.normalized : transform.forward;

        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
        float outOfLine = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        Vector3 pole = transform.TransformDirection(limb.bendDirectionRootLocal);
        Vector3 bendDirection = Vector3.ProjectOnPlane(pole, direction).normalized;
        if (bendDirection.sqrMagnitude < 0.0001f)
            bendDirection = Vector3.ProjectOnPlane(transform.right, direction).normalized;

        Vector3 desiredJoint = root + direction * along + bendDirection * outOfLine;

        Vector3 currentUpperDirection = limb.lower.position - limb.upper.position;
        Vector3 desiredUpperDirection = desiredJoint - root;
        if (currentUpperDirection.sqrMagnitude > 0.000001f && desiredUpperDirection.sqrMagnitude > 0.000001f)
            limb.upper.rotation = Quaternion.FromToRotation(currentUpperDirection, desiredUpperDirection) * limb.upper.rotation;

        Vector3 currentLowerDirection = limb.endEffector.position - limb.lower.position;
        Vector3 desiredLowerDirection = goal - limb.lower.position;
        if (currentLowerDirection.sqrMagnitude > 0.000001f && desiredLowerDirection.sqrMagnitude > 0.000001f)
            limb.lower.rotation = Quaternion.FromToRotation(currentLowerDirection, desiredLowerDirection) * limb.lower.rotation;
    }

    static bool HasChain(Limb limb) =>
        limb != null && limb.upper != null && limb.lower != null && limb.endEffector != null && limb.target != null;

    void OnDrawGizmosSelected()
    {
        DrawTarget(leftArm, new Color(0.2f, 0.8f, 1f));
        DrawTarget(rightArm, new Color(0.2f, 0.8f, 1f));
        DrawTarget(leftLeg, new Color(1f, 0.75f, 0.2f));
        DrawTarget(rightLeg, new Color(1f, 0.75f, 0.2f));
    }

    static void DrawTarget(Limb limb, Color color)
    {
        if (limb == null || limb.target == null) return;
        Gizmos.color = color;
        Gizmos.DrawWireSphere(limb.target.position, 0.07f);
        if (limb.endEffector != null)
            Gizmos.DrawLine(limb.target.position, limb.endEffector.position);
    }
}