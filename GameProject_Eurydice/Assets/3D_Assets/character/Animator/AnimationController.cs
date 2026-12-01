using System;
using UnityEngine;

public class AnimationController : MonoBehaviour
{
    [SerializeField] private float maxRunSpeed = 1.0f;
    [SerializeField] private float dampTime = 0.1f;
    [SerializeField] private float smoothing = 0.03f;

    public float HorizontalSpeed { get; private set; }      // 수평 이동 속도 (m/s)
    public float VerticalSpeed { get; private set; }        // 수직(점프/낙하) 속도 (m/s)
    public float NormalizedSpeed { get; private set; }      // 0.0 ~ 1.0 정규화 속도 (1D Blend Tree용)
    public Vector2 LocalVelocity2D { get; private set; }    // 캐릭터 기준 좌우(X), 전후(Y) 속도 (2D Blend Tree용)

    private float smoothedSpeed;
    private Vector2 smoothedLocalDir;

    [SerializeField] private CharacterController controller;
    [SerializeField] private Animator animator;



    private void Awake()
    {
        controller = GetComponentInParent<CharacterController>();
        animator = GetComponent<Animator>();
    }

    // Update is called once per frame
    void Update()
    {
        CalculateLocomotionSpeed();
        UpdateAnimatorParameters();
    }

    private void CalculateLocomotionSpeed()
    {
        Vector3 worldVelocity = controller.velocity;

        Vector3 flatVelocity = new Vector3(worldVelocity.x, 0f, worldVelocity.z);
        HorizontalSpeed = flatVelocity.magnitude;
        VerticalSpeed = worldVelocity.y;

        NormalizedSpeed = Mathf.Clamp01(HorizontalSpeed / Mathf.Max(0.01f, maxRunSpeed));

        Vector3 localVelocity = transform.InverseTransformDirection(flatVelocity);
        LocalVelocity2D = new Vector2(localVelocity.x, localVelocity.z);
    }

    private void UpdateAnimatorParameters()
    {

        if (animator == null) return;

        smoothedSpeed = Mathf.Lerp(smoothedSpeed, HorizontalSpeed, smoothing);
        smoothedLocalDir = Vector2.Lerp(smoothedLocalDir, LocalVelocity2D / Mathf.Max(0.01f, maxRunSpeed), smoothing);

        if(smoothedLocalDir.x <  0f)
        {
            smoothedLocalDir.x *= -smoothedLocalDir.x;
        }
        if(smoothedLocalDir.y < 0f)
        {
            smoothedLocalDir.y *= -smoothedLocalDir.y;
        }

        animator.SetFloat("x", smoothedLocalDir.x, dampTime, Time.deltaTime);
        animator.SetFloat("y", smoothedLocalDir.y, dampTime, Time.deltaTime);
    }
}

