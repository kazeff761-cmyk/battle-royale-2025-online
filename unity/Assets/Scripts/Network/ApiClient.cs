using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — ApiClient (HTTP REST)
// UnityWebRequest JSON client for the backend REST API.
// Base URL: {serverUrl}/api, Bearer token auth.
// Token is stored in PlayerPrefs under key "br2025_token".
//
// CONTRACT (backend): POST /api/auth/register|login {username,password}
//   -> {token, player:{id,username,displayName,role,diamonds,xp,level,rank,
//      rankPoints,verified,banned,inventory,equipped}}
//   GET /api/player/profile ; GET /api/ranking ; GET /api/shop ;
//   POST /api/shop/buy {itemId} ; GET /api/pass ;
//   POST /api/matches/create {mode} -> {matchId} ;
//   GET /api/status {maintenance,announcements,season}.
// Friends (endpoints assumed from the contract — see unity/CHECKS.md):
//   GET /api/friends ; POST /api/friends/request {username} ;
//   POST /api/friends/accept {friendId}.
// NOTE: the DevKit backend in the zip returns "user" instead of "player" in
// auth/profile responses. AuthResponse/ProfileResponse below accept BOTH
// keys, so the client works against either shape.
// ============================================================================

/// <summary>Player profile exactly as the backend returns it (publicPlayer).</summary>
[Serializable]
public class EquippedDto
{
    public string skin;
    public string personagem;
    public string arma;
}

[Serializable]
public class PlayerProfile
{
    public int id;
    public string username;
    public string displayName;
    public string role;
    public int diamonds;
    public int xp;
    public int level;
    public int rankPoints;
    public string rankTier;
    public bool verified;
    public bool banned;
    public string banReason;
    public int kills;
    public int wins;
    public int matches;
    public EquippedDto equipped;
    public string IdString => id.ToString();
    public string Rank => rankTier;
}

[Serializable]
public class AuthResponse
{
    public string token;
    public PlayerProfile player;
    public PlayerProfile user; // DevKit backend shape; accepted as fallback.

    public PlayerProfile Profile => player ?? user;
}

[Serializable]
public class ProfileResponse
{
    public PlayerProfile player;
    public PlayerProfile user; // DevKit backend shape; accepted as fallback.

    public PlayerProfile Profile => player ?? user;
}

[Serializable]
public class RankingEntry
{
    public int rank;
    public string username;
    public string displayName;
    public int rankPoints;
    public string rankTier;
    public int level;
    public int kills;
    public int wins;
    public int matches;
}

[Serializable]
public class RankingResponse
{
    public RankingEntry[] ranking;
    public RankingEntry[] players; // fallback key
    public RankingEntry[] Entries => ranking ?? players;
}

[Serializable]
public class ShopItem
{
    public string id;
    public string name;
    public string description;
    public int price;
    public string type; // "skin" | "weapon" | "emote" | "crate" | ...
    public string currency; // "diamonds" (default)
}

[Serializable]
public class ShopResponse
{
    public ShopItem[] items;
    public ShopItem[] shop; // fallback key
    public ShopItem[] Items => items ?? shop;
}

[Serializable]
public class BuyResponse
{
    public bool ok;
    public string message;
    public PlayerProfile player;
    public PlayerProfile user;
    public PlayerProfile Profile => player ?? user;
}

[Serializable]
public class EquipResponse
{
    public bool ok;
    public EquippedDto equipped;
}

[Serializable]
public class InventoryResponse
{
    public ShopItem[] inventory;
    public EquippedDto equipped;
}

[Serializable]
public class ClaimPassResponse
{
    public bool ok;
    public PassReward reward;
    public PlayerProfile player;
    public PlayerProfile user;
    public PlayerProfile Profile => player ?? user;
}

[Serializable]
public class PassReward
{
    public int level;
    public string type; // "diamonds" | "item"
    public int amount;
    public string itemId;
    public string name;
    public string seasonId; // só nas recompensas do Hall das Temporadas
    public int globalLevel; // nível global (1..90) da recompensa no Hall
}

