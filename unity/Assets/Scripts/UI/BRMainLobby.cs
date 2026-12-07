using UnityEngine;

// ============================================================================
// FF 25 — BRMainLobby (lobby 3D estilo battle royale, OnGUI)
// Palco 3D com avatar (primitivas, conteúdo original) + abas
// INÍCIO / PERSONAGEM / COFRE / LOJA / PASSES / EVENTOS / AJUSTES.
// Adaptado do protótipo offline: TODOS os dados vêm do servidor —
// diamantes, nome, rank, nível e selo verificado do perfil real; a loja,
// o personagem e o cofre listam os 12 itens reais do servidor
// (SkinCatalog / GET /api/shop) com comprar e equipar pelos endpoints
// reais (POST /api/shop/buy, POST /api/player/equip). A aba PASSES
// mostra o Hall das Temporadas (2017–2025, nomes e temas originais) com
// os 10 níveis de cada temporada e o resgate no servidor
// (GET /api/pass, POST /api/pass/claim). A skin equipada muda a cor do
// avatar do palco e do jogador na partida. NÃO há moedas nem diamantes
// falsos: sem conexão, a loja mostra o catálogo com preços e avisa que
// é preciso estar online para comprar.
// ============================================================================
public class BRMainLobby : MonoBehaviour
{
    private enum Page { Home, Character, Vault, Store, Passes, Events, Settings }

    private Page page = Page.Home;
    private GameObject stageRoot, avatarRoot;
    private Camera lobbyCamera;
    private CameraController cameraController;
    private Vector3 oldCamPos;
    private Quaternion oldCamRot;
    private CameraClearFlags oldClearFlags;
    private Color oldBgColor;
    private float oldFov;
    private bool oldCameraSaved;

    private GUIStyle title, subtitle, button, tiny, header, card, wrap, navButton;
    private float uiScale = 1f;
    private int selectedMode; // 0 solo, 1 duo, 2 squad

    /// <summary>Verdadeiro quando o painel 3D com a imagem foi criado na cena.</summary>
    private bool backdropInScene;
    /// <summary>Verdadeiro se montar o palco 3D falhou: a tela usa o fundo 2D.</summary>
    private bool stageBuildFailed;

    private ApiClient api;
    private BRGameBootstrap bootstrap;

    // Dados do servidor (carregados ao abrir o lobby).
    private ShopItem[] shopItems;
    private bool shopLoaded;
    private string shopError;
    private bool inventoryLoaded;
    private string inventoryError;
    private string seasonName = "";
    private string announcements = "";
    private string shopStatus = "";
    private Vector2 itemScroll;
    private Texture2D backgroundTexture;

    // Hall das Temporadas (GET /api/pass).
    private BattlePassInfo passInfo;
    private bool passLoaded;
    private string passError;
    private int selectedSeason = -1;
    private Vector2 passScroll;

    private void Start()
    {
        api = FindObjectOfType<ApiClient>();
        bootstrap = FindObjectOfType<BRGameBootstrap>();
        backgroundTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");
        if (stageRoot == null)
        {
            Build3DLobby();
        }
        LoadServerData();
    }

    /// <summary>Reabre o lobby (depois de uma partida): reconstrói o palco 3D e recarrega os dados.</summary>
    public void Show()
    {
        if (api == null) api = FindObjectOfType<ApiClient>();
        if (bootstrap == null) bootstrap = FindObjectOfType<BRGameBootstrap>();
        if (backgroundTexture == null) backgroundTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");
        if (stageRoot == null)
        {
            Build3DLobby();
        }
        enabled = true;
        LoadServerData();
    }

    /// <summary>Esconde o lobby para a partida: destrói o palco, devolve a câmera e desliga a tela.</summary>
    public void HideForMatch()
    {
        if (stageRoot != null)
        {
            Destroy(stageRoot);
            stageRoot = null;
            avatarRoot = null;
        }
        RestoreCamera();
        enabled = false;
    }

    private void LoadServerData()
    {
        BRProfile profile = BRProfile.Instance;
        if (api == null || profile == null) return;

        api.GetProfile((p, error) =>
        {
            if (error == null && p != null) profile.ApplyProfile(p);
        });
        api.GetShop((items, error) =>
        {
            shopLoaded = true;
            if (error != null)
            {
                shopError = error;
                shopItems = null;
            }
            else
            {
                shopError = null;
                shopItems = items;
            }
        });
        profile.RefreshInventory(api, (error) =>
        {
            inventoryLoaded = true;
            inventoryError = error;
        });
        api.GetStatus((status, error) =>
        {
            if (error != null || status == null) return;
            seasonName = status.SeasonName;
            if (status.AnnouncementTexts != null && status.AnnouncementTexts.Length > 0)
            {
                announcements = string.Join("\n", status.AnnouncementTexts);
            }
        });
        api.GetPass((info, error) =>
        {
            passLoaded = true;
            if (error != null)
            {
                passError = error;
                passInfo = null;
            }
            else
            {
                passError = null;
                passInfo = info;
            }
        });
    }

