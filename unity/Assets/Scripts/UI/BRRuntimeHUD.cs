using UnityEngine;

// ============================================================================
// FF 25 — BRRuntimeHUD (HUD da partida, OnGUI — sem Canvas/TMP)
// Adaptado do protótipo offline para a partida ONLINE: vivos e abates
// vêm do MatchManager (servidor); o fim de partida chega pelo evento
// MatchManager.OnMatchEndedUI (placement, XP, pontos de patente); os
// botões de toque substituem o joystick de Canvas do MobileControls
// (movimento vai direto para ThirdPersonController.mobileMoveInput e
// arrastar o lado direito da tela gira a câmera via
// CameraController.touchLookDelta). A loja e o perfil do HUD usam os
// dados reais do servidor (BRProfile / ApiClient). NÃO há painel de
// administração nem moedas/diamantes falsos.
// ============================================================================
public class BRRuntimeHUD : MonoBehaviour
{
    private PlayerHealth hp;
    private WeaponController weapon;
    private GameManager gm;
    private ZoneController zone;
    private ThirdPersonController mover;
    private CameraController cam;
    private MatchManager match;
    private ApiClient api;
    private ParachuteController parachute;
    private LootManager lootManager;

    private bool showProfile;
    private bool showShop;
    private string shopStatus = "";
    private string killFeed = "";
    private float killFeedUntil;
    private MatchEndedDto endResult;
    private GUIStyle title, panel, text, button;
    private Vector2 shopScroll;

    /// <summary>Erro ao iniciar a partida: o HUD mostra no centro com botão de voltar.</summary>
    public string bootError;

    /// <summary>Mostra um erro no centro da tela (nunca deixa só a tela azul).</summary>
    public void ShowError(string message)
    {
        bootError = message;
    }

    private void Start()
    {
        hp = FindObjectOfType<PlayerHealth>();
        weapon = FindObjectOfType<WeaponController>();
        gm = FindObjectOfType<GameManager>();
        zone = FindObjectOfType<ZoneController>();
        mover = FindObjectOfType<ThirdPersonController>();
        cam = FindObjectOfType<CameraController>();
        match = FindObjectOfType<MatchManager>();
        api = FindObjectOfType<ApiClient>();
        parachute = FindObjectOfType<ParachuteController>();
        lootManager = FindObjectOfType<LootManager>();
        if (hp != null && gm != null) hp.OnDied += gm.RegisterPlayerDeath;
        if (match != null)
        {
            match.OnKillChanged += OnKill;
            match.OnMatchEndedUI += OnMatchEnded;
        }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDestroy()
    {
        if (hp != null && gm != null) hp.OnDied -= gm.RegisterPlayerDeath;
        if (match != null)
        {
            match.OnKillChanged -= OnKill;
            match.OnMatchEndedUI -= OnMatchEnded;
        }
    }

    private void OnKill(int kills)
    {
        killFeed = "Você eliminou um jogador!";
        killFeedUntil = Time.time + 4f;
    }

    private void OnMatchEnded(MatchEndedDto dto)
    {
        endResult = dto;
    }

    /// <summary>Limpa o resultado de fim de partida (ao voltar ao lobby).</summary>
    public void ClearEndResult()
    {
        endResult = null;
        bootError = null;
        showProfile = false;
        showShop = false;
    }

    private void Update()
    {
        // Girar a câmera arrastando o lado direito da tela (celular).
        // A faixa inferior direita tem os botões, então só vale acima deles.
        if (cam != null && Application.isMobilePlatform)
        {
            foreach (Touch touch in Input.touches)
            {
                if (touch.position.x < Screen.width * 0.5f) continue;
                if (touch.position.y < 220f) continue;
                if (touch.phase == TouchPhase.Moved)
                {
                    cam.touchLookDelta += touch.deltaPosition * 0.02f;
                }
            }
        }
    }

    private void Init()
    {
        title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        text = new GUIStyle(GUI.skin.label) { fontSize = 15, normal = { textColor = Color.white } };
        panel = new GUIStyle(GUI.skin.box) { normal = { background = Texture2D.whiteTexture }, fontSize = 15 };
        button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
    }

    private void OnGUI()
    {
        if (title == null) Init();

        // --- Fim de partida (servidor) ---
        if (endResult != null)
        {
            DrawEndPanel();
            return;
        }

        // --- Morte do jogador local ---
        if (hp != null && hp.IsDead)
        {
            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Box(new Rect(Screen.width / 2 - 170, Screen.height / 2 - 65, 340, 130), GUIContent.none);
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width / 2 - 110, Screen.height / 2 - 50, 250, 35), "VOCÊ FOI ELIMINADO", title);
            if (GUI.Button(new Rect(Screen.width / 2 - 70, Screen.height / 2 + 5, 140, 35), "VOLTAR AO LOBBY"))
            {
                var bootstrap = FindObjectOfType<BRGameBootstrap>();
                if (bootstrap != null) bootstrap.ReturnToLobby();
            }
            return;
        }