[Serializable]
public class BattlePassInfo
{
    public int level;
    public int xp;
    public PassReward[] rewards;
    public int[] claimed;
    public int ClaimedCount => claimed != null ? claimed.Length : 0;
    public SeasonPassDto[] seasons; // Hall das Temporadas (2017–2025)
}

/// <summary>Uma temporada do Hall das Temporadas (2017–2025).</summary>
[Serializable]
public class SeasonPassDto
{
    public string id;
    public int year;
    public string name;
    public string theme;
    public int level; // progresso do jogador na temporada (0..10)
    public PassReward[] rewards;
    public int[] claimed;
    public int ClaimedCount => claimed != null ? claimed.Length : 0;

    public bool IsClaimed(int rewardLevel)
    {
        if (claimed == null) return false;
        foreach (int c in claimed) if (c == rewardLevel) return true;
        return false;
    }
}

[Serializable]
public class CreateMatchResponse
{
    public string matchId;
    public string mode;
}

[Serializable]
public class AnnouncementDto
{
    public int id;
    public string message;
    public string createdAt;
}

[Serializable]
public class SeasonDto
{
    public string id;
    public string name;
    public string endsAt;
}

[Serializable]
public class ServerStatus
{
    public bool maintenance;
    public string message;
    public AnnouncementDto[] announcements;
    public SeasonDto season;
    public string SeasonName => season != null ? season.name : string.Empty;
    public string[] AnnouncementTexts
    {
        get
        {
            if (announcements == null) return new string[0];
            var texts = new string[announcements.Length];
            for (int i = 0; i < announcements.Length; i++) texts[i] = announcements[i].message;
            return texts;
        }
    }
}

[Serializable]
public class FriendUser
{
    public int id;
    public string username;
    public string displayName;
}

[Serializable]
public class FriendEntry
{
    public int id; // id da amizade (usado em accept/decline/delete)
    public FriendUser friend;
    public string status; // "pending" | "accepted"
    public string direction; // "incoming" | "outgoing"
    public string createdAt;
    public string Username => friend != null ? friend.username : string.Empty;
    public string DisplayName => friend != null ? friend.displayName : string.Empty;
}

[Serializable]
public class FriendsResponse
{
    public FriendEntry[] friends;
}

public class ApiClient : MonoBehaviour
{
    public const string TokenPlayerPrefsKey = "br2025_token";

    [Header("Backend")]
    [Tooltip("Base URL do backend SEM /api no final. Ex.: https://seu-backend.onrender.com (produção) ou http://localhost:3000 (teste local).")]
    public string serverUrl = "https://battle-royale-2025-online.onrender.com";

