using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — controles de toque para Android.
/// Mostra o joystick e os botões na tela quando o jogo roda no celular
/// (ou quando "forceMobileControls" está ligado no Editor para testar).
/// Liga o joystick ao ThirdPersonController e os botões à arma, ao pulo,
/// ao paraquedas e à saída do avião.
/// </summary>
public class MobileControls : MonoBehaviour
{
    [Header("Ativação")]
    public bool forceMobileControls = false;

    [Header("Referências")]
    public GameObject mobileUIRoot;         // painel com joystick + botões
    public TouchJoystick joystick;
    public ThirdPersonController playerController;
    public WeaponController weapon;
    public CameraController cameraController;

    [Header("Online (opcional)")]
    public MatchManager matchManager;
    public ParachuteController parachuteController;

    public bool IsMobile { get; private set; }

    private void Awake()
    {
        IsMobile = forceMobileControls
            || Application.platform == RuntimePlatform.Android
            || Application.platform == RuntimePlatform.IPhonePlayer;

        if (mobileUIRoot != null)
        {
            mobileUIRoot.SetActive(IsMobile);
        }
    }

    private void Update()
    {
        if (!IsMobile)
        {
            return;
        }

        // Joystick -> movimento do jogador.
        if (joystick != null && playerController != null)
        {
            playerController.mobileMoveInput = joystick.Direction;
        }

        // Arrastar no lado direito da tela gira a câmera.
        HandleTouchLook();
    }

    private void HandleTouchLook()
    {
        if (cameraController == null)
        {
            return;
        }

        foreach (Touch touch in Input.touches)
        {
            // Lado direito da tela = olhar. O joystick fica no lado esquerdo.
            if (touch.position.x < Screen.width * 0.5f)
            {
                continue;
            }

            if (touch.phase == TouchPhase.Moved)
            {
                cameraController.touchLookDelta += touch.deltaPosition * 0.02f;
            }
        }
    }

    // --- Botões da tela (ligar no OnClick / eventos dos botões) ---

    public void OnFireButtonDown()
    {
        weapon?.SetFiring(true);
    }

    public void OnFireButtonUp()
    {
        weapon?.SetFiring(false);
    }

    public void OnJumpButton()
    {
        playerController?.MobileJump();
    }

    public void OnReloadButton()
    {
        weapon?.MobileReload();
    }

    /// <summary>Botão "Pular" — sai do avião (partida online).</summary>
    public void OnDropButton()
    {
        matchManager?.DropFromPlane();
    }

    /// <summary>Botão "Paraquedas" — abre o paraquedas durante a queda.</summary>
    public void OnParachuteButton()
    {
        parachuteController?.OpenParachute();
    }

    public void OnCrouchButton()
    {
        // O agachar por toque pode ser ligado a uma tecla simulada;
        // na versão 1, o botão alterna o agachar segurando C via Input
        // não é possível — por isso o crouch no celular é feito pelo
        // botão que chama este método e o ThirdPersonController lê
        // mobileMoveInput. Para agachar de verdade no celular, use o
        // botão "Agachar" ligado a um toggle no ThirdPersonController.
        Debug.Log("Botão Agachar pressionado (ligar ao toggle de agachar).");
    }
}
