using UnityEngine;

// ============================================================================
// BATTLE ROYALE 2025 ONLINE — NetworkPlayer (remote player / bot avatar)
// Represents one other player in the match. The server is authoritative:
// positions arrive via "player:moved" and are interpolated locally (never
// teleported), health arrives via "player:hit", death via "player:died".
// Bots sent by the server (roster entries with bot=true) use this same class;
// local EnemyAI bots are disabled online (see EnemyAI.IsServerBot).
// Attach to the remote-player prefab referenced by MatchManager.
// The prefab needs a visible body (capsule or character model). The verified
// badge and name label are optional and null-safe.
// ============================================================================
public class NetworkPlayer : MonoBehaviour
{
    [Header("Identidade")]
    public string PlayerId { get; private set; }
    public string Username { get; private set; }
    public bool IsBot { get; private set; }
    public bool IsLocal { get; private set; }
    public bool Verified { get; private set; }

    [Header("Vida")]
    public int maxHealth = 100;
    public int CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    [Header("Sincronização")]
    [Tooltip("Quão rápido o avatar persegue a posição recebida do servidor.")]
    public float lerpSpeed = 12f;

    [Header("Visual (opcional)")]
    [Tooltip("Marcador de verificado (ex.: pequeno sprite/quad com ✓). Ligado só se Verified.")]
    public GameObject verifiedBadge;
    [Tooltip("Rótulo 3D com o nome do jogador (TextMesh), opcional.")]
    public TextMesh playerNameText;
    [Tooltip("Barra de vida flutuante (Slider), opcional.")]
    public UnityEngine.UI.Slider healthBar;

    private Vector3 targetPosition;
    private float targetRotY;
    private bool hasTargetPosition;

    private void Awake()
    {
        CurrentHealth = maxHealth;
        targetPosition = transform.position;
        targetRotY = transform.eulerAngles.y;
    }

    private void Update()
    {
        if (IsDead || !hasTargetPosition)
        {
            return;
        }

        // Interpola posição e rotação em direção ao último estado do servidor.
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * lerpSpeed);
        float newRotY = Mathf.LerpAngle(transform.eulerAngles.y, targetRotY, Time.deltaTime * lerpSpeed);
        transform.rotation = Quaternion.Euler(0f, newRotY, 0f);
    }

    /// <summary>Initializes a remote player (or server bot) from a roster entry.</summary>
    public void Initialize(string id, string username, bool verified, bool isBot)
    {
        PlayerId = id;
        Username = username;
        Verified = verified;
        IsBot = isBot;
        IsLocal = false;
        CurrentHealth = maxHealth;
        IsDead = false;

        if (playerNameText != null)
        {
            playerNameText.text = username;
        }

        ShowVerifiedBadge(verified);
        UpdateHealthBar();
    }

    /// <summary>Compatibility overload (DevKit prototype signature).</summary>
    public void Initialize(string id, bool isLocal)
    {
        Initialize(id, id, false, false);
        IsLocal = isLocal;
    }

    /// <summary>Called by MatchManager when "player:moved" arrives for this id.
    /// Stores the target; Update() lerps toward it.</summary>
    public void ApplyRemotePosition(Vector3 position, float rotY)
    {
        if (IsLocal || IsDead)
        {
            return;
        }

        targetPosition = position;
        targetRotY = rotY;
        hasTargetPosition = true;
    }

    /// <summary>Compatibility overload (DevKit prototype signature).</summary>
    public void ApplyRemotePosition(Vector3 position)
    {
        ApplyRemotePosition(position, transform.eulerAngles.y);
    }

    /// <summary>Applies server-authoritative health (from "player:hit").</summary>
    public void SetHealth(int hp)
    {
        if (IsDead)
        {
            return;
        }

        CurrentHealth = Mathf.Clamp(hp, 0, maxHealth);
        UpdateHealthBar();

        if (CurrentHealth <= 0)
        {
            Die();
        }
    }

    /// <summary>Shows or hides the verified badge (✓) above the player.</summary>
    public void ShowVerifiedBadge(bool show)
    {
        if (verifiedBadge != null)
        {
            verifiedBadge.SetActive(show);
        }
    }

    /// <summary>Death: falls over and stops syncing. The object is removed
    /// by MatchManager after a few seconds.</summary>
    public void Die()
    {
        if (IsDead)
        {
            return;
        }

        IsDead = true;
        CurrentHealth = 0;
        UpdateHealthBar();

        var controller = GetComponent<CharacterController>();
        if (controller != null)
        {
            controller.enabled = false;
        }

        transform.Rotate(90f, 0f, 0f);
    }

    private void UpdateHealthBar()
    {
        if (healthBar != null)
        {
            healthBar.maxValue = maxHealth;
            healthBar.value = CurrentHealth;
        }
    }
}
