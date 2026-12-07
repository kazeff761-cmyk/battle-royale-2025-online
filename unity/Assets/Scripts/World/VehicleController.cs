using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — VehicleController (veículo dirigível simples)
// Um carro feito de caixas/cápsula (sem assets pagos). O jogador entra com E
// perto do veículo (MatchManager detecta e chama EnterVehicle), dirige com
// WASD (setas também funcionam) e sai com E.
// Enquanto dirige, o ThirdPersonController do jogador fica desligado e o
// jogador fica sentado no driverSeat; a posição do jogador continua sendo
// enviada ao servidor pelo MatchManager (SendMove lê o transform do jogador),
// então o veículo é sincronizado sem canal próprio.
// ============================================================================
[RequireComponent(typeof(BoxCollider))]
public class VehicleController : MonoBehaviour
{
    [Header("Identidade")]
    [Tooltip("ID do veículo enviado ao servidor em enterVehicle/exitVehicle.")]
    public string VehicleId = "vehicle_01";

    [Header("Dirigibilidade")]
    public float maxSpeed = 22f;
    public float acceleration = 12f;
    public float brakeDeceleration = 25f;
    public float turnSpeed = 90f;
    public float reverseMaxSpeed = 8f;

    [Header("Assento")]
    public Transform driverSeat;

    public bool IsOccupied { get; private set; }
    public float CurrentSpeed { get; private set; }

    private Transform driver;
    private ThirdPersonController driverController;

    private void Awake()
    {
        if (driverSeat == null)
        {
            // Cria um ponto de assento padrão no topo do veículo.
            GameObject seat = new GameObject("DriverSeat");
            seat.transform.SetParent(transform);
            seat.transform.localPosition = new Vector3(0f, 1f, 0f);
            driverSeat = seat.transform;
        }

        // Garante que o collider não bloqueie o próprio motorista.
        var collider = GetComponent<BoxCollider>();
        if (collider != null)
        {
            collider.isTrigger = false;
        }
    }

    private void Update()
    {
        if (!IsOccupied || driver == null)
        {
            CurrentSpeed = 0f;
            return;
        }

        // --- Entrada (teclado ou joystick do celular) ---
        float throttle = Input.GetAxisRaw("Vertical");
        float steer = Input.GetAxisRaw("Horizontal");

        if (driverController != null)
        {
            Vector2 mobile = driverController.mobileMoveInput;
            if (mobile.sqrMagnitude > 0.01f)
            {
                throttle = mobile.y;
                steer = mobile.x;
            }
        }

        // --- Aceleração / freio / ré ---
        if (throttle > 0f)
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, maxSpeed, acceleration * Time.deltaTime);
        }
        else if (throttle < 0f)
        {
            if (CurrentSpeed > 0.5f)
            {
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, brakeDeceleration * Time.deltaTime);
            }
            else
            {
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, -reverseMaxSpeed, acceleration * 0.6f * Time.deltaTime);
            }
        }
        else
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, brakeDeceleration * 0.4f * Time.deltaTime);
        }

        // --- Direção (só vira se estiver andando) ---
        if (Mathf.Abs(CurrentSpeed) > 0.1f)
        {
            float direction = CurrentSpeed >= 0f ? 1f : -1f;
            transform.Rotate(0f, steer * turnSpeed * direction * Time.deltaTime, 0f);
        }

        // --- Movimento (mantém o veículo no chão, y = 0) ---
        Vector3 move = transform.forward * CurrentSpeed * Time.deltaTime;
        move.y = 0f;
        transform.position += move;
        transform.position = new Vector3(transform.position.x, 0f, transform.position.z);

        // O motorista acompanha o assento.
        driver.position = driverSeat.position;
        driver.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    /// <summary>Coloca o jogador no banco do motorista.</summary>
    public void EnterVehicle(Transform player)
    {
        if (IsOccupied || player == null)
        {
            return;
        }

        driver = player;
        IsOccupied = true;
        CurrentSpeed = 0f;

        driverController = player.GetComponent<ThirdPersonController>();
        if (driverController != null)
        {
            driverController.enabled = false;
        }

        var characterController = player.GetComponent<CharacterController>();
        if (characterController != null)
        {
            characterController.enabled = false;
        }

        player.position = driverSeat.position;
        player.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    /// <summary>Tira o jogador do veículo e o coloca ao lado.</summary>
    public void ExitVehicle(Transform player)
    {
        if (!IsOccupied || player == null)
        {
            return;
        }

        IsOccupied = false;
        driver = null;
        CurrentSpeed = 0f;

        // Sai pelo lado esquerdo do veículo.
        Vector3 exitPosition = transform.position - transform.right * 2.5f;
        exitPosition.y = 0f;
        player.position = exitPosition;

        var characterController = player.GetComponent<CharacterController>();
        if (characterController != null)
        {
            characterController.enabled = true;
        }

        if (driverController != null)
        {
            driverController.enabled = true;
            driverController = null;
        }
    }
}
