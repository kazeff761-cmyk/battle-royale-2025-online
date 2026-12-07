// RuntimeBootstrap — monta o mundo, o jogador e a rede em runtime.
// [RuntimeInitializeOnLoadMethod] AutoStart: se a cena nao tiver um
// RuntimeBootstrap, cria um sozinho. Awake roda em try/finally e SEMPRE
// cria o fluxo BR (login/lobby/partida), mesmo no caminho degradado.
// Materiais sempre pela cadeia segura de FF25Materials — nunca crie um
// Material direto de uma busca de shader sem checar nulo antes.
using UnityEngine;

public class RuntimeBootstrap : MonoBehaviour
{
    static RuntimeBootstrap instance;

    public ApiClient api;
    public OnlineGameClient net;
    public MatchManager match;
    public BRProfile profile;
    public BRGameBootstrap bootstrap;
    public GameManager gameManager;
    public LootManager lootManager;
    public ZoneController zoneController;
    public GameObject localPlayer;
    public GameObject planeGO;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoStart()
    {
        if (FindObjectOfType<RuntimeBootstrap>() != null) return;
        var go = new GameObject("RuntimeBootstrap");
        go.AddComponent<RuntimeBootstrap>();
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        try
        {
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            BuildWorld();
            BuildPlayer();
            EnsureNetwork();
            BuildBRFlow();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[FF25] RuntimeBootstrap falhou parcialmente: " + e.Message);
            try { EnsureNetwork(); } catch (System.Exception e2) { Debug.LogWarning("[FF25] EnsureNetwork falhou: " + e2.Message); }
        }
        finally
        {
            try { BuildBRFlow(); } catch (System.Exception e) { Debug.LogWarning("[FF25] BuildBRFlow falhou: " + e.Message); }
        }
    }

    // ---- Mundo ----

    void BuildWorld()
    {
        // Ground 800x800 em runtime (a cena ja tem escala 80, mas garantimos).
        var ground = GameObject.Find("Ground");
        if (ground != null)
        {
            ground.transform.localScale = new Vector3(80f, 1f, 80f);
            FF25Materials.ApplyColor(ground, new Color(0.35f, 0.6f, 0.3f));
        }

        // Predios (caixas) espalhados pelo mapa.
        Vector3[] buildings = new Vector3[]
        {
            new Vector3(40f, 0f, 30f), new Vector3(-60f, 0f, -20f), new Vector3(90f, 0f, -80f),
            new Vector3(-90f, 0f, 70f), new Vector3(20f, 0f, -120f), new Vector3(-30f, 0f, 110f),
            new Vector3(130f, 0f, 60f), new Vector3(-140f, 0f, -60f)
        };
        Color[] buildingColors = new Color[]
        {
            new Color(0.6f, 0.6f, 0.65f), new Color(0.7f, 0.55f, 0.4f), new Color(0.5f, 0.5f, 0.55f),
            new Color(0.65f, 0.6f, 0.5f), new Color(0.55f, 0.6f, 0.65f), new Color(0.7f, 0.65f, 0.55f),
            new Color(0.6f, 0.55f, 0.6f), new Color(0.5f, 0.55f, 0.5f)
        };
        for (int i = 0; i < buildings.Length; i++)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = "Building" + i;
            b.transform.position = buildings[i] + new Vector3(0f, 6f, 0f);
            b.transform.localScale = new Vector3(16f, 12f, 16f);
            FF25Materials.ApplyColor(b, buildingColors[i % buildingColors.Length]);
        }

        // Coberturas (caixas baixas).
        for (int i = 0; i < 10; i++)
        {
            float x = (i * 67f) % 300f - 150f;
            float z = (i * 113f) % 300f - 150f;
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "Cover" + i;
            c.transform.position = new Vector3(x, 0.6f, z);
            c.transform.localScale = new Vector3(3f, 1.2f, 3f);
            FF25Materials.ApplyColor(c, new Color(0.45f, 0.38f, 0.28f));
        }

        // Zona (visual): cilindro translucido gigante.
        var zoneGO = new GameObject("Zone");
        zoneController = zoneGO.AddComponent<ZoneController>();

        // Aviao (visual, voa sobre o mapa na fase Plane).
        planeGO = new GameObject("Plane");
        var fuselage = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fuselage.name = "Fuselage";
        fuselage.transform.SetParent(planeGO.transform, false);
        fuselage.transform.localScale = new Vector3(3f, 2f, 18f);
        FF25Materials.ApplyColor(fuselage, new Color(0.85f, 0.85f, 0.9f));
        for (int i = 0; i < 2; i++)
        {
            var wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wing.name = "Wing" + i;
            wing.transform.SetParent(planeGO.transform, false);
            wing.transform.localPosition = new Vector3(i == 0 ? -6f : 6f, 0f, 0f);
            wing.transform.localScale = new Vector3(10f, 0.4f, 4f);
            FF25Materials.ApplyColor(wing, new Color(0.8f, 0.2f, 0.2f));
        }
        planeGO.transform.position = new Vector3(0f, 120f, -300f);

        // 3 veiculos visuais parados.
        Vector3[] vehiclePos = new Vector3[]
        {
            new Vector3(10f, 0f, 15f), new Vector3(-25f, 0f, -40f), new Vector3(55f, 0f, -10f)
        };
        for (int i = 0; i < vehiclePos.Length; i++)
        {
            var v = new GameObject("Vehicle" + i);
            v.transform.position = vehiclePos[i];
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(v.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            body.transform.localScale = new Vector3(2f, 0.9f, 4f);
            FF25Materials.ApplyColor(body, new Color(0.2f, 0.4f, 0.8f));
            var cabin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabin.name = "Cabin";
            cabin.transform.SetParent(v.transform, false);
            cabin.transform.localPosition = new Vector3(0f, 1.4f, -0.3f);
            cabin.transform.localScale = new Vector3(1.8f, 0.8f, 2f);
            FF25Materials.ApplyColor(cabin, new Color(0.15f, 0.3f, 0.6f));
            v.AddComponent<VehicleController>();
        }
    }

