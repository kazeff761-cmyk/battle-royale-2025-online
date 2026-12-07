using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — UIManager (fluxo completo de telas)
// Telas: Login/Registro -> Lobby (perfil, diamantes, rank, verificado, temporada,
// anúncios, Solo/Duo/Squad, Play) -> Loja / Passe / Ranking / Amigos / Perfil
// -> HUD da partida -> tela de fim de partida.
// Code-driven: todos os painéis e textos são [SerializeField] e ligados no
// Inspector; os botões também são ligados por código em Start() (não é preciso
// configurar OnClick no Inspector). Se um campo ficar vazio, a tela
// correspondente é ignorada com segurança (null-check em tudo).
// Listas (loja, ranking, amigos) são renderizadas como texto com um campo de
// ID para comprar/aceitar — ver unity/README.md para trocar por prefabs de linha.
// ============================================================================
public class UIManager : MonoBehaviour
{
    [Header("Rede")]
    public ApiClient apiClient;
    public MatchManager matchManager;

    [Header("Painéis")]
    public GameObject loginPanel;
    public GameObject lobbyPanel;
    public GameObject shopPanel;
    public GameObject passPanel;
    public GameObject rankingPanel;
    public GameObject friendsPanel;
    public GameObject profilePanel;
    public GameObject hudPanel;
    public GameObject endPanel;
    public GameObject planePromptPanel;

    [Header("Login")]
    public TMP_InputField usernameInput;
    public TMP_InputField passwordInput;
    public Button loginButton;
    public Button registerButton;
    public TextMeshProUGUI loginStatusText;

    [Header("Lobby")]
    public TextMeshProUGUI profileNameText;
    public TextMeshProUGUI diamondsText;
    public TextMeshProUGUI rankText;
    public TextMeshProUGUI levelText;
    public GameObject verifiedBadge;
    public TextMeshProUGUI seasonText;
    public TextMeshProUGUI announcementsText;
    public Button playSoloButton;
    public Button playDuoButton;
    public Button playSquadButton;
    public Button shopButton;
    public Button passButton;
    public Button rankingButton;
    public Button friendsButton;
    public Button profileButton;
    public Button logoutButton;
    public TextMeshProUGUI lobbyStatusText;

    [Header("Loja")]
    public TextMeshProUGUI shopListText;
    public TMP_InputField shopItemIdInput;
    public Button buyButton;
    public Button shopCloseButton;
    public TextMeshProUGUI shopStatusText;

    [Header("Passe")]
    public TextMeshProUGUI passInfoText;
    public Button passCloseButton;

    [Header("Ranking")]
    public TextMeshProUGUI rankingListText;
    public Button rankingCloseButton;

    [Header("Amigos")]
    public TextMeshProUGUI friendsListText;
    public TMP_InputField friendUsernameInput;
    public Button friendRequestButton;
    public TMP_InputField friendAcceptIdInput;
    public Button friendAcceptButton;
    public Button friendsCloseButton;
    public TextMeshProUGUI friendsStatusText;

    [Header("Perfil")]
    public TextMeshProUGUI profileInfoText;
    public Button profileCloseButton;

    [Header("Partida")]
    public TextMeshProUGUI planePromptText;
    public Button dropButton;
    public TextMeshProUGUI endStatsText;
    public Button backToLobbyButton;

    private string selectedMode = "solo";
    private bool isLoggedIn;

