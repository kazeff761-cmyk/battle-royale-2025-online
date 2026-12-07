// LootManager — caixas de loot espalhadas pelo mapa.
// PEGAR remove a caixa e avisa o servidor (match.Loot); o que o jogador
// ganha vem do servidor, nunca inventado localmente.
using System.Collections.Generic;
using UnityEngine;

public class LootManager : MonoBehaviour
{
    public MatchManager match;

    class LootItem
    {
        public string id;
        public GameObject go;
    }

    readonly List<LootItem> loots = new List<LootItem>();
    const float PickupRange = 3f;

    void Start()
    {
        SpawnLoot();
    }

    void SpawnLoot()
    {
        Vector3[] spots = new Vector3[]
        {
            new Vector3(5f, 0f, 8f), new Vector3(-12f, 0f, -6f), new Vector3(20f, 0f, -15f),
            new Vector3(-30f, 0f, 25f), new Vector3(45f, 0f, 10f), new Vector3(-55f, 0f, -35f),
            new Vector3(70f, 0f, -50f), new Vector3(-80f, 0f, 40f), new Vector3(15f, 0f, 60f),
            new Vector3(-20f, 0f, -70f), new Vector3(100f, 0f, 30f), new Vector3(-110f, 0f, -20f)
        };
        for (int i = 0; i < spots.Length; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Loot_" + i;
            go.transform.position = spots[i] + new Vector3(0f, 0.5f, 0f);
            go.transform.localScale = new Vector3(1f, 1f, 1f);
            FF25Materials.ApplyColor(go, new Color(0.95f, 0.8f, 0.2f));
            loots.Add(new LootItem { id = "loot-" + i, go = go });
        }
    }

    public string NearestLootId(Vector3 playerPos)
    {
        string best = null;
        float bestDist = PickupRange;
        foreach (var l in loots)
        {
            if (l.go == null) continue;
            float d = Vector3.Distance(playerPos, l.go.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = l.id;
            }
        }
        return best;
    }

    public void Pickup(string lootId)
    {
        foreach (var l in loots)
        {
            if (l.id != lootId) continue;
            if (l.go != null) Destroy(l.go);
            loots.Remove(l);
            return;
        }
    }
}
