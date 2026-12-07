// SkinCatalog — os 12 itens ORIGINAIS do FF 25 (mesmos ids/nomes do servidor).
// Nada do Free Fire aqui: nomes, cores e conceitos sao proprios do projeto.
using System.Collections.Generic;
using UnityEngine;

public class SkinItemDef
{
    public string id;
    public string name;
    public string type;
    public Color color;

    public SkinItemDef(string id, string name, string type, Color color)
    {
        this.id = id;
        this.name = name;
        this.type = type;
        this.color = color;
    }
}

public static class SkinCatalog
{
    public static readonly SkinItemDef[] Items = new SkinItemDef[]
    {
        new SkinItemDef("skin-selva", "Camuflagem Selva", "skin", new Color(0.13f, 0.55f, 0.13f)),
        new SkinItemDef("skin-lobo", "Lobo Cinzento", "skin", new Color(0.55f, 0.55f, 0.6f)),
        new SkinItemDef("skin-neon", "Neon Urbano", "skin", new Color(0.1f, 0.9f, 0.9f)),
        new SkinItemDef("skin-dourada", "Dourada Real", "skin", new Color(1f, 0.84f, 0f)),
        new SkinItemDef("pers-rafa", "Rafa — Tanque", "personagem", new Color(0.75f, 0.25f, 0.15f)),
        new SkinItemDef("pers-luna", "Luna — Médica", "personagem", new Color(0.95f, 0.75f, 0.85f)),
        new SkinItemDef("pers-kai", "Kai — Atirador", "personagem", new Color(0.2f, 0.35f, 0.9f)),
        new SkinItemDef("arma-pistola", "Pistola Relâmpago", "arma", new Color(0.9f, 0.9f, 0.2f)),
        new SkinItemDef("arma-espingarda", "Espingarda Fênix", "arma", new Color(1f, 0.45f, 0.1f)),
        new SkinItemDef("arma-m4", "M4 Neon", "arma", new Color(0.1f, 0.9f, 0.5f)),
        new SkinItemDef("arma-sniper", "AWP Gelo", "arma", new Color(0.6f, 0.85f, 1f)),
        new SkinItemDef("arma-ak", "AK-47 Dourada", "arma", new Color(1f, 0.75f, 0.1f)),
    };

    static readonly Dictionary<string, SkinItemDef> byId = BuildIndex();

    static Dictionary<string, SkinItemDef> BuildIndex()
    {
        var d = new Dictionary<string, SkinItemDef>();
        foreach (var it in Items) d[it.id] = it;
        return d;
    }

    public static SkinItemDef Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        SkinItemDef def;
        if (byId.TryGetValue(id, out def)) return def;
        return null;
    }

    public static string NameOf(string id, string fallback)
    {
        var def = Get(id);
        return def != null ? def.name : fallback;
    }

    public static Color ColorFor(string id, Color fallback)
    {
        var def = Get(id);
        return def != null ? def.color : fallback;
    }

    // Muda a cor da capsula do jogador conforme o item equipado.
    public static void ApplyToPlayer(GameObject player, string itemId)
    {
        if (player == null) return;
        var def = Get(itemId);
        if (def == null) return;
        FF25Materials.ApplyColor(player, def.color);
    }

    public static void ApplyToPlayer(GameObject player, string itemId, Color fallback)
    {
        if (player == null) return;
        var def = Get(itemId);
        FF25Materials.ApplyColor(player, def != null ? def.color : fallback);
    }
}
