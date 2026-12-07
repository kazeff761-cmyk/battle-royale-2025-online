using System;
using System.Collections.Generic;
using System.Text;
using NativeWebSocket;
using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — OnlineGameClient (plain WebSocket, NO Socket.IO)
// Transport: NativeWebSocket (com.endel.nativewebsocket 1.1.5).
// The backend speaks PLAIN WebSocket JSON at {serverUrl ws}/ws?token=JWT.
// Do NOT add Socket.IO / Engine.IO here — the backend does not speak it.
//
// Wire protocol (JSON {type, ...}):
//   Client -> server: join {matchId}, move {x,y,z,rotY}, shoot {targetId,weaponId},
//                     loot {lootId}, drop {x,z}, enterVehicle {vehicleId},
//                     exitVehicle, ping.
//   Server -> client: match:joined, roster, plane {from,to}, zone {cx,cz,radius,phase},
//                     loot:spawned, player:moved, player:shot, player:hit {targetId,hp},
//                     player:died, match:ended {placement,xpEarned,rankPointsDelta},
//                     announcement, error.
//
// Threading: NativeWebSocket delivers messages during DispatchMessageQueue()
// (called from Update, i.e. the main thread). Incoming JSON is queued and
// parsed in Update as an extra safety net, so every event fires on the
// Unity main thread and handlers may touch GameObjects freely.
// ============================================================================

[Serializable]
public class RosterPlayer
{
    public string id;
    public string name;
    public bool isBot;
    public bool alive;
    public float x;
    public float z;
    public int hp;
    public string Username => name;
    public bool Bot => isBot;
}

[Serializable]
public class MatchJoinedDto
{
    public int matchId;
    public string mode;
    public string status;
    public string MatchIdString => matchId.ToString();
}

[Serializable]
public class RosterDto
{
    public RosterPlayer[] players;
}

[Serializable]
public class PlanePoint
{
    public float x;
    public float z;
}

[Serializable]
public class PlaneDto
{
    public PlanePoint from;
    public PlanePoint to;
    public Vector3 From3 => from != null ? new Vector3(from.x, 120f, from.z) : Vector3.zero;
    public Vector3 To3 => to != null ? new Vector3(to.x, 120f, to.z) : Vector3.zero;
}

[Serializable]
public class ZoneDto
{
    public float cx;
    public float cz;
    public float radius;
    public int phase;
    public int secondsToShrink;
}

[Serializable]
public class LootItem
{
    public string lootId;
    public string kind; // "weapon" | "armor" | "medkit" | "ammo"
    public string weapon; // id da arma quando kind == "weapon" (ex.: "rifle")
    public float x;
    public float z;
    public Vector3 Position => new Vector3(x, 0f, z);
    public string WeaponId => weapon;
}

[Serializable]
public class LootSpawnedDto
{
    public LootItem[] loot;
}

[Serializable]
public class LootTakenDto
{
    public string lootId;
    public string effect; // "weapon:rifle" | "medkit" | "armor" | "ammo"
    public int hp;
    public string weapon; // arma atual do jogador após pegar o loot
}

[Serializable]
public class PlayerMovedDto
{
    public string id;
    public float x;
    public float y;
    public float z;
    public float rotY;
}

[Serializable]
public class PlayerShotDto
{
    public string shooterId;
    public string targetId;
    public string weaponId;
    public bool hit;
}

[Serializable]
public class PlayerHitDto
{
    public string targetId;
    public int hp;
    public int damage;
    public int armor;
}

[Serializable]
public class PlayerDiedDto
{
    public string id;
    public string killerId;
    public string weaponId;
}

[Serializable]
public class MatchEndedDto
{
    public int placement;
    public int xpEarned;
    public int rankPointsDelta;
    public int kills;
    public int diamondsEarned;
}

[Serializable]
public class AnnouncementDto
{
    public string message;
}

[Serializable]
public class ErrorDto
{
    public string error;
    public string message;
    public string Message => !string.IsNullOrEmpty(message) ? message : error;
}

public class OnlineGameClient : MonoBehaviour
{
    [Header("Backend")]
    [Tooltip("Base HTTP(S) do backend. O endereço ws:// ou wss:// é derivado daqui. Ex.: https://seu-backend.onrender.com")]
    public string serverUrl = "http://localhost:3000";

    [Header("Rede")]
    [Tooltip("Movimentos por segundo enviados ao servidor (limite 10/s).")]
    public float moveSendRate = 10f;
    [Tooltip("Tenta reconectar uma vez se a conexão cair sem ser um Disconnect() intencional.")]
    public bool autoReconnectOnce = true;

