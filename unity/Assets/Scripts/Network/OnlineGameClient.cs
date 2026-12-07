// OnlineGameClient — WebSocket do servidor FF 25 (System.Net.WebSockets).
// URL derivada do serverUrl: https -> wss, /ws?token=...
// Recebe em thread de fundo e despacha na thread principal via fila
// (nunca toca objetos Unity fora da main thread).
// Reconnect NAO automatico: erro aparece na tela.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class RemotePlayerState
{
    public string id;
    public string username;
    public float x;
    public float y;
    public float z;
    public float hp;
    public bool alive;
    public int teamId;
}

public class MatchStateDto
{
    public string phase;
    public List<RemotePlayerState> players = new List<RemotePlayerState>();
    public int alive;
    public float zoneX;
    public float zoneZ;
    public float zoneRadius;
    public List<Vector3> vehicles = new List<Vector3>();
}

public class MatchResultDto
{
    public int placement;
    public int xp;
    public int rankPoints;
    public int diamonds;
    public int kills;
}

public class OnlineGameClient : MonoBehaviour
{
    public string serverUrl = ApiClient.DefaultServerUrl;
    public string Token { get; set; }

    public bool Connected { get; private set; }
    public string LastError { get; private set; }
    public string MatchId { get; private set; }

    public event Action OnConnectedEvent;
    public event Action<MatchStateDto> OnMatchState;
    public event Action<RemotePlayerState> OnPlayerJoined;
    public event Action<string> OnPlayerLeft;
    public event Action<string, string> OnPlayerDied;
    public event Action<float, float, float> OnZoneUpdate;
    public event Action<MatchResultDto> OnMatchEnded;
    public event Action<string> OnErrorEvent;

    ClientWebSocket ws;
    CancellationTokenSource cts;
    readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
    bool disconnecting;

    public string WsUrl
    {
        get
        {
            string baseUrl = (serverUrl ?? ApiClient.DefaultServerUrl).TrimEnd('/');
            string wsBase = baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? "wss://" + baseUrl.Substring("https://".Length)
                : baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    ? "ws://" + baseUrl.Substring("http://".Length)
                    : baseUrl;
            return wsBase + "/ws?token=" + Uri.EscapeDataString(Token ?? "");
        }
    }

    void Update()
    {
        string msg;
        while (incoming.TryDequeue(out msg))
            Dispatch(msg);
    }

    public async void Connect(string matchId)
    {
        MatchId = matchId;
        LastError = null;
        disconnecting = false;
        await ConnectAsync();
    }

    async Task ConnectAsync()
    {
        DisconnectInternal();
        cts = new CancellationTokenSource();
        ws = new ClientWebSocket();
        try
        {
            await ws.ConnectAsync(new Uri(WsUrl), cts.Token);
        }
        catch (Exception e)
        {
            LastError = "Não foi possível conectar ao servidor. Tente de novo.";
            Debug.LogWarning("[FF25] WS connect falhou: " + e.Message);
            // Via fila: o despacho acontece na main thread (Update).
            incoming.Enqueue("__error__:" + LastError);
            return;
        }
        Connected = true;
        incoming.Enqueue("__connected__");
        _ = ReceiveLoopAsync();
    }

    async Task ReceiveLoopAsync()
    {
        var buffer = new byte[16384];
        try
        {
            while (ws != null && ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
            {
                var sb = new StringBuilder();
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token);
                    if (result.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                } while (!result.EndOfMessage);
                if (result.MessageType == WebSocketMessageType.Close) break;
                if (sb.Length > 0) incoming.Enqueue(sb.ToString());
            }
        }
        catch (Exception e)
        {
            if (!disconnecting)
            {
                LastError = "Conexão com o servidor perdida.";
                Debug.LogWarning("[FF25] WS receive falhou: " + e.Message);
                // Via fila: o despacho acontece na main thread (Update).
                incoming.Enqueue("__error__:" + LastError);
            }
        }
        finally
        {
            Connected = false;
        }
    }

    public void Disconnect()
    {
        disconnecting = true;
        DisconnectInternal();
        Connected = false;
        MatchId = null;
    }

