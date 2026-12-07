using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 — câmera em terceira pessoa.
/// Segue o jogador por trás, gira com o mouse e encurta a distância
/// quando há uma parede no meio (evita atravessar o cenário).
/// Controles PC: mover o mouse para girar a câmera.
/// No celular: arrastar o lado direito da tela.
/// </summary>
public class CameraController : MonoBehaviour
{
    [Header("Alvo")]
    public Transform target;

    [Header("Distância e altura")]
    public float distance = 5f;
    public float minDistance = 1.5f;
    public float height = 2f;

    [Header("Sensibilidade")]
    public float mouseSensitivity = 3f;
    public float touchSensitivity = 2f;

    [Header("Limites verticais")]
    public float minPitch = -30f;
    public float maxPitch = 60f;

    [Header("Colisão")]
    public LayerMask collisionLayers = ~0;

    private float yaw;
    private float pitch = 15f;

    // Entrada de toque (arrastar na tela). Definida pelo MobileControls.
    public Vector2 touchLookDelta;

    private void Start()
    {
        if (target != null)
        {
            yaw = target.eulerAngles.y;
        }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        // --- Girar com o mouse (PC) ---
        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        yaw += mouseX * mouseSensitivity;
        pitch -= mouseY * mouseSensitivity;

        // --- Girar com o toque (celular) ---
        if (touchLookDelta.sqrMagnitude > 0.01f)
        {
            yaw += touchLookDelta.x * touchSensitivity;
            pitch -= touchLookDelta.y * touchSensitivity;
            touchLookDelta = Vector2.zero;
        }

        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        // Posição desejada da câmera.
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + Vector3.up * height;
        Vector3 desiredPosition = pivot - rotation * Vector3.forward * distance;

        // --- Colisão: encurta a câmera se houver parede no caminho ---
        RaycastHit hit;
        float finalDistance = distance;
        if (Physics.Linecast(pivot, desiredPosition, out hit, collisionLayers))
        {
            finalDistance = Mathf.Max(minDistance, hit.distance - 0.3f);
            desiredPosition = pivot - rotation * Vector3.forward * finalDistance;
        }

        transform.position = desiredPosition;
        transform.rotation = rotation;
    }

    /// <summary>Libera o cursor (menus, morte, vitória).</summary>
    public void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
