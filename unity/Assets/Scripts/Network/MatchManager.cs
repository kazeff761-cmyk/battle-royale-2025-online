using System;
using System.Collections.Generic;
using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — MatchManager (orquestrador da partida online)
// Flow: login (UIManager/ApiClient) -> CreateMatch(mode) -> WS Connect ->
// JoinMatch -> "match:joined" (roster) -> "plane" (fly along path, press F
// to drop) -> ParachuteController fall -> gameplay (zone sync, loot, vehicles)
// -> "match:ended" (placement / XP / rank points) -> end screen.
// The server is authoritative for roster, zone, loot, damage and results.
// Offline mode: if GameManager is used without MatchManager, the game runs
// exactly as before (local bots via EnemyAI).
// ============================================================================

public enum MatchPhase
{
    Idle,       // in lobby, no match
    Connecting, // creating match / connecting WS
    Plane,      // flying in the plane, waiting to drop
    Falling,    // parachute drop
    Playing,    // on the ground, fighting
    Ended       // match ended, showing results
}

public class MatchManager : MonoBehaviour
{
    [Header("Rede")]
    public ApiClient apiClient;
    public OnlineGameClient onlineClient;

    [Header("Mundo")]
    public ZoneController zoneController;
    public LootManager lootManager;
    public GameObject remotePlayerPrefab;
    public Transform remotePlayersRoot;

    [Header("Avião")]
    public GameObject planeObject;
    [Tooltip("Quanto tempo o avião leva para cruzar o mapa (s). Ignorado se o servidor enviar duration.")]
    public float planeDuration = 25f;
    [Tooltip("Altura do avião.")]
    public float planeAltitude = 120f;

    [Header("Jogador local")]
    public GameObject localPlayer;

    /// <summary>Último erro da partida, para o HUD mostrar (nunca fica só a tela azul).</summary>
    public string LastError { get; private set; }

    /// <summary>Tempo máximo esperando o servidor antes de desistir (s).</summary>
    public float connectTimeoutSeconds = 25f;
    private float connectingSince;
    public ThirdPersonController localController;
    public PlayerHealth localHealth;
    public WeaponController localWeapon;
    public ParachuteController parachuteController;
    public CameraController cameraController;

    [Header("UI")]
    public UIManager uiManager;
    public HUDController hud;

    public MatchPhase Phase { get; private set; } = MatchPhase.Idle;
    public bool IsOnline => Phase != MatchPhase.Idle && Phase != MatchPhase.Ended;
    public string CurrentMatchId { get; private set; }
    public string LocalPlayerId { get; private set; }
    public int AliveCount { get; private set; }
    public int KillCount { get; private set; }

    public event Action<int> OnAliveChanged;
    public event Action<int> OnKillChanged;

    /// <summary>Disparado quando o servidor envia "match:ended" (fim de partida online).
    /// O HUD BR (BRRuntimeHUD) assina para mostrar o placar — o UIManager antigo
    /// não existe mais neste fluxo, então o fim de partida chega por aqui.</summary>
    public event Action<MatchEndedDto> OnMatchEndedUI;

    /// <summary>Último resultado de partida recebido do servidor (null antes de terminar).</summary>
    public MatchEndedDto LastMatchResult { get; private set; }

    private readonly Dictionary<string, NetworkPlayer> remotePlayers = new Dictionary<string, NetworkPlayer>();
    private Vector3 planeFrom;
    private Vector3 planeTo;
    private float planeElapsed;
    private float planeTotalDuration;
    private bool planeActive;
    private VehicleController currentVehicle;

    private void Awake()
    {
        if (localPlayer == null)
        {
            localPlayer = GameObject.FindGameObjectWithTag("Player");
        }
        if (localPlayer != null)
        {
            if (localController == null) localController = localPlayer.GetComponent<ThirdPersonController>();
            if (localHealth == null) localHealth = localPlayer.GetComponent<PlayerHealth>();
            if (localWeapon == null) localWeapon = localPlayer.GetComponent<WeaponController>();
            if (parachuteController == null) parachuteController = localPlayer.GetComponent<ParachuteController>();
        }
        if (cameraController == null)
        {
            cameraController = FindObjectOfType<CameraController>();
        }
    }