    private void Start()
    {
        WireButton(loginButton, OnLoginButton);
        WireButton(registerButton, OnRegisterButton);
        WireButton(playSoloButton, () => OnPlayButton("solo"));
        WireButton(playDuoButton, () => OnPlayButton("duo"));
        WireButton(playSquadButton, () => OnPlayButton("squad"));
        WireButton(shopButton, OnShopButton);
        WireButton(passButton, OnPassButton);
        WireButton(rankingButton, OnRankingButton);
        WireButton(friendsButton, OnFriendsButton);
        WireButton(profileButton, OnProfileButton);
        WireButton(logoutButton, OnLogoutButton);
        WireButton(buyButton, OnBuyButton);
        WireButton(shopCloseButton, () => { SetPanel(shopPanel, false); });
        WireButton(passCloseButton, () => { SetPanel(passPanel, false); });
        WireButton(rankingCloseButton, () => { SetPanel(rankingPanel, false); });
        WireButton(friendsCloseButton, () => { SetPanel(friendsPanel, false); });
        WireButton(profileCloseButton, () => { SetPanel(profilePanel, false); });
        WireButton(friendRequestButton, OnFriendRequestButton);
        WireButton(friendAcceptButton, OnFriendAcceptButton);
        WireButton(dropButton, () => matchManager?.DropFromPlane());
        WireButton(backToLobbyButton, () =>
        {
            SetPanel(endPanel, false);
            ShowLobby();
        });

        ShowLogin();

        // Auto-login com o token salvo, se houver.
        if (apiClient != null && apiClient.IsLoggedIn)
        {
            SetLoginStatus("Entrando com a sessão salva...");
            apiClient.GetProfile((profile, error) =>
            {
                if (error != null)
                {
                    apiClient.Logout();
                    SetLoginStatus("Sessão expirada. Faça login novamente.");
                    return;
                }
                OnLoggedIn(profile);
            });
        }

        RefreshServerStatus();
    }

    // --- Wiring ---------------------------------------------------------------

