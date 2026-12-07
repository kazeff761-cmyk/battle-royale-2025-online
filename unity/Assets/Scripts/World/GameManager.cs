using UnityEngine;
using System;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — gerenciador da partida.
/// OFFLINE: conta jogadores vivos e eliminações, e decide vitória ou derrota.
/// 1 jogador + 10 bots (11 vivos no início).
/// ONLINE: delega ao MatchManager — o servidor é a autoridade para vivos,
/// mortes e fim de partida. Neste modo StartMatch NÃO spawna bots locais
/// (os bots vêm do servidor como NetworkPlayers) e RegisterKill/RegisterPlayerDeath
/// não decidem vitória/derrota sozinhos.
/// </summary>
public class GameManager : MonoBehaviour
{
    [Header("Partida")]
    public int totalBots = 10;

    [Header("Referências")]
    public GameObject playerPrefab;
    public Transform playerSpawnPoint;
    public GameObject[] enemyPrefabs;
    public Transform[] enemySpawnPoints;

    [Header("Online (opcional)")]
    [Tooltip("Se preenchido e online, o GameManager delega contagem e fim de partida ao MatchManager/servidor.")]
    public MatchManager matchManager;

    public int AliveCount { get; private set; }
    public int KillCount { get; private set; }
    public bool IsGameOver { get; private set; }

    /// <summary>True quando uma partida online está em andamento.</summary>
    public bool OnlineMode => matchManager != null && matchManager.IsOnline;

    public event Action<int> OnAliveChanged;
    public event Action<int> OnKillChanged;
    public event Action<bool> OnGameOver;   // true = vitória, false = derrota

    private void Start()
    {
        // Online: o MatchManager assume (roster/avião/zona vêm do servidor).
        if (OnlineMode)
        {
            return;
        }

        StartMatch();
    }

    public void StartMatch()
    {
        if (OnlineMode)
        {
            Debug.LogWarning("[GameManager] StartMatch ignorado: partida online ativa (MatchManager).");
            return;
        }

        KillCount = 0;
        IsGameOver = false;

        // Spawna os bots nos pontos definidos na cena.
        // (Quando o GameManager é criado em runtime pelo RuntimeBootstrap,
        // enemySpawnPoints/enemyPrefabs são nulos: sem esta guarda o Start()
        // quebra com NullReferenceException em todo lançamento.)
        int spawned = 0;
        if (enemySpawnPoints != null && enemyPrefabs != null && enemyPrefabs.Length > 0)
        {
            foreach (Transform spawn in enemySpawnPoints)
            {
                if (spawn == null) continue;
                if (spawned >= totalBots)
                {
                    break;
                }

                GameObject prefab = enemyPrefabs[spawned % enemyPrefabs.Length];
                Instantiate(prefab, spawn.position, spawn.rotation);
                spawned++;
            }
        }

        AliveCount = 1 + spawned; // jogador + bots
        OnAliveChanged?.Invoke(AliveCount);
        OnKillChanged?.Invoke(KillCount);
    }

    /// <summary>Chamado por EnemyAI quando um bot morre (offline).
    /// Online, o MatchManager conta as eliminações via "player:died".</summary>
    public void RegisterKill()
    {
        if (IsGameOver)
        {
            return;
        }

        KillCount++;
        OnKillChanged?.Invoke(KillCount);

        if (OnlineMode)
        {
            // O servidor mantém o contador de vivos; não decide vitória aqui.
            return;
        }

        AliveCount = Mathf.Max(0, AliveCount - 1);
        OnAliveChanged?.Invoke(AliveCount);
        CheckWin();
    }

    /// <summary>Chamado por PlayerHealth quando o jogador morre (offline).
    /// Online, o servidor envia "player:died" + "match:ended".</summary>
    public void RegisterPlayerDeath()
    {
        if (IsGameOver || OnlineMode)
        {
            return;
        }

        AliveCount = Mathf.Max(0, AliveCount - 1);
        OnAliveChanged?.Invoke(AliveCount);
        EndGame(false);
    }

    private void CheckWin()
    {
        // Só sobrou o jogador.
        if (AliveCount <= 1)
        {
            EndGame(true);
        }
    }

    private void EndGame(bool victory)
    {
        IsGameOver = true;
        OnGameOver?.Invoke(victory);

        // Libera o cursor para o menu de fim de partida.
        var cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null)
        {
            cameraController.UnlockCursor();
        }
    }
}