        // --- Erro ao iniciar / sem conexão / falha na partida: mostra no
        // centro com botão de voltar — nunca deixa só a tela azul.
        if (!string.IsNullOrEmpty(bootError))
        {
            DrawCenterMessage("OPS!", bootError);
            return;
        }
        if (match == null)
        {
            DrawCenterMessage("SEM CONEXÃO", "Sem conexão com o servidor. Tente de novo.");
            return;
        }
        if (!string.IsNullOrEmpty(match.LastError))
        {
            DrawCenterMessage("OPS!", match.LastError);
            return;
        }

        // --- HUD principal ---
        int alive = match != null ? match.AliveCount : (gm != null ? gm.AliveCount : 1);
        int kills = match != null ? match.KillCount : (gm != null ? gm.KillCount : 0);
        GUI.color = new Color(0.025f, 0.04f, 0.07f, 0.88f);
        GUI.Box(new Rect(12, 12, 260, 148), GUIContent.none);
        GUI.color = Color.white;
        GUI.Label(new Rect(24, 18, 240, 30), "FF 25", title);
        GUI.Label(new Rect(24, 50, 240, 22), "HP: " + (hp != null ? hp.currentHealth : 0) + " / " + (hp != null ? hp.maxHealth : 100), text);
        GUI.Label(new Rect(24, 73, 240, 22), "Munição: " + (weapon != null ? weapon.currentAmmo : 0) + " / " + (weapon != null ? weapon.reserveAmmo : 0), text);
        GUI.Label(new Rect(24, 96, 240, 22), "Vivos: " + alive + "   Kills: " + kills, text);
        if (zone != null)
        {
            GUI.Label(new Rect(24, 118, 240, 22), "Zona: raio " + Mathf.RoundToInt(zone.CurrentRadius) + " m", text);
        }
        if (!string.IsNullOrEmpty(killFeed) && Time.time < killFeedUntil)
        {
            GUI.Label(new Rect(Screen.width - 324, 12, 300, 24), killFeed, text);
        }

        // --- Fase da partida (avião / conexão) ---
        if (match != null && match.Phase == MatchPhase.Connecting)
        {
            DrawCenterMessage("CONECTANDO...", "Criando partida... O servidor pode demorar alguns segundos na primeira vez.");
        }
        if (match != null && match.Phase == MatchPhase.Plane)
        {
            GUI.Label(new Rect(Screen.width / 2 - 200, 20, 400, 26), "No avião — pule quando quiser!", text);
            if (GUI.Button(new Rect(Screen.width / 2 - 110, 52, 220, 48), "PULAR DO AVIÃO", button))
            {
                match.DropFromPlane();
            }
        }
        if (match != null && match.Phase == MatchPhase.Falling && parachute != null)
        {
            if (GUI.Button(new Rect(Screen.width - 250, Screen.height - 55, 105, 42), "PARAQUEDAS", button))
            {
                parachute.OpenParachute();
            }
        }

        GUI.Label(new Rect(24, 166, 420, 24), "WASD mover • Shift correr • Espaço pular • Mouse mirar/atirar • R recarregar", text);
        if (GUI.Button(new Rect(12, 198, 92, 30), "PERFIL")) showProfile = !showProfile;
        if (GUI.Button(new Rect(112, 198, 92, 30), "LOJA")) showShop = !showShop;

