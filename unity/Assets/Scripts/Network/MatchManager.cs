// MatchManager — estado da partida online.
// Fases: Idle / Connecting / Plane / Falling / Playing / Ended.
// Se nao conectar em connectTimeoutSeconds (25s): volta para Idle e
// LastError explica o problema — nunca tela azul sem explicacao.
// Validacao local minima: nao atira se estiver morto.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RemotePlayer
{
    public string id;
    public string username;
    public Vector3 position;
    public float hp = 100f;
    public bool alive = true;
    public int teamId;
    public NetworkPlayer view;
}

public class MatchManager : MonoBehaviour
{
    public enum Phase { Idle, Connecting, Plane, Falling, Playing, Ended }

    public ApiClient api;
    public OnlineGameClient net;
    public BRGameBootstrap bootstrap;

    public Phase CurrentPhase { get; private set; }
    public string LastError { get; private set; }
    public float connectTimeoutSeconds = 25f;
    public string MatchId { get; private set; }
    public string Mode { get; private set; }

    public List<RemotePlayer> players = new List<RemotePlayer>();
    public int AliveCount { get; private set; }
    public int Kills { get; private set; }
    public float ZoneX { get; private set; }
    public float ZoneZ { get; private set; }
    public float ZoneRadius { get; private set; }
    public string LocalPlayerId { get; set; }
    public bool LocalAlive { get; private set; }
    public MatchResultDto LastMatchResult { get; private set; }

    public event Action OnMatchEndedUI;

    Coroutine timeoutRoutine;
    bool subscribed;

    void Awake()
    {
        CurrentPhase = Phase.Idle;
        LocalAlive = true;
    }

    void Subscribe()
    {
        if (subscribed || net == null) return;
        subscribed = true;
        net.OnConnectedEvent += HandleConnected;
        net.OnMatchState += HandleMatchState;
        net.OnPlayerJoined += HandlePlayerJoined;
        net.OnPlayerLeft += HandlePlayerLeft;
        net.OnPlayerDied += HandlePlayerDied;
        net.OnZoneUpdate += HandleZoneUpdate;
        net.OnMatchEnded += HandleMatchEnded;
        net.OnErrorEvent += HandleNetError;
    }

    void OnDestroy()
    {
        if (!subscribed || net == null) return;
        net.OnConnectedEvent -= HandleConnected;
        net.OnMatchState -= HandleMatchState;
        net.OnPlayerJoined -= HandlePlayerJoined;
        net.OnPlayerLeft -= HandlePlayerLeft;
        net.OnPlayerDied -= HandlePlayerDied;
        net.OnZoneUpdate -= HandleZoneUpdate;
        net.OnMatchEnded -= HandleMatchEnded;
        net.OnErrorEvent -= HandleNetError;
    }

    public void StartOnlineMatch(string mode)
    {
        if (CurrentPhase == Phase.Connecting || CurrentPhase == Phase.Playing ||
            CurrentPhase == Phase.Plane || CurrentPhase == Phase.Falling)
            return;
        Mode = string.IsNullOrEmpty(mode) ? "solo" : mode.ToLowerInvariant();
        LastError = null;
        LastMatchResult = null;
        Kills = 0;
        LocalAlive = true;
        CurrentPhase = Phase.Connecting;
        Subscribe();
        if (api == null || net == null)
        {
            FailConnect("Servidor indisponível. Tente de novo.");
            return;
        }
        if (timeoutRoutine != null) StopCoroutine(timeoutRoutine);
        timeoutRoutine = StartCoroutine(ConnectTimeout());
        api.CreateMatch(Mode, (matchId, err) =>
        {
            if (!string.IsNullOrEmpty(err))
            {
                FailConnect(err);
                return;
            }
            MatchId = matchId;
            net.Token = api.Token;
            net.serverUrl = api.serverUrl;
            net.Connect(matchId);
        });
    }

    IEnumerator ConnectTimeout()
    {
        yield return new WaitForSeconds(connectTimeoutSeconds);
        if (CurrentPhase == Phase.Connecting)
            FailConnect("Não foi possível conectar ao servidor. Tente de novo.");
    }

    void FailConnect(string message)
    {
        if (timeoutRoutine != null) { StopCoroutine(timeoutRoutine); timeoutRoutine = null; }
        LastError = message;
        CurrentPhase = Phase.Idle;
        MatchId = null;
        if (net != null) net.Disconnect();
    }

    public void LeaveMatch()
    {
        if (timeoutRoutine != null) { StopCoroutine(timeoutRoutine); timeoutRoutine = null; }
        if (net != null)
        {
            try { net.SendLeave(); } catch { }
            net.Disconnect();
        }
        ClearRemoteViews();
        players.Clear();
        CurrentPhase = Phase.Idle;
        MatchId = null;
    }

    // ---- Eventos do servidor ----