    private void Start()
    {
        if (onlineClient != null)
        {
            onlineClient.OnJoined += HandleJoined;
            onlineClient.OnRoster += HandleRoster;
            onlineClient.OnPlane += HandlePlane;
            onlineClient.OnZone += HandleZone;
            onlineClient.OnLootSpawned += HandleLootSpawned;
            onlineClient.OnLootTaken += HandleLootTaken;
            onlineClient.OnPlayerMoved += HandlePlayerMoved;
            onlineClient.OnPlayerHit += HandlePlayerHit;
            onlineClient.OnPlayerDied += HandlePlayerDied;
            onlineClient.OnMatchEnded += HandleMatchEnded;
            onlineClient.OnAnnouncement += HandleAnnouncement;
            onlineClient.OnError += HandleError;
        }

        if (parachuteController != null)
        {
            parachuteController.OnLanded += HandleLanded;
        }

        if (localHealth != null)
        {
            localHealth.OnDied += HandleLocalDeath;
        }

        // The local player starts hidden/disabled until a match begins.
        SetLocalPlayerControl(false);
    }

    private void OnDestroy()
    {
        if (onlineClient != null)
        {
            onlineClient.OnJoined -= HandleJoined;
            onlineClient.OnRoster -= HandleRoster;
            onlineClient.OnPlane -= HandlePlane;
            onlineClient.OnZone -= HandleZone;
            onlineClient.OnLootSpawned -= HandleLootSpawned;
            onlineClient.OnLootTaken -= HandleLootTaken;
            onlineClient.OnPlayerMoved -= HandlePlayerMoved;
            onlineClient.OnPlayerHit -= HandlePlayerHit;
            onlineClient.OnPlayerDied -= HandlePlayerDied;
            onlineClient.OnMatchEnded -= HandleMatchEnded;
            onlineClient.OnAnnouncement -= HandleAnnouncement;
            onlineClient.OnError -= HandleError;
        }
    }