    // ---- Jogador local ----

    void BuildPlayer()
    {
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam != null && cam.GetComponent<AudioListener>() == null)
            cam.gameObject.AddComponent<AudioListener>();

        localPlayer = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        localPlayer.name = "LocalPlayer";
        localPlayer.tag = "Player";
        localPlayer.transform.position = new Vector3(0f, 1f, 0f);
        FF25Materials.ApplyColor(localPlayer, new Color(0.2f, 0.5f, 0.9f));
        localPlayer.SetActive(false);

        var controller = localPlayer.AddComponent<ThirdPersonController>();
        var health = localPlayer.AddComponent<PlayerHealth>();
        var weapon = localPlayer.AddComponent<WeaponController>();
        localPlayer.AddComponent<ParachuteController>();

        if (cam != null)
        {
            var camCtrl = cam.gameObject.GetComponent<CameraController>();
            if (camCtrl == null) camCtrl = cam.gameObject.AddComponent<CameraController>();
            camCtrl.target = localPlayer.transform;
            controller.cameraController = camCtrl;
        }
        controller.planeTransform = planeGO != null ? planeGO.transform : null;
        health.match = match;
        weapon.match = match;
    }

    // ---- Rede (cria mesmo no caminho degradado) ----

    void EnsureNetwork()
    {
        var gm = GameObject.Find("GameManager");
        if (gm == null) gm = gameObject;

        if (api == null)
        {
            api = gm.GetComponent<ApiClient>();
            if (api == null) api = gm.AddComponent<ApiClient>();
        }
        if (net == null)
        {
            net = gm.GetComponent<OnlineGameClient>();
            if (net == null) net = gm.AddComponent<OnlineGameClient>();
            net.serverUrl = api.serverUrl;
            net.Token = api.Token;
        }
        if (match == null)
        {
            match = gm.GetComponent<MatchManager>();
            if (match == null) match = gm.AddComponent<MatchManager>();
            match.api = api;
            match.net = net;
        }
        if (profile == null)
        {
            profile = gm.GetComponent<BRProfile>();
            if (profile == null) profile = gm.AddComponent<BRProfile>();
        }
        if (gameManager == null)
        {
            gameManager = gm.GetComponent<GameManager>();
            if (gameManager == null) gameManager = gm.AddComponent<GameManager>();
            gameManager.match = match;
        }
        if (lootManager == null)
        {
            lootManager = gm.GetComponent<LootManager>();
            if (lootManager == null) lootManager = gm.AddComponent<LootManager>();
            lootManager.match = match;
        }
        if (zoneController != null)
            zoneController.match = match;

        // Liga o jogador local ao MatchManager (criado depois de BuildPlayer).
        if (localPlayer != null)
        {
            var health = localPlayer.GetComponent<PlayerHealth>();
            if (health != null) health.match = match;
            var weapon = localPlayer.GetComponent<WeaponController>();
            if (weapon != null) weapon.match = match;
            var controller = localPlayer.GetComponent<ThirdPersonController>();
            if (controller != null) controller.match = match;
        }
    }

    // ---- Fluxo BR (login/lobby/HUD) — null-safe ----

    void BuildBRFlow()
    {
        if (bootstrap != null) return;
        var gm = GameObject.Find("GameManager");
        if (gm == null) gm = gameObject;

        bootstrap = gm.GetComponent<BRGameBootstrap>();
        if (bootstrap == null) bootstrap = gm.AddComponent<BRGameBootstrap>();

        var loginGO = new GameObject("LoginScreen");
        var login = loginGO.AddComponent<BRLoginScreen>();
        login.api = api;
        login.bootstrap = bootstrap;

        var lobbyGO = new GameObject("MainLobby");
        var lobby = lobbyGO.AddComponent<BRMainLobby>();
        lobby.api = api;
        lobby.profile = profile;
        lobby.bootstrap = bootstrap;
        lobby.match = match;

        var hudGO = new GameObject("RuntimeHUD");
        var hud = hudGO.AddComponent<BRRuntimeHUD>();
        hud.match = match;
        hud.bootstrap = bootstrap;
        hud.loot = lootManager;
        if (localPlayer != null)
        {
            hud.controller = localPlayer.GetComponent<ThirdPersonController>();
            hud.weapon = localPlayer.GetComponent<WeaponController>();
            hud.playerHealth = localPlayer.GetComponent<PlayerHealth>();
            Camera cam = Camera.main;
            if (cam == null) cam = FindObjectOfType<Camera>();
            if (cam != null) hud.cameraController = cam.GetComponent<CameraController>();
        }

        bootstrap.api = api;
        bootstrap.profile = profile;
        bootstrap.loginScreen = login;
        bootstrap.lobby = lobby;
        bootstrap.hud = hud;
        bootstrap.match = match;
        bootstrap.localPlayer = localPlayer;
        Camera mainCam = Camera.main;
        if (mainCam == null) mainCam = FindObjectOfType<Camera>();
        if (mainCam != null) bootstrap.cameraController = mainCam.GetComponent<CameraController>();

        if (match != null) match.bootstrap = bootstrap;
        if (zoneController != null) zoneController.match = match;

        login.Hide();
        lobby.Hide();
        hud.Hide();
        bootstrap.ShowLogin();
    }
}