    // --- Events (all fired on the main thread) ---------------------------------
    public event Action OnConnected;
    public event Action<string> OnDisconnected;      // reason
    public event Action<MatchJoinedDto> OnJoined;
    public event Action<RosterDto> OnRoster;
    public event Action<PlaneDto> OnPlane;
    public event Action<ZoneDto> OnZone;
    public event Action<LootSpawnedDto> OnLootSpawned;
    public event Action<LootTakenDto> OnLootTaken;
    public event Action<PlayerMovedDto> OnPlayerMoved;
    public event Action<PlayerShotDto> OnPlayerShot;
    public event Action<PlayerHitDto> OnPlayerHit;
    public event Action<PlayerDiedDto> OnPlayerDied;
    public event Action<MatchEndedDto> OnMatchEnded;
    public event Action<string> OnAnnouncement;
    public event Action<string> OnError;
    public event Action<string> OnStatusChanged;     // human-readable status line

    public bool IsConnected => websocket != null && websocket.State == WebSocketState.Open;
    public bool IsConnecting { get; private set; }
    public string CurrentMatchId { get; private set; }
    public string LocalPlayerId { get; private set; }

    private WebSocket websocket;
    private string token;
    private string pendingMatchId;
    private bool intentionalDisconnect;
    private bool reconnectAttempted;
    private bool wasOpen; // true between OnOpen and OnClose (State is already Closed inside OnClose)
    private float reconnectAtTime = -1f;
    private float lastMoveSendTime;
    private readonly Queue<string> incomingQueue = new Queue<string>();

    private void Update()
    {
        if (websocket != null)
        {
            websocket.DispatchMessageQueue();
        }

        // Drain the incoming queue on the main thread.
        while (true)
        {
            string message;
            lock (incomingQueue)
            {
                if (incomingQueue.Count == 0) break;
                message = incomingQueue.Dequeue();
            }
            HandleMessage(message);
        }

        // Single auto-reconnect, 2s after an unexpected close.
        if (reconnectAtTime > 0f && Time.time >= reconnectAtTime)
        {
            reconnectAtTime = -1f;
            if (!intentionalDisconnect && !string.IsNullOrEmpty(token))
            {
                OnStatusChanged?.Invoke("Reconectando ao servidor...");
                Connect(token);
            }
        }
    }

    private void OnDestroy()
    {
        Disconnect();
    }

    // --- Connection ------------------------------------------------------------

    /// <summary>Connects to {ws}/ws?token=JWT. Token comes from ApiClient after login.</summary>
    public void Connect(string jwtToken)
    {
        if (IsConnecting || IsConnected)
        {
            return;
        }

        if (string.IsNullOrEmpty(jwtToken))
        {
            OnError?.Invoke("Faça login para conectar.");
            return;
        }

        token = jwtToken;
        intentionalDisconnect = false;
        IsConnecting = true;

        string wsBase = DeriveWsUrl(serverUrl);
        string url = wsBase + "/ws?token=" + Uri.EscapeDataString(jwtToken);

        websocket = new WebSocket(url);

        websocket.OnOpen += () =>
        {
            IsConnecting = false;
            wasOpen = true;
            reconnectAttempted = false;
            OnStatusChanged?.Invoke("Conectado ao servidor.");
            OnConnected?.Invoke();
            // Re-join the match we were in, if any (auto-reconnect path).
            if (!string.IsNullOrEmpty(pendingMatchId))
            {
                JoinMatch(pendingMatchId);
            }
        };

        websocket.OnMessage += (byte[] data) =>
        {
            string text = Encoding.UTF8.GetString(data);
            lock (incomingQueue)
            {
                incomingQueue.Enqueue(text);
            }
        };

        websocket.OnError += (string errorMessage) =>
        {
            IsConnecting = false;
            OnStatusChanged?.Invoke("Erro de rede: " + errorMessage);
            OnError?.Invoke("Erro de rede: " + errorMessage);
        };

        websocket.OnClose += (WebSocketCloseCode code) =>
        {
            // NOTE: websocket.State is already Closed here, so IsConnected is
            // false — use the wasOpen flag captured at OnOpen instead.
            bool wasConnected = wasOpen;
            wasOpen = false;
            IsConnecting = false;
            websocket = null;
            OnStatusChanged?.Invoke("Desconectado (" + code + ").");
            OnDisconnected?.Invoke(code.ToString());
            if (!intentionalDisconnect && wasConnected && autoReconnectOnce && !reconnectAttempted)
            {
                reconnectAttempted = true;
                reconnectAtTime = Time.time + 2f;
            }
        };

        // Fire-and-forget: completion is reported through OnOpen / OnError.
        _ = websocket.Connect();
    }

    /// <summary>Closes the connection intentionally (no auto-reconnect).</summary>
    public void Disconnect()
    {
        intentionalDisconnect = true;
        wasOpen = false;
        reconnectAtTime = -1f;
        pendingMatchId = null;
        CurrentMatchId = null;
        if (websocket != null)
        {
            _ = websocket.Close();
            websocket = null;
        }
        IsConnecting = false;
    }

    public void SetServerUrl(string url)
    {
        serverUrl = url;
    }

    public void SetLocalPlayerId(string playerId)
    {
        LocalPlayerId = playerId;
    }