    void DisconnectInternal()
    {
        try { if (cts != null) cts.Cancel(); } catch { }
        try
        {
            if (ws != null && (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived))
                ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).Wait(500);
        }
        catch { }
        try { if (ws != null) ws.Dispose(); } catch { }
        ws = null;
        if (cts != null) { cts.Dispose(); cts = null; }
    }

    void OnDestroy()
    {
        disconnecting = true;
        DisconnectInternal();
    }

    // ---- Envio ----

    public void Send(Dictionary<string, object> payload)
    {
        if (ws == null || ws.State != WebSocketState.Open) return;
        string json = MiniJson.Serialize(payload);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            _ = ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[FF25] WS send falhou: " + e.Message);
        }
    }

    Dictionary<string, object> Base(string type)
    {
        var d = new Dictionary<string, object>();
        d["type"] = type;
        return d;
    }

    public void SendJoin(string matchId)
    {
        var d = Base("join");
        d["matchId"] = matchId;
        Send(d);
    }

    public void SendMove(float x, float y, float z, float rotY)
    {
        var d = Base("move");
        d["x"] = x; d["y"] = y; d["z"] = z; d["rotY"] = rotY;
        Send(d);
    }

    public void SendShoot(string targetId, int damage)
    {
        var d = Base("shoot");
        d["targetId"] = targetId;
        d["damage"] = damage;
        Send(d);
    }

    public void SendJump()
    {
        Send(Base("jump"));
    }

    public void SendParachute()
    {
        Send(Base("parachute"));
    }

    public void SendLoot(string lootId)
    {
        var d = Base("loot");
        d["lootId"] = lootId;
        Send(d);
    }

    public void SendLeave()
    {
        Send(Base("leave"));
    }

    // ---- Recebimento (main thread) ----

    void Dispatch(string json)
    {
        // Mensagens internas da fila (sempre despachadas na main thread).
        if (json == "__connected__")
        {
            if (OnConnectedEvent != null) OnConnectedEvent();
            return;
        }
        if (json.StartsWith("__error__:"))
        {
            string errMsg = json.Substring("__error__:".Length);
            if (OnErrorEvent != null) OnErrorEvent(errMsg);
            return;
        }
        Dictionary<string, object> data = null;
        try { data = MiniJson.ParseObject(json); } catch { return; }
        if (data == null) return;
        string type = MiniJson.GetString(data, "type");
        switch (type)
        {
            case "connected":
                break;
            case "match_state":
                if (OnMatchState != null) OnMatchState(ParseMatchState(data));
                break;
            case "player_joined":
                if (OnPlayerJoined != null) OnPlayerJoined(ParsePlayer(MiniJson.GetObject(data, "player") ?? data));
                break;
            case "player_left":
                if (OnPlayerLeft != null) OnPlayerLeft(MiniJson.GetString(data, "playerId"));
                break;
            case "player_died":
                if (OnPlayerDied != null) OnPlayerDied(MiniJson.GetString(data, "playerId"), MiniJson.GetString(data, "killerId"));
                break;
            case "zone_update":
                {
                    var z = MiniJson.GetObject(data, "zone");
                    if (z != null && OnZoneUpdate != null)
                        OnZoneUpdate((float)MiniJson.GetInt(z, "x"), (float)MiniJson.GetInt(z, "z"), (float)MiniJson.GetInt(z, "radius"));
                    break;
                }
            case "match_ended":
                if (OnMatchEnded != null) OnMatchEnded(new MatchResultDto
                {
                    placement = MiniJson.GetInt(data, "placement"),
                    xp = MiniJson.GetInt(data, "xp"),
                    rankPoints = MiniJson.GetInt(data, "rankPoints"),
                    diamonds = MiniJson.GetInt(data, "diamonds"),
                    kills = MiniJson.GetInt(data, "kills")
                });
                break;
            case "error":
                {
                    string msg = MiniJson.GetString(data, "message");
                    if (string.IsNullOrEmpty(msg)) msg = MiniJson.GetString(data, "code");
                    LastError = string.IsNullOrEmpty(msg) ? "Erro do servidor." : msg;
                    if (OnErrorEvent != null) OnErrorEvent(LastError);
                    break;
                }
        }
    }

    static RemotePlayerState ParsePlayer(Dictionary<string, object> d)
    {
        if (d == null) return null;
        return new RemotePlayerState
        {
            id = MiniJson.GetString(d, "id"),
            username = MiniJson.GetString(d, "username"),
            x = (float)MiniJson.GetInt(d, "x"),
            y = (float)MiniJson.GetInt(d, "y"),
            z = (float)MiniJson.GetInt(d, "z"),
            hp = MiniJson.GetInt(d, "hp"),
            alive = MiniJson.GetBool(d, "alive", true),
            teamId = MiniJson.GetInt(d, "teamId")
        };
    }

    static MatchStateDto ParseMatchState(Dictionary<string, object> data)
    {
        var st = new MatchStateDto();
        st.phase = MiniJson.GetString(data, "phase");
        st.alive = MiniJson.GetInt(data, "alive");
        var zone = MiniJson.GetObject(data, "zone");
        if (zone != null)
        {
            st.zoneX = (float)MiniJson.GetInt(zone, "x");
            st.zoneZ = (float)MiniJson.GetInt(zone, "z");
            st.zoneRadius = (float)MiniJson.GetInt(zone, "radius");
        }
        var players = MiniJson.GetArray(data, "players");
        if (players != null)
            foreach (var raw in players)
            {
                var p = ParsePlayer(raw as Dictionary<string, object>);
                if (p != null) st.players.Add(p);
            }
        var vehicles = MiniJson.GetArray(data, "vehicles");
        if (vehicles != null)
            foreach (var raw in vehicles)
            {
                var v = raw as Dictionary<string, object>;
                if (v != null) st.vehicles.Add(new Vector3((float)MiniJson.GetInt(v, "x"), 0f, (float)MiniJson.GetInt(v, "z")));
            }
        return st;
    }
}