    private void Update()
    {
        // --- Tempo esgotado conectando: não deixa o jogador preso na tela
        // azul sem explicação; o HUD mostra o erro e o botão de voltar.
        if (Phase == MatchPhase.Connecting && Time.time - connectingSince > connectTimeoutSeconds)
        {
            Phase = MatchPhase.Idle;
            LastError = "Não foi possível conectar ao servidor. Tente de novo.";
            onlineClient?.Disconnect();
        }

        // --- Plane flight ---
        if (planeActive && planeObject != null)
        {
            planeElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(planeElapsed / Mathf.Max(1f, planeTotalDuration));
            planeObject.transform.position = Vector3.Lerp(planeFrom, planeTo, t);
            planeObject.transform.LookAt(planeTo);

            // Keep the local player glued to the plane until they drop.
            if (localPlayer != null && Phase == MatchPhase.Plane)
            {
                localPlayer.transform.position = planeObject.transform.position;
            }

            if (t >= 1f)
            {
                // Plane left the map: force the drop.
                DropFromPlane();
            }
        }

        // --- Drop / loot / vehicle keys (PC) ---
        if (Phase == MatchPhase.Plane && Input.GetKeyDown(KeyCode.F))
        {
            DropFromPlane();
        }

        if (Phase == MatchPhase.Playing)
        {
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (currentVehicle != null)
                {
                    ExitVehicle();
                }
                else if (lootManager != null && lootManager.TryPickupNearest())
                {
                    // Loot picked up (server notified inside LootManager).
                }
                else
                {
                    TryEnterNearbyVehicle();
                }
            }

            // Send our position to the server (throttled inside SendMove).
            if (onlineClient != null && localPlayer != null)
            {
                onlineClient.SendMove(localPlayer.transform.position, localPlayer.transform.eulerAngles.y);
            }
        }
    }

    // --- Match flow ------------------------------------------------------------

    /// <summary>Starts an online match: creates it via REST, then joins via WS.
    /// Called by UIManager when the player presses Play (Solo/Duo/Squad).</summary>
    public void StartOnlineMatch(string mode)
    {
        if (apiClient == null || onlineClient == null)
        {
            Debug.LogError("[MatchManager] ApiClient ou OnlineGameClient não configurado.");
            return;
        }

        if (Phase != MatchPhase.Idle && Phase != MatchPhase.Ended)
        {
            Debug.LogWarning("[MatchManager] Já existe uma partida em andamento.");
            return;
        }

        Phase = MatchPhase.Connecting;
        LastError = null;
        connectingSince = Time.time;
        uiManager?.ShowStatus("Criando partida...");

        apiClient.CreateMatch(mode, (matchId, error) =>
        {
            if (error != null)
            {
                Phase = MatchPhase.Idle;
                LastError = "Falha ao criar partida: " + error;
                uiManager?.ShowStatus("Falha ao criar partida: " + error);
                return;
            }

            CurrentMatchId = matchId;
            LocalPlayerId = apiClient.LastProfile != null ? apiClient.LastProfile.IdString : null;
            onlineClient.SetLocalPlayerId(LocalPlayerId);

            uiManager?.ShowStatus("Conectando ao servidor...");
            if (!onlineClient.IsConnected)
            {
                onlineClient.Connect(apiClient.Token);
                onlineClient.OnConnected += OnWsConnectedJoinMatch;
            }
            else
            {
                onlineClient.JoinMatch(matchId);
            }
        });
    }

    private void OnWsConnectedJoinMatch()
    {
        onlineClient.OnConnected -= OnWsConnectedJoinMatch;
        if (!string.IsNullOrEmpty(CurrentMatchId))
        {
            onlineClient.JoinMatch(CurrentMatchId);
        }
    }

    /// <summary>Leaves the current match and returns to the lobby.</summary>
    public void LeaveMatch()
    {
        onlineClient?.Disconnect();
        ClearRemotePlayers();
        planeActive = false;
        if (planeObject != null) planeObject.SetActive(false);
        Phase = MatchPhase.Idle;
        CurrentMatchId = null;
        SetLocalPlayerControl(false);
        uiManager?.ShowLobby();
    }

    // --- Server event handlers ---------------------------------------------------

    private void HandleJoined(MatchJoinedDto dto)
    {
        if (dto == null) return;
        LastError = null;
        CurrentMatchId = dto.MatchIdString;
        uiManager?.ShowStatus("Entrou na partida! Aguardando o avião...");
    }

    private void HandleRoster(RosterDto dto)
    {
        if (dto == null) return;
        SpawnRoster(dto.players);
        int total = dto.players != null ? dto.players.Length : 0;
        SetAliveCount(total);
    }

    private void HandlePlane(PlaneDto dto)
    {
        if (dto == null) return;
        Phase = MatchPhase.Plane;

        planeFrom = dto.From3;
        planeTo = dto.To3;
        if (planeFrom == Vector3.zero && planeTo == Vector3.zero)
        {
            // Server sent no path: default crossing over the map.
            planeFrom = new Vector3(-350f, planeAltitude, -350f);
            planeTo = new Vector3(350f, planeAltitude, 350f);
        }
        planeFrom.y = planeAltitude;
        planeTo.y = planeAltitude;
        planeTotalDuration = planeDuration;
        planeElapsed = 0f;
        planeActive = true;

        if (planeObject != null)
        {
            planeObject.SetActive(true);
            planeObject.transform.position = planeFrom;
        }

        if (localPlayer != null)
        {
            localPlayer.transform.position = planeFrom;
            localPlayer.SetActive(true);
        }
        SetLocalPlayerControl(false);
        uiManager?.ShowPlanePrompt("Pressione F para pular do avião!");
    }

    /// <summary>Player jumps out of the plane (F key, mobile button, or plane end).</summary>
    public void DropFromPlane()
    {
        if (Phase != MatchPhase.Plane) return;

        Phase = MatchPhase.Falling;
        planeActive = false;
        if (planeObject != null) planeObject.SetActive(false);

        uiManager?.HidePlanePrompt();

        if (localPlayer != null)
        {
            onlineClient?.SendDrop(localPlayer.transform.position.x, localPlayer.transform.position.z);
            onlineClient?.SendMove(localPlayer.transform.position, localPlayer.transform.eulerAngles.y, true);
        }

        if (parachuteController != null)
        {
            parachuteController.BeginDrop(localPlayer != null ? localPlayer.transform.position : planeFrom);
        }
        else
        {
            // No parachute controller: land immediately at the drop point.
            HandleLanded();
        }
    }

    private void HandleLanded()
    {
        if (Phase != MatchPhase.Falling) return;
        Phase = MatchPhase.Playing;
        SetLocalPlayerControl(true);
        uiManager?.ShowHUD();
        hud?.SetVerified(apiClient != null && apiClient.LastProfile != null && apiClient.LastProfile.verified);
    }

    private void HandleZone(ZoneDto dto)
    {
        if (dto == null || zoneController == null) return;
        zoneController.ApplyServerZone(dto.cx, dto.cz, dto.radius, dto.phase);
        hud?.SetZoneInfo(dto.radius, dto.phase);
    }

    private void HandleLootSpawned(LootSpawnedDto dto)
    {
        if (dto == null || lootManager == null) return;
        lootManager.SpawnLoot(dto);
    }

    private void HandleLootTaken(LootTakenDto dto)
    {
        if (dto == null) return;
        // O servidor confirma o loot: arma equipada, vida e munição.
        if (!string.IsNullOrEmpty(dto.weapon) && localWeapon != null)
        {
            localWeapon.EquipWeapon(dto.weapon);
        }
        if (dto.effect == "ammo" && localWeapon != null)
        {
            localWeapon.AddReserveAmmo(30);
        }
        if (localHealth != null)
        {
            localHealth.SetHealth(dto.hp);
        }
        hud?.ShowLootPrompt("Loot: " + dto.effect);
    }

    private void HandlePlayerMoved(PlayerMovedDto dto)
    {
        if (dto == null) return;
        if (dto.id == LocalPlayerId) return; // ignore our own echo
        if (remotePlayers.TryGetValue(dto.id, out NetworkPlayer net))
        {
            net.ApplyRemotePosition(new Vector3(dto.x, dto.y, dto.z), dto.rotY);
        }
    }

    private void HandlePlayerHit(PlayerHitDto dto)
    {
        if (dto == null) return;

        if (dto.targetId == LocalPlayerId)
        {
            // We were hit: server tells us our new HP.
            if (localHealth != null)
            {
                int damage = Mathf.Max(0, localHealth.currentHealth - dto.hp);
                if (damage > 0)
                {
                    localHealth.TakeDamage(damage);
                }
                else
                {
                    localHealth.Heal(dto.hp - localHealth.currentHealth);
                }
            }
            return;
        }

        if (remotePlayers.TryGetValue(dto.targetId, out NetworkPlayer net))
        {
            net.SetHealth(dto.hp);
        }
    }

    private void HandlePlayerDied(PlayerDiedDto dto)
    {
        if (dto == null) return;

        if (dto.id == LocalPlayerId)
        {
            // Server says we died.
            if (localHealth != null && !localHealth.IsDead)
            {
                localHealth.TakeDamage(localHealth.currentHealth);
            }
            return;
        }

        if (remotePlayers.TryGetValue(dto.id, out NetworkPlayer net))
        {
            net.Die();
            Destroy(net.gameObject, 5f);
            remotePlayers.Remove(dto.id);
        }

        SetAliveCount(Mathf.Max(0, AliveCount - 1));

        if (dto.killerId == LocalPlayerId)
        {
            KillCount++;
            OnKillChanged?.Invoke(KillCount);
            hud?.AddKillFeed("Você eliminou " + dto.id);
        }
    }

    private void HandleMatchEnded(MatchEndedDto dto)
    {
        if (dto == null) return;
        Phase = MatchPhase.Ended;
        LastMatchResult = dto;
        OnMatchEndedUI?.Invoke(dto);
        planeActive = false;
        SetLocalPlayerControl(false);
        onlineClient?.Disconnect();
        uiManager?.ShowEndScreen(dto.placement, dto.xpEarned, dto.rankPointsDelta, KillCount);
    }

    private void HandleAnnouncement(string message)
    {
        uiManager?.ShowAnnouncement(message);
    }

    private void HandleError(string error)
    {
        uiManager?.ShowStatus("Erro: " + error);
    }

    private void HandleLocalDeath()
    {
        // Local HP reached 0 (zone damage or server-confirmed hit).
        // The server sends player:died + match:ended; the end screen comes from there.
        // If we are offline (should not happen here), fall back to GameManager.
        if (Phase == MatchPhase.Playing)
        {
            SetLocalPlayerControl(false);
        }
    }

    // --- Roster -------------------------------------------------------------------

    private void SpawnRoster(RosterPlayer[] players)
    {
        if (players == null) return;

        foreach (RosterPlayer entry in players)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
            if (entry.id == LocalPlayerId) continue;
            if (remotePlayers.ContainsKey(entry.id)) continue;

            NetworkPlayer net = SpawnRemotePlayer(entry);
            if (net != null)
            {
                remotePlayers[entry.id] = net;
            }
        }

        // Bots do servidor: o servidor os move como NetworkPlayers remotos
        // quando envia player:moved para os ids deles (criados sob demanda
        // em HandlePlayerMoved).
    }

    private NetworkPlayer SpawnRemotePlayer(RosterPlayer entry)
    {
        GameObject instance;
        if (remotePlayerPrefab != null)
        {
            instance = Instantiate(remotePlayerPrefab, Vector3.zero, Quaternion.identity,
                remotePlayersRoot);
        }
        else
        {
            // Fallback: primitive capsule so the roster is visible even without a prefab.
            instance = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            instance.name = "RemotePlayer_" + entry.Username;
            var bodyRenderer = instance.GetComponent<Renderer>();
            if (bodyRenderer != null)
            {
                bodyRenderer.material.color = entry.Bot ? Color.gray : new Color(0.9f, 0.3f, 0.3f);
            }
            Destroy(instance.GetComponent<Collider>());
        }

        instance.name = "RemotePlayer_" + entry.Username;
        NetworkPlayer net = instance.GetComponent<NetworkPlayer>();
        if (net == null)
        {
            net = instance.AddComponent<NetworkPlayer>();
        }
        net.Initialize(entry.id, entry.Username, false, entry.Bot);
        return net;
    }

    private void ClearRemotePlayers()
    {
        foreach (var kv in remotePlayers)
        {
            if (kv.Value != null) Destroy(kv.Value.gameObject);
        }
        remotePlayers.Clear();
    }

    private void SetAliveCount(int count)
    {
        AliveCount = count;
        OnAliveChanged?.Invoke(AliveCount);
        hud?.SetAliveCount(AliveCount);
    }

    // --- Vehicles -------------------------------------------------------------------

    private void TryEnterNearbyVehicle()
    {
        if (localPlayer == null) return;
        VehicleController nearest = null;
        float nearestDistance = 4f;
        foreach (VehicleController vehicle in FindObjectsOfType<VehicleController>())
        {
            float d = Vector3.Distance(localPlayer.transform.position, vehicle.transform.position);
            if (d < nearestDistance)
            {
                nearest = vehicle;
                nearestDistance = d;
            }
        }

        if (nearest != null)
        {
            EnterVehicle(nearest);
        }
    }

    public void EnterVehicle(VehicleController vehicle)
    {
        if (vehicle == null || currentVehicle != null) return;
        currentVehicle = vehicle;
        vehicle.EnterVehicle(localPlayer.transform);
        onlineClient?.SendEnterVehicle(vehicle.VehicleId);
        SetLocalPlayerControl(false);
        hud?.ShowVehiclePrompt("Dirigindo — WASD para mover, E para sair");
    }

    public void ExitVehicle()
    {
        if (currentVehicle == null) return;
        currentVehicle.ExitVehicle(localPlayer.transform);
        onlineClient?.SendExitVehicle();
        currentVehicle = null;
        SetLocalPlayerControl(true);
        hud?.HideVehiclePrompt();
    }

    public bool IsDriving => currentVehicle != null;

    // --- Helpers ----------------------------------------------------------------------

    private void SetLocalPlayerControl(bool enabled)
    {
        if (localController != null) localController.enabled = enabled;
        if (localWeapon != null) localWeapon.enabled = enabled;
        if (cameraController != null && enabled)
        {
            cameraController.enabled = true;
        }
    }
}
