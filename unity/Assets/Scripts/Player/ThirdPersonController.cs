using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 — movimentação em terceira pessoa.
/// Requer um CharacterController no mesmo GameObject.
/// Controles PC: WASD mover, Shift correr, Espaço pular, C agachar.
/// No celular, o movimento vem do MobileControls / TouchJoystick.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ThirdPersonController : MonoBehaviour
{
    [Header("Movimento")]
    public float walkSpeed = 6f;
    public float runSpeed = 10f;
    public float crouchSpeed = 3f;
    public float jumpHeight = 1.6f;
    public float gravity = -20f;
    public float turnSmoothTime = 0.1f;

    [Header("Agachar")]
    public float standingHeight = 1.8f;
    public float crouchHeight = 1.1f;

    [Header("Referências")]
    public Transform cameraTransform;

    private CharacterController controller;
    private Vector3 velocity;
    private float turnSmoothVelocity;
    private bool isCrouching;

    // Entrada vinda do celular (joystick). 0,0 no PC.
    public Vector2 mobileMoveInput;

    public bool IsRunning { get; private set; }
    public bool IsCrouching => isCrouching;
    public bool IsGrounded => controller.isGrounded;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }
    }

    private void Update()
    {
        // --- Entrada (teclado ou joystick do celular) ---
        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

        if (mobileMoveInput.sqrMagnitude > 0.01f)
        {
            horizontal = mobileMoveInput.x;
            vertical = mobileMoveInput.y;
        }

        Vector3 direction = new Vector3(horizontal, 0f, vertical).normalized;

        // --- Correr / agachar ---
        bool wantRun = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        bool wantCrouch = Input.GetKey(KeyCode.C);

        // Agachar só no chão.
        isCrouching = wantCrouch && controller.isGrounded;

        float speed = walkSpeed;
        if (isCrouching)
        {
            speed = crouchSpeed;
        }
        else if (wantRun && direction.magnitude > 0.1f)
        {
            speed = runSpeed;
            IsRunning = true;
        }
        else
        {
            IsRunning = false;
        }

        // Altura do CharacterController ao agachar.
        controller.height = isCrouching ? crouchHeight : standingHeight;

        // --- Rotação: virar o personagem para a direção do movimento,
        // relativa à câmera (terceira pessoa) ---
        if (direction.magnitude >= 0.1f)
        {
            float targetAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg
                + cameraTransform.eulerAngles.y;
            float angle = Mathf.SmoothDampAngle(
                transform.eulerAngles.y, targetAngle, ref turnSmoothVelocity, turnSmoothTime);
            transform.rotation = Quaternion.Euler(0f, angle, 0f);

            Vector3 moveDir = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
            controller.Move(moveDir.normalized * speed * Time.deltaTime);
        }

        // --- Pulo e gravidade ---
        if (controller.isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }

        bool jumpPressed = Input.GetButtonDown("Jump");
        if (jumpPressed && controller.isGrounded && !isCrouching)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }

    /// <summary>Chamado pelo botão de pulo do celular.</summary>
    public void MobileJump()
    {
        if (controller.isGrounded && !isCrouching)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
    }
}
