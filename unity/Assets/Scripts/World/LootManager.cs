using System.Collections.Generic;
using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — LootManager
// Spawns loot pickups from server "loot:spawned" messages and lets the local
// player pick them up with E (PC) or the loot button (mobile).
// Kinds: weapon (grants a weapon by weaponId), armor (+25 max HP),
//        medkit (+50 HP), ammo (+60 reserve ammo).
// Pickup is confirmed to the server via OnlineGameClient.SendLoot(lootId);
// the server is authoritative — if it rejects, the item simply stays.
// Prefabs are optional: without them, colored primitive boxes are built.
// ============================================================================

/// <summary>One loot pickup in the world. Added at runtime to the spawned instance.</summary>
public class LootPickup : MonoBehaviour
{
    public string lootId;
    public string kind;
    public string weaponId;
}

public class LootManager : MonoBehaviour
{
    [Header("Prefabs (opcional — sem eles, caixas coloridas são criadas)")]
    public GameObject weaponPickupPrefab;
    public GameObject armorPickupPrefab;
    public GameObject medkitPickupPrefab;
    public GameObject ammoPickupPrefab;

    [Header("Coleta")]
    public float pickupRange = 2.5f;

    [Header("Referências")]
    public OnlineGameClient onlineClient;
    public WeaponController playerWeapon;
    public PlayerHealth playerHealth;
    public GameObject localPlayer;
    public HUDController hud;

    private readonly Dictionary<string, LootPickup> activeLoot = new Dictionary<string, LootPickup>();

    private void Awake()
    {
        if (localPlayer == null)
        {
            localPlayer = GameObject.FindGameObjectWithTag("Player");
        }
        if (localPlayer != null)
        {
            if (playerWeapon == null) playerWeapon = localPlayer.GetComponent<WeaponController>();
            if (playerHealth == null) playerHealth = localPlayer.GetComponent<PlayerHealth>();
        }
    }

    private void Update()
    {
        // Show the loot prompt when the player stands near a pickup.
        LootPickup nearest = GetNearestPickup();
        if (nearest != null && hud != null)
        {
            hud.ShowLootPrompt("Pressione E para pegar: " + Describe(nearest));
        }
        else if (hud != null)
        {
            hud.HideLootPrompt();
        }
    }

    /// <summary>Spawns pickups from a server "loot:spawned" message (array).</summary>
    public void SpawnLoot(LootSpawnedDto dto)
    {
        if (dto == null || dto.loot == null) return;
        foreach (LootItem item in dto.loot)
        {
            SpawnOne(item);
        }
    }

    private void SpawnOne(LootItem item)
    {
        if (item == null || string.IsNullOrEmpty(item.lootId)) return;
        if (activeLoot.ContainsKey(item.lootId)) return;

        GameObject prefab = PrefabForKind(item.kind);
        GameObject instance;
        if (prefab != null)
        {
            instance = Instantiate(prefab, item.Position, Quaternion.identity, transform);
        }
        else
        {
            instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
            instance.transform.SetParent(transform);
            instance.transform.position = item.Position;
            instance.transform.localScale = new Vector3(0.7f, 0.7f, 0.7f);
            var renderer = instance.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = ColorForKind(item.kind);
            }
            Destroy(instance.GetComponent<Collider>());
        }

        instance.name = "Loot_" + item.kind + "_" + item.lootId;
        LootPickup pickup = instance.GetComponent<LootPickup>();
        if (pickup == null)
        {
            pickup = instance.AddComponent<LootPickup>();
        }
        pickup.lootId = item.lootId;
        pickup.kind = item.kind;
        pickup.weaponId = item.WeaponId;
        activeLoot[item.lootId] = pickup;
    }

    /// <summary>Tries to pick up the nearest loot in range. Returns true if one was taken.</summary>
    public bool TryPickupNearest()
    {
        LootPickup nearest = GetNearestPickup();
        if (nearest == null)
        {
            return false;
        }

        GrantLoot(nearest);
        onlineClient?.SendLoot(nearest.lootId);
        activeLoot.Remove(nearest.lootId);
        Destroy(nearest.gameObject);
        return true;
    }

    public int ActiveLootCount => activeLoot.Count;

    private LootPickup GetNearestPickup()
    {
        if (localPlayer == null || activeLoot.Count == 0)
        {
            return null;
        }

        LootPickup nearest = null;
        float nearestDistance = pickupRange;
        foreach (var kv in activeLoot)
        {
            LootPickup pickup = kv.Value;
            if (pickup == null) continue;
            float d = Vector3.Distance(localPlayer.transform.position, pickup.transform.position);
            if (d < nearestDistance)
            {
                nearest = pickup;
                nearestDistance = d;
            }
        }
        return nearest;
    }

    private void GrantLoot(LootPickup pickup)
    {
        switch (pickup.kind)
        {
            case "weapon":
                if (playerWeapon != null && !string.IsNullOrEmpty(pickup.weaponId))
                {
                    playerWeapon.EquipWeapon(pickup.weaponId);
                }
                break;
            case "armor":
                // Colete: +25 de vida máxima e cura 25.
                if (playerHealth != null)
                {
                    playerHealth.maxHealth += 25;
                    playerHealth.Heal(25);
                }
                break;
            case "medkit":
                playerHealth?.Heal(50);
                break;
            case "ammo":
                playerWeapon?.AddReserveAmmo(60);
                break;
            default:
                Debug.LogWarning("[LootManager] Tipo de loot desconhecido: " + pickup.kind);
                break;
        }
    }

    private static string Describe(LootPickup pickup)
    {
        if (pickup.kind == "weapon" && !string.IsNullOrEmpty(pickup.weaponId))
        {
            return pickup.weaponId;
        }
        switch (pickup.kind)
        {
            case "armor": return "Colete (+25 HP máx)";
            case "medkit": return "Kit médico (+50 HP)";
            case "ammo": return "Munição (+60)";
            default: return pickup.kind;
        }
    }

    private GameObject PrefabForKind(string kind)
    {
        switch (kind)
        {
            case "weapon": return weaponPickupPrefab;
            case "armor": return armorPickupPrefab;
            case "medkit": return medkitPickupPrefab;
            case "ammo": return ammoPickupPrefab;
            default: return null;
        }
    }

    private static Color ColorForKind(string kind)
    {
        switch (kind)
        {
            case "weapon": return new Color(1f, 0.8f, 0.2f); // amarelo
            case "armor": return new Color(0.2f, 0.5f, 1f);  // azul
            case "medkit": return new Color(0.2f, 0.9f, 0.3f); // verde
            case "ammo": return new Color(0.9f, 0.4f, 0.1f);  // laranja
            default: return Color.white;
        }
    }
}
