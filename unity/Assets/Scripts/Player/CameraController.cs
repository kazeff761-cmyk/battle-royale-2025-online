// CameraController — camera em terceira pessoa atras do jogador.
// O HUD (arrastar no lado direito) muda o Yaw.
using UnityEngine;

public class CameraController : MonoBehaviour
{
    public Transform target;
    public float Yaw;
    public float distance = 6f;
    public float height = 3f;

    void LateUpdate()
    {
        if (target == null) return;
        UpdatePosition();
    }

    void UpdatePosition()
    {
        Vector3 back = Quaternion.Euler(0f, Yaw, 0f) * Vector3.back;
        transform.position = target.position + back * distance + Vector3.up * height;
        transform.LookAt(target.position + Vector3.up * 1.5f);
    }

    // Coloca a camera IMEDIATAMENTE atras do jogador.
    public void SnapBehind(Transform player)
    {
        if (player == null) return;
        target = player;
        Yaw = player.eulerAngles.y;
        UpdatePosition();
    }
}