        if (showProfile) DrawProfilePanel();
        if (showShop) DrawShopPanel();

        // --- Controles de toque (celular) ---
        if (Application.isMobilePlatform)
        {
            Vector2 move = Vector2.zero;
            if (GUI.RepeatButton(new Rect(18, Screen.height - 128, 58, 52), "◀")) move.x = -1;
            if (GUI.RepeatButton(new Rect(138, Screen.height - 128, 58, 52), "▶")) move.x = 1;
            if (GUI.RepeatButton(new Rect(78, Screen.height - 184, 58, 52), "▲")) move.y = 1;
            if (GUI.RepeatButton(new Rect(78, Screen.height - 72, 58, 52), "▼")) move.y = -1;
            if (mover != null) mover.mobileMoveInput = move;
            if (GUI.RepeatButton(new Rect(Screen.width - 130, Screen.height - 120, 112, 58), "ATIRAR") && weapon != null) weapon.Shoot();
            if (GUI.Button(new Rect(Screen.width - 130, Screen.height - 55, 112, 42), "RECARREGAR") && weapon != null) weapon.MobileReload();
            if (GUI.Button(new Rect(Screen.width - 250, Screen.height - 55, 105, 42), "PULAR") && mover != null) mover.MobileJump();
            if (match != null && match.Phase == MatchPhase.Playing && lootManager != null)
            {
                if (GUI.Button(new Rect(Screen.width - 370, Screen.height - 55, 105, 42), "PEGAR")) lootManager.TryPickupNearest();
            }
        }
    }

    /// <summary>Painel central com mensagem e botão de voltar ao lobby.</summary>
    private void DrawCenterMessage(string headerText, string bodyText)
    {
        float pw = 380, ph = 170;
        float px = Screen.width / 2 - pw / 2, py = Screen.height / 2 - ph / 2;
        GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.95f);
        GUI.Box(new Rect(px, py, pw, ph), GUIContent.none);
        GUI.color = Color.white;
        GUI.Label(new Rect(px + 20, py + 16, pw - 40, 32), headerText, title);
        GUI.Label(new Rect(px + 20, py + 54, pw - 40, 48), bodyText, text);
        if (GUI.Button(new Rect(px + pw / 2 - 90, py + 108, 180, 42), "VOLTAR AO LOBBY", button))
        {
            var bootstrap = FindObjectOfType<BRGameBootstrap>();
            if (bootstrap != null) bootstrap.ReturnToLobby();
        }
    }

    private void DrawEndPanel()
    {
        GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.95f);
        GUI.Box(new Rect(Screen.width / 2 - 190, Screen.height / 2 - 110, 380, 220), GUIContent.none);
        GUI.color = Color.white;
        string place = endResult.placement == 1 ? "🏆 BOOYAH! #1" : "#" + endResult.placement + " lugar";
        GUI.Label(new Rect(Screen.width / 2 - 170, Screen.height / 2 - 95, 340, 32), "FIM DE PARTIDA — " + place, title);
        GUI.Label(new Rect(Screen.width / 2 - 170, Screen.height / 2 - 55, 340, 24),
            "Eliminações: " + endResult.kills + "   •   XP: +" + endResult.xpEarned, text);
        GUI.Label(new Rect(Screen.width / 2 - 170, Screen.height / 2 - 28, 340, 24),
            "Pontos de patente: " + (endResult.rankPointsDelta >= 0 ? "+" : "") + endResult.rankPointsDelta
            + "   •   Diamantes: +" + endResult.diamondsEarned, text);
        if (GUI.Button(new Rect(Screen.width / 2 - 90, Screen.height / 2 + 20, 180, 42), "VOLTAR AO LOBBY", button))
        {
            var bootstrap = FindObjectOfType<BRGameBootstrap>();
            if (bootstrap != null) bootstrap.ReturnToLobby();
        }
    }

    private void DrawProfilePanel()
    {
        GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.94f);
        GUI.Box(new Rect(12, 236, 300, 185), GUIContent.none);
        GUI.color = Color.white;
        BRProfile p = BRProfile.Instance;
        if (p == null || !p.HasProfile)
        {
            GUI.Label(new Rect(24, 246, 270, 24), "Perfil indisponível (sem login).", text);
            return;
        }
        GUI.Label(new Rect(24, 246, 270, 24), p.DisplayName + (p.Verified ? "  ✔ VERIFICADO" : ""), text);
        GUI.Label(new Rect(24, 272, 270, 24), "Nível " + p.Level + "  •  Patente: " + p.RankTier + " (" + p.RankPoints + " pts)", text);
        GUI.Label(new Rect(24, 298, 270, 24), "Diamantes: ◆ " + p.Diamonds, text);
        GUI.Label(new Rect(24, 324, 270, 24), "Abates: " + p.Kills + "  •  Vitórias: " + p.Wins + "  •  Partidas: " + p.Matches, text);
        GUI.Label(new Rect(24, 350, 270, 24), "Skin: " + p.EquippedName("skin") + "  •  Arma: " + p.EquippedName("arma"), text);
        if (GUI.Button(new Rect(24, 380, 130, 30), "FECHAR")) showProfile = false;
    }

    private void DrawShopPanel()
    {
        GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.95f);
        GUI.Box(new Rect(320, 12, 320, 300), GUIContent.none);
        GUI.color = Color.white;
        GUI.Label(new Rect(332, 22, 290, 25), "LOJA DE VISUAIS", title);
        BRProfile p = BRProfile.Instance;
        if (p == null || api == null)
        {
            GUI.Label(new Rect(332, 55, 290, 24), "Loja indisponível (sem login).", text);
            return;
        }

        Rect viewRect = new Rect(332, 55, 296, 200);
        Rect contentRect = new Rect(0, 0, viewRect.width - 8, SkinCatalog.All.Length * 38);
        shopScroll = GUI.BeginScrollView(viewRect, shopScroll, contentRect);
        for (int i = 0; i < SkinCatalog.All.Length; i++)
        {
            SkinDef def = SkinCatalog.All[i];
            float yy = i * 38;
            bool owned = p.OwnsItem(def.id);
            bool equipped = p.IsEquipped(def.id);
            GUI.Label(new Rect(2, yy + 6, 170, 26), def.name + "  •  💎 " + def.price, text);
            string action = equipped ? "EQUIPADO ✔" : owned ? "USAR" : "COMPRAR";
            GUI.enabled = !equipped;
            if (GUI.Button(new Rect(178, yy, 104, 32), action, button))
            {
                if (owned) EquipShopItem(def);
                else BuyShopItem(def);
            }
            GUI.enabled = true;
        }
        GUI.EndScrollView();

        if (!string.IsNullOrEmpty(shopStatus))
        {
            GUI.Label(new Rect(332, 262, 296, 22), shopStatus, text);
        }
        if (GUI.Button(new Rect(332, 286, 120, 24), "FECHAR")) showShop = false;
    }

    private void BuyShopItem(SkinDef def)
    {
        if (api == null) return;
        shopStatus = "Comprando " + def.name + "...";
        api.BuyItem(def.id, (profile, error) =>
        {
            if (error != null)
            {
                shopStatus = "Falha: " + error;
                return;
            }
            shopStatus = "Comprado! ✅ " + def.name;
            if (profile != null && BRProfile.Instance != null) BRProfile.Instance.ApplyProfile(profile);
            BRProfile.Instance?.RefreshInventory(api, null);
        });
    }

    private void EquipShopItem(SkinDef def)
    {
        if (api == null) return;
        shopStatus = "Equipando " + def.name + "...";
        api.EquipItem(def.id, def.type, (equipped, error) =>
        {
            if (error != null)
            {
                shopStatus = "Falha: " + error;
                return;
            }
            shopStatus = "Equipado: " + def.name + " ✅";
            MatchManager m = FindObjectOfType<MatchManager>();
            if (m != null && m.localPlayer != null)
            {
                SkinCatalog.ApplyToPlayer(m.localPlayer, equipped);
            }
            if (BRProfile.Instance != null)
            {
                api.GetProfile((profile, profileError) =>
                {
                    if (profileError == null && profile != null) BRProfile.Instance.ApplyProfile(profile);
                });
                BRProfile.Instance.RefreshInventory(api, null);
            }
        });
    }
}
