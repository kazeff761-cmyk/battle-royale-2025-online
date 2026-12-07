using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — sistema de armas.
/// ONLINE: modo servidor-autoritativo — o tiro continua sendo por Raycast a
/// partir da câmera (para mirar), mas o DANO só acontece no servidor: ao
/// acertar um NetworkPlayer, o cliente envia SendShoot(targetId, weaponId) e
/// o servidor devolve "player:hit" com o HP novo. Dano local só é aplicado
/// offline (EnemyAI / PlayerHealth) ou quando serverAuthoritative = false.
/// Controles PC: botão esquerdo do mouse atira, R recarrega.
/// No celular: botão de tiro na tela.
/// </summary>
public class WeaponController : MonoBehaviour
{
    /// <summary>Stats de uma arma identificada por weaponId (tabela no Inspector).</summary>
    [Serializable]
    public class WeaponStats
    {
        public string id = "rifle_br25";
        public string displayName = "Rifle BR-25";
        public int damage = 34;
        public float fireRate = 0.12f;
        public float range = 100f;
        public int magazineSize = 30;
        public float reloadTime = 1.8f;
    }

    [Header("Arma atual")]
    public string weaponId = "rifle_br25";
    public string weaponName = "Rifle BR-25";
    public int damage = 34;
    public float fireRate = 0.12f;      // segundos entre tiros
    public float range = 100f;
    public int magazineSize = 30;
    public float reloadTime = 1.8f;

    [Header("Tabela de armas (id -> stats)")]
    public WeaponStats[] weaponTable =
    {
        // Ids do servidor (backend WEAPONS): dano/alcance/cadência autoritativos.
        new WeaponStats { id = "rifle", displayName = "Rifle BR-25", damage = 24, fireRate = 0.125f, range = 120f, magazineSize = 30, reloadTime = 1.8f },
        new WeaponStats { id = "smg", displayName = "SMG Fúria", damage = 16, fireRate = 0.083f, range = 60f, magazineSize = 40, reloadTime = 1.4f },
        new WeaponStats { id = "shotgun", displayName = "Shotgun Trovão", damage = 40, fireRate = 0.5f, range = 35f, magazineSize = 6, reloadTime = 2.2f },
        new WeaponStats { id = "sniper", displayName = "Sniper Águia", damage = 80, fireRate = 1.0f, range = 200f, magazineSize = 5, reloadTime = 2.5f },
        // Apelidos locais (mesmas armas, nomes de vitrine).
        new WeaponStats { id = "rifle_br25", displayName = "Rifle BR-25", damage = 24, fireRate = 0.125f, range = 120f, magazineSize = 30, reloadTime = 1.8f },
        new WeaponStats { id = "smg_furia", displayName = "SMG Fúria", damage = 16, fireRate = 0.083f, range = 60f, magazineSize = 40, reloadTime = 1.4f },
        new WeaponStats { id = "sniper_aguia", displayName = "Sniper Águia", damage = 80, fireRate = 1.0f, range = 200f, magazineSize = 5, reloadTime = 2.5f },
        new WeaponStats { id = "shotgun_trovao", displayName = "Shotgun Trovão", damage = 40, fireRate = 0.5f, range = 35f, magazineSize = 6, reloadTime = 2.2f },
    };

    [Header("Munição")]
    public int currentAmmo;
    public int reserveAmmo = 120;

    [Header("Online")]
    [Tooltip("Ligado = o servidor decide o dano (envia SendShoot). Desligado = dano local (modo offline/teste).")]
    public bool serverAuthoritative = true;
    public OnlineGameClient onlineClient;

    [Header("Referências")]
    public Camera playerCamera;
    public Transform muzzle;            // ponta da arma (efeito de disparo)
    public GameObject tracerPrefab;     // opcional: linha do tiro
    public AudioSource shootSound;      // opcional

    public bool IsReloading { get; private set; }

    public event Action<int, int> OnAmmoChanged;
    public event Action<string> OnWeaponEquipped; // weaponId

    private float nextFireTime;
    private bool isFiring;              // segurar o botão (celular)

    private void Awake()
    {
        currentAmmo = magazineSize;
        if (playerCamera == null && Camera.main != null)
        {
            playerCamera = Camera.main;
        }
        if (onlineClient == null)
        {
            onlineClient = FindObjectOfType<OnlineGameClient>();
        }
    }

