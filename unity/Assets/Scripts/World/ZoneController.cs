using UnityEngine;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — zona segura que encolhe.
/// ONLINE: o servidor é a autoridade — ApplyServerZone(cx, cz, radius, phase)
/// recebe a zona do servidor ("zone") e desliga o encolhimento local.
/// OFFLINE: o comportamento original é mantido (encolhe sozinha por fases).
/// A zona é um círculo no mapa. Fora dela, o jogador leva dano por segundo.
/// </summary>
public class ZoneController : MonoBehaviour
{
    [Header("Zona")]
    public float startRadius = 90f;
    public float minRadius = 8f;
    public float shrinkAmount = 15f;     // quanto o raio diminui por fase
    public float timeBetweenShrinks = 45f;
    public float shrinkDuration = 10f;

    [Header("Dano fora da zona")]
    public int damagePerSecond = 2;
    public int damageIncreasePerPhase = 2;

    [Header("Visual (opcional)")]
    public GameObject zoneRing;           // cilindro transparente / linha do círculo

    public float CurrentRadius { get; private set; }
    public float TimeUntilNextShrink { get; private set; }
    public int CurrentPhase { get; private set; }

    /// <summary>True quando a zona é controlada pelo servidor (online).</summary>
    public bool ServerDriven { get; private set; }

    /// <summary>Centro atual da zona (x, z).</summary>
    public Vector2 ZoneCenter => new Vector2(transform.position.x, transform.position.z);

    private Transform player;
    private float damageTimer;
    private float shrinkTimer;
    private float targetRadius;
    private bool isShrinking;

    private void Start()
    {
        CurrentRadius = startRadius;
        targetRadius = startRadius;
        TimeUntilNextShrink = timeBetweenShrinks;

        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null)
        {
            player = playerObject.transform;
        }

        UpdateZoneVisual();
    }

    private void Update()
    {
        if (player == null)
        {
            return;
        }

        // --- Encolhimento local (só offline; online o servidor manda) ---
        if (!ServerDriven)
        {
            if (!isShrinking)
            {
                TimeUntilNextShrink -= Time.deltaTime;

                if (TimeUntilNextShrink <= 0f && CurrentRadius > minRadius)
                {
                    isShrinking = true;
                    shrinkTimer = shrinkDuration;
                    targetRadius = Mathf.Max(minRadius, CurrentRadius - shrinkAmount);
                    CurrentPhase++;
                }
            }
            else
            {
                // Encolhe aos poucos até o raio alvo.
                shrinkTimer -= Time.deltaTime;
                float step = (CurrentRadius - targetRadius) / Mathf.Max(shrinkTimer, 0.01f) * Time.deltaTime;
                CurrentRadius = Mathf.Max(targetRadius, CurrentRadius - step);
                UpdateZoneVisual();

                if (shrinkTimer <= 0f || CurrentRadius <= targetRadius)
                {
                    CurrentRadius = targetRadius;
                    isShrinking = false;
                    TimeUntilNextShrink = timeBetweenShrinks;
                    UpdateZoneVisual();
                }
            }
        }

        // --- Dano fora da zona (vale online e offline) ---
        float distanceToCenter = Vector3.Distance(
            new Vector3(player.position.x, 0f, player.position.z),
            new Vector3(transform.position.x, 0f, transform.position.z));

        if (distanceToCenter > CurrentRadius)
        {
            damageTimer += Time.deltaTime;
            if (damageTimer >= 1f)
            {
                damageTimer = 0f;
                var health = player.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    health.TakeDamage(damagePerSecond + damageIncreasePerPhase * CurrentPhase);
                }
            }
        }
        else
        {
            damageTimer = 0f;
        }
    }

    /// <summary>
    /// Aplica a zona enviada pelo servidor ("zone" {cx, cz, radius, phase}).
    /// Move o centro, define o raio e desliga o encolhimento local.
    /// </summary>
    public void ApplyServerZone(float cx, float cz, float radius, int phase = -1)
    {
        ServerDriven = true;
        isShrinking = false;

        Vector3 pos = transform.position;
        pos.x = cx;
        pos.z = cz;
        transform.position = pos;

        CurrentRadius = Mathf.Max(minRadius, radius);
        targetRadius = CurrentRadius;
        if (phase >= 0)
        {
            CurrentPhase = phase;
        }
        TimeUntilNextShrink = 0f;
        UpdateZoneVisual();
    }

    /// <summary>Volta ao modo local (ex.: fim da partida online / teste offline).</summary>
    public void SetLocalMode()
    {
        ServerDriven = false;
        TimeUntilNextShrink = timeBetweenShrinks;
    }

    /// <summary>True se a posição está dentro da zona segura.</summary>
    public bool IsInsideZone(Vector3 position)
    {
        float distance = Vector3.Distance(
            new Vector3(position.x, 0f, position.z),
            new Vector3(transform.position.x, 0f, transform.position.z));
        return distance <= CurrentRadius;
    }

    private void UpdateZoneVisual()
    {
        if (zoneRing == null)
        {
            return;
        }

        // O anel é um cilindro achatado; escala = diâmetro da zona.
        zoneRing.transform.localScale = new Vector3(CurrentRadius * 2f, 1f, CurrentRadius * 2f);
    }
}
