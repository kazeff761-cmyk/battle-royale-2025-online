using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// ============================================================================
// FF 25 — RuntimeBootstrap
// A cena Main.unity veio do DevKit sem nenhum MonoBehaviour e sem UI: só
// câmera, luz, chão, caixas, ZoneCenter, PlayerSpawn e um GameManager vazio.
// Este script (anexado ao GameObject GameManager na cena) cria em Awake()
// TUDO o que falta em runtime, para não depender de montagem manual no
// Editor: orientação paisagem, mapa 800x800 com prédios, zona, avião,
// veículos, jogador local, rede (ApiClient/OnlineGameClient/MatchManager/
// LootManager) e TODA a UI em código (login, lobby, loja, passe, ranking,
// amigos, perfil, skins, HUD, controles de toque).
// Nada aqui usa DontDestroyOnLoad: tudo são objetos da cena e some junto
// com ela se a cena for recarregada (HUDController.RestartMatch).
// ============================================================================
public class RuntimeBootstrap : MonoBehaviour
{
    public const string ServerUrl = "https://battle-royale-2025-online.onrender.com";

    // --- Cores (fundo escuro + dourado, estilo do painel FF 25) ---
    private static readonly Color BgDark = new Color(0.05f, 0.05f, 0.07f, 1f);
    private static readonly Color PanelDark = new Color(0.10f, 0.10f, 0.13f, 1f);
    private static readonly Color PanelDim = new Color(0.03f, 0.03f, 0.05f, 0.92f);
    private static readonly Color Gold = new Color(1f, 0.8f, 0.2f);
    private static readonly Color DarkText = new Color(0.08f, 0.08f, 0.10f, 1f);
    private static readonly Color ButtonBg = new Color(0.16f, 0.16f, 0.20f, 1f);
    private static readonly Color InputBg = new Color(0.12f, 0.12f, 0.16f, 1f);
    private static readonly Color Muted = new Color(0.75f, 0.75f, 0.80f, 1f);
    private static readonly Color Danger = new Color(0.45f, 0.15f, 0.15f, 1f);
    private static readonly Color FireRed = new Color(0.85f, 0.25f, 0.15f, 1f);
    private static readonly Color HealthGreen = new Color(0.2f, 0.9f, 0.3f, 1f);
    private static readonly Color StatusRed = new Color(1f, 0.5f, 0.45f, 1f);

    private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    private static readonly Vector2 TopRight = new Vector2(1f, 1f);
    private static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
    private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
    private static readonly Vector2 BottomRight = new Vector2(1f, 0f);
    private static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
    private static readonly Vector2 FullMin = new Vector2(0f, 0f);
    private static readonly Vector2 FullMax = new Vector2(1f, 1f);

    // --- Referências criadas em runtime ---
    private GameObject playerGO;
    private ThirdPersonController playerController;
    private PlayerHealth playerHealth;
    private WeaponController playerWeapon;
    private ParachuteController parachuteController;
    private CameraController cameraController;
    private ApiClient apiClient;
    private OnlineGameClient onlineClient;
    private MatchManager matchManager;
    private ZoneController zoneController;
    private LootManager lootManager;
    private GameManager gameManager;
    private UIManager uiManager;
    private HUDController hud;
    private MobileControls mobileControls;

    // --- UI (painéis e campos) ---
    private GameObject loginPanel, lobbyPanel, shopPanel, passPanel, rankingPanel,
        friendsPanel, profilePanel, skinsPanel, hudPanel, endPanel, planePromptPanel;
    private TMP_InputField usernameInput, passwordInput;
    private Button loginButton, registerButton;
    private TextMeshProUGUI loginStatusText;
    private TextMeshProUGUI profileNameText, diamondsText, rankText, levelText,
        seasonText, announcementsText, lobbyStatusText;
    private GameObject lobbyVerifiedBadge;
    private Button playSoloButton, playDuoButton, playSquadButton, shopButton,
        passButton, rankingButton, friendsButton, profileButton, skinsButton, logoutButton;
    private TextMeshProUGUI shopListText, shopStatusText;
    private TMP_InputField shopItemIdInput, equipItemIdInput;
    private Button buyButton, equipButton, shopCloseButton;
    private TextMeshProUGUI passInfoText, passStatusText;
    private TMP_InputField passLevelInput;
    private Button claimPassButton, passCloseButton;
    private TextMeshProUGUI rankingListText;
    private Button rankingCloseButton;
    private TextMeshProUGUI friendsListText, friendsStatusText;
    private TMP_InputField friendUsernameInput, friendAcceptIdInput;
    private Button friendRequestButton, friendAcceptButton, friendsCloseButton;
    private TextMeshProUGUI profileInfoText;
    private Button profileCloseButton;
    private TextMeshProUGUI skinsListText, skinsStatusText;
    private TMP_InputField skinsItemIdInput;
    private Button skinsEquipButton, skinsCloseButton;
    private Slider healthBar;
    private TextMeshProUGUI healthText, ammoText, aliveText, killsText,
        zoneTimerText, lootPromptText, vehiclePromptText, killFeedText;
    private GameObject hudVerifiedBadge;
    private TextMeshProUGUI planePromptText;
    private Button dropButton;
    private TextMeshProUGUI endStatsText;
    private Button backToLobbyButton;
    private GameObject mobileUIRoot;
    private TouchJoystick joystick;

    private static Sprite circleSprite;

    private void Awake()
    {
        ForceLandscape();

        // --- Objetos que já existem na cena ---
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            Debug.LogError("[RuntimeBootstrap] Main Camera não encontrada na cena.");
            return;
        }
        Transform groundT = FindOrWarn("Ground");
        if (groundT != null)
        {
            groundT.localScale = new Vector3(800f, 1f, 800f);
        }
        Transform zoneCenterT = FindOrWarn("ZoneCenter");
        Transform spawnT = FindOrWarn("PlayerSpawn");

        // A cena não tem AudioListener: sem ele não há som nenhum.
        if (mainCamera.GetComponent<AudioListener>() == null)
        {
            mainCamera.gameObject.AddComponent<AudioListener>();
        }
        cameraController = mainCamera.GetComponent<CameraController>();
        if (cameraController == null)
        {
            cameraController = mainCamera.gameObject.AddComponent<CameraController>();
        }
        cameraController.distance = 5f;
        cameraController.height = 2f;

