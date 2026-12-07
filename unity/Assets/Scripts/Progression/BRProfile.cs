using System;
using UnityEngine;

// ============================================================================
// FF 25 — BRProfile (perfil do jogador, espelho do SERVIDOR)
// Adaptado do protótipo offline: NÃO há mais economia local. Nome, diamantes,
// rank, nível, selo verificado, itens possuídos e skin equipada vêm do
// backend (ApiClient) e são preenchidos após o login. Nada aqui é usado
// para comprar nada sem passar pelos endpoints reais.
// ============================================================================
public class BRProfile : MonoBehaviour
{
    public static BRProfile Instance { get; private set; }

    /// <summary>Perfil devolvido pelo servidor (null antes do login).</summary>
    public PlayerProfile Profile { get; private set; }

    /// <summary>Itens que o jogador possui no servidor (null até carregar).</summary>
    public ShopItem[] OwnedItems { get; private set; }

    public bool HasProfile => Profile != null;
    public string Username => Profile != null ? Profile.username : string.Empty;
    public string DisplayName => Profile != null
        ? (string.IsNullOrEmpty(Profile.displayName) ? Profile.username : Profile.displayName)
        : "Jogador";
    public int Diamonds => Profile != null ? Profile.diamonds : 0;
    public int Xp => Profile != null ? Profile.xp : 0;
    public int Level => Profile != null ? Profile.level : 1;
    public string RankTier => Profile != null ? Profile.Rank : "Bronze III";
    public int RankPoints => Profile != null ? Profile.rankPoints : 0;
    public bool Verified => Profile != null && Profile.verified;
    public int Kills => Profile != null ? Profile.kills : 0;
    public int Wins => Profile != null ? Profile.wins : 0;
    public int Matches => Profile != null ? Profile.matches : 0;
    public EquippedDto Equipped => Profile != null ? Profile.equipped : null;

    /// <summary>Cor do corpo do jogador a partir da skin/personagem equipada no servidor.</summary>
    public Color CurrentSkinColor => SkinCatalog.ColorForEquipped(Equipped);

    /// <summary>Nome do item equipado num slot ("skin" | "personagem" | "arma").</summary>
    public string EquippedName(string slot)
    {
        if (Equipped == null) return "-";
        string id = slot == "skin" ? Equipped.skin
            : slot == "personagem" ? Equipped.personagem
            : slot == "arma" ? Equipped.arma : null;
        SkinDef def = SkinCatalog.Find(id);
        return def != null ? def.name : "-";
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>Preenche o espelho com o perfil devolvido pelo servidor.</summary>
    public void ApplyProfile(PlayerProfile profile)
    {
        Profile = profile;
    }

    /// <summary>Limpa o perfil (logout).</summary>
    public void Clear()
    {
        Profile = null;
        OwnedItems = null;
    }

    /// <summary>True se o jogador possui o item no servidor.</summary>
    public bool OwnsItem(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || OwnedItems == null) return false;
        foreach (ShopItem item in OwnedItems)
        {
            if (item != null && item.id == itemId) return true;
        }
        return false;
    }

    /// <summary>True se o item está equipado no servidor.</summary>
    public bool IsEquipped(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || Equipped == null) return false;
        return Equipped.skin == itemId || Equipped.personagem == itemId || Equipped.arma == itemId;
    }

    /// <summary>Recarrega o inventário no servidor. done recebe null ou a mensagem de erro.</summary>
    public void RefreshInventory(ApiClient api, Action<string> done)
    {
        if (api == null)
        {
            done?.Invoke("Sem conexão com o servidor.");
            return;
        }
        api.GetInventory((items, equipped, error) =>
        {
            if (error != null)
            {
                done?.Invoke(error);
                return;
            }
            OwnedItems = items;
            if (equipped != null && Profile != null)
            {
                Profile.equipped = equipped;
            }
            done?.Invoke(null);
        });
    }
}
