using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// A stand-in player so you can try Spark's animations. It runs on a flat, endless floor at the height
/// where Spark starts and ignores walls and platforms. Replace it with your own controller.
///
/// A / D or arrows: run.   Space: jump, hold for a higher jump.   Left Shift: ground dash.
/// </summary>
[RequireComponent(typeof(SparkAnimator))]
public class SparkTestMover : MonoBehaviour
{
    [SerializeField] float runSpeed = 4.9f;
    [SerializeField] float acceleration = 40f;
    [SerializeField] float jumpHeight = 2.4f;
    [SerializeField] float timeToApex = 0.38f;
    [SerializeField] float dashSpeed = 13f;
    [SerializeField] float dashTime = 0.20f;
    [SerializeField] float dashCooldown = 0.50f;

    SparkAnimator spark;
    Vector2 velocity;
    float floorY;
    float dashClock = 99f;
    int dashDirection;
    bool grounded = true;

    void Awake()
    {
        spark = GetComponent<SparkAnimator>();
        floorY = transform.position.y;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        ReadInput(out float direction, out bool jumpDown, out bool jumpHeld, out bool dashDown);

        dashClock += dt;
        if (dashDown && grounded && dashClock > dashTime + dashCooldown)
        {
            dashClock = 0f;
            dashDirection = direction != 0f ? (int)Mathf.Sign(direction) : spark.Facing;
            if (dashDirection != spark.Facing) spark.SnapFacing(dashDirection);
            spark.Dash();
        }

        bool dashing = dashClock < dashTime;
        if (dashing) velocity.x = dashDirection * dashSpeed;
        else
        {
            if (Mathf.Abs(velocity.x) > runSpeed) velocity.x = Mathf.Sign(velocity.x) * runSpeed;      // the dash has just ended
            velocity.x = Mathf.MoveTowards(velocity.x, direction * runSpeed, acceleration * dt);
        }

        float gravity = 2f * jumpHeight / (timeToApex * timeToApex);
        if (grounded && jumpDown && !dashing)
        {
            velocity.y = gravity * timeToApex;
            grounded = false;
        }
        if (!grounded)
        {
            bool cutShort = velocity.y > 0f && !jumpHeld;
            velocity.y -= gravity * (cutShort ? 2.5f : 1f) * dt;
        }

        Vector3 position = transform.position + new Vector3(velocity.x, velocity.y, 0f) * dt;
        if (!grounded && position.y <= floorY)
        {
            position.y = floorY;
            velocity.y = 0f;
            grounded = true;
        }
        transform.position = position;

        spark.SetMotion(dashing ? 0f : direction, velocity, grounded);
    }

    static void ReadInput(out float direction, out bool jumpDown, out bool jumpHeld, out bool dashDown)
    {
        direction = 0f;
        jumpDown = jumpHeld = dashDown = false;
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) direction -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) direction += 1f;
        jumpDown = Input.GetKeyDown(KeyCode.Space);
        jumpHeld = Input.GetKey(KeyCode.Space);
        dashDown = Input.GetKeyDown(KeyCode.LeftShift);
#elif ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k == null) return;
        if (k.aKey.isPressed || k.leftArrowKey.isPressed) direction -= 1f;
        if (k.dKey.isPressed || k.rightArrowKey.isPressed) direction += 1f;
        jumpDown = k.spaceKey.wasPressedThisFrame;
        jumpHeld = k.spaceKey.isPressed;
        dashDown = k.leftShiftKey.wasPressedThisFrame;
#endif
    }
}