        // Prédios e coberturas (SETUP.md §2) para o mapa não ficar vazio.
        BuildMapProps();

        // --- Zona segura ---
        if (zoneCenterT != null)
        {
            zoneController = zoneCenterT.GetComponent<ZoneController>();
            if (zoneController == null)
            {
                zoneController = zoneCenterT.gameObject.AddComponent<ZoneController>();
            }
            zoneController.startRadius = 380f;
            zoneController.minRadius = 8f;
            zoneController.shrinkAmount = 60f;
            zoneController.timeBetweenShrinks = 45f;
            GameObject ring = AddMeshPart(zoneCenterT.gameObject, "ZoneRing", "Cylinder.fbx",
                new Vector3(0f, 1f, 0f), Vector3.one,
                TransparentMaterial(new Color(0.2f, 0.8f, 1f, 0.22f)));
            zoneController.zoneRing = ring;
        }

        // --- Avião (inativo até a partida começar) ---
        GameObject plane = BuildPlane();

        // --- Veículos (SETUP.md §6) ---
        BuildVehicle("Vehicle_01", new Vector3(40f, 0f, -20f), "vehicle_01");
        BuildVehicle("Vehicle_02", new Vector3(-120f, 0f, 80f), "vehicle_02");
        BuildVehicle("Vehicle_03", new Vector3(180f, 0f, 120f), "vehicle_03");

        // --- Rede (antes do jogador: WeaponController procura o
        // OnlineGameClient no Awake, e o MatchManager procura o jogador) ---
        GameObject network = new GameObject("Network");
        apiClient = network.AddComponent<ApiClient>();
        apiClient.serverUrl = ServerUrl;
        onlineClient = network.AddComponent<OnlineGameClient>();
        onlineClient.serverUrl = ServerUrl;

        // --- Jogador local ---
        BuildPlayer(spawnT != null ? spawnT.position : new Vector3(0f, 1f, 0f), mainCamera.transform);

        // --- MatchManager / LootManager ---
        matchManager = network.AddComponent<MatchManager>();
        GameObject lootGO = new GameObject("LootManager");
        lootManager = lootGO.AddComponent<LootManager>();

        // --- GameManager (o objeto existe na cena, sem o script) ---
        gameManager = GetComponent<GameManager>();
        if (gameManager == null)
        {
            gameManager = gameObject.AddComponent<GameManager>();
        }
        gameManager.playerSpawnPoint = spawnT;

        // --- Liga as referências entre os sistemas ---
        WireManagers(plane);

        // --- UI completa em código ---
        BuildUI();
        WireUI();

