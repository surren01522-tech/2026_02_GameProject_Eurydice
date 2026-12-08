using UnityEngine;

public class AnimationHandler : MonoBehaviour
{
    private static readonly int HashX = Animator.StringToHash("x");
    private static readonly int HashY = Animator.StringToHash("y");

    [SerializeField] private Animator animator;
    [SerializeField, Min(0.1f)] private float smoothSpeed = 10f;

    private Vector2 current;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();
    }

    public void UpdateMovement(Vector2 target, float dt)
    {
        if (animator == null) return;

        float t = 1f - Mathf.Exp(-smoothSpeed * dt);
        current = Vector2.Lerp(current, target, t);

        if (current.sqrMagnitude < 0.0001f && target.sqrMagnitude < 0.0001f)
            current = Vector2.zero;

        animator.SetFloat(HashX, current.x);
        animator.SetFloat(HashY, current.y);
    }

    public void Stop()
    {
        current = Vector2.zero;
        if (animator == null) return;

        animator.SetFloat(HashX, 0f);
        animator.SetFloat(HashY, 0f);
    }

    public void Jump()
    {
        animator.SetTrigger("Jump");
    }
}
