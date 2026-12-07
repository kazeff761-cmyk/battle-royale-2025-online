using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — inteligência artificial dos inimigos (bots).
/// OFFLINE: simula outros jogadores da partida — vagueia, persegue o jogador
/// quando ele está perto e atira com chance de acerto.
/// ONLINE: os bots são NetworkPlayers controlados pelo servidor (o roster
/// marca bot=true). EnemyAI NÃO deve rodar online: ligue IsServerBot (ou
/// deixe o MatchManager/GameManager desativar estes objetos) e a IA local
/// fica completamente desligada.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class EnemyAI : MonoBehaviour
{
    [Header("Vida")]
    public int maxHealth = 100;
    public int currentHealth;

    [Header("Movimento")]
    public float walkSpeed = 3.5f;
    public float chaseSpeed = 5f;
    public float detectionRange = 25f;
    public float attackRange = 18f;
    public float wanderRadius = 20f;

    [Header("Ataque")]
    public int damage = 8;
    public float fireInterval = 1.2f;
    public float hitChance = 0.35f;     // 35% de chance de acertar cada tiro

    [Header("Online")]
    [Tooltip("True = este bot é só visual e o servidor controla tudo via NetworkPlayer. A IA local é desligada.")]
    public bool IsServerBot;

    public bool IsDead { get; private set; }

    private CharacterController controller;
    private Transform player;
    private Vector3 wanderTarget;
    private float nextFireTime;
    private float wanderTimer;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        currentHealth = maxHealth;
    }

    private void Start()
    {
        if (IsServerBot)
        {
            // Online: o servidor move e mata este bot via NetworkPlayer.
            // Desliga a IA local para não lutar contra o servidor.
            enabled = false;
            return;
        }

        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null)
        {
            player = playerObject.transform;
        }
        PickNewWanderTarget();
    }

    /// <summary>Marca este bot como controlado pelo servidor e desliga a IA.</summary>
    public void SetAsServerBot()
    {
        IsServerBot = true;
        enabled = false;
    }

    private void Update()
    {
        if (IsDead || IsServerBot)
        {
            return;
        }

        if (player == null)
        {
            Wander();
            return;
        }

        float distanceToPlayer = Vector3.Distance(transform.position, player.position);
        var playerHealth = player.GetComponent<PlayerHealth>();
        bool playerAlive = playerHealth == null || !playerHealth.IsDead;

        if (playerAlive && distanceToPlayer <= detectionRange)
        {
            // Olha para o jogador.
            Vector3 lookDirection = player.position - transform.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(lookDirection),
                    Time.deltaTime * 5f);
            }

            if (distanceToPlayer > attackRange)
            {
                // Persegue.
                controller.Move(transform.forward * chaseSpeed * Time.deltaTime);
            }
            else
            {
                // Atira.
                if (Time.time >= nextFireTime)
                {
                    nextFireTime = Time.time + fireInterval;
                    ShootAtPlayer(playerHealth);
                }
            }
        }
        else
        {
            Wander();
        }

        // Gravidade simples.
        controller.Move(Vector3.down * 9.8f * Time.deltaTime);
    }

    private void Wander()
    {
        wanderTimer -= Time.deltaTime;

        Vector3 toTarget = wanderTarget - transform.position;
        toTarget.y = 0f;

        if (toTarget.sqrMagnitude < 1f || wanderTimer <= 0f)
        {
            PickNewWanderTarget();
            return;
        }

        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            Quaternion.LookRotation(toTarget),
            Time.deltaTime * 3f);
        controller.Move(transform.forward * walkSpeed * Time.deltaTime);
    }

    private void PickNewWanderTarget()
    {
        Vector3 randomOffset = new Vector3(
            Random.Range(-wanderRadius, wanderRadius),
            0f,
            Random.Range(-wanderRadius, wanderRadius));
        wanderTarget = transform.position + randomOffset;
        wanderTimer = Random.Range(4f, 8f);
    }

    private void ShootAtPlayer(PlayerHealth playerHealth)
    {
        if (playerHealth == null)
        {
            return;
        }

        // Chance de acerto — o bot erra a maioria dos tiros.
        if (Random.value <= hitChance)
        {
            playerHealth.TakeDamage(damage);
        }
    }

    /// <summary>Recebe dano (chamado pelo WeaponController do jogador).</summary>
    public void TakeDamage(int amount)
    {
        if (IsDead || IsServerBot)
        {
            return;
        }

        currentHealth -= amount;

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            Die();
        }
    }

    private void Die()
    {
        IsDead = true;

        // Avisa o GameManager para contar a eliminação.
        GameManager gameManager = FindObjectOfType<GameManager>();
        if (gameManager != null)
        {
            gameManager.RegisterKill();
        }

        // Cai no chão e some depois de alguns segundos.
        controller.enabled = false;
        transform.Rotate(90f, 0f, 0f);
        Destroy(gameObject, 5f);
    }
}
