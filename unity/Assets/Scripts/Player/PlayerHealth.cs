using UnityEngine;
using System;

/// <summary>
/// BATTLE ROYALE 2025 — vida do jogador.
/// HP 100. Recebe dano, regenera devagar fora de combate e morre aos 0.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [Header("Vida")]
    public int maxHealth = 100;
    public int currentHealth;

    [Header("Regeneração")]
    public float regenDelay = 5f;
    public float regenRate = 5f;

    public bool IsDead { get; private set; }

    public event Action<int, int> OnHealthChanged;
    public event Action OnDied;

    private float lastDamageTime;

    private void Awake()
    {
        currentHealth = maxHealth;
    }

    private void Update()
    {
        if (IsDead)
        {
            return;
        }

        // Regenera após alguns segundos sem levar dano.
        if (currentHealth < maxHealth && Time.time - lastDamageTime > regenDelay)
        {
            currentHealth = Mathf.Min(maxHealth, currentHealth + Mathf.RoundToInt(regenRate * Time.deltaTime));
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    /// <summary>Aplica dano ao jogador. Chamado por EnemyAI e pela zona.</summary>
    public void TakeDamage(int amount)
    {
        if (IsDead || amount <= 0)
        {
            return;
        }

        currentHealth -= amount;
        lastDamageTime = Time.time;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            Die();
        }
    }

    public void Heal(int amount)
    {
        if (IsDead)
        {
            return;
        }

        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    /// <summary>Define a vida com o valor autoritativo do servidor.</summary>
    public void SetHealth(int hp)
    {
        if (IsDead && hp > 0)
        {
            return; // morto continua morto; o servidor decide a ressurreição (não há).
        }
        currentHealth = Mathf.Clamp(hp, 0, maxHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        if (currentHealth <= 0)
        {
            currentHealth = 0;
            Die();
        }
    }

    private void Die()
    {
        IsDead = true;
        OnDied?.Invoke();

        // Desliga o controle do jogador.
        var controller = GetComponent<ThirdPersonController>();
        if (controller != null)
        {
            controller.enabled = false;
        }
    }
}
