// ApiClient — REST do servidor FF 25 via UnityWebRequest.
// serverUrl padrao: https://battle-royale-2025-online.onrender.com
// Token salvo em PlayerPrefs (SO o token, NUNCA a senha).
// Erro de rede: "Sem conexão com o servidor. Tente de novo."
// Erro do servidor: devolve a mensagem do servidor quando houver.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

public class ProfileDto
{
    public string id;
    public string username;
    public string displayName;
    public string role;
    public int diamonds;
    public int xp;
    public int level;
    public int xpToNext;
    public int rankPoints;
    public string rankTier;
    public bool verified;
    public int kills;
    public int wins;
    public int matches;
}

public class ShopItemDto
{
    public string id;
    public string name;
    public string type;
    public int price;
    public string rarity;
}

public class ShopResult
{
    public List<ShopItemDto> items = new List<ShopItemDto>();
    public List<string> owned = new List<string>();
    public Dictionary<string, string> equipped = new Dictionary<string, string>();
}

public class PassReward
{
    public int level;
    public string type;
    public int amount;
    public string itemId;
    public int globalLevel;
    public bool claimed;
}

public class SeasonPassDto
{
    public string id;
    public int year;
    public string name;
    public string theme;
    public int progress;
    public List<int> claimed = new List<int>();
    public List<PassReward> rewards = new List<PassReward>();
}

public class BattlePassInfo
{
    public int level;
    public int xp;
    public int xpToNext;
    public List<PassReward> rewards = new List<PassReward>();
    public List<int> claimed = new List<int>();
    public List<SeasonPassDto> seasons = new List<SeasonPassDto>();
}

public class RankingEntry
{
    public string username;
    public string displayName;
    public int rankPoints;
    public int level;
    public int wins;
    public int kills;
}

public class StatusDto
{
    public string season;
    public bool maintenance;
    public List<string> announcements = new List<string>();
    public int playersOnline;
}

public class ApiClient : MonoBehaviour
{
    public const string DefaultServerUrl = "https://battle-royale-2025-online.onrender.com";
    public const string NoConnectionMessage = "Sem conexão com o servidor. Tente de novo.";

    public string serverUrl = DefaultServerUrl;
    public string Token { get; private set; }
    public string LastError { get; private set; }

    const string TokenKey = "ff25_token";

    void Awake()
    {
        if (string.IsNullOrEmpty(serverUrl)) serverUrl = DefaultServerUrl;
        Token = PlayerPrefs.GetString(TokenKey, null);
    }

    public bool IsLoggedIn { get { return !string.IsNullOrEmpty(Token); } }

    public void Logout()
    {
        Token = null;
        PlayerPrefs.DeleteKey(TokenKey);
        PlayerPrefs.Save();
    }

    void SaveToken(string token)
    {
        Token = token;
        if (string.IsNullOrEmpty(token)) PlayerPrefs.DeleteKey(TokenKey);
        else PlayerPrefs.SetString(TokenKey, token);
        PlayerPrefs.Save();
    }

    // ---- Chamadas de alto nivel ----

    public void Register(string username, string displayName, string password, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["username"] = username;
        body["displayName"] = displayName;
        body["password"] = password;
        StartCoroutine(Request("POST", "/api/auth/register", MiniJson.Serialize(body), (data, err) =>
        {
            if (err != null) { if (cb != null) cb(false, err); return; }
            string token = MiniJson.GetString(data, "token");
            if (string.IsNullOrEmpty(token)) { if (cb != null) cb(false, "Resposta inválida do servidor."); return; }
            SaveToken(token);
            if (cb != null) cb(true, null);
        }));
    }

    public void Login(string username, string password, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["username"] = username;
        body["password"] = password;
        StartCoroutine(Request("POST", "/api/auth/login", MiniJson.Serialize(body), (data, err) =>
        {
            if (err != null) { if (cb != null) cb(false, err); return; }
            string token = MiniJson.GetString(data, "token");
            if (string.IsNullOrEmpty(token)) { if (cb != null) cb(false, "Resposta inválida do servidor."); return; }
            SaveToken(token);
            if (cb != null) cb(true, null);
        }));
    }

