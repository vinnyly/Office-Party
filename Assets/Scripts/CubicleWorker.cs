using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
internal sealed class CubicleWorker : MonoBehaviour
{
    [SerializeField] private Transform chair;
    [SerializeField] private Vector2Int cubicleCenter;

    private Animator animator;
    private Transform hips;
    private Quaternion seatedRotation;
    private Quaternion chairOffset;
    private Quaternion pushRotation;
    private Vector3 pushDirection;
    private AvatarIKGoal pushHand;
    private Vector3 contactPoint;
    private float reachWeight;
    private bool handWasReaching;

    internal Vector2Int CubicleCenter => cubicleCenter;

    private void Awake()
    {
        if (chair == null)
        {
            enabled = false;
            return;
        }

        animator = GetComponent<Animator>();
        if (animator.isHuman)
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);

        seatedRotation = transform.rotation;
        chairOffset = Quaternion.Inverse(seatedRotation) * chair.rotation;
    }

    internal Vector3 BeginPush(Vector3 destination)
    {
        pushDirection = Vector3.ProjectOnPlane(destination - chair.position, Vector3.up).normalized;
        pushRotation = Quaternion.LookRotation(pushDirection);
        pushHand = Vector3.Dot(seatedRotation * Vector3.right, pushDirection) < 0f
            ? AvatarIKGoal.LeftHand
            : AvatarIKGoal.RightHand;
        return chair.position + pushDirection * 0.48f + Vector3.up * 0.73f;
    }

    internal void PosePush(Vector3 contact, float turnWeight, float handWeight)
    {
        Quaternion rotation = Quaternion.Slerp(seatedRotation, pushRotation, turnWeight);
        transform.rotation = rotation;
        chair.rotation = rotation * chairOffset;
        contactPoint = contact - pushDirection * 0.12f;
        reachWeight = handWeight;
    }

    internal void RestoreSeatedPose()
    {
        reachWeight = 0f;
        transform.rotation = seatedRotation;
        chair.rotation = seatedRotation * chairOffset;
    }

    private void LateUpdate()
    {
        if (hips != null)
        {
            Vector3 seat = chair.TransformPoint(new Vector3(0f, 0.63f, -0.07f));
            transform.position += seat - hips.position;
        }
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (hips == null || (reachWeight == 0f && !handWasReaching))
            return;

        handWasReaching = reachWeight > 0f;
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, pushHand == AvatarIKGoal.LeftHand ? reachWeight : 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, pushHand == AvatarIKGoal.RightHand ? reachWeight : 0f);
        if (reachWeight > 0f)
            animator.SetIKPosition(pushHand, contactPoint);
    }
}