    private void Update()
    {
        // PC: segurar o botão esquerdo atira.
        bool mouseFire = Input.GetMouseButton(0);

        if ((mouseFire || isFiring) && Time.time >= nextFireTime && !IsReloading)
        {
            Shoot();
        }

        // Recarregar com R (PC).
        if (Input.GetKeyDown(KeyCode.R))
        {
            StartCoroutine(Reload());
        }
    }

    /// <summary>Dispara um tiro por Raycast a partir do centro da câmera.</summary>
    public void Shoot()
    {
        if (currentAmmo <= 0)
        {
            StartCoroutine(Reload());
            return;
        }

        nextFireTime = Time.time + fireRate;
        currentAmmo--;
        OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, range))
        {
            // Acertou um jogador remoto? -> servidor decide o dano.
            NetworkPlayer networkPlayer = hit.collider.GetComponent<NetworkPlayer>();
            if (networkPlayer == null)
            {
                networkPlayer = hit.collider.GetComponentInParent<NetworkPlayer>();
            }

            if (networkPlayer != null)
            {
                if (serverAuthoritative && onlineClient != null && onlineClient.IsConnected)
                {
                    onlineClient.SendShoot(networkPlayer.PlayerId, weaponId);
                }
                else
                {
                    // Offline / sem servidor: aplica o dano localmente.
                    networkPlayer.SetHealth(networkPlayer.CurrentHealth - damage);
                }
            }
            else
            {
                // Acertou um bot local (EnemyAI) — só existe offline.
                EnemyAI enemy = hit.collider.GetComponent<EnemyAI>();
                if (enemy == null)
                {
                    enemy = hit.collider.GetComponentInParent<EnemyAI>();
                }
                if (enemy != null)
                {
                    enemy.TakeDamage(damage);
                }

                // Acertou outro jogador local? (só em teste offline)
                PlayerHealth player = hit.collider.GetComponent<PlayerHealth>();
                if (player != null && player.gameObject != gameObject)
                {
                    player.TakeDamage(damage);
                }
            }

            SpawnTracer(muzzle != null ? muzzle.position : ray.origin, hit.point);
        }
        else
        {
            SpawnTracer(muzzle != null ? muzzle.position : ray.origin, ray.origin + ray.direction * range);
        }

        if (shootSound != null)
        {
            shootSound.Play();
        }
    }

    private void SpawnTracer(Vector3 from, Vector3 to)
    {
        if (tracerPrefab == null)
        {
            return;
        }

        GameObject tracer = Instantiate(tracerPrefab, from, Quaternion.identity);
        var line = tracer.GetComponent<LineRenderer>();
        if (line != null)
        {
            line.SetPosition(0, from);
            line.SetPosition(1, to);
        }
        Destroy(tracer, 0.08f);
    }

    public IEnumerator Reload()
    {
        if (IsReloading || currentAmmo == magazineSize || reserveAmmo <= 0)
        {
            yield break;
        }

        IsReloading = true;
        yield return new WaitForSeconds(reloadTime);

        int needed = magazineSize - currentAmmo;
        int taken = Mathf.Min(needed, reserveAmmo);
        currentAmmo += taken;
        reserveAmmo -= taken;
        IsReloading = false;
        OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
    }

    /// <summary>Equipa uma arma pelo weaponId (loot, loja ou inventário).
    /// Recarrega o pente cheio; a reserva é mantida.</summary>
    public void EquipWeapon(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        WeaponStats stats = FindStats(id);
        if (stats == null)
        {
            Debug.LogWarning("[WeaponController] Arma desconhecida: " + id);
            return;
        }

        weaponId = stats.id;
        weaponName = stats.displayName;
        damage = stats.damage;
        fireRate = stats.fireRate;
        range = stats.range;
        magazineSize = stats.magazineSize;
        reloadTime = stats.reloadTime;
        currentAmmo = magazineSize;
        IsReloading = false;
        OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        OnWeaponEquipped?.Invoke(weaponId);
    }

    /// <summary>Soma munição de reserva (loot de munição).</summary>
    public void AddReserveAmmo(int amount)
    {
        reserveAmmo = Mathf.Max(0, reserveAmmo + amount);
        OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
    }

    private WeaponStats FindStats(string id)
    {
        if (weaponTable == null)
        {
            return null;
        }
        foreach (WeaponStats stats in weaponTable)
        {
            if (stats != null && stats.id == id)
            {
                return stats;
            }
        }
        return null;
    }

    /// <summary>Chamado pelos botões de tiro do celular.</summary>
    public void SetFiring(bool firing)
    {
        isFiring = firing;
    }

    /// <summary>Chamado pelo botão de recarregar do celular.</summary>
    public void MobileReload()
    {
        StartCoroutine(Reload());
    }
}