    private static void WireButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null && action != null)
        {
            button.onClick.AddListener(action);
        }
    }

    private static void SetPanel(GameObject panel, bool active)
    {
        if (panel != null)
        {
            panel.SetActive(active);
        }
    }

    private void ShowOnly(params GameObject[] panelsToShow)
    {
        GameObject[] all = { loginPanel, lobbyPanel, shopPanel, passPanel, rankingPanel, friendsPanel, profilePanel, hudPanel, endPanel };
        foreach (GameObject panel in all)
        {
            SetPanel(panel, false);
        }
        foreach (GameObject panel in panelsToShow)
        {
            SetPanel(panel, true);
        }
    }

    // --- Login / registro --------------------------------------------------------

    public void ShowLogin()
    {
        ShowOnly(loginPanel);
        SetPanel(planePromptPanel, false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnLoginButton()
    {
        if (!ReadCredentials(out string username, out string password)) return;
        SetLoginStatus("Entrando...");
        apiClient.Login(username, password, (profile, error) =>
        {
            if (error != null) { SetLoginStatus("Falha no login: " + error); return; }
            OnLoggedIn(profile);
        });
    }

    private void OnRegisterButton()
    {
        if (!ReadCredentials(out string username, out string password)) return;
        SetLoginStatus("Criando conta...");
        apiClient.Register(username, password, (profile, error) =>
        {
            if (error != null) { SetLoginStatus("Falha no registro: " + error); return; }
            OnLoggedIn(profile);
        });
    }

    private bool ReadCredentials(out string username, out string password)
    {
        username = usernameInput != null ? usernameInput.text.Trim() : string.Empty;
        password = passwordInput != null ? passwordInput.text : string.Empty;
        if (username.Length < 3)
        {
            SetLoginStatus("Usuário precisa ter ao menos 3 caracteres.");
            return false;
        }
        if (password.Length < 10)
        {
            SetLoginStatus("Senha precisa ter ao menos 10 caracteres.");
            return false;
        }
        return true;
    }

    private void OnLoggedIn(PlayerProfile profile)
    {
        isLoggedIn = true;
        SetLoginStatus(string.Empty);
        RefreshLobby(profile);
        ShowLobby();
    }

    private void OnLogoutButton()
    {
        apiClient?.Logout();
        isLoggedIn = false;
        ShowLogin();
        SetLoginStatus("Sessão encerrada.");
    }

    // --- Lobby -------------------------------------------------------------------

    public void ShowLobby()
    {
        ShowOnly(lobbyPanel);
        SetPanel(planePromptPanel, false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshServerStatus();
    }

    public void ShowStatus(string message)
    {
        if (lobbyStatusText != null)
        {
            lobbyStatusText.text = message;
        }
        if (loginStatusText != null && !isLoggedIn)
        {
            loginStatusText.text = message;
        }
    }

    public void ShowAnnouncement(string message)
    {
        if (announcementsText != null)
        {
            announcementsText.text = "📢 " + message;
        }
        ShowStatus("📢 " + message);
    }

    public void RefreshLobby(PlayerProfile profile)
    {
        if (profile == null) return;
        if (profileNameText != null)
        {
            profileNameText.text = string.IsNullOrEmpty(profile.displayName) ? profile.username : profile.displayName;
        }
        if (diamondsText != null)
        {
            diamondsText.text = "💎 " + profile.diamonds;
        }
        if (rankText != null)
        {
            rankText.text = "Patente: " + profile.Rank + " (" + profile.rankPoints + " pts)";
        }
        if (levelText != null)
        {
            levelText.text = "Nv. " + profile.level + " • " + profile.xp + " XP";
        }
        if (verifiedBadge != null)
        {
            verifiedBadge.SetActive(profile.verified);
        }
    }

    private void RefreshServerStatus()
    {
        if (apiClient == null) return;
        apiClient.GetStatus((status, error) =>
        {
            if (error != null || status == null) return;
            if (seasonText != null)
            {
                seasonText.text = "Temporada: " + status.SeasonName;
            }
            if (status.maintenance)
            {
                ShowStatus("⚠️ O servidor está em manutenção.");
            }
            if (status.AnnouncementTexts != null && status.AnnouncementTexts.Length > 0 && announcementsText != null)
            {
                announcementsText.text = "📢 " + string.Join("\n📢 ", status.AnnouncementTexts);
            }
        });
    }

    // --- Partida ------------------------------------------------------------------

    private void OnPlayButton(string mode)
    {
        selectedMode = mode;
        if (matchManager == null)
        {
            ShowStatus("MatchManager não configurado na cena.");
            return;
        }
        ShowOnly(hudPanel);
        SetPanel(planePromptPanel, false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        matchManager.StartOnlineMatch(mode);
    }

    public void ShowHUD()
    {
        ShowOnly(hudPanel);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void ShowPlanePrompt(string message)
    {
        SetPanel(planePromptPanel, true);
        if (planePromptText != null)
        {
            planePromptText.text = message;
        }
    }

    public void HidePlanePrompt()
    {
        SetPanel(planePromptPanel, false);
    }

    public void ShowEndScreen(int placement, int xpEarned, int rankPointsDelta, int kills)
    {
        ShowOnly(endPanel);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (endStatsText != null)
        {
            var sb = new StringBuilder();
            sb.AppendLine(placement == 1 ? "🏆 BOOYAH! #1" : "#" + placement + " lugar");
            sb.AppendLine("Eliminações: " + kills);
            sb.AppendLine("XP ganho: +" + xpEarned);
            sb.AppendLine("Pontos de patente: " + (rankPointsDelta >= 0 ? "+" : "") + rankPointsDelta);
            endStatsText.text = sb.ToString();
        }
        // Atualiza o perfil (diamantes/XP podem ter mudado).
        apiClient?.GetProfile((profile, error) =>
        {
            if (error == null) RefreshLobby(profile);
        });
    }

    // --- Loja ----------------------------------------------------------------------

    private void OnShopButton()
    {
        SetPanel(shopPanel, true);
        if (shopListText != null) shopListText.text = "Carregando loja...";
        apiClient.GetShop((items, error) =>
        {
            if (error != null)
            {
                if (shopListText != null) shopListText.text = "Erro ao carregar a loja: " + error;
                return;
            }
            if (items == null || items.Length == 0)
            {
                if (shopListText != null) shopListText.text = "A loja está vazia no momento.";
                return;
            }
            var sb = new StringBuilder();
            foreach (ShopItem item in items)
            {
                sb.AppendLine($"[{item.id}] {item.name} — 💎 {item.price} ({item.type})");
                if (!string.IsNullOrEmpty(item.description))
                {
                    sb.AppendLine("    " + item.description);
                }
            }
            sb.AppendLine("\nDigite o ID do item no campo abaixo e toque em Comprar.");
            if (shopListText != null) shopListText.text = sb.ToString();
        });
    }

    private void OnBuyButton()
    {
        string itemId = shopItemIdInput != null ? shopItemIdInput.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(itemId))
        {
            if (shopStatusText != null) shopStatusText.text = "Digite o ID do item.";
            return;
        }
        if (shopStatusText != null) shopStatusText.text = "Comprando...";
        apiClient.BuyItem(itemId, (profile, error) =>
        {
            if (error != null)
            {
                if (shopStatusText != null) shopStatusText.text = "Falha na compra: " + error;
                return;
            }
            if (shopStatusText != null) shopStatusText.text = "Compra concluída! ✅";
            RefreshLobby(profile);
        });
    }

    // --- Passe ---------------------------------------------------------------------

    private void OnPassButton()
    {
        SetPanel(passPanel, true);
        if (passInfoText != null) passInfoText.text = "Carregando passe...";
        apiClient.GetPass((pass, error) =>
        {
            if (error != null)
            {
                if (passInfoText != null) passInfoText.text = "Erro ao carregar o passe: " + error;
                return;
            }
            if (pass == null)
            {
                if (passInfoText != null) passInfoText.text = "Passe indisponível.";
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("Passe de Temporada");
            sb.AppendLine("Nível: " + pass.level + " • XP: " + pass.xp + " • Recompensas resgatadas: " + pass.ClaimedCount);
            if (pass.rewards != null && pass.rewards.Length > 0)
            {
                sb.AppendLine("Recompensas:");
                foreach (PassReward reward in pass.rewards)
                {
                    string label = reward.type == "diamonds" ? reward.amount + " 💎" : reward.name;
                    sb.AppendLine($" • Nv {reward.level}: {label}");
                }
            }
            if (passInfoText != null) passInfoText.text = sb.ToString();
        });
    }

    // --- Ranking --------------------------------------------------------------------

    private void OnRankingButton()
    {
        SetPanel(rankingPanel, true);
        if (rankingListText != null) rankingListText.text = "Carregando ranking...";
        apiClient.GetRanking((entries, error) =>
        {
            if (error != null)
            {
                if (rankingListText != null) rankingListText.text = "Erro ao carregar o ranking: " + error;
                return;
            }
            if (entries == null || entries.Length == 0)
            {
                if (rankingListText != null) rankingListText.text = "Ranking vazio.";
                return;
            }
            var sb = new StringBuilder();
            for (int i = 0; i < entries.Length; i++)
            {
                RankingEntry e = entries[i];
                sb.AppendLine($"#{e.rank} {e.displayName} (@{e.username}) — {e.rankTier} • {e.rankPoints} pts • Nv. {e.level} • {e.wins} vitórias");
            }
            if (rankingListText != null) rankingListText.text = sb.ToString();
        });
    }

    // --- Amigos ---------------------------------------------------------------------

    private void OnFriendsButton()
    {
        SetPanel(friendsPanel, true);
        RefreshFriendsList();
    }

    private void RefreshFriendsList()
    {
        if (friendsListText != null) friendsListText.text = "Carregando amigos...";
        apiClient.GetFriends((response, error) =>
        {
            if (error != null)
            {
                if (friendsListText != null) friendsListText.text = "Erro ao carregar amigos: " + error;
                return;
            }
            var sb = new StringBuilder();
            if (response != null && response.friends != null)
            {
                sb.AppendLine("— Amigos —");
                foreach (FriendEntry f in response.friends)
                {
                    if (f.status == "accepted")
                        sb.AppendLine($"• {f.DisplayName} (@{f.Username})  [amizade: {f.id}]");
                }
                sb.AppendLine("\n— Pedidos recebidos —");
                foreach (FriendEntry r in response.friends)
                {
                    if (r.status == "pending" && r.direction == "incoming")
                        sb.AppendLine($"• {r.DisplayName} (@{r.Username})  [pedido: {r.id}] — digite o id no campo Aceitar");
                }
                sb.AppendLine("\n— Pedidos enviados —");
                foreach (FriendEntry r in response.friends)
                {
                    if (r.status == "pending" && r.direction == "outgoing")
                        sb.AppendLine($"• {r.DisplayName} (@{r.Username})  [pedido: {r.id}]");
                }
            }
            if (sb.Length == 0)
            {
                sb.AppendLine("Você ainda não tem amigos. Envie um pedido pelo nome de usuário!");
            }
            if (friendsListText != null) friendsListText.text = sb.ToString();
        });
    }

    private void OnFriendRequestButton()
    {
        string username = friendUsernameInput != null ? friendUsernameInput.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(username))
        {
            if (friendsStatusText != null) friendsStatusText.text = "Digite o nome de usuário.";
            return;
        }
        apiClient.SendFriendRequest(username, (ok, error) =>
        {
            if (friendsStatusText != null)
            {
                friendsStatusText.text = ok ? "Pedido enviado para " + username + "! ✅" : "Falha: " + error;
            }
            if (ok) RefreshFriendsList();
        });
    }

    private void OnFriendAcceptButton()
    {
        string friendId = friendAcceptIdInput != null ? friendAcceptIdInput.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(friendId) || !int.TryParse(friendId, out int friendshipId))
        {
            if (friendsStatusText != null) friendsStatusText.text = "Digite o id numérico do pedido.";
            return;
        }
        apiClient.AcceptFriend(friendshipId, (ok, error) =>
        {
            if (friendsStatusText != null)
            {
                friendsStatusText.text = ok ? "Amizade aceita! ✅" : "Falha: " + error;
            }
            if (ok) RefreshFriendsList();
        });
    }

    // --- Perfil -----------------------------------------------------------------------

    private void OnProfileButton()
    {
        SetPanel(profilePanel, true);
        if (profileInfoText != null) profileInfoText.text = "Carregando perfil...";
        apiClient.GetProfile((profile, error) =>
        {
            if (error != null)
            {
                if (profileInfoText != null) profileInfoText.text = "Erro: " + error;
                return;
            }
            if (profile == null)
            {
                if (profileInfoText != null) profileInfoText.text = "Perfil indisponível.";
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("Usuário: " + profile.username);
            sb.AppendLine("Nome: " + profile.displayName);
            sb.AppendLine("Papel: " + profile.role);
            sb.AppendLine("Patente: " + profile.Rank + " (" + profile.rankPoints + " pts)");
            sb.AppendLine("Nível: " + profile.level + " • XP: " + profile.xp);
            sb.AppendLine("Abates: " + profile.kills + " • Vitórias: " + profile.wins + " • Partidas: " + profile.matches);
            sb.AppendLine("Diamantes: 💎 " + profile.diamonds);
            sb.AppendLine("Verificado: " + (profile.verified ? "✅ Sim" : "Não"));
            if (profile.equipped != null)
            {
                sb.AppendLine("Equipado: skin " + (profile.equipped.skin ?? "-") + " • personagem " + (profile.equipped.personagem ?? "-") + " • arma " + (profile.equipped.arma ?? "-"));
            }
            if (profileInfoText != null) profileInfoText.text = sb.ToString();
        });
    }

    private void SetLoginStatus(string message)
    {
        if (loginStatusText != null)
        {
            loginStatusText.text = message;
        }
    }
}