    /// <summary>WebSocket base URL derived from serverUrl (http->ws, https->wss).</summary>
    public string WsUrl
    {
        get
        {
            if (string.IsNullOrEmpty(serverUrl)) return "ws://localhost:3000";
            string url = serverUrl.TrimEnd('/');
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
    }

    public string Token { get; private set; }
    public bool IsLoggedIn => !string.IsNullOrEmpty(Token);
    public PlayerProfile LastProfile { get; private set; }

    private void Awake()
    {
        LoadSavedToken();
    }

    // --- Token ---------------------------------------------------------------

    public void LoadSavedToken()
    {
        Token = PlayerPrefs.GetString(TokenPlayerPrefsKey, string.Empty);
        if (string.IsNullOrEmpty(Token)) Token = null;
    }

    public void SetToken(string token)
    {
        Token = token;
        if (string.IsNullOrEmpty(token))
        {
            PlayerPrefs.DeleteKey(TokenPlayerPrefsKey);
        }
        else
        {
            PlayerPrefs.SetString(TokenPlayerPrefsKey, token);
        }
        PlayerPrefs.Save();
    }

    public void Logout()
    {
        SetToken(null);
        LastProfile = null;
    }

    // --- Auth ------------------------------------------------------------------

    /// <summary>Callback: (profile, error). error is null on success.</summary>
    public void Register(string username, string password, Action<PlayerProfile, string> callback)
    {
        StartCoroutine(PostJson<AuthResponse>("/api/auth/register",
            JsonUtility.ToJson(new AuthRequest { username = username, password = password }),
            (response, error) => HandleAuth(response, error, callback)));
    }

    public void Login(string username, string password, Action<PlayerProfile, string> callback)
    {
        StartCoroutine(PostJson<AuthResponse>("/api/auth/login",
            JsonUtility.ToJson(new AuthRequest { username = username, password = password }),
            (response, error) => HandleAuth(response, error, callback)));
    }

    private void HandleAuth(AuthResponse response, string error, Action<PlayerProfile, string> callback)
    {
        if (error != null)
        {
            callback?.Invoke(null, error);
            return;
        }

        if (response == null || string.IsNullOrEmpty(response.token))
        {
            callback?.Invoke(null, "Resposta de login inválida (sem token).");
            return;
        }

        SetToken(response.token);
        LastProfile = response.Profile;
        callback?.Invoke(LastProfile, null);
    }

    // --- Player / ranking / shop / pass / status --------------------------------

    /// <summary>GET /api/player/profile. Accepts {player}, {user} or the
    /// profile fields directly at the top level.</summary>
    public void GetProfile(Action<PlayerProfile, string> callback)
    {
        StartCoroutine(GetRaw("/api/player/profile", (json, error) =>
        {
            if (error != null) { callback?.Invoke(null, error); return; }
            var wrapped = JsonUtility.FromJson<ProfileResponse>(json);
            PlayerProfile profile = wrapped != null ? wrapped.Profile : null;
            if (profile == null || profile.id == 0)
            {
                // Fallback: profile fields directly at top level.
                profile = JsonUtility.FromJson<PlayerProfile>(json);
            }
            if (profile == null || profile.id == 0)
            {
                callback?.Invoke(null, "Perfil inválido.");
                return;
            }
            LastProfile = profile;
            callback?.Invoke(profile, null);
        }));
    }

    public void GetRanking(Action<RankingEntry[], string> callback)
    {
        StartCoroutine(GetJson<RankingResponse>("/api/ranking",
            (r, e) => callback?.Invoke(e == null ? r.Entries : null, e)));
    }

    public void GetShop(Action<ShopItem[], string> callback)
    {
        StartCoroutine(GetJson<ShopResponse>("/api/shop",
            (r, e) => callback?.Invoke(e == null ? r.Items : null, e)));
    }

    public void BuyItem(string itemId, Action<PlayerProfile, string> callback)
    {
        StartCoroutine(PostJson<BuyResponse>("/api/shop/buy",
            JsonUtility.ToJson(new BuyRequest { itemId = itemId }),
            (response, error) =>
            {
                if (error != null) { callback?.Invoke(null, error); return; }
                if (response != null && response.Profile != null)
                {
                    LastProfile = response.Profile;
                    callback?.Invoke(LastProfile, null);
                }
                else
                {
                    // Purchase accepted but no profile returned: refresh it.
                    GetProfile(callback);
                }
            }));
    }

    public void GetPass(Action<BattlePassInfo, string> callback)
    {
        StartCoroutine(GetJson<BattlePassInfo>("/api/pass", callback));
    }

    /// <summary>POST /api/pass/claim {level} — resgata a recompensa do nível.</summary>
    public void ClaimPassReward(int level, Action<PlayerProfile, string> callback)
    {
        ClaimPass(JsonUtility.ToJson(new ClaimPassRequest { level = level }), callback);
    }

    /// <summary>POST /api/pass/claim {seasonId, level} — resgata a recompensa
    /// de um nível de uma temporada do Hall das Temporadas.</summary>
    public void ClaimSeasonPassReward(string seasonId, int level, Action<PlayerProfile, string> callback)
    {
        ClaimPass(JsonUtility.ToJson(new ClaimSeasonPassRequest { seasonId = seasonId, level = level }), callback);
    }

    private void ClaimPass(string json, Action<PlayerProfile, string> callback)
    {
        StartCoroutine(PostJson<ClaimPassResponse>("/api/pass/claim", json,
            (response, error) =>
            {
                if (error != null) { callback?.Invoke(null, error); return; }
                if (response != null && response.Profile != null)
                {
                    LastProfile = response.Profile;
                    callback?.Invoke(LastProfile, null);
                }
                else
                {
                    // Recompensa aceita mas sem perfil: atualiza o perfil.
                    GetProfile(callback);
                }
            }));
    }

    /// <summary>GET /api/player/inventory — itens que o jogador possui + equipados.</summary>
    public void GetInventory(Action<ShopItem[], EquippedDto, string> callback)
    {
        StartCoroutine(GetJson<InventoryResponse>("/api/player/inventory",
            (response, error) =>
            {
                if (error != null) { callback?.Invoke(null, null, error); return; }
                callback?.Invoke(response != null ? response.inventory : null,
                    response != null ? response.equipped : null, null);
            }));
    }

    /// <summary>POST /api/player/equip {itemId, slot} — slot: skin | personagem | arma.</summary>
    public void EquipItem(string itemId, string slot, Action<EquippedDto, string> callback)
    {
        StartCoroutine(PostJson<EquipResponse>("/api/player/equip",
            JsonUtility.ToJson(new EquipRequest { itemId = itemId, slot = slot }),
            (response, error) =>
            {
                if (error != null) { callback?.Invoke(null, error); return; }
                callback?.Invoke(response != null ? response.equipped : null, null);
            }));
    }

    public void CreateMatch(string mode, Action<string, string> callback)
    {
        StartCoroutine(PostJson<CreateMatchResponse>("/api/matches/create",
            JsonUtility.ToJson(new CreateMatchRequest { mode = mode }),
            (response, error) =>
            {
                if (error != null) { callback?.Invoke(null, error); return; }
                if (response == null || string.IsNullOrEmpty(response.matchId))
                {
                    callback?.Invoke(null, "Servidor não devolveu matchId.");
                    return;
                }
                callback?.Invoke(response.matchId, null);
            }));
    }

    public void GetStatus(Action<ServerStatus, string> callback)
    {
        StartCoroutine(GetJson<ServerStatus>("/api/status", callback));
    }

    // --- Friends (endpoints assumed — see CHECKS.md) ---------------------------

    public void GetFriends(Action<FriendsResponse, string> callback)
    {
        StartCoroutine(GetJson<FriendsResponse>("/api/friends", callback));
    }

    public void SendFriendRequest(string username, Action<bool, string> callback)
    {
        StartCoroutine(PostJson<GenericOkResponse>("/api/friends/request",
            JsonUtility.ToJson(new FriendRequestBody { username = username }),
            (response, error) => callback?.Invoke(error == null, error)));
    }

    public void AcceptFriend(int friendshipId, Action<bool, string> callback)
    {
        StartCoroutine(PostJson<GenericOkResponse>("/api/friends/" + friendshipId + "/accept",
            "{}",
            (response, error) => callback?.Invoke(error == null, error)));
    }

    public void DeclineFriend(int friendshipId, Action<bool, string> callback)
    {
        StartCoroutine(PostJson<GenericOkResponse>("/api/friends/" + friendshipId + "/decline",
            "{}",
            (response, error) => callback?.Invoke(error == null, error)));
    }

    public void RemoveFriend(int friendshipId, Action<bool, string> callback)
    {
        StartCoroutine(DeleteJson<GenericOkResponse>("/api/friends/" + friendshipId,
            (response, error) => callback?.Invoke(error == null, error)));
    }

    // --- HTTP plumbing ---------------------------------------------------------

    private IEnumerator GetJson<T>(string path, Action<T, string> callback) where T : class
    {
        yield return GetRaw(path, (json, error) =>
        {
            if (error != null) { callback?.Invoke(null, error); return; }
            T result = null;
            try { result = JsonUtility.FromJson<T>(json); }
            catch (Exception ex) { callback?.Invoke(null, "JSON inválido: " + ex.Message); return; }
            callback?.Invoke(result, null);
        });
    }

    private IEnumerator GetRaw(string path, Action<string, string> callback)
    {
        string url = serverUrl.TrimEnd('/') + path;
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            AddAuthHeader(request);
            yield return request.SendWebRequest();
            callback?.Invoke(request.downloadHandler.text, ReadError(request));
        }
    }

