using UnityEngine;
using UnityEngine.InputSystem;

public class AnimationHandler : MonoBehaviour
{   
    [Header("The Character Animator")]
    [SerializeField]
    private Animator animator; // Reference to the Animator component

    [Header("Setup")]
    [SerializeField]
    private float smoothing = 0.03f; // Smoothing factor for transitions
    [SerializeField]
    private float runningSmoothing = 0.03f; // Smoothing factor for running transitions

    [SerializeField] private float walkSpeed = 0.5f;
    [SerializeField] private float runSpeed = 1f;

    // Target values for x and y parameters
    private float targetX = 0f;
    private float targetY = 0f;

    // Current values for x and y parameters
    private float currentX = 0f;
    private float currentY = 0f;

    // Track if the shift key was held before movement
    private bool shiftHeldBeforeMovement = false;

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        // Check if Shift is pressed
        bool isRunning = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

        // Determine which smoothing factor to use
        float currentSmoothing = isRunning ? runningSmoothing : smoothing;

        // Reset target values
        targetX = 0f;
        targetY = 0f;

        // WASD input handling
        if (keyboard.wKey.isPressed)
        {
            targetY = isRunning ? runSpeed : walkSpeed; // Forward walk or run
        }
        else if (keyboard.sKey.isPressed)
        {
            targetY = isRunning ? -runSpeed : -walkSpeed; // Backward walk or run
        }

        if (keyboard.aKey.isPressed)
        {
            targetX = isRunning ? -runSpeed : -walkSpeed; // Strafe left walk or run
        }
        else if (keyboard.dKey.isPressed)
        {
            targetX = isRunning ? runSpeed : walkSpeed; // Strafe right walk or run
        }

        // Smoothly interpolate current values towards target values
        currentX = Mathf.Lerp(currentX, targetX, currentSmoothing);
        currentY = Mathf.Lerp(currentY, targetY, currentSmoothing);

        // Apply the smoothed x and y parameters to the Animator
        animator.SetFloat("x", currentX);
        animator.SetFloat("y", currentY);

        // Update shiftHeldBeforeMovement
        shiftHeldBeforeMovement = isRunning && keyboard.wKey.isPressed;
    }
}
