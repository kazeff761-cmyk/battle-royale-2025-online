// ZoneController — visual da zona segura (cilindro translucido).
// Os valores (x, z, raio) vem do servidor via MatchManager (zone_update /
// match_state). Sem zona do servidor, o cilindro fica escondido.
using UnityEngine;

public class ZoneController : MonoBehaviour
{
    public MatchManager match;

    GameObject visual;
    float currentRadius;

    void Start()
    {
        visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        visual.name = "ZoneVisual";
        visual.transform.SetParent(transform, false);
        visual.transform.position = new Vector3(0f, 0.5f, 0f);
        visual.transform.localScale = new Vector3(600f, 1f, 600f);
        var mat = FF25Materials.Transparent(new Color(1f, 0.15f, 0.15f, 0.18f));
        if (mat != null)
        {
            var r = visual.GetComponent<Renderer>();
            if (r != null) r.material = mat;
        }
        visual.SetActive(false);
        currentRadius = 0f;
    }

    void Update()
    {
        if (match == null || visual == null) return;
        if (match.ZoneRadius <= 0f)
        {
            visual.SetActive(false);
            return;
        }
        visual.SetActive(true);
        visual.transform.position = new Vector3(match.ZoneX, 0.5f, match.ZoneZ);
        float diameter = match.ZoneRadius * 2f;
        visual.transform.localScale = new Vector3(diameter, 1f, diameter);
        currentRadius = match.ZoneRadius;
    }

    public void UpdateZone(float x, float z, float radius)
    {
        if (visual == null) return;
        visual.SetActive(radius > 0f);
        visual.transform.position = new Vector3(x, 0.5f, z);
        visual.transform.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
        currentRadius = radius;
    }

    public float CurrentRadius { get { return currentRadius; } }
}
