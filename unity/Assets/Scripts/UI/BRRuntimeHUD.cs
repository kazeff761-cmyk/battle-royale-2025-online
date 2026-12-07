// BRRuntimeHUD — HUD da partida em OnGUI (IMGUI, sem Canvas/TMP).
// Vida, kills, vivos, zona; aviao (PULAR DO AVIAO), queda (PARAQUEDAS),
// PEGAR loot perto, ATOES ATIRAR / RECARREGAR / PULAR + setas de movimento
// (toque) + arrastar lado direito gira a camera.
// Painel central em Connecting ("CONECTANDO..." + VOLTAR AO LOBBY),
// em erro ("SEM CONEXAO" / LastError) e no fim de partida.
// Morte: "VOCE FOI ELIMINADO" + VOLTAR AO LOBBY.
using UnityEngine;

public class BRRuntimeHUD : MonoBehaviour
{
    public MatchManager match;
    public BRGameBootstrap bootstrap;
    public ThirdPersonController controller;
    public WeaponController weapon;
    public PlayerHealth playerHealth;
    public LootManager loot;
    public CameraController cameraController;

    public bool visible;
    public bool IsVisible { get { return visible; } }
    public string bootError;

    GUIStyle labelStyle;
    GUIStyle bigStyle;
    GUIStyle buttonStyle;
    GUIStyle centerStyle;
    bool stylesBuilt;

    Vector2 dragStart;
    bool dragging;
    float dragStartYaw;

    void Update()
    {
        if (!visible) return;
        HandleCameraDrag();
    }

    void HandleCameraDrag()
    {
        // Arrastar no lado direito da tela gira a camera (mouse ou toque).
        if (Input.touchCount > 0)
        {
            foreach (var t in Input.touches)
            {
                if (t.position.x < Screen.width * 0.5f) continue;
                if (t.phase == TouchPhase.Began) { dragging = true; dragStart = t.position; dragStartYaw = cameraController != null ? cameraController.Yaw : 0f; }
                else if (t.phase == TouchPhase.Moved && dragging && cameraController != null)
                    cameraController.Yaw = dragStartYaw + (t.position.x - dragStart.x) * 0.35f;
                else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragging = false;
            }
            return;
        }
        if (Input.GetMouseButtonDown(0) && Input.mousePosition.x > Screen.width * 0.5f)
        {
            dragging = true;
            dragStart = Input.mousePosition;
            dragStartYaw = cameraController != null ? cameraController.Yaw : 0f;
        }
        else if (Input.GetMouseButton(0) && dragging && cameraController != null)
        {
            cameraController.Yaw = dragStartYaw + (Input.mousePosition.x - dragStart.x) * 0.35f;
        }
        else if (Input.GetMouseButtonUp(0))
        {
            dragging = false;
        }
    }

    public void Show()
    {
        visible = true;
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        visible = false;
        gameObject.SetActive(false);
    }

    public void ShowError(string message)
    {
        bootError = message;
        Show();
    }

    void BuildStyles()
    {
        if (stylesBuilt) return;
        stylesBuilt = true;
        float scale = Mathf.Clamp(Screen.width / 1000f, 0.7f, 1.5f);

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = Mathf.RoundToInt(18 * scale);
        labelStyle.fontStyle = FontStyle.Bold;
        labelStyle.normal.textColor = Color.white;
        labelStyle.alignment = TextAnchor.MiddleLeft;

        bigStyle = new GUIStyle(GUI.skin.label);
        bigStyle.fontSize = Mathf.RoundToInt(30 * scale);
        bigStyle.fontStyle = FontStyle.Bold;
        bigStyle.normal.textColor = Color.white;
        bigStyle.alignment = TextAnchor.MiddleCenter;
        bigStyle.wordWrap = true;

        centerStyle = new GUIStyle(GUI.skin.label);
        centerStyle.fontSize = Mathf.RoundToInt(18 * scale);
        centerStyle.normal.textColor = Color.white;
        centerStyle.alignment = TextAnchor.MiddleCenter;
        centerStyle.wordWrap = true;

        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.fontSize = Mathf.RoundToInt(18 * scale);
        buttonStyle.fontStyle = FontStyle.Bold;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.alignment = TextAnchor.MiddleCenter;
    }

    void OnGUI()
    {
        if (!visible) return;
        BuildStyles();

        // Painel central: conectando / erro / fim de partida / morte.
        if (match != null && match.CurrentPhase == MatchManager.Phase.Connecting)
        {
            DrawCenterPanel("CONECTANDO...", null, true);
            return;
        }
        if (!string.IsNullOrEmpty(bootError))
        {
            DrawCenterPanel(bootError, null, true);
            return;
        }
        if (match == null)
        {
            DrawCenterPanel("SEM CONEXÃO", "Não foi possível conectar ao servidor.", true);
            return;
        }
        if (!string.IsNullOrEmpty(match.LastError) && match.CurrentPhase == MatchManager.Phase.Idle)
        {
            DrawCenterPanel("ERRO", match.LastError, true);
            return;
        }
        if (match.CurrentPhase == MatchManager.Phase.Ended)
        {
            string result = "FIM DE PARTIDA";
            var r = match.LastMatchResult;
            if (r != null)
                result += "\nColocação: #" + r.placement + "\nXP: " + r.xp + "   •   Pontos: " + r.rankPoints +
                    "   •   Diamantes: " + r.diamonds + "\nAbates: " + r.kills;
            DrawCenterPanel(result, null, true);
            return;
        }
        if (playerHealth != null && !playerHealth.IsAlive)
        {
            DrawCenterPanel("VOCÊ FOI ELIMINADO", null, true);
            return;
        }

        DrawInGame();
    }

