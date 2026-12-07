using UnityEngine;

// ============================================================================
// FF 25 — BRLoginScreen (tela de login/cadastro ONLINE, OnGUI)
// Adaptado do protótipo offline: NÃO cria conta local em PlayerPrefs.
// Login e cadastro usam o ApiClient e os endpoints reais do servidor
// (POST /api/auth/login e /api/auth/register); a senha mínima é 8, como
// o backend exige. Só o último usuário digitado é guardado (nunca a senha).
// Se o servidor estiver fora do ar, a tela mostra o erro em vez de criar
// uma conta local falsa. Ao logar, o perfil do servidor é aplicado no
// BRProfile e o lobby é aberto pelo BRGameBootstrap.
// ============================================================================
public class BRLoginScreen : MonoBehaviour
{
    private const string LastUserKey = "FF25_LAST_USER";

    private ApiClient api;
    private BRGameBootstrap bootstrap;

    private string username = "";
    private string password = "";
    private string message = "Entre ou crie sua conta.";
    private bool registerMode;
    private bool busy;
    private bool autoLoginTried;

    private GUIStyle title, subtitle, button, field;
    private Texture2D backgroundTexture;

    private void Awake()
    {
        api = FindObjectOfType<ApiClient>();
        bootstrap = FindObjectOfType<BRGameBootstrap>();
        username = PlayerPrefs.GetString(LastUserKey, string.Empty);
        backgroundTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");
    }

    private void Start()
    {
        // Sessão salva: tenta entrar direto com o token guardado.
        if (!autoLoginTried && api != null && api.IsLoggedIn)
        {
            autoLoginTried = true;
            busy = true;
            message = "Entrando com a sessão salva...";
            api.GetProfile((profile, error) =>
            {
                busy = false;
                if (error != null || profile == null)
                {
                    api.Logout();
                    message = "Sessão expirada. Faça login novamente.";
                    return;
                }
                OnLoggedIn(profile);
            });
        }
    }

    private void OnGUI()
    {
        // O cursor fica livre nos menus (a câmera trava ele no início da cena).
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (title == null)
        {
            float scale = Mathf.Clamp(Screen.width / 900f, 0.75f, 1.35f);
            title = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(34 * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            title.normal.textColor = Color.white;
            subtitle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(14 * scale),
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            subtitle.normal.textColor = new Color(0.78f, 0.86f, 0.94f);
            button = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(17 * scale),
                fontStyle = FontStyle.Bold
            };
            field = new GUIStyle(GUI.skin.textField)
            {
                fontSize = Mathf.RoundToInt(17 * scale),
                alignment = TextAnchor.MiddleLeft
            };
        }

        float w = Screen.width, h = Screen.height;
        // Fundo incluído em Assets/Resources: funciona também no APK, sem caminho externo.
        if (backgroundTexture != null)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, w, h), backgroundTexture, ScaleMode.ScaleAndCrop, false);
            GUI.color = new Color(0.008f, 0.025f, 0.045f, 0.66f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        }
        else
        {
            GUI.color = new Color(0.018f, 0.045f, 0.075f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        }
        GUI.color = new Color(0.025f, 0.18f, 0.24f, 0.55f);
        GUI.DrawTexture(new Rect(0, h * 0.66f, w, h * 0.34f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.55f, 0.72f, 0.65f);
        GUI.DrawTexture(new Rect(w * 0.12f, h * 0.18f, 5, h * 0.52f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(w * 0.12f, h * 0.12f, w * 0.76f, 60), "FF 25", title);
        GUI.Label(new Rect(w * 0.12f, h * 0.12f + 56, w * 0.76f, 24), "BATTLE ROYALE ONLINE", subtitle);

        float pw = Mathf.Min(430, w * 0.86f), ph = 362;
        Rect panel = new Rect((w - pw) / 2, (h - ph) / 2 + 35, pw, ph);
        GUI.color = new Color(0.012f, 0.035f, 0.055f, 0.96f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUI.Label(new Rect(panel.x + 18, panel.y + 15, panel.width - 36, 46),
            registerMode ? "CRIAR CONTA" : "BEM-VINDO DE VOLTA", title);
        GUI.Label(new Rect(panel.x + 20, panel.y + 66, panel.width - 40, 25), "Usuário", subtitle);
        GUI.enabled = !busy;
        username = GUI.TextField(new Rect(panel.x + 20, panel.y + 92, panel.width - 40, 42), username, field);
        GUI.Label(new Rect(panel.x + 20, panel.y + 140, panel.width - 40, 25), "Senha", subtitle);
        password = GUI.PasswordField(new Rect(panel.x + 20, panel.y + 167, panel.width - 40, 42), password, '●', field);
        GUI.Label(new Rect(panel.x + 20, panel.y + 212, panel.width - 40, 38), message, subtitle);
        if (GUI.Button(new Rect(panel.x + 20, panel.y + 254, panel.width - 40, 45),
            registerMode ? "CADASTRAR E ENTRAR" : "ENTRAR", button))
        {
            Authenticate();
        }
        if (GUI.Button(new Rect(panel.x + 20, panel.y + 304, panel.width - 40, 34),
            registerMode ? "JÁ TENHO CONTA" : "CRIAR CONTA", button))
        {
            registerMode = !registerMode;
            message = registerMode
                ? "Escolha usuário e senha para criar sua conta no servidor."
                : "Entre com sua conta do servidor.";
        }
        GUI.enabled = true;
        GUI.Label(new Rect(10, h - 27, w - 20, 20), "CONTA ONLINE • SERVIDOR FF 25", subtitle);
    }

    private void Authenticate()
    {
        if (busy) return;
        username = username.Trim();
        if (username.Length < 3 || username.Length > 24)
        {
            message = "Usuário precisa ter de 3 a 24 caracteres.";
            return;
        }
        if (password.Length < 8)
        {
            message = "Senha precisa ter ao menos 8 caracteres.";
            return;
        }
        if (api == null) api = FindObjectOfType<ApiClient>();
        if (api == null)
        {
            message = "Sem conexão com o servidor. Tente de novo.";
            return;
        }

        busy = true;
        message = registerMode ? "Criando conta..." : "Entrando...";
        if (registerMode)
        {
            api.Register(username, password, (profile, error) =>
            {
                busy = false;
                if (error != null || profile == null)
                {
                    message = "Falha no cadastro: " + (error ?? "resposta inválida do servidor.");
                    return;
                }
                OnLoggedIn(profile);
            });
        }
        else
        {
            api.Login(username, password, (profile, error) =>
            {
                busy = false;
                if (error != null || profile == null)
                {
                    message = "Falha no login: " + (error ?? "resposta inválida do servidor.");
                    return;
                }
                OnLoggedIn(profile);
            });
        }
    }

    private void OnLoggedIn(PlayerProfile profile)
    {
        // Só o usuário digitado é guardado; a senha nunca vai para PlayerPrefs.
        PlayerPrefs.SetString(LastUserKey, username);
        PlayerPrefs.Save();

        if (BRProfile.Instance == null)
        {
            new GameObject("BR_Profile").AddComponent<BRProfile>();
        }
        BRProfile.Instance.ApplyProfile(profile);

        if (bootstrap == null) bootstrap = FindObjectOfType<BRGameBootstrap>();
        if (bootstrap != null) bootstrap.ShowLobby();
        Destroy(gameObject);
    }
}
