using UnityEngine;

// ============================================================================
// FF 25 — BRGameBootstrap (orquestrador das telas BR)
// Adaptado do protótipo offline: NÃO constrói mundo, jogador, bots, zona
// nem loot — tudo isso já é feito pelo RuntimeBootstrap (mundo 800x800,
// prédios, zona, avião, veículos, ApiClient/OnlineGameClient, jogador
// local, MatchManager, LootManager). Este script só orquestra o fluxo:
// login BR -> lobby BR 3D -> COMEÇAR (partida ONLINE pelo MatchManager)
// -> HUD BR -> fim de partida -> voltar ao lobby.
// Criado pelo RuntimeBootstrap no fim do Awake, depois que a rede e o
// jogador já existem — a ordem é determinística.
// ============================================================================
public class BRGameBootstrap : MonoBehaviour
{
    public ApiClient Api { get; private set; }
    public MatchManager Match { get; private set; }
    public bool MatchStarted { get; private set; }

    private BRLoginScreen loginScreen;
    private BRMainLobby lobby;
    private BRRuntimeHUD hud;

    private void Awake()
    {
        Api = FindObjectOfType<ApiClient>();
        Match = FindObjectOfType<MatchManager>();
        if (Api == null)
        {
            Debug.LogError("[BRGameBootstrap] ApiClient não encontrado na cena.");
        }
        if (Match == null)
        {
            Debug.LogError("[BRGameBootstrap] MatchManager não encontrado na cena.");
        }
        ShowLogin();
    }

    /// <summary>Mostra a tela de login BR (tela inicial do jogo).</summary>
    public void ShowLogin()
    {
        if (Api == null) Api = FindObjectOfType<ApiClient>();
        if (Match == null) Match = FindObjectOfType<MatchManager>();
        if (loginScreen == null)
        {
            loginScreen = new GameObject("BR_LoginScreen").AddComponent<BRLoginScreen>();
        }
        loginScreen.enabled = true;
        if (lobby != null)
        {
            lobby.HideForMatch();
        }
        HidePlayer();
    }

    /// <summary>Mostra o lobby BR 3D (depois do login ou do fim de uma partida).</summary>
    public void ShowLobby()
    {
        if (loginScreen != null)
        {
            loginScreen.enabled = false;
        }
        if (hud != null)
        {
            hud.enabled = false;
        }
        if (lobby == null)
        {
            lobby = new GameObject("BR_MainLobby").AddComponent<BRMainLobby>();
        }
        lobby.Show();
        HidePlayer();
    }

    /// <summary>Inicia a partida ONLINE pelo fluxo que já existe:
    /// MatchManager.StartOnlineMatch(mode) — o mesmo que os botões
    /// SOLO/DUO/SQUAD do UIManager chamavam. Modos: "solo" | "duo" | "squad".</summary>
    public void StartMatch(string mode)
    {
        if (MatchStarted)
        {
            return;
        }
        if (Match == null) Match = FindObjectOfType<MatchManager>();
        if (Match == null)
        {
            Debug.LogError("[BRGameBootstrap] MatchManager não configurado — não dá para iniciar a partida.");
            return;
        }
        MatchStarted = true;
        if (loginScreen != null)
        {
            loginScreen.enabled = false;
        }
        try
        {
            if (lobby != null)
            {
                lobby.HideForMatch();
            }
            ShowPlayer();
            SnapCameraToPlayer();
            EnsureHUD();
            Match.StartOnlineMatch(mode);
        }
        catch (System.Exception e)
        {
            Debug.LogError("[BRGameBootstrap] Falha ao iniciar a partida: " + e);
            EnsureHUD();
            if (hud != null) hud.ShowError("Não foi possível iniciar a partida. Tente de novo.");
        }
    }

    /// <summary>Coloca a câmera atrás do jogador na hora: sem isso a câmera
    /// pode ficar parada no lugar do lobby e a partida começa só no azul.</summary>
    private void SnapCameraToPlayer()
    {
        GameObject player = LocalPlayerGO();
        if (player == null) return;
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam == null) return;
        CameraController controller = cam.GetComponent<CameraController>();
        if (controller == null) controller = FindObjectOfType<CameraController>();
        if (controller != null)
        {
            controller.target = player.transform;
            controller.enabled = true;
        }
        Vector3 behind = player.transform.position + Vector3.up * 2f
            - player.transform.forward * 5f;
        cam.transform.position = behind;
        cam.transform.LookAt(player.transform.position + Vector3.up * 1.5f);
    }

    /// <summary>Volta ao lobby depois de uma partida (morte ou fim).
    /// Sai da partida online primeiro e depois reabre o lobby 3D.</summary>
    public void ReturnToLobby()
    {
        MatchStarted = false;
        if (Match != null)
        {
            // LeaveMatch é seguro em qualquer fase (Disconnect é null-safe
            // e o uiManager dele é nulo neste fluxo — tudo com "?.").
            Match.LeaveMatch();
        }
        if (hud != null)
        {
            hud.enabled = false;
            hud.ClearEndResult();
        }
        ShowLobby();
    }

    /// <summary>Sai da conta: limpa o token e o perfil e volta à tela de login.</summary>
    public void Logout()
    {
        MatchStarted = false;
        Api?.Logout();
        BRProfile.Instance?.Clear();
        if (hud != null)
        {
            hud.enabled = false;
        }
        if (lobby != null)
        {
            lobby.HideForMatch();
        }
        ShowLogin();
    }

    private void EnsureHUD()
    {
        if (hud == null)
        {
            hud = new GameObject("BR_RuntimeHUD").AddComponent<BRRuntimeHUD>();
        }
        hud.enabled = true;
    }

    private GameObject LocalPlayerGO()
    {
        if (Match != null && Match.localPlayer != null) return Match.localPlayer;
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        return player;
    }

    /// <summary>Esconde o jogador local enquanto o lobby 3D está na tela
    /// (o avatar do palco é outro objeto, criado pelo lobby).</summary>
    private void HidePlayer()
    {
        GameObject player = LocalPlayerGO();
        if (player != null) player.SetActive(false);
    }

    private void ShowPlayer()
    {
        GameObject player = LocalPlayerGO();
        if (player != null) player.SetActive(true);
    }
}