        // Skin padrão até o login carregar a equipada do servidor.
        SkinCatalog.ApplyToPlayer(playerGO, null);
    }

    private static void ForceLandscape()
    {
        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Application.targetFrameRate = 60;
    }

    private static Transform FindOrWarn(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go == null)
        {
            Debug.LogWarning("[RuntimeBootstrap] Objeto da cena não encontrado: " + name);
            return null;
        }
        return go.transform;
    }

    // --- Mundo ------------------------------------------------------------------

    private void BuildMapProps()
    {
        Color buildingColor = new Color(0.55f, 0.55f, 0.60f, 1f);
        Color coverColor = new Color(0.40f, 0.40f, 0.45f, 1f);
        AddBox("Building_A", new Vector3(-120f, 4f, -80f), new Vector3(24f, 8f, 18f), buildingColor);
        AddBox("Building_B", new Vector3(60f, 4f, -140f), new Vector3(20f, 8f, 20f), buildingColor);
        AddBox("Building_C", new Vector3(150f, 3f, 40f), new Vector3(18f, 6f, 24f), buildingColor);
        AddBox("Building_D", new Vector3(-40f, 3f, 120f), new Vector3(22f, 6f, 16f), buildingColor);
        AddBox("Building_E", new Vector3(220f, 5f, -60f), new Vector3(16f, 10f, 16f), buildingColor);
        AddBox("Building_F", new Vector3(-220f, 4f, 90f), new Vector3(20f, 8f, 20f), buildingColor);
        AddBox("Building_G", new Vector3(20f, 3f, 220f), new Vector3(24f, 6f, 14f), buildingColor);
        AddBox("Building_H", new Vector3(-160f, 5f, 200f), new Vector3(16f, 10f, 16f), buildingColor);
        AddBox("Cover_01", new Vector3(100f, 1f, 100f), new Vector3(6f, 2f, 4f), coverColor);
        AddBox("Cover_02", new Vector3(-90f, 1f, 30f), new Vector3(4f, 2f, 6f), coverColor);
        AddBox("Cover_03", new Vector3(0f, 1f, -220f), new Vector3(8f, 2f, 4f), coverColor);
        AddBox("Cover_04", new Vector3(260f, 1f, 160f), new Vector3(4f, 2f, 6f), coverColor);
        AddBox("Cover_05", new Vector3(-280f, 1f, -160f), new Vector3(6f, 2f, 4f), coverColor);
    }

    private void AddBox(string name, Vector3 position, Vector3 scale, Color color)
    {
        GameObject box = AddMeshPart(null, name, "Cube.fbx", position, scale, SolidMaterial(color));
        box.AddComponent<BoxCollider>();
    }

    private GameObject BuildPlane()
    {
        GameObject plane = new GameObject("Plane");
        plane.transform.position = new Vector3(-350f, 120f, -350f);
        AddMeshPart(plane, "Fuselage", "Cube.fbx", Vector3.zero,
            new Vector3(18f, 2f, 5f), SolidMaterial(new Color(0.7f, 0.7f, 0.75f)));
        AddMeshPart(plane, "Wings", "Cube.fbx", Vector3.zero,
            new Vector3(5f, 0.6f, 16f), SolidMaterial(new Color(0.85f, 0.65f, 0.1f)));
        plane.SetActive(false);
        return plane;
    }

    private void BuildVehicle(string name, Vector3 position, string vehicleId)
    {
        GameObject v = new GameObject(name);
        v.transform.position = position;
        VehicleController vc = v.AddComponent<VehicleController>();
        vc.VehicleId = vehicleId;
        AddMeshPart(v, "Body", "Cube.fbx", new Vector3(0f, 0.7f, 0f),
            new Vector3(2f, 1f, 4f), SolidMaterial(new Color(0.2f, 0.5f, 0.9f)));
        AddMeshPart(v, "Cabin", "Cube.fbx", new Vector3(0f, 1.5f, 0f),
            new Vector3(1.6f, 0.8f, 2f), SolidMaterial(new Color(0.15f, 0.35f, 0.7f)));
    }

    // --- Jogador local -----------------------------------------------------------

    private void BuildPlayer(Vector3 spawnPosition, Transform cameraTransform)
    {
        playerGO = new GameObject("Player");
        playerGO.tag = "Player";
        playerGO.transform.position = spawnPosition;

        CharacterController cc = playerGO.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.4f;
        cc.center = new Vector3(0f, 0.9f, 0f);

        // Corpo visível: cápsula (a cor muda com a skin equipada).
        AddMeshPart(playerGO, "Body", "Capsule.fbx", new Vector3(0f, 0.9f, 0f),
            new Vector3(0.9f, 0.9f, 0.9f), SolidMaterial(SkinCatalog.DefaultColor));

        playerController = playerGO.AddComponent<ThirdPersonController>();
        playerController.cameraTransform = cameraTransform;

        playerHealth = playerGO.AddComponent<PlayerHealth>();

        playerWeapon = playerGO.AddComponent<WeaponController>();
        playerWeapon.playerCamera = Camera.main;
        playerWeapon.serverAuthoritative = true;
        playerWeapon.onlineClient = onlineClient;

        parachuteController = playerGO.AddComponent<ParachuteController>();
        GameObject chute = AddMeshPart(playerGO, "Parachute", "Sphere.fbx",
            new Vector3(0f, 2.6f, 0f), new Vector3(3f, 0.4f, 3f),
            SolidMaterial(new Color(0.9f, 0.15f, 0.15f)));
        chute.SetActive(false);
        parachuteController.parachuteObject = chute;
    }

    // --- Ligações entre sistemas --------------------------------------------------

    private void WireManagers(GameObject plane)
    {
        matchManager.apiClient = apiClient;
        matchManager.onlineClient = onlineClient;
        matchManager.zoneController = zoneController;
        matchManager.lootManager = lootManager;
        matchManager.remotePlayerPrefab = null; // MatchManager cria cápsulas
        matchManager.planeObject = plane;
        matchManager.localPlayer = playerGO;
        matchManager.localController = playerController;
        matchManager.localHealth = playerHealth;
        matchManager.localWeapon = playerWeapon;
        matchManager.parachuteController = parachuteController;
        matchManager.cameraController = cameraController;

        lootManager.onlineClient = onlineClient;
        lootManager.playerWeapon = playerWeapon;
        lootManager.playerHealth = playerHealth;
        lootManager.localPlayer = playerGO;

        cameraController.target = playerGO.transform;

        gameManager.matchManager = matchManager;
    }

    // --- Helpers de malha/material -------------------------------------------------

    /// <summary>Cria uma parte visual com uma malha built-in (sem Collider).
    /// Malhas built-in: "Cube.fbx", "Sphere.fbx", "Capsule.fbx", "Cylinder.fbx".</summary>
    private static GameObject AddMeshPart(GameObject parent, string name, string meshName,
        Vector3 localPosition, Vector3 localScale, Material material)
    {
        GameObject part = new GameObject(name);
        if (parent != null)
        {
            part.transform.SetParent(parent.transform, false);
        }
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        Mesh mesh = Resources.GetBuiltinResource<Mesh>(meshName);
        if (mesh == null)
        {
            Debug.LogWarning("[RuntimeBootstrap] Malha built-in não encontrada: " + meshName);
            return part;
        }
        MeshFilter filter = part.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        renderer.material = material;
        return part;
    }

    private static Material SolidMaterial(Color color)
    {
        Material mat = new Material(Shader.Find("Standard"));
        mat.color = color;
        return mat;
    }

    private static Material TransparentMaterial(Color color)
    {
        Material mat = new Material(Shader.Find("Standard"));
        mat.color = color;
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
        return mat;
    }

    // --- UI: construção ------------------------------------------------------------

    private void BuildUI()
    {
        GameObject uiRoot = new GameObject("UI");

        GameObject canvasGO = NewUI("Canvas", uiRoot.transform);
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<GraphicRaycaster>();
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject eventSystem = new GameObject("EventSystem");
        eventSystem.transform.SetParent(uiRoot.transform, false);
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<StandaloneInputModule>();

        uiManager = uiRoot.AddComponent<UIManager>();
        hud = uiRoot.AddComponent<HUDController>();
        mobileControls = uiRoot.AddComponent<MobileControls>();

        BuildLoginPanel(canvasGO.transform);
        BuildLobbyPanel(canvasGO.transform);
        BuildShopPanel(canvasGO.transform);
        BuildPassPanel(canvasGO.transform);
        BuildRankingPanel(canvasGO.transform);
        BuildFriendsPanel(canvasGO.transform);
        BuildProfilePanel(canvasGO.transform);
        BuildSkinsPanel(canvasGO.transform);
        BuildHudPanel(canvasGO.transform);
        BuildPlanePromptPanel(canvasGO.transform);
        BuildEndPanel(canvasGO.transform);

        // Estado inicial: só o login visível
        // (UIManager.Start também chama ShowLogin no primeiro frame).
        lobbyPanel.SetActive(false);
        shopPanel.SetActive(false);
        passPanel.SetActive(false);
        rankingPanel.SetActive(false);
        friendsPanel.SetActive(false);
        profilePanel.SetActive(false);
        skinsPanel.SetActive(false);
        hudPanel.SetActive(false);
        endPanel.SetActive(false);
        planePromptPanel.SetActive(false);
    }

    private void BuildLoginPanel(Transform canvas)
    {
        loginPanel = MakePanel(canvas, "LoginPanel", BgDark);
        Label(loginPanel.transform, "Title", "FF 25", 110, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 300f), new Vector2(900f, 150f));
        Label(loginPanel.transform, "Subtitle", "BATTLE ROYALE ONLINE", 34, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 205f), new Vector2(900f, 55f));
        usernameInput = MakeInput(loginPanel.transform, "UsernameInput", "Usuário", false,
            Center, Center, new Vector2(0f, 90f), new Vector2(640f, 84f));
        passwordInput = MakeInput(loginPanel.transform, "PasswordInput", "Senha", true,
            Center, Center, new Vector2(0f, -10f), new Vector2(640f, 84f));
        loginButton = MakeButton(loginPanel.transform, "LoginButton", "ENTRAR", 40,
            Center, Center, new Vector2(0f, -120f), new Vector2(640f, 92f), Gold, DarkText);
        registerButton = MakeButton(loginPanel.transform, "RegisterButton", "CRIAR CONTA", 40,
            Center, Center, new Vector2(0f, -230f), new Vector2(640f, 92f), ButtonBg, Gold);
        loginStatusText = Label(loginPanel.transform, "LoginStatus", "", 28, StatusRed,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -320f), new Vector2(900f, 60f));
    }

    private void BuildLobbyPanel(Transform canvas)
    {
        lobbyPanel = MakePanel(canvas, "LobbyPanel", BgDark);

        GameObject topBar = NewUI("TopBar", lobbyPanel.transform);
        Image topImg = topBar.AddComponent<Image>();
        topImg.color = PanelDark;
        topImg.raycastTarget = false;
        RT(topBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -70f), new Vector2(0f, 140f));

        profileNameText = Label(lobbyPanel.transform, "ProfileName", "Jogador", 44, Color.white,
            TextAlignmentOptions.Left, TopLeft, TopLeft, new Vector2(30f, -45f), new Vector2(700f, 60f));
        lobbyVerifiedBadge = Label(lobbyPanel.transform, "VerifiedBadge", "✔ VERIFICADO", 28, Gold,
            TextAlignmentOptions.Left, TopLeft, TopLeft, new Vector2(740f, -45f), new Vector2(320f, 50f)).gameObject;
        lobbyVerifiedBadge.SetActive(false);
        diamondsText = Label(lobbyPanel.transform, "Diamonds", "💎 0", 40, Gold,
            TextAlignmentOptions.Right, TopRight, TopRight, new Vector2(-30f, -45f), new Vector2(400f, 60f));
        rankText = Label(lobbyPanel.transform, "Rank", "Patente: Bronze III", 30, Muted,
            TextAlignmentOptions.Left, TopLeft, TopLeft, new Vector2(30f, -105f), new Vector2(700f, 44f));
        levelText = Label(lobbyPanel.transform, "Level", "Nv. 1", 30, Muted,
            TextAlignmentOptions.Right, TopRight, TopRight, new Vector2(-30f, -105f), new Vector2(400f, 44f));
        seasonText = Label(lobbyPanel.transform, "Season", "Temporada: —", 30, Gold,
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(0f, -45f), new Vector2(600f, 50f));
        announcementsText = Label(lobbyPanel.transform, "Announcements", "", 28, new Color(1f, 0.85f, 0.4f),
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(0f, -190f), new Vector2(1500f, 60f));

        playSoloButton = MakeButton(lobbyPanel.transform, "PlaySoloButton", "SOLO", 48,
            Center, Center, new Vector2(-420f, 40f), new Vector2(380f, 120f), Gold, DarkText);
        playDuoButton = MakeButton(lobbyPanel.transform, "PlayDuoButton", "DUO", 48,
            Center, Center, new Vector2(0f, 40f), new Vector2(380f, 120f), Gold, DarkText);
        playSquadButton = MakeButton(lobbyPanel.transform, "PlaySquadButton", "SQUAD", 48,
            Center, Center, new Vector2(420f, 40f), new Vector2(380f, 120f), Gold, DarkText);

        shopButton = MakeButton(lobbyPanel.transform, "ShopButton", "Loja", 34,
            Center, Center, new Vector2(-798f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        passButton = MakeButton(lobbyPanel.transform, "PassButton", "Passe", 34,
            Center, Center, new Vector2(-532f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        rankingButton = MakeButton(lobbyPanel.transform, "RankingButton", "Ranking", 34,
            Center, Center, new Vector2(-266f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        friendsButton = MakeButton(lobbyPanel.transform, "FriendsButton", "Amigos", 34,
            Center, Center, new Vector2(0f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        profileButton = MakeButton(lobbyPanel.transform, "ProfileButton", "Perfil", 34,
            Center, Center, new Vector2(266f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        skinsButton = MakeButton(lobbyPanel.transform, "SkinsButton", "Skins", 34,
            Center, Center, new Vector2(532f, -140f), new Vector2(250f, 84f), ButtonBg, Gold);
        logoutButton = MakeButton(lobbyPanel.transform, "LogoutButton", "Sair", 34,
            Center, Center, new Vector2(798f, -140f), new Vector2(250f, 84f), Danger, Color.white);

        lobbyStatusText = Label(lobbyPanel.transform, "LobbyStatus", "", 28, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -430f), new Vector2(1400f, 50f));
    }

    private void BuildShopPanel(Transform canvas)
    {
        shopPanel = MakePanel(canvas, "ShopPanel", PanelDim);
        GameObject box = MakeBox(shopPanel.transform, "Box", new Vector2(1300f, 900f), PanelDark);
        Label(box.transform, "Title", "LOJA", 52, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 390f), new Vector2(1200f, 70f));
        shopCloseButton = MakeButton(box.transform, "ShopCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(560f, 390f), new Vector2(150f, 60f), ButtonBg, Gold);
        shopListText = MakeScrollText(box.transform, "ShopList", Center, new Vector2(0f, 90f), new Vector2(1200f, 480f));
        shopItemIdInput = MakeInput(box.transform, "ShopItemIdInput", "ID do item para comprar", false,
            Center, Center, new Vector2(-330f, -230f), new Vector2(560f, 70f));
        buyButton = MakeButton(box.transform, "BuyButton", "COMPRAR", 32,
            Center, Center, new Vector2(250f, -230f), new Vector2(280f, 70f), Gold, DarkText);
        equipItemIdInput = MakeInput(box.transform, "EquipItemIdInput", "ID do item para equipar", false,
            Center, Center, new Vector2(-330f, -320f), new Vector2(560f, 70f));
        equipButton = MakeButton(box.transform, "EquipButton", "EQUIPAR", 32,
            Center, Center, new Vector2(250f, -320f), new Vector2(280f, 70f), Gold, DarkText);
        shopStatusText = Label(box.transform, "ShopStatus", "", 26, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -400f), new Vector2(1200f, 50f));
    }

    private void BuildPassPanel(Transform canvas)
    {
        passPanel = MakePanel(canvas, "PassPanel", PanelDim);
        GameObject box = MakeBox(passPanel.transform, "Box", new Vector2(1200f, 860f), PanelDark);
        Label(box.transform, "Title", "PASSE DE TEMPORADA", 48, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 365f), new Vector2(1100f, 70f));
        passCloseButton = MakeButton(box.transform, "PassCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(500f, 365f), new Vector2(150f, 60f), ButtonBg, Gold);
        passInfoText = MakeScrollText(box.transform, "PassInfo", Center, new Vector2(0f, 70f), new Vector2(1100f, 480f));
        passLevelInput = MakeInput(box.transform, "PassLevelInput", "Nível para resgatar (1-30)", false,
            Center, Center, new Vector2(-280f, -240f), new Vector2(420f, 70f));
        claimPassButton = MakeButton(box.transform, "ClaimPassButton", "RESGATAR", 32,
            Center, Center, new Vector2(250f, -240f), new Vector2(320f, 70f), Gold, DarkText);
        passStatusText = Label(box.transform, "PassStatus", "", 26, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -330f), new Vector2(1100f, 50f));
    }

    private void BuildRankingPanel(Transform canvas)
    {
        rankingPanel = MakePanel(canvas, "RankingPanel", PanelDim);
        GameObject box = MakeBox(rankingPanel.transform, "Box", new Vector2(1200f, 800f), PanelDark);
        Label(box.transform, "Title", "RANKING", 52, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 335f), new Vector2(1100f, 70f));
        rankingCloseButton = MakeButton(box.transform, "RankingCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(500f, 335f), new Vector2(150f, 60f), ButtonBg, Gold);
        rankingListText = MakeScrollText(box.transform, "RankingList", Center, new Vector2(0f, 0f), new Vector2(1100f, 560f));
    }

    private void BuildFriendsPanel(Transform canvas)
    {
        friendsPanel = MakePanel(canvas, "FriendsPanel", PanelDim);
        GameObject box = MakeBox(friendsPanel.transform, "Box", new Vector2(1300f, 900f), PanelDark);
        Label(box.transform, "Title", "AMIGOS", 52, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 390f), new Vector2(1200f, 70f));
        friendsCloseButton = MakeButton(box.transform, "FriendsCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(560f, 390f), new Vector2(150f, 60f), ButtonBg, Gold);
        friendsListText = MakeScrollText(box.transform, "FriendsList", Center, new Vector2(0f, 110f), new Vector2(1200f, 440f));
        friendUsernameInput = MakeInput(box.transform, "FriendUsernameInput", "Usuário para pedir amizade", false,
            Center, Center, new Vector2(-330f, -170f), new Vector2(560f, 70f));
        friendRequestButton = MakeButton(box.transform, "FriendRequestButton", "ENVIAR PEDIDO", 30,
            Center, Center, new Vector2(280f, -170f), new Vector2(360f, 70f), Gold, DarkText);
        friendAcceptIdInput = MakeInput(box.transform, "FriendAcceptIdInput", "ID do pedido para aceitar", false,
            Center, Center, new Vector2(-330f, -260f), new Vector2(560f, 70f));
        friendAcceptButton = MakeButton(box.transform, "FriendAcceptButton", "ACEITAR", 32,
            Center, Center, new Vector2(280f, -260f), new Vector2(360f, 70f), Gold, DarkText);
        friendsStatusText = Label(box.transform, "FriendsStatus", "", 26, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -340f), new Vector2(1200f, 50f));
    }

    private void BuildProfilePanel(Transform canvas)
    {
        profilePanel = MakePanel(canvas, "ProfilePanel", PanelDim);
        GameObject box = MakeBox(profilePanel.transform, "Box", new Vector2(1200f, 800f), PanelDark);
        Label(box.transform, "Title", "PERFIL", 52, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 335f), new Vector2(1100f, 70f));
        profileCloseButton = MakeButton(box.transform, "ProfileCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(500f, 335f), new Vector2(150f, 60f), ButtonBg, Gold);
        profileInfoText = MakeScrollText(box.transform, "ProfileInfo", Center, new Vector2(0f, 0f), new Vector2(1100f, 560f));
    }

    private void BuildSkinsPanel(Transform canvas)
    {
        skinsPanel = MakePanel(canvas, "SkinsPanel", PanelDim);
        GameObject box = MakeBox(skinsPanel.transform, "Box", new Vector2(1300f, 900f), PanelDark);
        Label(box.transform, "Title", "SKINS", 52, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 390f), new Vector2(1200f, 70f));
        skinsCloseButton = MakeButton(box.transform, "SkinsCloseButton", "FECHAR", 28,
            Center, Center, new Vector2(560f, 390f), new Vector2(150f, 60f), ButtonBg, Gold);
        skinsListText = MakeScrollText(box.transform, "SkinsList", Center, new Vector2(0f, 90f), new Vector2(1200f, 480f));
        skinsItemIdInput = MakeInput(box.transform, "SkinsItemIdInput", "ID da skin para equipar", false,
            Center, Center, new Vector2(-330f, -230f), new Vector2(560f, 70f));
        skinsEquipButton = MakeButton(box.transform, "SkinsEquipButton", "EQUIPAR", 32,
            Center, Center, new Vector2(250f, -230f), new Vector2(280f, 70f), Gold, DarkText);
        skinsStatusText = Label(box.transform, "SkinsStatus", "", 26, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -320f), new Vector2(1200f, 50f));
        Label(box.transform, "Hint", "Compre mais itens na Loja. A skin muda a cor do seu jogador.", 26, Muted,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, -390f), new Vector2(1200f, 50f));
    }

    private void BuildHudPanel(Transform canvas)
    {
        hudPanel = NewUI("HudPanel", canvas);
        RT(hudPanel, FullMin, FullMax, Vector2.zero, Vector2.zero);

        healthBar = MakeSlider(hudPanel.transform, new Vector2(230f, -50f), new Vector2(420f, 36f));
        healthText = Label(hudPanel.transform, "HealthText", "100 / 100", 28, Color.white,
            TextAlignmentOptions.Left, TopLeft, TopLeft, new Vector2(20f, -95f), new Vector2(420f, 40f));
        aliveText = Label(hudPanel.transform, "AliveText", "Vivos: 0", 32, Color.white,
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(-260f, -50f), new Vector2(300f, 50f));
        killsText = Label(hudPanel.transform, "KillsText", "Eliminações: 0", 32, Color.white,
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(0f, -50f), new Vector2(300f, 50f));
        zoneTimerText = Label(hudPanel.transform, "ZoneTimerText", "Zona: —", 32, Color.white,
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(260f, -50f), new Vector2(340f, 50f));
        killFeedText = Label(hudPanel.transform, "KillFeedText", "", 26, Color.white,
            TextAlignmentOptions.TopRight, TopRight, TopRight, new Vector2(-30f, -50f), new Vector2(500f, 150f));
        hudVerifiedBadge = Label(hudPanel.transform, "HudVerifiedBadge", "✔ VERIFICADO", 26, Gold,
            TextAlignmentOptions.Right, TopRight, TopRight, new Vector2(-30f, -215f), new Vector2(300f, 40f)).gameObject;
        hudVerifiedBadge.SetActive(false);
        ammoText = Label(hudPanel.transform, "AmmoText", "30 / 120", 32, Color.white,
            TextAlignmentOptions.Right, TopRight, TopRight, new Vector2(-30f, -270f), new Vector2(300f, 50f));
        lootPromptText = Label(hudPanel.transform, "LootPromptText", "", 30, Color.white,
            TextAlignmentOptions.Center, BottomCenter, BottomCenter, new Vector2(0f, 300f), new Vector2(900f, 50f));
        vehiclePromptText = Label(hudPanel.transform, "VehiclePromptText", "", 30, Color.white,
            TextAlignmentOptions.Center, BottomCenter, BottomCenter, new Vector2(0f, 360f), new Vector2(900f, 50f));

        BuildMobileControls(hudPanel.transform);
    }

    private void BuildMobileControls(Transform hudParent)
    {
        mobileUIRoot = NewUI("MobileUI", hudParent);
        RT(mobileUIRoot, FullMin, FullMax, Vector2.zero, Vector2.zero);

        // Joystick (canto inferior esquerdo).
        GameObject joyBg = NewUI("Joystick", mobileUIRoot.transform);
        Image joyImg = joyBg.AddComponent<Image>();
        joyImg.sprite = CircleSprite();
        joyImg.color = new Color(1f, 1f, 1f, 0.25f);
        RT(joyBg, BottomLeft, BottomLeft, new Vector2(190f, 190f), new Vector2(280f, 280f));
        GameObject knob = NewUI("Knob", joyBg.transform);
        Image knobImg = knob.AddComponent<Image>();
        knobImg.sprite = CircleSprite();
        knobImg.color = new Color(1f, 0.8f, 0.2f, 0.85f);
        RT(knob, Center, Center, Vector2.zero, new Vector2(120f, 120f));
        joystick = joyBg.AddComponent<TouchJoystick>();
        joystick.joystickBackground = joyBg.GetComponent<RectTransform>();
        joystick.joystickKnob = knob.GetComponent<RectTransform>();

        // Botões (canto inferior direito).
        Button fireButton = MakeCircleButton(mobileUIRoot.transform, "FireButton", "ATIRAR", 30,
            BottomRight, new Vector2(-200f, 200f), new Vector2(170f, 170f), FireRed, Color.white);
        AddPointerEvents(fireButton,
            () => mobileControls.OnFireButtonDown(),
            () => mobileControls.OnFireButtonUp());
        Button jumpButton = MakeCircleButton(mobileUIRoot.transform, "JumpButton", "PULAR", 26,
            BottomRight, new Vector2(-400f, 170f), new Vector2(130f, 130f), ButtonBg, Gold);
        jumpButton.onClick.AddListener(() => mobileControls.OnJumpButton());
        Button reloadButton = MakeCircleButton(mobileUIRoot.transform, "ReloadButton", "RECARREGAR", 20,
            BottomRight, new Vector2(-200f, 400f), new Vector2(130f, 130f), ButtonBg, Gold);
        reloadButton.onClick.AddListener(() => mobileControls.OnReloadButton());
        Button parachuteButton = MakeCircleButton(mobileUIRoot.transform, "ParachuteButton", "PARAQUEDAS", 20,
            BottomRight, new Vector2(-400f, 400f), new Vector2(140f, 140f), ButtonBg, Gold);
        parachuteButton.onClick.AddListener(() => mobileControls.OnParachuteButton());
    }

    private void BuildPlanePromptPanel(Transform canvas)
    {
        planePromptPanel = NewUI("PlanePromptPanel", canvas);
        RT(planePromptPanel, FullMin, FullMax, Vector2.zero, Vector2.zero);
        planePromptText = Label(planePromptPanel.transform, "PlanePromptText",
            "Pressione F para pular do avião!", 36, Color.white,
            TextAlignmentOptions.Center, TopCenter, TopCenter, new Vector2(0f, -240f), new Vector2(1200f, 60f));
        dropButton = MakeButton(planePromptPanel.transform, "DropButton", "PULAR DO AVIÃO", 36,
            TopCenter, TopCenter, new Vector2(0f, -330f), new Vector2(420f, 100f), Gold, DarkText);
    }

    private void BuildEndPanel(Transform canvas)
    {
        endPanel = MakePanel(canvas, "EndPanel", BgDark);
        Label(endPanel.transform, "Title", "FIM DE PARTIDA", 64, Gold,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 200f), new Vector2(1200f, 90f));
        endStatsText = Label(endPanel.transform, "EndStats", "", 36, Color.white,
            TextAlignmentOptions.Center, Center, Center, new Vector2(0f, 40f), new Vector2(1000f, 220f));
        backToLobbyButton = MakeButton(endPanel.transform, "BackToLobbyButton", "VOLTAR AO LOBBY", 40,
            Center, Center, new Vector2(0f, -180f), new Vector2(480f, 100f), Gold, DarkText);
    }

    // --- UI: ligações ---------------------------------------------------------------

    private void WireUI()
    {
        uiManager.apiClient = apiClient;
        uiManager.matchManager = matchManager;
        uiManager.loginPanel = loginPanel;
        uiManager.lobbyPanel = lobbyPanel;
        uiManager.shopPanel = shopPanel;
        uiManager.passPanel = passPanel;
        uiManager.rankingPanel = rankingPanel;
        uiManager.friendsPanel = friendsPanel;
        uiManager.profilePanel = profilePanel;
        uiManager.skinsPanel = skinsPanel;
        uiManager.hudPanel = hudPanel;
        uiManager.endPanel = endPanel;
        uiManager.planePromptPanel = planePromptPanel;
        uiManager.usernameInput = usernameInput;
        uiManager.passwordInput = passwordInput;
        uiManager.loginButton = loginButton;
        uiManager.registerButton = registerButton;
        uiManager.loginStatusText = loginStatusText;
        uiManager.profileNameText = profileNameText;
        uiManager.diamondsText = diamondsText;
        uiManager.rankText = rankText;
        uiManager.levelText = levelText;
        uiManager.verifiedBadge = lobbyVerifiedBadge;
        uiManager.seasonText = seasonText;
        uiManager.announcementsText = announcementsText;
        uiManager.playSoloButton = playSoloButton;
        uiManager.playDuoButton = playDuoButton;
        uiManager.playSquadButton = playSquadButton;
        uiManager.shopButton = shopButton;
        uiManager.passButton = passButton;
        uiManager.rankingButton = rankingButton;
        uiManager.friendsButton = friendsButton;
        uiManager.profileButton = profileButton;
        uiManager.skinsButton = skinsButton;
        uiManager.logoutButton = logoutButton;
        uiManager.lobbyStatusText = lobbyStatusText;
        uiManager.shopListText = shopListText;
        uiManager.shopItemIdInput = shopItemIdInput;
        uiManager.buyButton = buyButton;
        uiManager.shopCloseButton = shopCloseButton;
        uiManager.shopStatusText = shopStatusText;
        uiManager.equipItemIdInput = equipItemIdInput;
        uiManager.equipButton = equipButton;
        uiManager.passInfoText = passInfoText;
        uiManager.passCloseButton = passCloseButton;
        uiManager.passLevelInput = passLevelInput;
        uiManager.claimPassButton = claimPassButton;
        uiManager.passStatusText = passStatusText;
        uiManager.rankingListText = rankingListText;
        uiManager.rankingCloseButton = rankingCloseButton;
        uiManager.friendsListText = friendsListText;
        uiManager.friendUsernameInput = friendUsernameInput;
        uiManager.friendRequestButton = friendRequestButton;
        uiManager.friendAcceptIdInput = friendAcceptIdInput;
        uiManager.friendAcceptButton = friendAcceptButton;
        uiManager.friendsCloseButton = friendsCloseButton;
        uiManager.friendsStatusText = friendsStatusText;
        uiManager.profileInfoText = profileInfoText;
        uiManager.profileCloseButton = profileCloseButton;
        uiManager.skinsListText = skinsListText;
        uiManager.skinsItemIdInput = skinsItemIdInput;
        uiManager.skinsEquipButton = skinsEquipButton;
        uiManager.skinsCloseButton = skinsCloseButton;
        uiManager.skinsStatusText = skinsStatusText;
        uiManager.planePromptText = planePromptText;
        uiManager.dropButton = dropButton;
        uiManager.endStatsText = endStatsText;
        uiManager.backToLobbyButton = backToLobbyButton;

        hud.playerHealth = playerHealth;
        hud.weapon = playerWeapon;
        hud.gameManager = gameManager;
        hud.zone = zoneController;
        hud.matchManager = matchManager;
        hud.healthBar = healthBar;
        hud.healthText = healthText;
        hud.ammoText = ammoText;
        hud.aliveText = aliveText;
        hud.killsText = killsText;
        hud.zoneTimerText = zoneTimerText;
        hud.lootPromptText = lootPromptText;
        hud.vehiclePromptText = vehiclePromptText;
        hud.verifiedBadge = hudVerifiedBadge;
        hud.killFeedText = killFeedText;
        hud.victoryPanel = null;
        hud.defeatPanel = null;
        hud.finalStatsText = null;

        matchManager.uiManager = uiManager;
        matchManager.hud = hud;
        lootManager.hud = hud;

        mobileControls.mobileUIRoot = mobileUIRoot;
        mobileControls.joystick = joystick;
        mobileControls.playerController = playerController;
        mobileControls.weapon = playerWeapon;
        mobileControls.cameraController = cameraController;
        mobileControls.matchManager = matchManager;
        mobileControls.parachuteController = parachuteController;
        // O Awake do MobileControls rodou antes da raiz existir: aplica aqui.
        mobileUIRoot.SetActive(mobileControls.IsMobile);
    }

    // --- UI: helpers -----------------------------------------------------------------

    private static GameObject NewUI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static RectTransform RT(GameObject go, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = sizeDelta;
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    private static GameObject MakePanel(Transform parent, string name, Color bg)
    {
        GameObject go = NewUI(name, parent);
        Image img = go.AddComponent<Image>();
        img.color = bg;
        img.raycastTarget = true;
        RT(go, FullMin, FullMax, Vector2.zero, Vector2.zero);
        return go;
    }

    private static GameObject MakeBox(Transform parent, string name, Vector2 size, Color bg)
    {
        GameObject go = NewUI(name, parent);
        Image img = go.AddComponent<Image>();
        img.color = bg;
        img.raycastTarget = true;
        RT(go, Center, Center, Vector2.zero, size);
        return go;
    }

    private static TextMeshProUGUI Label(Transform parent, string name, string text, int fontSize,
        Color color, TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pos, Vector2 size)
    {
        GameObject go = NewUI(name, parent);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.raycastTarget = false;
        tmp.enableWordWrapping = true;
        RT(go, anchorMin, anchorMax, pos, size);
        return tmp;
    }

    private static Button MakeButton(Transform parent, string name, string label, int fontSize,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color bg, Color labelColor)
    {
        GameObject go = NewUI(name, parent);
        Image img = go.AddComponent<Image>();
        img.color = bg;
        img.raycastTarget = true;
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        ColorBlock cb = btn.colors;
        cb.normalColor = bg;
        cb.highlightedColor = bg * 1.25f;
        cb.pressedColor = bg * 0.8f;
        cb.disabledColor = bg * 0.6f;
        cb.colorMultiplier = 1f;
        btn.colors = cb;
        Label(go.transform, "Label", label, fontSize, labelColor,
            TextAlignmentOptions.Center, FullMin, FullMax, Vector2.zero, Vector2.zero);
        RT(go, anchorMin, anchorMax, pos, size);
        return btn;
    }

    private static Button MakeCircleButton(Transform parent, string name, string label, int fontSize,
        Vector2 anchorMin, Vector2 pos, Vector2 size, Color bg, Color labelColor)
    {
        Button btn = MakeButton(parent, name, label, fontSize, anchorMin, anchorMin, pos, size, bg, labelColor);
        btn.GetComponent<Image>().sprite = CircleSprite();
        return btn;
    }

    private static TMP_InputField MakeInput(Transform parent, string name, string placeholder,
        bool password, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
    {
        GameObject go = NewUI(name, parent);
        Image bg = go.AddComponent<Image>();
        bg.color = InputBg;
        TMP_InputField input = go.AddComponent<TMP_InputField>();
        RT(go, anchorMin, anchorMax, pos, size);

        GameObject area = NewUI("TextArea", go.transform);
        area.AddComponent<RectMask2D>();
        RT(area, FullMin, FullMax, Vector2.zero, new Vector2(-24f, -8f));
        TextMeshProUGUI text = Label(area.transform, "Text", "", 34, Color.white,
            TextAlignmentOptions.Left, FullMin, FullMax, Vector2.zero, Vector2.zero);
        text.enableWordWrapping = false;
        TextMeshProUGUI ph = Label(area.transform, "Placeholder", placeholder, 34,
            new Color(0.6f, 0.6f, 0.65f), TextAlignmentOptions.Left,
            FullMin, FullMax, Vector2.zero, Vector2.zero);
        ph.enableWordWrapping = false;

        input.textViewport = area.GetComponent<RectTransform>();
        input.textComponent = text;
        input.placeholder = ph;
        input.fontAsset = TMP_Settings.defaultFontAsset;
        input.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        input.characterLimit = 24;
        input.text = "";
        return input;
    }

    private static TextMeshProUGUI MakeScrollText(Transform parent, string name,
        Vector2 anchor, Vector2 pos, Vector2 size)
    {
        GameObject scrollGO = NewUI(name + "Scroll", parent);
        ScrollRect scroll = scrollGO.AddComponent<ScrollRect>();
        RT(scrollGO, anchor, anchor, pos, size);
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        GameObject viewport = NewUI("Viewport", scrollGO.transform);
        Image vpImg = viewport.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        viewport.AddComponent<RectMask2D>();
        RT(viewport, FullMin, FullMax, Vector2.zero, Vector2.zero);

        GameObject content = NewUI("Content", viewport.transform);
        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        RectTransform contentRT = content.GetComponent<RectTransform>();
        contentRT.anchorMin = new Vector2(0f, 1f);
        contentRT.anchorMax = new Vector2(1f, 1f);
        contentRT.pivot = new Vector2(0.5f, 1f);
        contentRT.anchoredPosition = Vector2.zero;
        contentRT.sizeDelta = Vector2.zero;

        TextMeshProUGUI tmp = Label(content.transform, "Text", "", 28, Color.white,
            TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
            Vector2.zero, new Vector2(0f, 0f));
        RectTransform trt = tmp.rectTransform;
        trt.anchorMin = new Vector2(0f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = Vector2.zero;
        trt.sizeDelta = new Vector2(-20f, 0f);

        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRT;
        return tmp;
    }

    private static Slider MakeSlider(Transform parent, Vector2 pos, Vector2 size)
    {
        GameObject sliderGO = NewUI("HealthBar", parent);
        Slider slider = sliderGO.AddComponent<Slider>();
        RT(sliderGO, TopLeft, TopLeft, pos, size);

        GameObject bgGO = NewUI("Background", sliderGO.transform);
        Image bgImg = bgGO.AddComponent<Image>();
        bgImg.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
        RT(bgGO, FullMin, FullMax, Vector2.zero, Vector2.zero);

        GameObject fillArea = NewUI("FillArea", sliderGO.transform);
        RT(fillArea, FullMin, FullMax, Vector2.zero, new Vector2(-10f, -8f));
        GameObject fill = NewUI("Fill", fillArea.transform);
        Image fillImg = fill.AddComponent<Image>();
        fillImg.color = HealthGreen;
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Horizontal;
        fillImg.fillOrigin = 0;
        RT(fill, FullMin, FullMax, Vector2.zero, Vector2.zero);

        slider.fillRect = fill.GetComponent<RectTransform>();
        slider.handleRect = null;
        slider.targetGraphic = bgImg;
        slider.transition = Selectable.Transition.None;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.value = 100f;
        slider.direction = Slider.Direction.LeftToRight;
        return slider;
    }

    private static void AddPointerEvents(Button btn, UnityEngine.Events.UnityAction down,
        UnityEngine.Events.UnityAction up)
    {
        EventTrigger trigger = btn.gameObject.AddComponent<EventTrigger>();
        EventTrigger.Entry eDown = new EventTrigger.Entry();
        eDown.eventID = EventTriggerType.PointerDown;
        eDown.callback.AddListener((data) => { if (down != null) down(); });
        trigger.triggers.Add(eDown);
        EventTrigger.Entry eUp = new EventTrigger.Entry();
        eUp.eventID = EventTriggerType.PointerUp;
        eUp.callback.AddListener((data) => { if (up != null) up(); });
        trigger.triggers.Add(eUp);
    }

    /// <summary>Sprite de círculo branco (para joystick e botões redondos).
    /// Gerado em código para não depender de nenhum asset de sprite.</summary>
    private static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float r = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - r + 0.5f;
                float dy = y - r + 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((r - d) / 2f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSprite;
    }
}


