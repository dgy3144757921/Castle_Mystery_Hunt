using UnityEngine;

/// <summary>课堂角色用动画根运动行走。XR 场景由 CastleRig 移动角色，保留此组件并关闭它。</summary>
public class PlayerMovement : MonoBehaviour
{
    public float turnSpeed = 20f;

    Animator animator;
    Rigidbody body;
    Vector3 movement;
    Quaternion rotation;

    void Start()
    {
        animator = GetComponent<Animator>();
        body = GetComponent<Rigidbody>();
        rotation = body.rotation;
    }

    void FixedUpdate()
    {
        // 归一化后，斜向与直行速度相同。停步时保留朝向。
        movement = new Vector3(Input.GetAxis("Horizontal"), 0f, Input.GetAxis("Vertical")).normalized;
        bool walking = movement != Vector3.zero;
        animator.SetBool("IsWalking", walking);
        if (!walking) return;

        var forward = Vector3.RotateTowards(transform.forward, movement, turnSpeed * Time.fixedDeltaTime, 0f);
        rotation = Quaternion.LookRotation(forward);
    }

    void OnAnimatorMove()
    {
        body.MovePosition(body.position + movement * animator.deltaPosition.magnitude);
        body.MoveRotation(rotation);
    }
}
