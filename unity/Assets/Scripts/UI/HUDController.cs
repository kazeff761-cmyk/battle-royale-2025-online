using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — interface do jogador (HUD).
/// Mostra vida, munição, jogadores vivos, eliminações, tempo da zona,
/// prompts de loot/veículo, selo de verificado e o kill feed.
/// ONLINE: as telas de vitória/derrota locais são suprimidas — o fim da
/// partida vem do servidor ("match:ended") e é mostrado pelo UIManager.
/// Arraste os componentes de UI nos campos no Inspector (todos opcionais).
/// </summary>
public class HUDController : MonoBehaviour
{
    [Header("HUD")]
    public Slider healthBar;
    public TextMeshProUGUI healthText;
    public TextMeshProUGUI ammoText;
    public TextMeshProUGUI aliveText;
    public TextMeshProUGUI killsText;
    public TextMeshProUGUI zoneTimerText;

    [Header("Prompts de interação")]
    public TextMeshProUGUI lootPromptText;
    public TextMeshProUGUI vehiclePromptText;

    [Header("Online")]
    public GameObject verifiedBadge;
    public TextMeshProUGUI killFeedText;
    [Tooltip("Quantas linhas o kill feed guarda.")]
    public int killFeedMaxLines = 5;

    [Header("Telas de fim de partida (só offline)")]
    public GameObject victoryPanel;
    public GameObject defeatPanel;
    public TextMeshProUGUI finalStatsText;

    [Header("Referências")]
    public PlayerHealth playerHealth;
    public WeaponController weapon;
    public GameManager gameManager;
    public ZoneController zone;
    public MatchManager matchManager;

    private readonly List<string> killFeedLines = new List<string>();

    private void Start()
    {
        if (victoryPanel != null) victoryPanel.SetActive(false);
        if (defeatPanel != null) defeatPanel.SetActive(false);
        HideLootPrompt();
        HideVehiclePrompt();

        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += UpdateHealth;
            playerHealth.OnDied += OnPlayerDied;
            UpdateHealth(playerHealth.currentHealth, playerHealth.maxHealth);
        }

        if (weapon != null)
        {
            weapon.OnAmmoChanged += UpdateAmmo;
            UpdateAmmo(weapon.currentAmmo, weapon.reserveAmmo);
        }

        if (gameManager != null)
        {
            gameManager.OnAliveChanged += UpdateAlive;
            gameManager.OnKillChanged += UpdateKills;
            gameManager.OnGameOver += OnGameOver;
            UpdateAlive(gameManager.AliveCount);
            UpdateKills(gameManager.KillCount);
        }

        if (matchManager != null)
        {
            matchManager.OnAliveChanged += UpdateAlive;
            matchManager.OnKillChanged += UpdateKills;
        }
    }

    private void Update()
    {
        if (zone != null && zoneTimerText != null)
        {
            zoneTimerText.text = $"Zona: {Mathf.CeilToInt(zone.TimeUntilNextShrink)}s  •  Raio {Mathf.RoundToInt(zone.CurrentRadius)}m";
        }
    }

    // --- Atualizações básicas ---------------------------------------------------

    private void UpdateHealth(int current, int max)
    {
        if (healthBar != null)
        {
            healthBar.maxValue = max;
            healthBar.value = current;
        }
        if (healthText != null)
        {
            healthText.text = $"{current} / {max}";
        }
    }

    private void UpdateAmmo(int current, int reserve)
    {
        if (ammoText != null)
        {
            ammoText.text = weapon != null && weapon.IsReloading
                ? "Recarregando..."
                : $"{current} / {reserve}";
        }
    }

    private void UpdateAlive(int alive)
    {
        if (aliveText != null)
        {
            aliveText.text = $"Vivos: {alive}";
        }
    }

    private void UpdateKills(int kills)
    {
        if (killsText != null)
        {
            killsText.text = $"Eliminações: {kills}";
        }
    }

    /// <summary>Chamado pelo MatchManager (online) para definir o contador de vivos.</summary>
    public void SetAliveCount(int alive)
    {
        UpdateAlive(alive);
    }

    // --- Zona (online) ------------------------------------------------------------

    /// <summary>Mostra o raio/fase da zona vindos do servidor.</summary>
    public void SetZoneInfo(float radius, int phase)
    {
        if (zoneTimerText != null)
        {
            zoneTimerText.text = $"Zona: Raio {Mathf.RoundToInt(radius)}m  •  Fase {phase}";
        }
    }

    // --- Prompts ----------------------------------------------------------------------

    public void ShowLootPrompt(string message)
    {
        if (lootPromptText != null)
        {
            lootPromptText.gameObject.SetActive(true);
            lootPromptText.text = message;
        }
    }

    public void HideLootPrompt()
    {
        if (lootPromptText != null)
        {
            lootPromptText.gameObject.SetActive(false);
        }
    }

    public void ShowVehiclePrompt(string message)
    {
        if (vehiclePromptText != null)
        {
            vehiclePromptText.gameObject.SetActive(true);
            vehiclePromptText.text = message;
        }
    }

    public void HideVehiclePrompt()
    {
        if (vehiclePromptText != null)
        {
            vehiclePromptText.gameObject.SetActive(false);
        }
    }

    // --- Verificado / kill feed ----------------------------------------------------------

    /// <summary>Mostra o selo ✓ se o jogador local é verificado.</summary>
    public void SetVerified(bool verified)
    {
        if (verifiedBadge != null)
        {
            verifiedBadge.SetActive(verified);
        }
    }

    /// <summary>Adiciona uma linha ao kill feed (ex.: "Você eliminou Fulano").</summary>
    public void AddKillFeed(string line)
    {
        if (killFeedText == null || string.IsNullOrEmpty(line))
        {
            return;
        }

        killFeedLines.Add(line);
        while (killFeedLines.Count > killFeedMaxLines)
        {
            killFeedLines.RemoveAt(0);
        }
        killFeedText.text = string.Join("\n", killFeedLines);
    }

    // --- Fim de partida -------------------------------------------------------------------

    private void OnPlayerDied()
    {
        // Online: o servidor decide o fim (player:died + match:ended).
        if (matchManager != null && matchManager.IsOnline)
        {
            return;
        }
        gameManager?.RegisterPlayerDeath();
    }

    private void OnGameOver(bool victory)
    {
        // Online: o UIManager mostra a tela de fim com colocação/XP.
        if (matchManager != null && matchManager.IsOnline)
        {
            return;
        }

        if (finalStatsText != null && gameManager != null)
        {
            finalStatsText.text = $"Eliminações: {gameManager.KillCount}";
        }

        if (victory && victoryPanel != null)
        {
            victoryPanel.SetActive(true);
        }
        else if (!victory && defeatPanel != null)
        {
            defeatPanel.SetActive(true);
        }
    }

    /// <summary>Botão "Jogar novamente" nas telas de fim de partida.</summary>
    public void RestartMatch()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }
}