    void DrawCenterPanel(string title, string subtitle, bool showLobbyButton)
    {
        float w = Mathf.Min(Screen.width * 0.8f, 560f);
        float h = string.IsNullOrEmpty(subtitle) ? 190f : 250f;
        if (title != null && title.Contains("\n")) h += 90f;
        float x = (Screen.width - w) / 2f;
        float y = (Screen.height - h) / 2f;
        GUI.Box(new Rect(x, y, w, h), "");
        GUI.Label(new Rect(x + 16f, y + 14f, w - 32f, 90f), title, bigStyle);
        if (!string.IsNullOrEmpty(subtitle))
            GUI.Label(new Rect(x + 16f, y + 100f, w - 32f, 60f), subtitle, centerStyle);
        if (showLobbyButton && GUI.Button(new Rect(x + 40f, y + h - 66f, w - 80f, 52f), "VOLTAR AO LOBBY", buttonStyle))
        {
            bootError = null;
            if (bootstrap != null) bootstrap.ReturnToLobby();
        }
    }

    void DrawInGame()
    {
        float margin = 16f;

        // Topo: vida, kills, vivos, zona.
        int hp = playerHealth != null ? playerHealth.Hp : 100;
        int alive = match != null ? match.AliveCount : 0;
        int kills = match != null ? match.Kills : 0;
        GUI.Label(new Rect(margin, 10f, 420f, 30f), "❤ " + hp + "    •    💀 " + kills + "    •    Vivos: " + alive, labelStyle);
        if (match != null && match.ZoneRadius > 0f)
            GUI.Label(new Rect(margin, 42f, 420f, 26f), "Zona: raio " + Mathf.RoundToInt(match.ZoneRadius) + "m", labelStyle);
        if (weapon != null)
            GUI.Label(new Rect(margin, 74f, 420f, 26f), "Munição: " + weapon.Ammo + "/" + weapon.MagazineSize, labelStyle);

        // Fase do aviao / queda.
        if (match != null && match.CurrentPhase == MatchManager.Phase.Plane)
        {
            if (GUI.Button(new Rect(Screen.width / 2f - 130f, Screen.height - 220f, 260f, 64f), "PULAR DO AVIÃO", buttonStyle))
            {
                match.JumpFromPlane();
                if (controller != null) controller.StartFalling();
            }
        }
        else if (match != null && match.CurrentPhase == MatchManager.Phase.Falling)
        {
            if (GUI.Button(new Rect(Screen.width / 2f - 130f, Screen.height - 220f, 260f, 64f), "🪂  PARAQUEDAS", buttonStyle))
            {
                if (controller != null) controller.OpenParachute();
                match.OpenParachute();
            }
        }

        // Loot perto.
        string nearLoot = loot != null && controller != null ? loot.NearestLootId(controller.transform.position) : null;
        if (!string.IsNullOrEmpty(nearLoot))
        {
            if (GUI.Button(new Rect(Screen.width / 2f - 90f, Screen.height - 300f, 180f, 56f), "PEGAR", buttonStyle))
            {
                loot.Pickup(nearLoot);
                if (match != null) match.Loot(nearLoot);
            }
        }

        // Setas de movimento (lado esquerdo, baixo).
        float ax = margin;
        float ay = Screen.height - 210f;
        float ab = 64f;
        DrawMoveButton(new Rect(ax + ab, ay, ab, ab), "▲", new Vector2(0f, 1f));
        DrawMoveButton(new Rect(ax, ay + ab, ab, ab), "◀", new Vector2(-1f, 0f));
        DrawMoveButton(new Rect(ax + ab, ay + ab, ab, ab), "▼", new Vector2(0f, -1f));
        DrawMoveButton(new Rect(ax + ab * 2f, ay + ab, ab, ab), "▶", new Vector2(1f, 0f));

        // Acoes (lado direito, baixo).
        float bx = Screen.width - margin - 150f;
        float by = Screen.height - 210f;
        if (GUI.Button(new Rect(bx, by, 150f, 64f), "ATIRAR", buttonStyle))
        {
            if (weapon != null) weapon.Shoot();
        }
        if (GUI.Button(new Rect(bx, by + 76f, 150f, 52f), "RECARREGAR", buttonStyle))
        {
            if (weapon != null) weapon.Reload();
        }
        if (GUI.Button(new Rect(bx, by + 140f, 150f, 52f), "PULAR", buttonStyle))
        {
            if (controller != null) controller.Jump();
            if (match != null) match.Jump();
        }
    }

    void DrawMoveButton(Rect rect, string label, Vector2 dir)
    {
        bool pressed = GUI.RepeatButton(rect, label, buttonStyle);
        if (controller == null) return;
        if (pressed)
            controller.moveInput = dir;
        else if (controller.moveInput == dir)
            controller.moveInput = Vector2.zero;
    }
}