    private static string DeriveWsUrl(string httpUrl)
    {
        if (string.IsNullOrEmpty(httpUrl)) return "ws://localhost:3000";
        string url = httpUrl.TrimEnd('/');
        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return "wss://" + url.Substring("https://".Length);
        }
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return "ws://" + url.Substring("http://".Length);
        }
        return url;
    }

    // --- Outgoing messages -------------------------------------------------------

    public void JoinMatch(string matchId)
    {
        if (string.IsNullOrEmpty(matchId)) return;
        CurrentMatchId = matchId;
        pendingMatchId = matchId;
        SendJson(new Dictionary<string, object>
        {
            { "type", "join" },
            { "matchId", matchId }
        });
    }

    /// <summary>Sends the local player's position. Throttled to moveSendRate/s.
    /// Call every frame from MatchManager; only every 1/rate seconds a packet
    /// actually goes out. Set force=true to send immediately (e.g. on drop).</summary>
    public void SendMove(Vector3 position, float rotY, bool force = false)
    {
        if (!force && Time.time - lastMoveSendTime < 1f / Mathf.Max(1f, moveSendRate))
        {
            return;
        }
        lastMoveSendTime = Time.time;
        SendJson(new Dictionary<string, object>
        {
            { "type", "move" },
            { "x", position.x },
            { "y", position.y },
            { "z", position.z },
            { "rotY", rotY }
        });
    }

    public void SendShoot(string targetId, string weaponId)
    {
        SendJson(new Dictionary<string, object>
        {
            { "type", "shoot" },
            { "targetId", targetId ?? string.Empty },
            { "weaponId", weaponId ?? string.Empty }
        });
    }

    public void SendLoot(string lootId)
    {
        SendJson(new Dictionary<string, object>
        {
            { "type", "loot" },
            { "lootId", lootId ?? string.Empty }
        });
    }

    /// <summary>Player jumps out of the plane at world x,z (y is computed server-side).</summary>
    public void SendDrop(float x, float z)
    {
        SendJson(new Dictionary<string, object>
        {
            { "type", "drop" },
            { "x", x },
            { "z", z }
        });
    }

    public void SendEnterVehicle(string vehicleId)
    {
        SendJson(new Dictionary<string, object>
        {
            { "type", "enterVehicle" },
            { "vehicleId", vehicleId ?? string.Empty }
        });
    }

    public void SendExitVehicle()
    {
        SendJson(new Dictionary<string, object> { { "type", "exitVehicle" } });
    }

    public void SendPing()
    {
        SendJson(new Dictionary<string, object> { { "type", "ping" } });
    }

    private void SendJson(Dictionary<string, object> payload)
    {
        if (!IsConnected || websocket == null)
        {
            return;
        }

        string json = MiniJson.Serialize(payload);
        _ = websocket.SendText(json);
    }

    // --- Incoming messages ---------------------------------------------------------

    private void HandleMessage(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return;
        }

        string type = MiniJson.GetString(json, "type");
        if (string.IsNullOrEmpty(type))
        {
            Debug.LogWarning("[OnlineGameClient] Mensagem sem 'type': " + json);
            return;
        }

        try
        {
            switch (type)
            {
                case "match:joined":
                    OnJoined?.Invoke(JsonUtility.FromJson<MatchJoinedDto>(json));
                    break;
                case "roster":
                    OnRoster?.Invoke(JsonUtility.FromJson<RosterDto>(json));
                    break;
                case "plane":
                    OnPlane?.Invoke(JsonUtility.FromJson<PlaneDto>(json));
                    break;
                case "zone":
                    OnZone?.Invoke(JsonUtility.FromJson<ZoneDto>(json));
                    break;
                case "loot:spawned":
                    OnLootSpawned?.Invoke(JsonUtility.FromJson<LootSpawnedDto>(json));
                    break;
                case "loot:taken":
                    OnLootTaken?.Invoke(JsonUtility.FromJson<LootTakenDto>(json));
                    break;
                case "player:moved":
                    OnPlayerMoved?.Invoke(JsonUtility.FromJson<PlayerMovedDto>(json));
                    break;
                case "player:shot":
                    OnPlayerShot?.Invoke(JsonUtility.FromJson<PlayerShotDto>(json));
                    break;
                case "player:hit":
                    OnPlayerHit?.Invoke(JsonUtility.FromJson<PlayerHitDto>(json));
                    break;
                case "player:died":
                    OnPlayerDied?.Invoke(JsonUtility.FromJson<PlayerDiedDto>(json));
                    break;
                case "match:ended":
                    OnMatchEnded?.Invoke(JsonUtility.FromJson<MatchEndedDto>(json));
                    break;
                case "announcement":
                    OnAnnouncement?.Invoke(JsonUtility.FromJson<AnnouncementDto>(json).message);
                    break;
                case "error":
                    OnError?.Invoke(JsonUtility.FromJson<ErrorDto>(json).Message);
                    break;
                default:
                    Debug.LogWarning("[OnlineGameClient] Tipo de mensagem desconhecido: " + type);
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[OnlineGameClient] Falha ao interpretar mensagem '" + type + "': " + ex.Message);
        }
    }
}