    /// <summary>Primeiro shader disponível na lista (nunca devolve nulo se
    /// algum existir). Shader.Find devolve nulo no APK quando o shader foi
    /// cortado do build — usar o resultado sem checar quebra o jogo.</summary>
    private static Shader FindShader(params string[] names)
    {
        foreach (string n in names)
        {
            Shader s = Shader.Find(n);
            if (s != null) return s;
        }
        return null;
    }

    private Material MakeMat(Color c, float metallic = 0f)
    {
        var shader = FindShader("Standard", "Diffuse");
        if (shader == null) return null;
        var m = new Material(shader);
        m.color = c;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        return m;
    }

    private GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Color color)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        var r = g.GetComponent<Renderer>();
        // Sem shader no build, mantém o material padrão da primitiva
        // (branco, mas visível) em vez de quebrar a montagem do palco.
        Material mat = MakeMat(color);
        if (r != null && mat != null) r.material = mat;
        var col = g.GetComponent<Collider>();
        if (col) Destroy(col);
        return g;
    }

    /// <summary>Monta o palco 3D com proteção: se qualquer parte falhar,
    /// registra a falha e o lobby usa o fundo 2D — nunca fica só no escuro.</summary>
    private void Build3DLobby()
    {
        try
        {
            backdropInScene = false;
            stageBuildFailed = false;
            Build3DLobbyImpl();
        }
        catch (System.Exception e)
        {
            Debug.LogError("[BRMainLobby] Falha ao montar o palco 3D: " + e);
            stageBuildFailed = true;
            backdropInScene = false;
        }
    }

    private void Build3DLobbyImpl()
    {
        stageRoot = new GameObject("BR_3D_LOBBY_STAGE");
        var cam = Camera.main;
        if (cam == null)
        {
            var cg = new GameObject("Main Camera");
            cg.tag = "MainCamera";
            cam = cg.AddComponent<Camera>();
            cg.AddComponent<AudioListener>();
        }
        lobbyCamera = cam;
        oldCamPos = cam.transform.position;
        oldCamRot = cam.transform.rotation;
        oldClearFlags = cam.clearFlags;
        oldBgColor = cam.backgroundColor;
        oldFov = cam.fieldOfView;
        oldCameraSaved = true;
        cam.transform.position = new Vector3(0, 3.4f, -10.5f);
        cam.transform.rotation = Quaternion.Euler(9, 0, 0);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.035f, 0.075f, 0.12f);
        cam.fieldOfView = 52;

        // A câmera de terceira pessoa não pode seguir o jogador no lobby.
        if (cameraController == null) cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null) cameraController.enabled = false;

        // A imagem da ilha vira o fundo DENTRO da cena 3D, atrás do palco:
        // antes ela era desenhada por cima de tudo na tela e escondia o
        // palco, o avatar e os objetos — por isso o lobby parecia vazio.
        // CUIDADO: Unlit/Texture é cortado do build quando nada o usa;
        // Shader.Find sem checar devolve nulo e o `new Material(null)`
        // derruba a montagem do palco inteiro (foi o que aconteceu no #11).
        if (backgroundTexture != null)
        {
            Shader bgShader = FindShader("Unlit/Texture", "Standard", "Diffuse");
            if (bgShader != null)
            {
                var backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
                backdrop.name = "Lobby_Backdrop";
                backdrop.transform.SetParent(stageRoot.transform, false);
                backdrop.transform.localPosition = new Vector3(0, 4.5f, 7.5f);
                backdrop.transform.localRotation = Quaternion.Euler(0, 180, 0);
                backdrop.transform.localScale = new Vector3(38, 21, 1);
                var backdropMat = new Material(bgShader);
                backdropMat.mainTexture = backgroundTexture;
                backdrop.GetComponent<Renderer>().material = backdropMat;
                Destroy(backdrop.GetComponent<Collider>());
                backdropInScene = true;
            }
        }

        // Chão do palco.
        Shape(PrimitiveType.Cube, "Lobby_Floor", stageRoot.transform, new Vector3(0, -0.5f, 0), new Vector3(34, 0.3f, 18), new Color(0.03f, 0.07f, 0.1f));
        Shape(PrimitiveType.Cylinder, "Lobby_Podium", stageRoot.transform, new Vector3(0, -0.18f, 0), new Vector3(4.8f, 0.35f, 4.8f), new Color(0.055f, 0.12f, 0.17f));
        Shape(PrimitiveType.Cylinder, "Podium_Ring", stageRoot.transform, new Vector3(0, -0.02f, 0), new Vector3(4.2f, 0.08f, 4.2f), new Color(0.95f, 0.75f, 0.25f));
        // Pódios laterais com os companheiros de esquadrão.
        Shape(PrimitiveType.Cylinder, "Podium_Left", stageRoot.transform, new Vector3(-4.2f, -0.24f, 0.6f), new Vector3(2.4f, 0.24f, 2.4f), new Color(0.05f, 0.1f, 0.15f));
        Shape(PrimitiveType.Cylinder, "Podium_Right", stageRoot.transform, new Vector3(4.2f, -0.24f, 0.6f), new Vector3(2.4f, 0.24f, 2.4f), new Color(0.05f, 0.1f, 0.15f));
        // Caixas de loot e barris espalhados pelo palco.
        Shape(PrimitiveType.Cube, "Crate_Left", stageRoot.transform, new Vector3(-6.2f, 0.15f, 2.6f), new Vector3(1.2f, 1.2f, 1.2f), new Color(0.45f, 0.32f, 0.12f));
        Shape(PrimitiveType.Cube, "Crate_LeftTop", stageRoot.transform, new Vector3(-6.2f, 0.95f, 2.6f), new Vector3(0.8f, 0.5f, 0.8f), new Color(0.55f, 0.4f, 0.16f));
        Shape(PrimitiveType.Cube, "Crate_Right", stageRoot.transform, new Vector3(6.4f, 0.15f, 2.2f), new Vector3(1.2f, 1.2f, 1.2f), new Color(0.45f, 0.32f, 0.12f));
        Shape(PrimitiveType.Cylinder, "Barrel_Left", stageRoot.transform, new Vector3(-7.2f, 0.1f, -0.8f), new Vector3(0.9f, 1.1f, 0.9f), new Color(0.16f, 0.28f, 0.2f));
        Shape(PrimitiveType.Cylinder, "Barrel_Right", stageRoot.transform, new Vector3(7.4f, 0.1f, -0.4f), new Vector3(0.9f, 1.1f, 0.9f), new Color(0.28f, 0.16f, 0.14f));
        // Suporte de armas: duas armas cruzadas encostadas num suporte.
        Shape(PrimitiveType.Cube, "Rack_Post", stageRoot.transform, new Vector3(5.6f, 0.7f, 3.6f), new Vector3(0.16f, 1.4f, 0.16f), new Color(0.1f, 0.1f, 0.12f));
        var rifle1 = Shape(PrimitiveType.Cube, "Rifle_1", stageRoot.transform, new Vector3(5.35f, 0.9f, 3.6f), new Vector3(0.12f, 1.7f, 0.12f), new Color(0.12f, 0.12f, 0.14f));
        rifle1.transform.localRotation = Quaternion.Euler(0, 0, 18);
        var rifle2 = Shape(PrimitiveType.Cube, "Rifle_2", stageRoot.transform, new Vector3(5.85f, 0.9f, 3.6f), new Vector3(0.12f, 1.7f, 0.12f), new Color(0.12f, 0.12f, 0.14f));
        rifle2.transform.localRotation = Quaternion.Euler(0, 0, -18);
        // Luzes verticais na frente do fundo.
        for (int i = 0; i < 7; i++)
        {
            float x = -6 + i * 2;
            Shape(PrimitiveType.Cube, "WallLight_" + i, stageRoot.transform, new Vector3(x, 5.4f, 5.2f), new Vector3(0.08f, 2.4f, 0.08f), new Color(0.05f, 0.65f, 0.9f));
        }
        avatarRoot = new GameObject("Lobby_Player_Character");
        avatarRoot.transform.SetParent(stageRoot.transform, false);
        avatarRoot.transform.localPosition = new Vector3(0, 0.15f, 0);
        BuildAvatar(avatarRoot.transform);
        // Companheiros de esquadrão nos pódios laterais.
        var mateLeft = new GameObject("Lobby_Squadmate_Left");
        mateLeft.transform.SetParent(stageRoot.transform, false);
        mateLeft.transform.localPosition = new Vector3(-4.2f, -0.1f, 0.6f);
        mateLeft.transform.localScale = new Vector3(0.85f, 0.85f, 0.85f);
        BuildAvatar(mateLeft.transform, new Color(0.75f, 0.25f, 0.2f));
        var mateRight = new GameObject("Lobby_Squadmate_Right");
        mateRight.transform.SetParent(stageRoot.transform, false);
        mateRight.transform.localPosition = new Vector3(4.2f, -0.1f, 0.6f);
        mateRight.transform.localScale = new Vector3(0.85f, 0.85f, 0.85f);
        BuildAvatar(mateRight.transform, new Color(0.2f, 0.6f, 0.25f));

        var light = FindObjectOfType<Light>();
        if (light == null)
        {
            var l = new GameObject("Lobby_KeyLight").AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.35f;
            l.transform.rotation = Quaternion.Euler(42, -28, 0);
        }
        RenderSettings.ambientLight = new Color(0.48f, 0.54f, 0.62f);
    }

    private void BuildAvatar(Transform root)
    {
        Color suit = BRProfile.Instance != null ? BRProfile.Instance.CurrentSkinColor : new Color(0.12f, 0.42f, 0.72f);
        BuildAvatar(root, suit);
    }

    private void BuildAvatar(Transform root, Color suit)
    {
        Shape(PrimitiveType.Capsule, "Body", root, new Vector3(0, 1.35f, 0), new Vector3(0.72f, 0.95f, 0.42f), suit);
        Shape(PrimitiveType.Sphere, "Head", root, new Vector3(0, 2.55f, 0), new Vector3(0.43f, 0.48f, 0.4f), new Color(0.72f, 0.55f, 0.42f));
        Shape(PrimitiveType.Cube, "ChestRig", root, new Vector3(0, 1.48f, -0.22f), new Vector3(0.58f, 0.55f, 0.12f), new Color(0.08f, 0.12f, 0.16f));
        Shape(PrimitiveType.Cube, "LeftArm", root, new Vector3(-0.53f, 1.48f, 0), new Vector3(0.22f, 0.78f, 0.25f), suit);
        Shape(PrimitiveType.Cube, "RightArm", root, new Vector3(0.53f, 1.48f, 0), new Vector3(0.22f, 0.78f, 0.25f), suit);
        Shape(PrimitiveType.Cube, "LeftLeg", root, new Vector3(-0.2f, 0.48f, 0), new Vector3(0.27f, 0.85f, 0.32f), new Color(0.12f, 0.15f, 0.19f));
        Shape(PrimitiveType.Cube, "RightLeg", root, new Vector3(0.2f, 0.48f, 0), new Vector3(0.27f, 0.85f, 0.32f), new Color(0.12f, 0.15f, 0.19f));
        Shape(PrimitiveType.Cube, "Belt", root, new Vector3(0, 0.92f, 0), new Vector3(0.72f, 0.16f, 0.42f), new Color(0.07f, 0.08f, 0.1f));
    }

    private void RefreshAvatar()
    {
        if (avatarRoot == null) return;
        foreach (Transform c in avatarRoot.transform) Destroy(c.gameObject);
        BuildAvatar(avatarRoot.transform);
    }

    /// <summary>O avatar gira devagar no pódio, como vitrine de personagem.</summary>
    private void Update()
    {
        if (avatarRoot != null)
        {
            avatarRoot.transform.Rotate(0, 18f * Time.deltaTime, 0);
        }
    }

    private void RestoreCamera()
    {
        if (lobbyCamera != null && oldCameraSaved)
        {
            lobbyCamera.transform.position = oldCamPos;
            lobbyCamera.transform.rotation = oldCamRot;
            lobbyCamera.clearFlags = oldClearFlags;
            lobbyCamera.backgroundColor = oldBgColor;
            lobbyCamera.fieldOfView = oldFov;
        }
        if (cameraController == null) cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null) cameraController.enabled = true;
    }

    private void InitStyles()
    {
        uiScale = Mathf.Clamp(Screen.width / 1000f, 0.72f, 1.45f);
        title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * uiScale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        title.normal.textColor = Color.white;
        subtitle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13 * uiScale), alignment = TextAnchor.MiddleLeft };
        subtitle.normal.textColor = new Color(0.72f, 0.85f, 0.91f);
        wrap = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13 * uiScale), wordWrap = true };
        wrap.normal.textColor = new Color(0.72f, 0.85f, 0.91f);
        button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(15 * uiScale), fontStyle = FontStyle.Bold };
        tiny = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(11 * uiScale), alignment = TextAnchor.MiddleCenter };
        tiny.normal.textColor = Color.white;
        header = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * uiScale), fontStyle = FontStyle.Bold };
        header.normal.textColor = Color.white;
        card = new GUIStyle(GUI.skin.box);
        // Botões das abas: fonte menor para caberem 7 abas sem cortar o texto.
        navButton = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(12 * uiScale), fontStyle = FontStyle.Bold };
    }

    private void OnGUI()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (title == null) InitStyles();

        float w = Screen.width, h = Screen.height;
        // Se o painel 3D não foi criado (ou falhou), a imagem volta a ser
        // desenhada na tela: o lobby nunca fica só no fundo escuro.
        if ((!backdropInScene || stageBuildFailed) && backgroundTexture != null)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, w, h), backgroundTexture, ScaleMode.ScaleAndCrop, false);
            GUI.color = new Color(0.008f, 0.025f, 0.045f, 0.34f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        }
        GUI.color = new Color(0.015f, 0.035f, 0.06f, 0.92f);
        GUI.DrawTexture(new Rect(0, 0, w, h * 0.16f), Texture2D.whiteTexture);
        GUI.color = new Color(0.015f, 0.035f, 0.06f, 0.86f);
        GUI.DrawTexture(new Rect(0, h * 0.84f, w, h * 0.16f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        BRProfile p = BRProfile.Instance;
        GUI.Label(new Rect(22, 10, w * 0.4f, 42), "FF 25", title);
        GUI.Label(new Rect(25, 49, w * 0.4f, 22), "BATTLE ROYALE ONLINE  •  SOBREVIVA. VENÇA.", subtitle);

        string rightHeader = "◆ " + (p != null ? p.Diamonds : 0) + " DIAMANTES";
        if (p != null && p.Verified) rightHeader += "   ✔ VERIFICADO";
        GUI.Label(new Rect(w - 340, 18, 320, 30), rightHeader, header);
        GUI.Label(new Rect(w - 340, 48, 320, 22),
            p != null ? p.DisplayName + "  •  Nv. " + p.Level : "Carregando perfil...", subtitle);

        float navY = h * 0.16f;
        string[] nav = { "INÍCIO", "PERSONAGEM", "COFRE", "LOJA", "PASSES", "EVENTOS", "AJUSTES" };
        for (int i = 0; i < nav.Length; i++)
        {
            float bw = Mathf.Min(150, (w - 28 - (nav.Length - 1) * 5) / nav.Length);
            if (GUI.Button(new Rect(14 + i * (bw + 5), navY, bw, 34), nav[i], navButton))
            {
                page = (Page)i;
                itemScroll = Vector2.zero;
                selectedSeason = -1;
                passScroll = Vector2.zero;
            }
        }

        Rect panel = new Rect(18, h * 0.27f, Mathf.Min(340, w * 0.37f), h * 0.49f);
        GUI.color = new Color(0.015f, 0.045f, 0.07f, 0.84f);
        GUI.Box(panel, GUIContent.none, card);
        GUI.color = Color.white;

        switch (page)
        {
            case Page.Home:
                DrawHome(panel, p);
                break;
            case Page.Character:
                GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "PERSONAGEM", header);
                DrawItemList(panel, ItemFilter.SkinsAndCharacters);
                break;
            case Page.Vault:
                GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "COFRE / COLEÇÃO", header);
                DrawItemList(panel, ItemFilter.OwnedOnly);
                break;
            case Page.Store:
                GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "LOJA", header);
                DrawItemList(panel, ItemFilter.All);
                break;
            case Page.Passes:
                DrawPasses(panel);
                break;
            case Page.Events:
                DrawEvents(panel);
                break;
            case Page.Settings:
                DrawSettings(panel, p);
                break;
        }
        if (!string.IsNullOrEmpty(shopStatus))
        {
            GUI.Label(new Rect(panel.x + 14, panel.y + panel.height - 26, panel.width - 28, 22), shopStatus, subtitle);
        }
        GUI.Label(new Rect(w * 0.42f, h * 0.79f, w * 0.55f, 24), "PERSONAGEM EM DESTAQUE", tiny);
        GUI.Label(new Rect(15, h - 31, w - 30, 24), "FF 25  •  LOBBY ONLINE", tiny);
    }

    private void DrawHome(Rect panel, BRProfile p)
    {
        GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "BATALHA ROYALE", header);
        GUI.Label(new Rect(panel.x + 16, panel.y + 49, panel.width - 30, 24), "Modo de jogo", subtitle);
        string[] modes = { "CLÁSSICO  •  SOLO", "CLÁSSICO  •  DUO", "CLÁSSICO  •  SQUAD" };
        for (int i = 0; i < modes.Length; i++)
        {
            int m = i;
            if (GUI.Button(new Rect(panel.x + 16, panel.y + 80 + i * 46, panel.width - 32, 40),
                selectedMode == m ? "▶  " + modes[m] : modes[m], button))
            {
                selectedMode = m;
            }
        }
        string info = p != null
            ? "Nível " + p.Level + "   •   Patente: " + p.RankTier + " (" + p.RankPoints + " pts)"
            : "Carregando perfil...";
        GUI.Label(new Rect(panel.x + 16, panel.y + 222, panel.width - 32, 22), info, subtitle);
        if (p != null)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 246, panel.width - 32, 22),
                "⚔ " + p.Kills + " abates   •   🏆 " + p.Wins + " vitórias   •   🎮 " + p.Matches + " partidas", subtitle);
        }
        if (!string.IsNullOrEmpty(seasonName))
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 270, panel.width - 32, 22), "Temporada: " + seasonName, subtitle);
        }
        if (GUI.Button(new Rect(panel.x + 16, panel.y + panel.height - 62, panel.width - 32, 48), "COMEÇAR", button))
        {
            StartBattle();
        }
    }

    private enum ItemFilter { All, SkinsAndCharacters, OwnedOnly }

    /// <summary>Lista de itens do servidor com comprar/equipar (com rolagem).</summary>
    private void DrawItemList(Rect panel, ItemFilter filter)
    {
        BRProfile p = BRProfile.Instance;
        if (!shopLoaded || !inventoryLoaded)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 32, 60), "Carregando itens do servidor...", subtitle);
            return;
        }

        // Fonte da verdade: a loja do servidor; sem ela, o catálogo local (mesmos 12 itens).
        SkinDef[] defs = SkinCatalog.All;
        if (shopItems != null && shopItems.Length > 0)
        {
            defs = new SkinDef[shopItems.Length];
            for (int i = 0; i < shopItems.Length; i++)
            {
                ShopItem s = shopItems[i];
                SkinDef local = SkinCatalog.Find(s.id);
                defs[i] = new SkinDef(s.id, s.name, s.type, s.price,
                    local != null ? local.rarity : string.Empty,
                    local != null ? local.color : Color.white);
            }
        }

        // Aplica o filtro.
        int count = 0;
        for (int i = 0; i < defs.Length; i++) if (PassesFilter(defs[i], filter, p)) count++;

        if (count == 0)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 32, 60),
                filter == ItemFilter.OwnedOnly
                    ? "Você ainda não possui itens. Compre na LOJA!"
                    : "Nenhum item nesta categoria.", subtitle);
            return;
        }

        Rect viewRect = new Rect(panel.x + 14, panel.y + 55, panel.width - 28, panel.height - 95);
        Rect contentRect = new Rect(0, 0, viewRect.width - 8, count * 43);
        itemScroll = GUI.BeginScrollView(viewRect, itemScroll, contentRect);
        int row = 0;
        for (int i = 0; i < defs.Length; i++)
        {
            SkinDef def = defs[i];
            if (!PassesFilter(def, filter, p)) continue;
            float yy = row * 43;
            bool owned = p != null && p.OwnsItem(def.id);
            bool equipped = p != null && p.IsEquipped(def.id);
            string label = def.name + "  •  💎 " + def.price;
            if (!string.IsNullOrEmpty(def.rarity)) label += "  •  " + def.rarity;
            GUI.Label(new Rect(2, yy + 6, viewRect.width - 118, 30), label, subtitle);
            string action = equipped ? "EQUIPADO ✔" : owned ? "USAR" : "COMPRAR";
            GUI.enabled = !equipped;
            if (GUI.Button(new Rect(viewRect.width - 112, yy, 104, 36), action, button))
            {
                if (owned) EquipItem(def);
                else BuyItem(def);
            }
            GUI.enabled = true;
            row++;
        }
        GUI.EndScrollView();

        if (!string.IsNullOrEmpty(shopError))
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + panel.height - 52, panel.width - 32, 22),
                "⚠️ Sem conexão: " + shopError, subtitle);
        }
    }

    private bool PassesFilter(SkinDef def, ItemFilter filter, BRProfile p)
    {
        switch (filter)
        {
            case ItemFilter.SkinsAndCharacters:
                return def.type == "skin" || def.type == "personagem";
            case ItemFilter.OwnedOnly:
                return p != null && p.OwnsItem(def.id);
            default:
                return true;
        }
    }

    private void BuyItem(SkinDef def)
    {
        if (api == null)
        {
            shopStatus = "Sem conexão com o servidor.";
            return;
        }
        shopStatus = "Comprando " + def.name + "...";
        api.BuyItem(def.id, (profile, error) =>
        {
            if (error != null)
            {
                shopStatus = "Falha na compra: " + error;
                return;
            }
            shopStatus = "Compra concluída! ✅ " + def.name;
            if (profile != null && BRProfile.Instance != null) BRProfile.Instance.ApplyProfile(profile);
            if (BRProfile.Instance != null)
            {
                BRProfile.Instance.RefreshInventory(api, (invError) =>
                {
                    if (invError != null) shopStatus = "Comprado, mas não deu para atualizar o cofre: " + invError;
                });
            }
        });
    }

    private void EquipItem(SkinDef def)
    {
        if (api == null)
        {
            shopStatus = "Sem conexão com o servidor.";
            return;
        }
        shopStatus = "Equipando " + def.name + "...";
        api.EquipItem(def.id, def.type, (equipped, error) =>
        {
            if (error != null)
            {
                shopStatus = "Falha ao equipar: " + error;
                return;
            }
            shopStatus = "Equipado: " + def.name + " ✅";
            RefreshAvatar();
            // Aplica a aparência no jogador real da partida.
            MatchManager match = FindObjectOfType<MatchManager>();
            if (match != null && match.localPlayer != null)
            {
                SkinCatalog.ApplyToPlayer(match.localPlayer, equipped);
            }
            if (BRProfile.Instance != null)
            {
                api.GetProfile((profile, profileError) =>
                {
                    if (profileError == null && profile != null) BRProfile.Instance.ApplyProfile(profile);
                });
                BRProfile.Instance.RefreshInventory(api, null);
            }
        });
    }

    /// <summary>Hall das Temporadas: lista as 9 temporadas (2017–2025) ou,
    /// com uma selecionada, os 10 níveis dela com o botão de resgate.
    /// Tudo vem do servidor (GET /api/pass); o resgate valida no servidor
    /// (POST /api/pass/claim). Temas e nomes das temporadas são originais
    /// do FF 25 — nada aqui copia passes do Free Fire.</summary>
    private void DrawPasses(Rect panel)
    {
        if (!passLoaded)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "HALL DAS TEMPORADAS", header);
            GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 32, 60), "Carregando passes do servidor...", subtitle);
            return;
        }
        if (passInfo == null || passInfo.seasons == null || passInfo.seasons.Length == 0)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "HALL DAS TEMPORADAS", header);
            GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 32, 60),
                "Não foi possível carregar os passes." + (string.IsNullOrEmpty(passError) ? "" : "\n" + passError), subtitle);
            return;
        }
        if (selectedSeason < 0)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "HALL DAS TEMPORADAS", header);
            DrawSeasonList(panel);
        }
        else
        {
            DrawSeasonDetail(panel);
        }
    }

    private void DrawSeasonList(Rect panel)
    {
        SeasonPassDto[] seasons = passInfo.seasons;
        Rect viewRect = new Rect(panel.x + 14, panel.y + 55, panel.width - 28, panel.height - 95);
        Rect contentRect = new Rect(0, 0, viewRect.width - 8, seasons.Length * 86);
        passScroll = GUI.BeginScrollView(viewRect, passScroll, contentRect);
        for (int i = 0; i < seasons.Length; i++)
        {
            SeasonPassDto s = seasons[i];
            float yy = i * 86;
            GUI.Label(new Rect(2, yy, viewRect.width - 118, 24), s.year + " — " + s.name, header);
            GUI.Label(new Rect(2, yy + 24, viewRect.width - 118, 30), s.theme, wrap);
            // Barra de progresso da temporada (0..10).
            GUI.color = new Color(0.02f, 0.06f, 0.09f, 0.9f);
            GUI.DrawTexture(new Rect(2, yy + 58, viewRect.width - 118, 8), Texture2D.whiteTexture);
            GUI.color = new Color(0.05f, 0.72f, 0.88f);
            GUI.DrawTexture(new Rect(2, yy + 58, (viewRect.width - 118) * Mathf.Clamp01(s.level / 10f), 8), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(2, yy + 68, viewRect.width - 118, 18), "Nível " + s.level + "/10  •  " + s.ClaimedCount + " resgatados", subtitle);
            int index = i;
            if (GUI.Button(new Rect(viewRect.width - 112, yy + 22, 104, 36), "ABRIR", button))
            {
                selectedSeason = index;
                passScroll = Vector2.zero;
            }
        }
        GUI.EndScrollView();
    }

    private void DrawSeasonDetail(Rect panel)
    {
        SeasonPassDto s = passInfo.seasons[selectedSeason];
        BRProfile p = BRProfile.Instance;
        int playerLevel = p != null ? p.Level : 1;
        if (GUI.Button(new Rect(panel.x + 16, panel.y + 14, 92, 30), "◀ VOLTAR", button))
        {
            selectedSeason = -1;
            passScroll = Vector2.zero;
        }
        GUI.Label(new Rect(panel.x + 116, panel.y + 14, panel.width - 132, 30), s.year + " — " + s.name, header);
        GUI.Label(new Rect(panel.x + 16, panel.y + 48, panel.width - 32, 22),
            "Seu progresso: nível " + s.level + "/10  •  Nível global: " + playerLevel, subtitle);
        if (s.rewards == null || s.rewards.Length == 0)
        {
            GUI.Label(new Rect(panel.x + 16, panel.y + 78, panel.width - 32, 40), "Sem recompensas nesta temporada.", subtitle);
            return;
        }
        Rect viewRect = new Rect(panel.x + 14, panel.y + 76, panel.width - 28, panel.height - 116);
        Rect contentRect = new Rect(0, 0, viewRect.width - 8, s.rewards.Length * 43);
        passScroll = GUI.BeginScrollView(viewRect, passScroll, contentRect);
        for (int i = 0; i < s.rewards.Length; i++)
        {
            PassReward r = s.rewards[i];
            float yy = i * 43;
            bool claimed = s.IsClaimed(r.level);
            bool unlocked = playerLevel >= r.globalLevel;
            GUI.Label(new Rect(2, yy + 6, viewRect.width - 118, 30), "Nv. " + r.level + " — " + SeasonRewardLabel(r), subtitle);
            string action = claimed ? "RESGATADO ✔" : unlocked ? "RESGATAR" : "Nível " + r.globalLevel;
            GUI.enabled = !claimed && unlocked;
            if (GUI.Button(new Rect(viewRect.width - 112, yy, 104, 36), action, button))
            {
                ClaimSeasonReward(s, r);
            }
            GUI.enabled = true;
        }
        GUI.EndScrollView();
    }

    private string SeasonRewardLabel(PassReward r)
    {
        if (r == null) return "-";
        if (r.type == "diamonds") return "◆ " + r.amount + " diamantes";
        SkinDef def = SkinCatalog.Find(r.itemId);
        if (def != null) return def.name;
        return !string.IsNullOrEmpty(r.name) ? r.name : r.itemId;
    }

    private void ClaimSeasonReward(SeasonPassDto season, PassReward reward)
    {
        if (api == null)
        {
            shopStatus = "Sem conexão com o servidor.";
            return;
        }
        shopStatus = "Resgatando " + SeasonRewardLabel(reward) + "...";
        api.ClaimSeasonPassReward(season.id, reward.level, (profile, error) =>
        {
            if (error != null)
            {
                shopStatus = "Falha no resgate: " + error;
                return;
            }
            shopStatus = "Resgatado: " + SeasonRewardLabel(reward) + " ✅";
            if (profile != null && BRProfile.Instance != null) BRProfile.Instance.ApplyProfile(profile);
            if (BRProfile.Instance != null)
            {
                BRProfile.Instance.RefreshInventory(api, null);
            }
            // Atualiza a lista de resgatados sem sair da aba.
            api.GetPass((info, passError) =>
            {
                if (passError == null && info != null) passInfo = info;
            });
        });
    }

    private void DrawEvents(Rect panel)
    {
        GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "EVENTOS", header);
        string text = "";
        if (!string.IsNullOrEmpty(seasonName)) text += "Temporada: " + seasonName + "\n\n";
        if (!string.IsNullOrEmpty(announcements)) text += "📢 " + announcements + "\n\n";
        if (string.IsNullOrEmpty(text)) text = "Nenhum evento ativo no momento.\nVolte depois para novidades da temporada.";
        GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 30, panel.height - 70), text, subtitle);
    }

    private void DrawSettings(Rect panel, BRProfile p)
    {
        GUI.Label(new Rect(panel.x + 16, panel.y + 14, panel.width - 30, 30), "CONFIGURAÇÕES", header);
        string text = "";
        if (p != null && p.HasProfile)
        {
            text += "Conta: " + p.Username + " (" + p.DisplayName + ")\n";
            text += "Patente: " + p.RankTier + " • Nv. " + p.Level + "\n";
            text += "Diamantes: ◆ " + p.Diamonds + "\n";
            text += "Verificado: " + (p.Verified ? "Sim ✔" : "Não") + "\n\n";
        }
        if (api != null) text += "Servidor: onrender.com\n";
        text += "Idioma: Português";
        GUI.Label(new Rect(panel.x + 16, panel.y + 55, panel.width - 30, 140), text, wrap);
        if (GUI.Button(new Rect(panel.x + 16, panel.y + panel.height - 62, panel.width - 32, 48), "SAIR DA CONTA", button))
        {
            if (bootstrap == null) bootstrap = FindObjectOfType<BRGameBootstrap>();
            if (bootstrap != null) bootstrap.Logout();
        }
    }

    private void StartBattle()
    {
        string mode = selectedMode == 1 ? "duo" : selectedMode == 2 ? "squad" : "solo";
        if (stageRoot != null)
        {
            Destroy(stageRoot);
            stageRoot = null;
            avatarRoot = null;
        }
        RestoreCamera();
        enabled = false;
        if (bootstrap == null) bootstrap = FindObjectOfType<BRGameBootstrap>();
        if (bootstrap != null) bootstrap.StartMatch(mode);
    }
}