    void HandleConnected()
    {
        if (timeoutRoutine != null) { StopCoroutine(timeoutRoutine); timeoutRoutine = null; }
        if (!string.IsNullOrEmpty(MatchId))
            net.SendJoin(MatchId);
        CurrentPhase = Phase.Plane;
    }

    void HandleMatchState(MatchStateDto st)
    {
        if (st == null) return;
        AliveCount = st.alive;
        ZoneX = st.zoneX; ZoneZ = st.zoneZ; ZoneRadius = st.zoneRadius;
        foreach (var ps in st.players)
        {
            var rp = FindPlayer(ps.id);
            if (rp == null)
            {
                rp = new RemotePlayer { id = ps.id, username = ps.username };
                players.Add(rp);
            }
            rp.username = ps.username;
            rp.position = new Vector3(ps.x, ps.y, ps.z);
            rp.hp = ps.hp;
            rp.alive = ps.alive;
            rp.teamId = ps.teamId;
            EnsureView(rp);
        }
        if (!string.IsNullOrEmpty(st.phase))
        {
            if (st.phase == "plane") CurrentPhase = Phase.Plane;
            else if (st.phase == "falling") CurrentPhase = Phase.Falling;
            else if (st.phase == "playing") CurrentPhase = Phase.Playing;
            else if (st.phase == "ended") CurrentPhase = Phase.Ended;
        }
    }

    void HandlePlayerJoined(RemotePlayerState ps)
    {
        if (ps == null) return;
        var rp = FindPlayer(ps.id);
        if (rp == null)
        {
            rp = new RemotePlayer { id = ps.id, username = ps.username };
            players.Add(rp);
        }
        rp.position = new Vector3(ps.x, ps.y, ps.z);
        rp.hp = ps.hp;
        rp.alive = ps.alive;
        EnsureView(rp);
    }

    void HandlePlayerLeft(string playerId)
    {
        var rp = FindPlayer(playerId);
        if (rp == null) return;
        if (rp.view != null) Destroy(rp.view.gameObject);
        players.Remove(rp);
    }

    void HandlePlayerDied(string playerId, string killerId)
    {
        var rp = FindPlayer(playerId);
        if (rp != null)
        {
            rp.alive = false;
            if (rp.view != null) rp.view.SetAlive(false);
        }
        if (!string.IsNullOrEmpty(killerId) && killerId == LocalPlayerId)
            Kills++;
    }

    void HandleZoneUpdate(float x, float z, float radius)
    {
        ZoneX = x; ZoneZ = z; ZoneRadius = radius;
    }

    void HandleMatchEnded(MatchResultDto result)
    {
        LastMatchResult = result;
        if (result != null) Kills = result.kills;
        CurrentPhase = Phase.Ended;
        if (OnMatchEndedUI != null) OnMatchEndedUI();
    }

    void HandleNetError(string message)
    {
        if (CurrentPhase == Phase.Connecting)
            FailConnect(message);
        else
            LastError = message;
    }

    // ---- Acoes locais ----

    public void SendLocalMove(Vector3 pos, float rotY)
    {
        if (net == null || !net.Connected) return;
        net.SendMove(pos.x, pos.y, pos.z, rotY);
    }

    public void Shoot(string targetId, int damage)
    {
        if (!LocalAlive) return;
        if (net == null || !net.Connected) return;
        net.SendShoot(targetId, damage);
    }

    public void Jump()
    {
        if (net != null && net.Connected) net.SendJump();
    }

    public void OpenParachute()
    {
        if (net != null && net.Connected) net.SendParachute();
        if (CurrentPhase == Phase.Falling) CurrentPhase = Phase.Playing;
    }

    public void JumpFromPlane()
    {
        if (CurrentPhase == Phase.Plane) CurrentPhase = Phase.Falling;
    }

    public void Loot(string lootId)
    {
        if (net != null && net.Connected) net.SendLoot(lootId);
    }

    public void NotifyLocalDeath()
    {
        LocalAlive = false;
    }

    public void NotifyLocalKill()
    {
        Kills++;
    }

    // ---- Jogadores remotos na cena ----

    RemotePlayer FindPlayer(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var p in players)
            if (p.id == id) return p;
        return null;
    }

    void EnsureView(RemotePlayer rp)
    {
        if (rp == null) return;
        if (rp.view == null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "RemotePlayer_" + rp.username;
            var np = go.AddComponent<NetworkPlayer>();
            np.playerId = rp.id;
            np.Setup(rp.username, ColorForPlayer(rp.id));
            rp.view = np;
        }
        rp.view.SetPosition(rp.position);
        rp.view.SetAlive(rp.alive);
    }

    void ClearRemoteViews()
    {
        foreach (var p in players)
            if (p.view != null) Destroy(p.view.gameObject);
    }

    static Color ColorForPlayer(string id)
    {
        if (string.IsNullOrEmpty(id)) return Color.gray;
        int hash = id.GetHashCode();
        float h = ((hash & 0xFFFF) / 65535f);
        return Color.HSVToRGB(h, 0.7f, 0.9f);
    }
}
