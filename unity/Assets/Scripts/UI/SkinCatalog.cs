using UnityEngine;

// ============================================================================
// FF 25 — SkinCatalog (catálogo de skins/itens + aparência do jogador)
// Os 12 itens são OS MESMOS do servidor (backend/src/db.js SEED_ITEMS):
// id, nome, tipo, preço em diamantes e raridade idênticos aos da loja.
// A cor de cada skin/personagem é aplicada ao corpo (cápsula) do jogador
// local; a arma equipada troca a arma do WeaponController (mapeada para o
// weaponId mais próximo da tabela local).
// Sem conexão com o servidor, o catálogo continua visível (ListText) para
// o jogador ver preços — comprar/equipar exige conexão.
// ============================================================================

/// <summary>Um item do catálogo (skin, personagem ou arma).</summary>
public class SkinDef
{
    public string id;
    public string name;
    public string type; // "skin" | "personagem" | "arma"
    public int price;
    public string rarity;
    public Color color;

    public SkinDef(string id, string name, string type, int price, string rarity, Color color)
    {
        this.id = id;
        this.name = name;
        this.type = type;
        this.price = price;
        this.rarity = rarity;
        this.color = color;
    }
}

public static class SkinCatalog
{
    /// <summary>Cor do jogador sem nenhuma skin equipada.</summary>
    public static readonly Color DefaultColor = new Color(1f, 0.55f, 0.15f); // laranja padrão

    /// <summary>Os 12 itens da loja do servidor, com a cor de cada um.</summary>
    public static readonly SkinDef[] All = new SkinDef[]
    {
        new SkinDef("skin-selva", "Camuflagem Selva", "skin", 150, "Comum", new Color(0.25f, 0.45f, 0.2f)),
        new SkinDef("skin-lobo", "Lobo Cinzento", "skin", 300, "Raro", new Color(0.55f, 0.55f, 0.6f)),
        new SkinDef("skin-neon", "Neon Urbano", "skin", 800, "Épico", new Color(0.9f, 0.15f, 0.75f)),
        new SkinDef("skin-dourada", "Dourada Real", "skin", 1200, "Épico", new Color(1f, 0.8f, 0.15f)),
        new SkinDef("pers-rafa", "Rafa — Tanque", "personagem", 500, "Raro", new Color(0.8f, 0.15f, 0.15f)),
        new SkinDef("pers-luna", "Luna — Médica", "personagem", 900, "Épico", new Color(0.7f, 0.3f, 0.9f)),
        new SkinDef("pers-kai", "Kai — Atirador", "personagem", 1000, "Lendário", new Color(0.15f, 0.4f, 0.9f)),
        new SkinDef("arma-pistola", "Pistola Relâmpago", "arma", 50, "Comum", new Color(0.9f, 0.9f, 0.9f)),
        new SkinDef("arma-espingarda", "Espingarda Fênix", "arma", 400, "Raro", new Color(0.9f, 0.4f, 0.1f)),
        new SkinDef("arma-m4", "M4 Neon", "arma", 700, "Épico", new Color(0.2f, 0.9f, 0.9f)),
        new SkinDef("arma-sniper", "AWP Gelo", "arma", 1100, "Épico", new Color(0.6f, 0.85f, 1f)),
        new SkinDef("arma-ak", "AK-47 Dourada", "arma", 1500, "Lendário", new Color(1f, 0.8f, 0.15f)),
    };

    /// <summary>Procura um item do catálogo pelo id. Retorna null se não existir.</summary>
    public static SkinDef Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (SkinDef def in All)
        {
            if (def.id == id) return def;
        }
        return null;
    }

    /// <summary>Cor do corpo do jogador a partir do que está equipado.
    /// Skin equipada vence; senão o personagem; senão a cor padrão.</summary>
    public static Color ColorForEquipped(EquippedDto equipped)
    {
        if (equipped != null)
        {
            SkinDef skin = Find(equipped.skin);
            if (skin != null) return skin.color;
            SkinDef person = Find(equipped.personagem);
            if (person != null) return person.color;
        }
        return DefaultColor;
    }

    /// <summary>Mapeia o id de arma da loja para o weaponId da tabela local
    /// do WeaponController (ids do servidor: arma-*; tabela local: rifle,
    /// smg, shotgun, sniper). Retorna null se não houver equivalente.</summary>
    public static string WeaponIdForArmaItem(string itemId)
    {
        switch (itemId)
        {
            case "arma-pistola": return "smg";
            case "arma-espingarda": return "shotgun";
            case "arma-m4": return "rifle";
            case "arma-sniper": return "sniper";
            case "arma-ak": return "rifle";
            default: return null;
        }
    }

    /// <summary>Aplica o visual equipado ao jogador local: cor do corpo
    /// (skin/personagem) e arma equipada. Null-safe; não faz nada se o
    /// jogador ou o corpo não existirem ainda.</summary>
    public static void ApplyToPlayer(GameObject player, EquippedDto equipped)
    {
        if (player == null) return;

        Transform body = player.transform.Find("Body");
        if (body != null)
        {
            Renderer renderer = body.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = ColorForEquipped(equipped);
            }
        }

        if (equipped != null && !string.IsNullOrEmpty(equipped.arma))
        {
            WeaponController weapon = player.GetComponent<WeaponController>();
            if (weapon != null)
            {
                string weaponId = WeaponIdForArmaItem(equipped.arma);
                if (!string.IsNullOrEmpty(weaponId))
                {
                    weapon.EquipWeapon(weaponId);
                }
            }
        }
    }

    /// <summary>Texto do catálogo completo (para exibir offline, com preços).</summary>
    public static string ListText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("— Catálogo FF 25 —");
        foreach (SkinDef def in All)
        {
            sb.AppendLine($"[{def.id}] {def.name} — 💎 {def.price} ({def.type} • {def.rarity})");
        }
        return sb.ToString();
    }

    /// <summary>Uma linha por item possuído, marcando o que está equipado.</summary>
    public static string OwnedListText(ShopItem[] owned, EquippedDto equipped)
    {
        var sb = new System.Text.StringBuilder();
        if (owned == null || owned.Length == 0)
        {
            sb.AppendLine("Você ainda não possui nenhum item.");
            sb.AppendLine("Compre na Loja ou resgate recompensas do Passe!");
            return sb.ToString();
        }
        sb.AppendLine("— Seus itens —");
        foreach (ShopItem item in owned)
        {
            bool isEquipped = equipped != null &&
                (equipped.skin == item.id || equipped.personagem == item.id || equipped.arma == item.id);
            sb.AppendLine($"[{(isEquipped ? "EQUIPADO ✔" : item.id)}] {item.name} ({item.type})");
        }
        sb.AppendLine("\nDigite o ID do item no campo abaixo e toque em EQUIPAR.");
        return sb.ToString();
    }
}
