using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// BATTLE ROYALE 2025 — joystick virtual de toque (Android).
/// Arraste este script para o objeto do joystick na UI (Canvas).
/// O joystick devolve Direction (-1 a 1 em X e Y) para o MobileControls.
/// </summary>
public class TouchJoystick : MonoBehaviour, IDragHandler, IPointerUpHandler, IPointerDownHandler
{
    [Header("Referências")]
    public RectTransform joystickBackground;  // círculo grande
    public RectTransform joystickKnob;        // bolinha que se move

    [Header("Ajustes")]
    public float knobRange = 60f;

    /// <summary>Direção do joystick: X = esquerda/direita, Y = frente/trás.</summary>
    public Vector2 Direction { get; private set; }

    private Vector2 backgroundCenter;

    private void Start()
    {
        if (joystickBackground != null)
        {
            backgroundCenter = joystickBackground.position;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        OnDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (joystickBackground == null || joystickKnob == null)
        {
            return;
        }

        Vector2 position;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            joystickBackground, eventData.position, eventData.pressEventCamera, out position);

        // Limita o movimento da bolinha ao raio do joystick.
        Vector2 clamped = Vector2.ClampMagnitude(position, knobRange);
        joystickKnob.anchoredPosition = clamped;

        // Normaliza: -1 a 1. Y invertido para frente = positivo.
        Direction = new Vector2(clamped.x / knobRange, clamped.y / knobRange);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (joystickKnob != null)
        {
            joystickKnob.anchoredPosition = Vector2.zero;
        }
        Direction = Vector2.zero;
    }
}
