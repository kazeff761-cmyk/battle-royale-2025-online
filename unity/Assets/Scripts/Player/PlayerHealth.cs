// PlayerHealth — vida do jogador local (100).
// Morreu: avisa o MatchManager e o HUD mostra "VOCE FOI ELIMINADO".
using System;
using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    public int MaxHp = 100;
    public int Hp { get; private set; }
    public bool IsAlive { get; private set; }
    public MatchManager match;

    public event Action OnDied;

    void Awake()
    {
        Hp = MaxHp;
        IsAlive = true;
    }

    public void TakeDamage(int damage)
    {
        if (!IsAlive || damage <= 0) return;
        Hp = Mathf.Max(0, Hp - damage);
        if (Hp <= 0)
            Die();
    }

    public void Heal(int amount)
    {
        if (!IsAlive) return;
        Hp = Mathf.Min(MaxHp, Hp + amount);
    }

    public void ResetHealth()
    {
        Hp = MaxHp;
        IsAlive = true;
    }

    void Die()
    {
        IsAlive = false;
        if (match != null) match.NotifyLocalDeath();
        if (OnDied != null) OnDied();
    }
}
