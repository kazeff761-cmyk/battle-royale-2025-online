// NetworkPlayer — representa outro jogador na cena (capsula colorida + nome).
// Os jogadores vem do servidor via MatchManager; nada de bot local aqui.
using UnityEngine;

public class NetworkPlayer : MonoBehaviour
{
    public string playerId;
    public string username;
    public float hp = 100f;
    public bool alive = true;

    TextMesh nameLabel;
    Color baseColor = Color.gray;

    public void Setup(string playerName, Color color)
    {
        username = playerName;
        baseColor = color;
        FF25Materials.ApplyColor(gameObject, color);
        var labelGO = new GameObject("NameLabel");
        labelGO.transform.SetParent(transform, false);
        labelGO.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        nameLabel = labelGO.AddComponent<TextMesh>();
        nameLabel.text = playerName ?? "";
        nameLabel.fontSize = 28;
        nameLabel.anchor = TextAnchor.MiddleCenter;
        nameLabel.alignment = TextAlignment.Center;
        nameLabel.color = Color.white;
        nameLabel.characterSize = 0.12f;
    }

    public void SetPosition(Vector3 pos)
    {
        transform.position = pos;
    }

    public void SetAlive(bool isAlive)
    {
        alive = isAlive;
        gameObject.SetActive(isAlive);
    }

    void Update()
    {
        // O nome sempre olha para a camera principal.
        if (nameLabel == null) return;
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam != null)
            nameLabel.transform.rotation = Quaternion.LookRotation(nameLabel.transform.position - cam.transform.position);
    }
}
