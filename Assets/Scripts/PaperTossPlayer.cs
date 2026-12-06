using UnityEngine;

[RequireComponent(typeof(Animator))]
internal sealed class PaperTossPlayer : MonoBehaviour
{
    private Animator animator;
    private Transform actor;
    private Transform chair;
    private Transform hips;
    private Transform hand;
    private Transform head;
    private Transform leftFoot;
    private Transform rightFoot;
    private Vector3 hipAnchor;
    private Vector3 danceFloor;
    private Quaternion idleFacing;
    private Quaternion aimFacing;
    private Quaternion chairOffset;
    private float reach;
    private float followThrough;
    private RuntimeAnimatorController typingController;
    private RuntimeAnimatorController danceController;
    private float danceEndsAt;
    private Vector3 captureHipPosition;
    private bool captured;

    internal Transform ModelRoot => actor;
    internal Vector3 HandPosition => hand.TransformPoint(new Vector3(0f, 0.05f, 0f));
    internal Vector3 HeadPosition => head.position;
    internal Vector3 SeatPosition => hipAnchor;
    internal Vector3 HipPosition => hips.position;
    internal bool IsDancing => Time.time < danceEndsAt;

    internal bool Initialize(Transform model, Transform seat, Transform computer,
        Vector3 basket, Vector3 seatOffset, RuntimeAnimatorController typing)
    {
        animator = GetComponent<Animator>();
        typingController = typing;
        animator.runtimeAnimatorController = typing;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (!animator.isHuman)
            return false;

        actor = model;
        chair = seat;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        hipAnchor = seat.TransformPoint(seatOffset);
        danceFloor = hipAnchor - Vector3.up * 0.12f;
        idleFacing = Face(computer.position - seat.position);
        aimFacing = Face(basket - seat.position);
        chairOffset = Quaternion.Inverse(idleFacing) * chair.rotation;
        actor.rotation = idleFacing;
        return hips != null && hand != null && head != null;
    }

    internal void Pose(float turnWeight, float reachWeight, float throwProgress, Vector3? target = null)
    {
        if (captured || IsDancing)
            return;

        reach = reachWeight;
        followThrough = throwProgress;
        Quaternion facing = Quaternion.Slerp(idleFacing,
            target.HasValue ? Face(target.Value - hipAnchor) : aimFacing, turnWeight);
        actor.rotation = facing;
        chair.rotation = facing * chairOffset;
    }

    internal void BeginDance(RuntimeAnimatorController dancing, float duration)
    {
        Pose(0f, 0f, 0f);
        danceController = dancing;
        danceEndsAt = Time.time + duration;
        if (!captured)
            animator.runtimeAnimatorController = danceController;
    }

    internal void BeginCapture(RuntimeAnimatorController flailing)
    {
        captureHipPosition = hips.position;
        captured = true;
        reach = 0f;
        animator.runtimeAnimatorController = flailing;
    }

    internal void MoveCaptured(Vector3 position, Quaternion rotation)
    {
        captureHipPosition = position;
        actor.rotation = rotation;
        AlignHips(position);
    }

    internal void ShowModel(bool visible) => actor.gameObject.SetActive(visible);

    internal void ReturnToSeat()
    {
        captured = false;
        if (IsDancing)
        {
            actor.rotation = idleFacing;
            chair.rotation = idleFacing * chairOffset;
            animator.runtimeAnimatorController = danceController;
            return;
        }

        danceEndsAt = 0f;
        animator.runtimeAnimatorController = typingController;
        Pose(0f, 0f, 0f);
        AlignHips(hipAnchor);
    }

    private void LateUpdate()
    {
        if (captured)
        {
            AlignHips(captureHipPosition);
            return;
        }

        if (IsDancing)
        {
            float footHeight = leftFoot != null && rightFoot != null
                ? Mathf.Min(leftFoot.position.y, rightFoot.position.y) - 0.06f
                : hips.position.y - 0.85f;
            actor.position += danceFloor - new Vector3(hips.position.x, footHeight, hips.position.z);
            return;
        }

        if (danceEndsAt > 0f)
            ReturnToSeat();
        else
            AlignHips(hipAnchor);
    }

    private void AlignHips(Vector3 position)
    {
        if (hips != null)
            actor.position += position - hips.position;
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (hand == null || head == null)
            return;

        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, reach);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, reach);
        if (reach <= 0f)
            return;

        Vector3 cocked = head.position + actor.right * 0.27f - actor.forward * 0.08f;
        Vector3 released = head.position + actor.right * 0.19f
            + actor.forward * 0.50f - Vector3.up * 0.34f;
        animator.SetIKPosition(AvatarIKGoal.RightHand, Vector3.Lerp(cocked, released, followThrough));
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, head.position + actor.right * 0.55f - Vector3.up * 0.33f);
    }

    private static Quaternion Face(Vector3 direction) =>
        Quaternion.LookRotation(Vector3.ProjectOnPlane(direction, Vector3.up));
}
