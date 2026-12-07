using UnityEngine;

// ============================================================================
// FF 25 — RuntimeBootstrap
// A cena Main.unity veio do DevKit sem nenhum MonoBehaviour e sem UI: só
// câmera, luz, chão, caixas, ZoneCenter, PlayerSpawn e um GameManager vazio.
// Este script (anexado ao GameObject GameManager na cena) cria em Awake()
// TUDO o que falta em runtime, para não depender de montagem manual no
// Editor: orientação paisagem, mapa 800x800 com prédios, zona, avião,
// veículos, jogador local, rede (ApiClient/OnlineGameClient/MatchManager/
// LootManager). As telas (login, lobby 3D, loja, passe, ranking, amigos,
// perfil, skins, HUD, controles de toque) são as telas BR em OnGUI
// (BRLoginScreen / BRMainLobby / BRRuntimeHUD, orquestradas pelo
// BRGameBootstrap) — nada de Canvas/TMP aqui: foi isso que deixava o
// jogo numa tela azul vazia.
// Nada aqui usa DontDestroyOnLoad: tudo são objetos da cena e some junto
// com ela se a cena for recarregada.
// ============================================================================
public class RuntimeBootstrap : MonoBehaviour
{
    public const string ServerUrl = "https://battle-royale-2025-online.onrender.com";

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

    // Se a cena não tiver o bootstrap anexado (ou a anexação falhar),
    // ele se cria sozinho ao carregar a cena — o jogo nunca pode ficar
    // sem tela por causa disso. Se já existir um na cena, não duplica.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoStart()
    {
        if (FindObjectOfType<RuntimeBootstrap>() == null)
        {
            new GameObject("RuntimeBootstrap").AddComponent<RuntimeBootstrap>();
        }
    }

    private void Awake()
    {
        try
        {
            AwakeImpl();
        }
        catch (System.Exception e)
        {
            Debug.LogError("[RuntimeBootstrap] Falha ao montar o mundo/rede: " + e);
        }
        finally
        {
            // A tela de login TEM que aparecer mesmo que algo do mundo falhe.
            BuildBRFlow();
        }
    }

    private void AwakeImpl()
    {
        ForceLandscape();

        // --- Objetos que já existem na cena ---
        // Camera.main depende da tag "MainCamera": o projeto já ficou
        // sem TagManager.asset uma vez e a tag sumiu do build, o que
        // fazia o Awake retornar aqui e o jogo ficar na tela azul.
        // O fallback não depende de tag nenhuma.
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            mainCamera = FindObjectOfType<Camera>();
        }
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

        // --- Telas BR (login/lobby/HUD em OnGUI) ---
        BuildBRFlow();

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
        // Sem shader no build, o material fica nulo e o objeto usa o
        // material padrão (visível) em vez de quebrar a montagem do mundo.
        if (material != null) renderer.material = material;
        return part;
    }

    private static Material SolidMaterial(Color color)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Diffuse");
        if (shader == null) return null;
        Material mat = new Material(shader);
        mat.color = color;
        return mat;
    }

    private static Material TransparentMaterial(Color color)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Diffuse");
        if (shader == null) return null;
        Material mat = new Material(shader);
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

    // --- Telas BR (OnGUI) -----------------------------------------------------

    /// <summary>Cria o fluxo de telas BR: perfil do servidor + orquestrador
    /// (BRGameBootstrap), que mostra a tela de login. O mundo, a rede e o
    /// jogador já existem neste ponto; nada de Canvas/TMP é criado aqui.</summary>
    private void BuildBRFlow()
    {
        // Se o mundo falhou antes de a rede ser criada, o login ainda
        // precisa funcionar: garante o ApiClient/OnlineGameClient aqui.
        EnsureNetwork();

        if (FindObjectOfType<BRProfile>() == null)
        {
            new GameObject("BR_Profile").AddComponent<BRProfile>();
        }
        if (FindObjectOfType<BRGameBootstrap>() == null)
        {
            new GameObject("BR_Flow").AddComponent<BRGameBootstrap>();
        }
        // O MatchManager não tem mais UIManager/HUD de Canvas neste fluxo:
        // os callbacks dele são null-safe ("?.") e o fim de partida chega
        // pelo evento MatchManager.OnMatchEndedUI, lido pelo BRRuntimeHUD.
        // (matchManager/lootManager podem ser nulos se o Awake falhou
        // antes de criá-los: o finally não pode lançar exceção.)
        if (matchManager != null)
        {
            matchManager.uiManager = null;
            matchManager.hud = null;
        }
        if (lootManager != null)
        {
            lootManager.hud = null;
        }
    }

    /// <summary>Garante ApiClient + OnlineGameClient mesmo se o Awake
    /// falhou antes de criar a rede (o login precisa deles para
    /// funcionar). Sem efeito quando a rede já existe.</summary>
    private void EnsureNetwork()
    {
        if (apiClient == null) apiClient = FindObjectOfType<ApiClient>();
        if (apiClient == null)
        {
            GameObject network = GameObject.Find("Network");
            if (network == null) network = new GameObject("Network");
            apiClient = network.AddComponent<ApiClient>();
            apiClient.serverUrl = ServerUrl;
        }
        if (onlineClient == null) onlineClient = FindObjectOfType<OnlineGameClient>();
        if (onlineClient == null)
        {
            GameObject network = GameObject.Find("Network");
            if (network == null) network = new GameObject("Network");
            onlineClient = network.AddComponent<OnlineGameClient>();
            onlineClient.serverUrl = ServerUrl;
        }
    }
}
