using System;
using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — ParachuteController (queda do avião)
// O jogador sai do avião com BeginDrop (tecla F ou botão no celular), cai em
// queda livre, abre o paraquedas com Espaço (ou botão) e pilota até o chão
// com WASD. Ao pousar, o controle em terceira pessoa é religado e o
// MatchManager é avisado via OnLanded.
// ============================================================================
public class ParachuteController : MonoBehaviour
{
    public enum DropState
    {
        OnPlane,
        FreeFall,
        Parachute,
        Landed
    }

    [Header("Queda")]
    public float freeFallSpeed = 28f;
    public float parachuteFallSpeed = 6f;
    public float steerSpeed = 10f;
    public float groundHeight = 0.5f;

    [Header("Visual (opcional)")]
    [Tooltip("Objeto do paraquedas (ex.: um plano/círculo acima do jogador). Ativado ao abrir.")]
    public GameObject parachuteObject;

    public DropState State { get; private set; } = DropState.OnPlane;
    public bool IsDropping => State == DropState.FreeFall || State == DropState.Parachute;

    public event Action OnLanded;

    private CharacterController characterController;
    private ThirdPersonController thirdPersonController;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        thirdPersonController = GetComponent<ThirdPersonController>();
        if (parachuteObject != null)
        {
            parachuteObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (State == DropState.OnPlane || State == DropState.Landed)
        {
            return;
        }

        // Abrir o paraquedas com Espaço (PC).
        if (State == DropState.FreeFall && Input.GetKeyDown(KeyCode.Space))
        {
            OpenParachute();
        }

        // Direção (WASD, relativa à câmera) — funciona em queda livre e com paraquedas.
        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");
        if (thirdPersonController != null && thirdPersonController.mobileMoveInput.sqrMagnitude > 0.01f)
        {
            horizontal = thirdPersonController.mobileMoveInput.x;
            vertical = thirdPersonController.mobileMoveInput.y;
        }

        Vector3 move = Vector3.zero;
        Transform cam = Camera.main != null ? Camera.main.transform : null;
        if (cam != null)
        {
            Vector3 forward = cam.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = cam.right;
            right.y = 0f;
            right.Normalize();
            move = (forward * vertical + right * horizontal).normalized * steerSpeed;
        }
        else
        {
            move = new Vector3(horizontal, 0f, vertical).normalized * steerSpeed;
        }

        float fallSpeed = State == DropState.Parachute ? parachuteFallSpeed : freeFallSpeed;
        Vector3 velocity = move + Vector3.down * fallSpeed;
        transform.position += velocity * Time.deltaTime;

        // Vira o jogador para a direção do movimento.
        if (move.sqrMagnitude > 0.1f)
        {
            float targetAngle = Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, targetAngle, 0f);
        }

        // --- Pouso ---
        if (transform.position.y <= groundHeight)
        {
            Land();
        }
    }

    /// <summary>Inicia a queda a partir da posição do avião.</summary>
    public void BeginDrop(Vector3 startPosition)
    {
        transform.position = startPosition;
        State = DropState.FreeFall;

        if (characterController != null)
        {
            characterController.enabled = false;
        }
        if (thirdPersonController != null)
        {
            thirdPersonController.enabled = false;
        }
        if (parachuteObject != null)
        {
            parachuteObject.SetActive(false);
        }
    }

    /// <summary>Abre o paraquedas (Espaço no PC, botão no celular).</summary>
    public void OpenParachute()
    {
        if (State != DropState.FreeFall)
        {
            return;
        }

        State = DropState.Parachute;
        if (parachuteObject != null)
        {
            parachuteObject.SetActive(true);
        }
    }

    private void Land()
    {
        Vector3 landed = transform.position;
        landed.y = groundHeight;
        transform.position = landed;
        State = DropState.Landed;

        if (parachuteObject != null)
        {
            parachuteObject.SetActive(false);
        }
        if (characterController != null)
        {
            characterController.enabled = true;
        }
        if (thirdPersonController != null)
        {
            thirdPersonController.enabled = true;
        }

        OnLanded?.Invoke();
    }
}
