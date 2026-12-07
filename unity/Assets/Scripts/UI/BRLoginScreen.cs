// BRLoginScreen — tela de login/cadastro em OnGUI (IMGUI, sem Canvas/TMP).
// Fundo da ilha (Resources/FF25_LobbyBackground), "FF 25",
// campos usuario/senha, ENTRAR / CRIAR CONTA.
// Sem conta local falsa: tudo passa pelo servidor. Auto-login com token salvo.
using UnityEngine;

public class BRLoginScreen : MonoBehaviour
{
    public ApiClient api;
    public BRGameBootstrap bootstrap;

    public bool visible;
    public bool IsVisible { get { return visible; } }

    string username = "";
    string password = "";
    string error = "";
    bool busy;
    bool triedAutoLogin;

    Texture2D bgTexture;
    GUIStyle titleStyle;
    GUIStyle subtitleStyle;
    GUIStyle labelStyle;
    GUIStyle errorStyle;
    GUIStyle buttonStyle;
    GUIStyle fieldStyle;
    bool stylesBuilt;

    void Start()
    {
        bgTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");
    }

    public void Show()
    {
        visible = true;
        gameObject.SetActive(true);
        if (!triedAutoLogin)
        {
            triedAutoLogin = true;
            TryAutoLogin();
        }
    }

    public void Hide()
    {
        visible = false;
        gameObject.SetActive(false);
    }

    void TryAutoLogin()
    {
        if (api == null || !api.IsLoggedIn) return;
        busy = true;
        error = "";
        api.GetProfile((profile, err) =>
        {
            busy = false;
            if (err != null)
            {
                // Token invalido/expirado: volta para o login manual.
                api.Logout();
                error = "";
                return;
            }
            if (bootstrap != null) bootstrap.ShowLobby();
        });
    }

    void BuildStyles()
    {
        if (stylesBuilt) return;
        stylesBuilt = true;
        float scale = Mathf.Clamp(Screen.width / 900f, 0.7f, 1.6f);

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = Mathf.RoundToInt(64 * scale);
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = Color.white;
        titleStyle.alignment = TextAnchor.MiddleCenter;

        subtitleStyle = new GUIStyle(GUI.skin.label);
        subtitleStyle.fontSize = Mathf.RoundToInt(20 * scale);
        subtitleStyle.fontStyle = FontStyle.Bold;
        subtitleStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
        subtitleStyle.alignment = TextAnchor.MiddleCenter;

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = Mathf.RoundToInt(18 * scale);
        labelStyle.normal.textColor = Color.white;
        labelStyle.alignment = TextAnchor.MiddleLeft;

        errorStyle = new GUIStyle(GUI.skin.label);
        errorStyle.fontSize = Mathf.RoundToInt(17 * scale);
        errorStyle.normal.textColor = new Color(1f, 0.45f, 0.4f);
        errorStyle.alignment = TextAnchor.MiddleCenter;
        errorStyle.wordWrap = true;

        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.fontSize = Mathf.RoundToInt(20 * scale);
        buttonStyle.fontStyle = FontStyle.Bold;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.alignment = TextAnchor.MiddleCenter;

        fieldStyle = new GUIStyle(GUI.skin.textField);
        fieldStyle.fontSize = Mathf.RoundToInt(20 * scale);
        fieldStyle.normal.textColor = Color.white;
        fieldStyle.alignment = TextAnchor.MiddleLeft;
    }

    void OnGUI()
    {
        if (!visible) return;
        BuildStyles();
        if (bgTexture == null)
            bgTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");

        // Fundo da ilha; se a imagem faltar, fundo escuro liso.
        if (bgTexture != null)
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), bgTexture, ScaleMode.ScaleToFit);
        else
            GUI.color = new Color(0.05f, 0.08f, 0.14f);
        if (bgTexture == null)
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float panelW = Mathf.Min(Screen.width * 0.86f, 560f);
        float panelH = Mathf.Min(Screen.height * 0.82f, 520f);
        float px = (Screen.width - panelW) / 2f;
        float py = (Screen.height - panelH) / 2f;

        GUI.Box(new Rect(px, py, panelW, panelH), "");

        float x = px + 24f;
        float w = panelW - 48f;
        float y = py + 18f;

        GUI.Label(new Rect(x, y, w, 80f), "FF 25", titleStyle);
        y += 84f;
        GUI.Label(new Rect(x, y, w, 30f), "BATTLE ROYALE ONLINE", subtitleStyle);
        y += 44f;

        GUI.Label(new Rect(x, y, w, 26f), "Usuário", labelStyle);
        y += 28f;
        username = GUI.TextField(new Rect(x, y, w, 44f), username, 32, fieldStyle);
        y += 56f;

        GUI.Label(new Rect(x, y, w, 26f), "Senha", labelStyle);
        y += 28f;
        password = GUI.PasswordField(new Rect(x, y, w, 44f), password, '*', 64, fieldStyle);
        y += 58f;

        GUI.enabled = !busy;
        if (GUI.Button(new Rect(x, y, w, 52f), busy ? "AGUARDE..." : "ENTRAR", buttonStyle))
            DoLogin(false);
        y += 62f;
        if (GUI.Button(new Rect(x, y, w, 52f), "CRIAR CONTA", buttonStyle))
            DoLogin(true);
        GUI.enabled = true;
        y += 62f;

        if (!string.IsNullOrEmpty(error))
            GUI.Label(new Rect(x, y, w, 60f), error, errorStyle);
    }

    void DoLogin(bool createAccount)
    {
        if (api == null)
        {
            error = ApiClient.NoConnectionMessage;
            return;
        }
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            error = "Digite usuário e senha.";
            return;
        }
        busy = true;
        error = "";
        if (createAccount)
        {
            api.Register(username, username, password, (ok, err) =>
            {
                busy = false;
                if (!ok) { error = string.IsNullOrEmpty(err) ? "Não foi possível criar a conta." : err; return; }
                if (bootstrap != null) bootstrap.ShowLobby();
            });
        }
        else
        {
            api.Login(username, password, (ok, err) =>
            {
                busy = false;
                if (!ok) { error = string.IsNullOrEmpty(err) ? "Usuário ou senha inválidos." : err; return; }
                if (bootstrap != null) bootstrap.ShowLobby();
            });
        }
    }
}
