// GameManager — orquestra as fases locais da partida.
// Os bots/jogadores vem do servidor via NetworkPlayer; o GameManager
// NAO cria bots locais. StartMatch tem guarda contra enemySpawnPoints nulos.
using UnityEngine;

public class GameManager : MonoBehaviour
{
    public MatchManager match;
    public BRGameBootstrap bootstrap;

    // Mantido por compatibilidade com a cena antiga; nao usado para spawn
    // de bots (os jogadores vem do servidor). Pode ficar vazio.
    public Transform[] enemySpawnPoints;

    Transform planeTransform;
    float planeSpeed = 30f;

    void Start()
    {
        if (enemySpawnPoints == null) enemySpawnPoints = new Transform[0];
        var plane = GameObject.Find("Plane");
        if (plane != null) planeTransform = plane.transform;
    }

    void Update()
    {
        // O aviao voa sobre o mapa durante a fase Plane.
        if (planeTransform == null) return;
        if (match != null && match.CurrentPhase == MatchManager.Phase.Plane)
        {
            Vector3 p = planeTransform.position;
            p.z += planeSpeed * Time.deltaTime;
            if (p.z > 320f) p.z = -320f;
            planeTransform.position = p;
        }
    }

    public void StartMatch(string mode)
    {
        if (enemySpawnPoints == null) enemySpawnPoints = new Transform[0];
        if (bootstrap != null)
            bootstrap.StartMatch(mode);
        else if (match != null)
            match.StartOnlineMatch(mode);
    }

    public void ReturnToLobby()
    {
        if (bootstrap != null) bootstrap.ReturnToLobby();
    }
}