    public void GetProfile(Action<ProfileDto, string> cb)
    {
        StartCoroutine(Request("GET", "/api/player/profile", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            if (cb != null) cb(ParseProfile(data), null);
        }));
    }

    public void GetShop(Action<ShopResult, string> cb)
    {
        StartCoroutine(Request("GET", "/api/shop", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            var result = new ShopResult();
            var items = MiniJson.GetArray(data, "items");
            if (items != null)
            {
                foreach (var raw in items)
                {
                    var d = raw as Dictionary<string, object>;
                    if (d == null) continue;
                    result.items.Add(new ShopItemDto
                    {
                        id = MiniJson.GetString(d, "id"),
                        name = MiniJson.GetString(d, "name"),
                        type = MiniJson.GetString(d, "type"),
                        price = MiniJson.GetInt(d, "price"),
                        rarity = MiniJson.GetString(d, "rarity")
                    });
                }
            }
            var owned = MiniJson.GetArray(data, "owned");
            if (owned != null)
                foreach (var o in owned) if (o != null) result.owned.Add(o.ToString());
            var eq = MiniJson.GetObject(data, "equipped");
            if (eq != null)
                foreach (var kv in eq) result.equipped[kv.Key] = kv.Value != null ? kv.Value.ToString() : null;
            if (cb != null) cb(result, null);
        }));
    }

    public void BuyItem(string itemId, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["itemId"] = itemId;
        StartCoroutine(Request("POST", "/api/shop/buy", MiniJson.Serialize(body), (data, err) =>
        {
            if (cb != null) cb(err == null, err);
        }));
    }

    public void EquipItem(string itemId, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["itemId"] = itemId;
        StartCoroutine(Request("POST", "/api/player/equip", MiniJson.Serialize(body), (data, err) =>
        {
            if (cb != null) cb(err == null, err);
        }));
    }

    public void GetInventory(Action<List<string>, string> cb)
    {
        StartCoroutine(Request("GET", "/api/player/inventory", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            var owned = new List<string>();
            var arr = MiniJson.GetArray(data, "owned");
            if (arr == null) arr = MiniJson.GetArray(data, "items");
            if (arr != null)
            {
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null) { string id = MiniJson.GetString(d, "id"); if (!string.IsNullOrEmpty(id)) owned.Add(id); }
                    else if (o != null) owned.Add(o.ToString());
                }
            }
            if (cb != null) cb(owned, null);
        }));
    }

    public void GetPass(Action<BattlePassInfo, string> cb)
    {
        StartCoroutine(Request("GET", "/api/pass", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            if (cb != null) cb(ParsePass(data), null);
        }));
    }

    public void ClaimPassReward(string seasonId, int level, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        if (!string.IsNullOrEmpty(seasonId)) body["seasonId"] = seasonId;
        body["level"] = level;
        StartCoroutine(Request("POST", "/api/pass/claim", MiniJson.Serialize(body), (data, err) =>
        {
            if (cb != null) cb(err == null, err);
        }));
    }

    public void ClaimSeasonPassReward(string seasonId, int level, Action<bool, string> cb)
    {
        ClaimPassReward(seasonId, level, cb);
    }

    public void GetRanking(Action<List<RankingEntry>, string> cb)
    {
        StartCoroutine(Request("GET", "/api/ranking?limit=50", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            var list = new List<RankingEntry>();
            var arr = MiniJson.GetArray(data, "ranking");
            if (arr == null) arr = MiniJson.GetArray(data, "players");
            if (arr != null)
            {
                foreach (var raw in arr)
                {
                    var d = raw as Dictionary<string, object>;
                    if (d == null) continue;
                    list.Add(new RankingEntry
                    {
                        username = MiniJson.GetString(d, "username"),
                        displayName = MiniJson.GetString(d, "displayName"),
                        rankPoints = MiniJson.GetInt(d, "rankPoints"),
                        level = MiniJson.GetInt(d, "level"),
                        wins = MiniJson.GetInt(d, "wins"),
                        kills = MiniJson.GetInt(d, "kills")
                    });
                }
            }
            if (cb != null) cb(list, null);
        }));
    }

    public void GetFriends(Action<List<string>, string> cb)
    {
        StartCoroutine(Request("GET", "/api/friends", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            var list = new List<string>();
            var arr = MiniJson.GetArray(data, "friends");
            if (arr != null)
            {
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null) { string u = MiniJson.GetString(d, "username"); if (!string.IsNullOrEmpty(u)) list.Add(u); }
                    else if (o != null) list.Add(o.ToString());
                }
            }
            if (cb != null) cb(list, null);
        }));
    }

    public void RequestFriend(string username, Action<bool, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["username"] = username;
        StartCoroutine(Request("POST", "/api/friends/request", MiniJson.Serialize(body), (data, err) =>
        {
            if (cb != null) cb(err == null, err);
        }));
    }

    public void GetStatus(Action<StatusDto, string> cb)
    {
        StartCoroutine(Request("GET", "/api/status", null, (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            var st = new StatusDto();
            st.season = MiniJson.GetString(data, "season");
            st.maintenance = MiniJson.GetBool(data, "maintenance", false);
            st.playersOnline = MiniJson.GetInt(data, "playersOnline");
            var ann = MiniJson.GetArray(data, "announcements");
            if (ann != null)
                foreach (var a in ann) if (a != null) st.announcements.Add(a.ToString());
            if (cb != null) cb(st, null);
        }));
    }

    public void CreateMatch(string mode, Action<string, string> cb)
    {
        var body = new Dictionary<string, object>();
        body["mode"] = string.IsNullOrEmpty(mode) ? "solo" : mode;
        StartCoroutine(Request("POST", "/api/matches/create", MiniJson.Serialize(body), (data, err) =>
        {
            if (err != null) { if (cb != null) cb(null, err); return; }
            string matchId = MiniJson.GetString(data, "matchId");
            if (string.IsNullOrEmpty(matchId)) { if (cb != null) cb(null, "Resposta inválida do servidor."); return; }
            if (cb != null) cb(matchId, null);
        }));
    }

    // ---- Parsing ----

    static ProfileDto ParseProfile(Dictionary<string, object> data)
    {
        if (data == null) return null;
        return new ProfileDto
        {
            id = MiniJson.GetString(data, "id"),
            username = MiniJson.GetString(data, "username"),
            displayName = MiniJson.GetString(data, "displayName"),
            role = MiniJson.GetString(data, "role"),
            diamonds = MiniJson.GetInt(data, "diamonds"),
            xp = MiniJson.GetInt(data, "xp"),
            level = MiniJson.GetInt(data, "level"),
            xpToNext = MiniJson.GetInt(data, "xpToNext"),
            rankPoints = MiniJson.GetInt(data, "rankPoints"),
            rankTier = MiniJson.GetString(data, "rankTier"),
            verified = MiniJson.GetBool(data, "verified", false),
            kills = MiniJson.GetInt(data, "kills"),
            wins = MiniJson.GetInt(data, "wins"),
            matches = MiniJson.GetInt(data, "matches")
        };
    }

    static PassReward ParseReward(Dictionary<string, object> d)
    {
        return new PassReward
        {
            level = MiniJson.GetInt(d, "level"),
            type = MiniJson.GetString(d, "type"),
            amount = MiniJson.GetInt(d, "amount"),
            itemId = MiniJson.GetString(d, "itemId"),
            globalLevel = MiniJson.GetInt(d, "globalLevel"),
            claimed = MiniJson.GetBool(d, "claimed", false)
        };
    }

    static List<int> ParseIntList(List<object> arr)
    {
        var list = new List<int>();
        if (arr == null) return list;
        foreach (var o in arr)
        {
            if (o is double) list.Add((int)(double)o);
            else { int n; if (int.TryParse(o != null ? o.ToString() : "", out n)) list.Add(n); }
        }
        return list;
    }

    static BattlePassInfo ParsePass(Dictionary<string, object> data)
    {
        var info = new BattlePassInfo();
        if (data == null) return info;
        info.level = MiniJson.GetInt(data, "level");
        info.xp = MiniJson.GetInt(data, "xp");
        info.xpToNext = MiniJson.GetInt(data, "xpToNext");
        info.claimed = ParseIntList(MiniJson.GetArray(data, "claimed"));
        var rewards = MiniJson.GetArray(data, "rewards");
        if (rewards != null)
            foreach (var raw in rewards)
            {
                var d = raw as Dictionary<string, object>;
                if (d != null) info.rewards.Add(ParseReward(d));
            }
        var seasons = MiniJson.GetArray(data, "seasons");
        if (seasons != null)
        {
            foreach (var raw in seasons)
            {
                var d = raw as Dictionary<string, object>;
                if (d == null) continue;
                var s = new SeasonPassDto
                {
                    id = MiniJson.GetString(d, "id"),
                    year = MiniJson.GetInt(d, "year"),
                    name = MiniJson.GetString(d, "name"),
                    theme = MiniJson.GetString(d, "theme"),
                    progress = MiniJson.GetInt(d, "progress"),
                    claimed = ParseIntList(MiniJson.GetArray(d, "claimed"))
                };
                var sr = MiniJson.GetArray(d, "rewards");
                if (sr != null)
                    foreach (var rraw in sr)
                    {
                        var rd = rraw as Dictionary<string, object>;
                        if (rd != null) s.rewards.Add(ParseReward(rd));
                    }
                info.seasons.Add(s);
            }
        }
        return info;
    }

    // ---- Transporte ----

    IEnumerator Request(string method, string path, string bodyJson, Action<Dictionary<string, object>, string> cb)
    {
        string url = serverUrl.TrimEnd('/') + path;
        UnityWebRequest req;
        if (method == "GET")
        {
            req = UnityWebRequest.Get(url);
        }
        else
        {
            req = new UnityWebRequest(url, method);
            if (!string.IsNullOrEmpty(bodyJson))
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(bodyJson);
                req.uploadHandler = new UploadHandlerRaw(bytes);
            }
            req.downloadHandler = new DownloadHandlerBuffer();
        }
        req.SetRequestHeader("Content-Type", "application/json");
        if (!string.IsNullOrEmpty(Token))
            req.SetRequestHeader("Authorization", "Bearer " + Token);
        req.timeout = 20;

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError)
        {
            LastError = NoConnectionMessage;
            if (cb != null) cb(null, NoConnectionMessage);
            yield break;
        }

        string text = req.downloadHandler != null ? req.downloadHandler.text : "";
        Dictionary<string, object> data = null;
        if (!string.IsNullOrEmpty(text))
        {
            try { data = MiniJson.ParseObject(text); } catch { data = null; }
        }

        if (req.result == UnityWebRequest.Result.ProtocolError)
        {
            string msg = null;
            if (data != null)
            {
                msg = MiniJson.GetString(data, "message");
                if (string.IsNullOrEmpty(msg)) msg = MiniJson.GetString(data, "error");
            }
            if (string.IsNullOrEmpty(msg))
            {
                if (req.responseCode == 401) msg = "Usuário ou senha inválidos.";
                else msg = "Erro do servidor (" + req.responseCode + ").";
            }
            LastError = msg;
            if (cb != null) cb(null, msg);
            yield break;
        }

        LastError = null;
        if (cb != null) cb(data, null);
    }
}
