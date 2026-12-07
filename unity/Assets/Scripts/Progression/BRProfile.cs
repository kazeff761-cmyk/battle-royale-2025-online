// BRProfile — espelha o perfil do SERVIDOR (nome, diamantes, patente,
// nivel, verificado, itens possuidos, equipados, kills/wins/matches).
// Sem economia local falsa: tudo vem de GET /api/player/profile,
// GET /api/shop e GET /api/player/inventory.
using System;
using System.Collections.Generic;
using UnityEngine;

public class BRProfile : MonoBehaviour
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

    public List<string> ownedItems = new List<string>();
    public Dictionary<string, string> equipped = new Dictionary<string, string>();

    public bool Loaded { get; private set; }

    public string EquippedSkinId
    {
        get
        {
            string v;
            if (equipped != null && equipped.TryGetValue("skin", out v)) return v;
            return null;
        }
    }

    public string EquippedPersonagemId
    {
        get
        {
            string v;
            if (equipped != null && equipped.TryGetValue("personagem", out v)) return v;
            return null;
        }
    }

    public string EquippedArmaId
    {
        get
        {
            string v;
            if (equipped != null && equipped.TryGetValue("arma", out v)) return v;
            return null;
        }
    }

    public void RefreshFrom(ProfileDto dto)
    {
        if (dto == null) return;
        id = dto.id;
        username = dto.username;
        displayName = dto.displayName;
        role = dto.role;
        diamonds = dto.diamonds;
        xp = dto.xp;
        level = dto.level;
        xpToNext = dto.xpToNext;
        rankPoints = dto.rankPoints;
        rankTier = dto.rankTier;
        verified = dto.verified;
        kills = dto.kills;
        wins = dto.wins;
        matches = dto.matches;
        Loaded = true;
    }

    public void RefreshFrom(ShopResult shop)
    {
        if (shop == null) return;
        ownedItems = shop.owned ?? new List<string>();
        equipped = shop.equipped ?? new Dictionary<string, string>();
    }

    public bool Owns(string itemId)
    {
        return !string.IsNullOrEmpty(itemId) && ownedItems != null && ownedItems.Contains(itemId);
    }

    public bool IsEquipped(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || equipped == null) return false;
        foreach (var kv in equipped)
            if (kv.Value == itemId) return true;
        return false;
    }

    // Cor da skin vem do SkinCatalog pelo item equipado.
    public Color SkinColor(Color fallback)
    {
        string skinId = EquippedSkinId;
        if (string.IsNullOrEmpty(skinId)) skinId = EquippedPersonagemId;
        return SkinCatalog.ColorFor(skinId, fallback);
    }

    public void ApplySkinTo(GameObject player)
    {
        if (player == null) return;
        string skinId = EquippedSkinId;
        if (string.IsNullOrEmpty(skinId)) skinId = EquippedPersonagemId;
        if (!string.IsNullOrEmpty(skinId))
            SkinCatalog.ApplyToPlayer(player, skinId);
    }

    public void LoadAll(ApiClient api, Action<string> done)
    {
        if (api == null) { if (done != null) done("Servidor indisponível."); return; }
        api.GetProfile((profile, err) =>
        {
            if (err != null) { if (done != null) done(err); return; }
            RefreshFrom(profile);
            api.GetShop((shop, shopErr) =>
            {
                if (shopErr == null) RefreshFrom(shop);
                if (done != null) done(null);
            });
        });
    }

    public void Clear()
    {
        id = null;
        username = null; displayName = null; role = null;
        diamonds = 0; xp = 0; level = 0; xpToNext = 0; rankPoints = 0;
        rankTier = null; verified = false; kills = 0; wins = 0; matches = 0;
        ownedItems.Clear();
        equipped.Clear();
        Loaded = false;
    }
}
