// ThirdPersonController — movimento em terceira pessoa.
// Le as setas do HUD (moveInput) ou WASD/teclado. Envia a posicao ao
// servidor (throttle 0.15s). Queda do aviao e paraquedas inclusos.
using UnityEngine;

public class ThirdPersonController : MonoBehaviour
{
    public float moveSpeed = 6f;
    public float jumpForce = 8f;
    public float gravity = -20f;
    public Vector2 moveInput;
    public CameraController cameraController;
    public MatchManager match;
    public Transform planeTransform;

    public bool IsFalling { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool RidePlane { get; private set; }

    float verticalVelocity;
    float sendTimer;
    const float SendInterval = 0.15f;

    void Update()
    {
        if (RidePlane)
        {
            FollowPlane();
            return;
        }

        Vector2 input = moveInput;
        if (input == Vector2.zero)
            input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));

        float yaw = cameraController != null ? cameraController.Yaw : transform.eulerAngles.y;
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        Vector3 move = (forward * input.y + right * input.x);
        if (move.sqrMagnitude > 1f) move.Normalize();

        if (IsFalling)
        {
            verticalVelocity += gravity * 0.35f * Time.deltaTime;
            float fallSpeed = ParachuteOpen ? 4f : 14f;
            verticalVelocity = Mathf.Max(verticalVelocity, -fallSpeed);
        }
        else
        {
            verticalVelocity += gravity * Time.deltaTime;
        }

        Vector3 pos = transform.position + move * moveSpeed * Time.deltaTime;
        pos.y += verticalVelocity * Time.deltaTime;

        float groundY = 1f;
        if (pos.y <= groundY)
        {
            pos.y = groundY;
            verticalVelocity = 0f;
            IsGrounded = true;
            if (IsFalling)
            {
                IsFalling = false;
                if (match != null && match.CurrentPhase == MatchManager.Phase.Falling)
                {
                    // Aterrissou: a fase vira Playing no proximo match_state,
                    // mas nao deixamos o jogador parado no ar.
                }
            }
        }
        else
        {
            IsGrounded = false;
        }

        // Limite do mapa 800x800.
        pos.x = Mathf.Clamp(pos.x, -395f, 395f);
        pos.z = Mathf.Clamp(pos.z, -395f, 395f);
        transform.position = pos;

        if (move.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(move);

        sendTimer += Time.deltaTime;
        if (sendTimer >= SendInterval)
        {
            sendTimer = 0f;
            if (match != null)
                match.SendLocalMove(transform.position, transform.eulerAngles.y);
        }
    }

    public bool ParachuteOpen { get; private set; }

    public void Jump()
    {
        if (IsFalling || !IsGrounded) return;
        verticalVelocity = jumpForce;
        IsGrounded = false;
    }

    public void StartFalling()
    {
        RidePlane = false;
        IsFalling = true;
        ParachuteOpen = false;
        verticalVelocity = 0f;
    }

    public void StartRidePlane()
    {
        RidePlane = true;
        IsFalling = false;
        transform.position = PlanePosition();
    }

    public void OpenParachute()
    {
        if (!IsFalling) return;
        ParachuteOpen = true;
        var para = GetComponent<ParachuteController>();
        if (para != null) para.OpenParachute();
    }

    void FollowPlane()
    {
        if (planeTransform == null) { RidePlane = false; return; }
        transform.position = PlanePosition();
        transform.rotation = planeTransform.rotation;
    }

    Vector3 PlanePosition()
    {
        if (planeTransform == null) return transform.position;
        return planeTransform.position + new Vector3(0f, -1f, 0f);
    }
}