    private IEnumerator PostJson<T>(string path, string jsonBody, Action<T, string> callback) where T : class
    {
        string url = serverUrl.TrimEnd('/') + path;
        byte[] body = System.Text.Encoding.UTF8.GetBytes(jsonBody);
        using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            AddAuthHeader(request);
            yield return request.SendWebRequest();

            string error = ReadError(request);
            if (error != null) { callback?.Invoke(null, error); yield break; }
            T result = null;
            try { result = JsonUtility.FromJson<T>(request.downloadHandler.text); }
            catch (Exception ex) { callback?.Invoke(null, "JSON inválido: " + ex.Message); yield break; }
            callback?.Invoke(result, null);
        }
    }

    private IEnumerator DeleteJson<T>(string path, Action<T, string> callback) where T : class
    {
        string url = serverUrl.TrimEnd('/') + path;
        using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbDELETE))
        {
            request.downloadHandler = new DownloadHandlerBuffer();
            AddAuthHeader(request);
            yield return request.SendWebRequest();

            string error = ReadError(request);
            if (error != null) { callback?.Invoke(null, error); yield break; }
            T result = null;
            try { result = JsonUtility.FromJson<T>(request.downloadHandler.text); }
            catch (Exception ex) { callback?.Invoke(null, "JSON inválido: " + ex.Message); yield break; }
            callback?.Invoke(result, null);
        }
    }

    private void AddAuthHeader(UnityWebRequest request)
    {
        if (!string.IsNullOrEmpty(Token))
        {
            request.SetRequestHeader("Authorization", "Bearer " + Token);
        }
    }

    private static string ReadError(UnityWebRequest request)
    {
        if (request.result == UnityWebRequest.Result.Success)
        {
            return null;
        }

        // Prefere a mensagem legível do servidor ("Usuário ou senha inválidos.")
        // ao código do erro ("invalid_credentials").
        string serverMessage = MiniJson.GetString(request.downloadHandler.text ?? string.Empty, "message");
        if (string.IsNullOrEmpty(serverMessage))
        {
            serverMessage = MiniJson.GetString(request.downloadHandler.text ?? string.Empty, "error");
        }

        if (!string.IsNullOrEmpty(serverMessage))
        {
            return serverMessage;
        }

        return $"HTTP {(int)request.responseCode} — {request.error}";
    }

    // --- Request bodies (JsonUtility needs serializable classes) ---------------

    [Serializable]
    private class AuthRequest
    {
        public string username;
        public string password;
    }

    [Serializable]
    private class BuyRequest
    {
        public string itemId;
    }

    [Serializable]
    private class EquipRequest
    {
        public string itemId;
        public string slot;
    }

    [Serializable]
    private class ClaimPassRequest
    {
        public int level;
    }

    [Serializable]
    private class ClaimSeasonPassRequest
    {
        public string seasonId;
        public int level;
    }

    [Serializable]
    private class CreateMatchRequest
    {
        public string mode;
    }

    [Serializable]
    private class FriendRequestBody
    {
        public string username;
    }

    [Serializable]
    private class GenericOkResponse
    {
        public bool ok;
    }
}
