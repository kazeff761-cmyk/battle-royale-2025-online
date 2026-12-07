// BRMainLobby — lobby em OnGUI (IMGUI, sem Canvas/TMP) + palco 3D.
// Camera do lobby em (0, 3.4, -10.5), FOV 52, olhando o palco.
// Se o palco 3D falhar, o fundo 2D da ilha aparece no lugar.
// Abas: INICIO / PERSONAGEM / COFRE / LOJA / PASSES / EVENTOS / AJUSTES.
using System.Collections.Generic;
using UnityEngine;

public class SeasonDef
{
    public int year;
    public string name;
    public string theme;
    public SeasonDef(int year, string name, string theme)
    {
        this.year = year; this.name = name; this.theme = theme;
    }
}

public class BRMainLobby : MonoBehaviour
{
    public ApiClient api;
    public BRProfile profile;
    public BRGameBootstrap bootstrap;
    public MatchManager match;

    public bool visible;
    public bool IsVisible { get { return visible; } }

    public static readonly SeasonDef[] Seasons = new SeasonDef[]
    {
        new SeasonDef(2017, "Origens da Ilha", "Ilha tropical"),
        new SeasonDef(2018, "Tempestade Neon", "Cidade neon"),
        new SeasonDef(2019, "Reino de Gelo", "Neve e gelo"),
        new SeasonDef(2020, "Areia e Fogo", "Deserto em chamas"),
        new SeasonDef(2021, "Maré Sombria", "Oceano profundo"),
        new SeasonDef(2022, "Céu de Aço", "Aço e nuvens"),
        new SeasonDef(2023, "Floresta Ancestral", "Selva antiga"),
        new SeasonDef(2024, "Eclipse Dourado", "Ouro e eclipse"),
        new SeasonDef(2025, "Horizonte Final", "Fim da jornada"),
    };

    static readonly string[] Tabs = new string[]
    {
        "INÍCIO", "PERSONAGEM", "COFRE", "LOJA", "PASSES", "EVENTOS", "AJUSTES"
    };

    int tab;
    string selectedMode = "solo";
    bool stageOk;
    bool stageBuilt;
    GameObject avatarGO;
    GameObject stageRoot;
    Texture2D bgTexture;

    ShopResult shopCache;
    bool shopLoading;
    string shopError;
    bool shopLoaded;

    BattlePassInfo passCache;
    bool passLoading;
    string passError;
    bool passLoaded;
    int selectedSeason;

    StatusDto statusCache;
    bool statusLoading;
    bool statusLoaded;

    Vector2 scrollPos;
    string message = "";

    GUIStyle titleStyle;
    GUIStyle tabStyle;
    GUIStyle buttonStyle;
    GUIStyle labelStyle;
    GUIStyle smallStyle;
    GUIStyle boxStyle;
    bool stylesBuilt;

    void Start()
    {
        bgTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");
        BuildStage();
    }

    public void Show()
    {
        visible = true;
        gameObject.SetActive(true);
        SetupLobbyCamera();
        if (profile != null && api != null && !profile.Loaded)
            profile.LoadAll(api, (err) => { if (err != null) message = err; });
        ApplyAvatarSkin();
    }

    public void Hide()
    {
        visible = false;
        gameObject.SetActive(false);
    }

    void SetupLobbyCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam == null) return;
        cam.transform.position = new Vector3(0f, 3.4f, -10.5f);
        cam.fieldOfView = 52f;
        cam.transform.LookAt(new Vector3(0f, 1.2f, 0f));
        cam.backgroundColor = new Color(0.05f, 0.08f, 0.14f);
    }

    void Update()
    {
        if (!visible) return;
        if (avatarGO != null)
            avatarGO.transform.Rotate(0f, 25f * Time.deltaTime, 0f);
    }

    // ---- Palco 3D (com try/catch + fallback 2D) ----

    void BuildStage()
    {
        if (stageBuilt) return;
        stageBuilt = true;
        try
        {
            stageRoot = new GameObject("LobbyStage");
            // Fundo da ilha como quad 3D atras do palco.
            var bgQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bgQuad.name = "LobbyBackgroundQuad";
            bgQuad.transform.SetParent(stageRoot.transform, false);
            bgQuad.transform.position = new Vector3(0f, 4f, 8f);
            bgQuad.transform.localScale = new Vector3(30f, 17f, 1f);
            if (bgTexture != null)
                FF25Materials.ApplyTexture(bgQuad, bgTexture);

            // Piso do palco.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "StageFloor";
            floor.transform.SetParent(stageRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.25f, 0f);
            floor.transform.localScale = new Vector3(14f, 0.5f, 10f);
            FF25Materials.ApplyColor(floor, new Color(0.16f, 0.16f, 0.2f));

            // Podio central com anel dourado.
            var podium = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            podium.name = "Podium";
            podium.transform.SetParent(stageRoot.transform, false);
            podium.transform.position = new Vector3(0f, 0.4f, 0f);
            podium.transform.localScale = new Vector3(2.4f, 0.8f, 2.4f);
            FF25Materials.ApplyColor(podium, new Color(0.25f, 0.25f, 0.3f));

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "GoldenRing";
            ring.transform.SetParent(stageRoot.transform, false);
            ring.transform.position = new Vector3(0f, 0.82f, 0f);
            ring.transform.localScale = new Vector3(2.6f, 0.06f, 2.6f);
            FF25Materials.ApplyColor(ring, new Color(1f, 0.84f, 0f));

            // Avatar principal no podio.
            avatarGO = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            avatarGO.name = "LobbyAvatar";
            avatarGO.transform.SetParent(stageRoot.transform, false);
            avatarGO.transform.position = new Vector3(0f, 1.9f, 0f);
            FF25Materials.ApplyColor(avatarGO, new Color(0.2f, 0.5f, 0.9f));

            // Podios laterais com companheiros de esquadrado.
            for (int i = 0; i < 2; i++)
            {
                float sx = i == 0 ? -4.5f : 4.5f;
                var side = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                side.name = "SidePodium" + i;
                side.transform.SetParent(stageRoot.transform, false);
                side.transform.position = new Vector3(sx, 0.3f, 0f);
                side.transform.localScale = new Vector3(1.8f, 0.6f, 1.8f);
                FF25Materials.ApplyColor(side, new Color(0.2f, 0.2f, 0.26f));

                var mate = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                mate.name = "SquadMate" + i;
                mate.transform.SetParent(stageRoot.transform, false);
                mate.transform.position = new Vector3(sx, 1.55f, 0f);
                FF25Materials.ApplyColor(mate, i == 0 ? new Color(0.85f, 0.3f, 0.3f) : new Color(0.3f, 0.8f, 0.4f));
            }

            // Caixas de loot e barris.
            for (int i = 0; i < 3; i++)
            {
                var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crate.name = "LootCrate" + i;
                crate.transform.SetParent(stageRoot.transform, false);
                crate.transform.position = new Vector3(-5.5f + i * 1.4f, 0.4f, 3.2f);
                crate.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
                FF25Materials.ApplyColor(crate, new Color(0.55f, 0.4f, 0.2f));
            }
            for (int i = 0; i < 2; i++)
            {
                var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                barrel.name = "Barrel" + i;
                barrel.transform.SetParent(stageRoot.transform, false);
                barrel.transform.position = new Vector3(5.5f, 0.6f, 3f - i * 1.5f);
                barrel.transform.localScale = new Vector3(0.9f, 1.2f, 0.9f);
                FF25Materials.ApplyColor(barrel, new Color(0.5f, 0.1f, 0.1f));
            }

            // Suporte de armas.
            var rack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rack.name = "WeaponRack";
            rack.transform.SetParent(stageRoot.transform, false);
            rack.transform.position = new Vector3(6.2f, 0.7f, -2f);
            rack.transform.localScale = new Vector3(0.3f, 1.4f, 2.4f);
            FF25Materials.ApplyColor(rack, new Color(0.3f, 0.3f, 0.35f));

            stageOk = true;
            ApplyAvatarSkin();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[FF25] Falha ao montar palco 3D: " + e.Message);
            stageOk = false;
            if (stageRoot != null) stageRoot.SetActive(false);
        }
    }

    void ApplyAvatarSkin()
    {
        if (avatarGO == null || profile == null) return;
        profile.ApplySkinTo(avatarGO);
    }

    // ---- Estilos ----

    void BuildStyles()
    {
        if (stylesBuilt) return;
        stylesBuilt = true;
        float scale = Mathf.Clamp(Screen.width / 1000f, 0.7f, 1.5f);

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = Mathf.RoundToInt(34 * scale);
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = Color.white;
        titleStyle.alignment = TextAnchor.MiddleLeft;

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = Mathf.RoundToInt(18 * scale);
        labelStyle.normal.textColor = Color.white;
        labelStyle.wordWrap = true;
        labelStyle.alignment = TextAnchor.MiddleLeft;

        smallStyle = new GUIStyle(GUI.skin.label);
        smallStyle.fontSize = Mathf.RoundToInt(15 * scale);
        smallStyle.normal.textColor = new Color(0.85f, 0.85f, 0.9f);
        smallStyle.wordWrap = true;
        smallStyle.alignment = TextAnchor.MiddleLeft;

        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.fontSize = Mathf.RoundToInt(18 * scale);
        buttonStyle.fontStyle = FontStyle.Bold;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.alignment = TextAnchor.MiddleCenter;

        boxStyle = new GUIStyle(GUI.skin.box);
        boxStyle.fontSize = Mathf.RoundToInt(16 * scale);
        boxStyle.normal.textColor = Color.white;
        boxStyle.alignment = TextAnchor.MiddleLeft;
        boxStyle.wordWrap = true;
    }

    int TabFontSize(float tabWidth)
    {
        return Mathf.Clamp(Mathf.RoundToInt(tabWidth / 11f), 12, 22);
    }

    // ---- OnGUI ----

    void OnGUI()
    {
        if (!visible) return;
        BuildStyles();
        if (bgTexture == null)
            bgTexture = Resources.Load<Texture2D>("FF25_LobbyBackground");

        // Fallback 2D: se o palco falhou, a imagem da ilha cobre a tela.
        if (!stageOk && bgTexture != null)
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), bgTexture, ScaleMode.ScaleToFit);

        float margin = 16f;
        float topH = 64f;

        // Cabecalho: nome + diamantes + nivel.
        string who = profile != null && profile.Loaded
            ? (string.IsNullOrEmpty(profile.displayName) ? profile.username : profile.displayName)
            : "FF 25";
        string verified = profile != null && profile.verified ? " ✔" : "";
        string header = who + verified + "   •   💎 " + (profile != null ? profile.diamonds : 0)
            + "   •   Nv. " + (profile != null ? profile.level : 0);
        GUI.Label(new Rect(margin, 8f, Screen.width - margin * 2f, 44f), header, titleStyle);

        // Abas: largura calculada para as 7 caberem sem cortar o texto.
        float tabsY = topH;
        float tabH = 46f;
        float tabW = (Screen.width - margin * 2f) / Tabs.Length;
        tabStyle = new GUIStyle(GUI.skin.button);
        tabStyle.fontSize = TabFontSize(tabW);
        tabStyle.fontStyle = FontStyle.Bold;
        tabStyle.normal.textColor = Color.white;
        tabStyle.alignment = TextAnchor.MiddleCenter;
        for (int i = 0; i < Tabs.Length; i++)
        {
            Rect r = new Rect(margin + i * tabW, tabsY, tabW - 4f, tabH);
            if (GUI.Button(r, Tabs[i], tabStyle))
            {
                tab = i;
                scrollPos = Vector2.zero;
                if (tab == 3) LoadShop();
                if (tab == 4) LoadPass();
                if (tab == 5) LoadStatus();
            }
        }

        // Painel da aba.
        float panelY = tabsY + tabH + 10f;
        float panelH = Screen.height - panelY - 14f;
        Rect panel = new Rect(margin, panelY, Screen.width - margin * 2f, panelH);
        GUI.Box(panel, "");
        Rect inner = new Rect(panel.x + 14f, panel.y + 10f, panel.width - 28f, panel.height - 20f);

        switch (tab)
        {
            case 0: DrawHome(inner); break;
            case 1: DrawCharacter(inner); break;
            case 2: DrawVault(inner); break;
            case 3: DrawShop(inner); break;
            case 4: DrawPasses(inner); break;
            case 5: DrawEvents(inner); break;
            case 6: DrawSettings(inner); break;
        }

        if (!string.IsNullOrEmpty(message))
            GUI.Label(new Rect(margin, Screen.height - 30f, Screen.width - margin * 2f, 24f), message, smallStyle);
    }

    void DrawHome(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "BEM-VINDO AO FF 25", labelStyle);
        y += 36f;
        if (profile != null && profile.Loaded)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f),
                "Vitórias: " + profile.wins + "    •    Abates: " + profile.kills + "    •    Partidas: " + profile.matches, labelStyle);
            y += 34f;
            GUI.Label(new Rect(r.x, y, r.width, 28f),
                "Patente: " + (string.IsNullOrEmpty(profile.rankTier) ? "—" : profile.rankTier) +
                "    •    Pontos: " + profile.rankPoints, labelStyle);
            y += 40f;
        }
        else
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando perfil do servidor...", smallStyle);
            y += 40f;
        }

        GUI.Label(new Rect(r.x, y, r.width, 28f), "Modo de jogo:", labelStyle);
        y += 32f;
        string[] modes = { "solo", "duo", "squad" };
        string[] modeLabels = { "SOLO", "DUO", "SQUAD" };
        float bw = (r.width - 20f) / 3f;
        for (int i = 0; i < 3; i++)
        {
            var style = new GUIStyle(buttonStyle);
            if (selectedMode == modes[i]) style.normal.textColor = new Color(1f, 0.85f, 0.3f);
            if (GUI.Button(new Rect(r.x + i * (bw + 10f), y, bw, 48f), modeLabels[i], style))
                selectedMode = modes[i];
        }
        y += 62f;

        if (GUI.Button(new Rect(r.x, y, r.width, 64f), "▶  COMEÇAR", buttonStyle))
        {
            if (bootstrap != null)
                bootstrap.StartMatch(selectedMode);
            else if (match != null)
                match.StartOnlineMatch(selectedMode);
        }
    }

    void DrawCharacter(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "MEU PERSONAGEM", labelStyle);
        y += 36f;
        if (profile == null || !profile.Loaded)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando...", smallStyle);
            return;
        }
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Skin: " + SkinCatalog.NameOf(profile.EquippedSkinId, "Padrão"), labelStyle);
        y += 32f;
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Personagem: " + SkinCatalog.NameOf(profile.EquippedPersonagemId, "Padrão"), labelStyle);
        y += 32f;
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Arma: " + SkinCatalog.NameOf(profile.EquippedArmaId, "Padrão"), labelStyle);
        y += 40f;

        GUI.Label(new Rect(r.x, y, r.width, 28f), "Meus itens (toque em USAR para equipar):", labelStyle);
        y += 32f;
        scrollPos = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.height - (y - r.y)), scrollPos,
            new Rect(0, 0, r.width - 20f, Mathf.Max(100f, profile.ownedItems.Count * 52f)));
        float iy = 0f;
        foreach (string id in profile.ownedItems)
        {
            GUI.Label(new Rect(0, iy, r.width - 130f, 44f), SkinCatalog.NameOf(id, id), labelStyle);
            if (GUI.Button(new Rect(r.width - 130f, iy, 110f, 44f), profile.IsEquipped(id) ? "EQUIPADO ✔" : "USAR", buttonStyle))
                Equip(id);
            iy += 52f;
        }
        GUI.EndScrollView();
    }

    void DrawVault(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "COFRE", labelStyle);
        y += 36f;
        if (profile == null || !profile.Loaded)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando...", smallStyle);
            return;
        }
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Itens possuidos: " + profile.ownedItems.Count, labelStyle);
        y += 34f;
        scrollPos = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.height - (y - r.y)), scrollPos,
            new Rect(0, 0, r.width - 20f, Mathf.Max(100f, profile.ownedItems.Count * 40f)));
        float iy = 0f;
        foreach (string id in profile.ownedItems)
        {
            GUI.Label(new Rect(0, iy, r.width - 20f, 36f), "• " + SkinCatalog.NameOf(id, id), labelStyle);
            iy += 40f;
        }
        GUI.EndScrollView();
    }

    void DrawShop(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "LOJA", labelStyle);
        y += 36f;
        if (shopLoading)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando loja...", smallStyle);
            return;
        }
        if (!string.IsNullOrEmpty(shopError))
        {
            GUI.Label(new Rect(r.x, y, r.width, 60f), shopError, smallStyle);
            return;
        }
        // Itens do servidor; se o servidor nao responder, fallback do catalogo local.
        List<ShopItemDto> items = new List<ShopItemDto>();
        if (shopCache != null && shopCache.items.Count > 0)
        {
            items = shopCache.items;
        }
        else
        {
            foreach (var def in SkinCatalog.Items)
                items.Add(new ShopItemDto { id = def.id, name = def.name, type = def.type, price = 0 });
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Loja offline: mostrando catálogo local.", smallStyle);
            y += 32f;
        }
        scrollPos = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.height - (y - r.y)), scrollPos,
            new Rect(0, 0, r.width - 20f, Mathf.Max(100f, items.Count * 56f)));
        float iy = 0f;
        foreach (var item in items)
        {
            bool owned = profile != null && profile.Owns(item.id);
            GUI.Label(new Rect(0, iy, r.width - 260f, 48f),
                item.name + "  •  " + item.type + "  •  💎 " + item.price, labelStyle);
            if (owned)
            {
                if (GUI.Button(new Rect(r.width - 250f, iy, 110f, 48f),
                    profile.IsEquipped(item.id) ? "EQUIPADO ✔" : "USAR", buttonStyle))
                    Equip(item.id);
            }
            else
            {
                if (GUI.Button(new Rect(r.width - 250f, iy, 110f, 48f), "COMPRAR", buttonStyle))
                    Buy(item.id);
            }
            iy += 56f;
        }
        GUI.EndScrollView();
    }

    void DrawPasses(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "HALL DAS TEMPORADAS", labelStyle);
        y += 36f;
        if (passLoading)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando passes...", smallStyle);
            return;
        }
        if (!string.IsNullOrEmpty(passError))
        {
            GUI.Label(new Rect(r.x, y, r.width, 60f), passError, smallStyle);
            return;
        }

        // Seletor de temporada.
        float sw = (r.width - 8f * 4f) / 5f;
        for (int i = 0; i < Seasons.Length; i++)
        {
            int row = i / 5;
            int col = i % 5;
            var style = new GUIStyle(buttonStyle);
            if (selectedSeason == i) style.normal.textColor = new Color(1f, 0.85f, 0.3f);
            if (GUI.Button(new Rect(r.x + col * (sw + 8f), y + row * 52f, sw, 44f), Seasons[i].year.ToString(), style))
                selectedSeason = i;
        }
        y += 112f;

        var def = Seasons[selectedSeason];
        GUI.Label(new Rect(r.x, y, r.width, 28f), def.year + " — " + def.name + " (" + def.theme + ")", labelStyle);
        y += 32f;

        SeasonPassDto season = null;
        if (passCache != null)
        {
            foreach (var s in passCache.seasons)
                if (s.year == def.year || s.name == def.name || s.id == def.year.ToString()) { season = s; break; }
        }
        int progress = season != null ? season.progress : 0;
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Progresso: nível " + progress + " de 10", labelStyle);
        y += 34f;

        scrollPos = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.height - (y - r.y)), scrollPos,
            new Rect(0, 0, r.width - 20f, 10 * 52f + 140f));
        float iy = 0f;
        for (int level = 1; level <= 10; level++)
        {
            PassReward reward = FindReward(season, level);
            string desc = RewardText(reward, level);
            bool claimed = season != null && season.claimed.Contains(level);
            bool unlocked = level <= progress;
            GUI.Label(new Rect(0, iy, r.width - 220f, 48f), "Nível " + level + " — " + desc, labelStyle);
            if (claimed)
            {
                GUI.Label(new Rect(r.width - 210f, iy, 190f, 48f), "RESGATADO ✔", smallStyle);
            }
            else if (unlocked)
            {
                if (GUI.Button(new Rect(r.width - 210f, iy, 190f, 48f), "RESGATAR", buttonStyle))
                    ClaimSeasonReward(season, level);
            }
            else
            {
                GUI.Label(new Rect(r.width - 210f, iy, 190f, 48f), "Nível " + level + " bloqueado", smallStyle);
            }
            iy += 52f;
        }

        // Passe classico (30 niveis) tambem visivel.
        iy += 12f;
        GUI.Label(new Rect(0, iy, r.width - 20f, 28f), "Passe clássico — nível " + (passCache != null ? passCache.level : 0) + " (30 níveis)", labelStyle);
        iy += 34f;
        if (passCache != null)
        {
            foreach (var rw in passCache.rewards)
            {
                bool claimed = passCache.claimed.Contains(rw.level);
                GUI.Label(new Rect(0, iy, r.width - 220f, 44f), "Nível " + rw.level + " — " + RewardText(rw, rw.level), labelStyle);
                if (claimed) GUI.Label(new Rect(r.width - 210f, iy, 190f, 44f), "RESGATADO ✔", smallStyle);
                else if (rw.level <= passCache.level)
                {
                    if (GUI.Button(new Rect(r.width - 210f, iy, 190f, 44f), "RESGATAR", buttonStyle))
                        ClaimSeasonReward(null, rw.level);
                }
                else GUI.Label(new Rect(r.width - 210f, iy, 190f, 44f), "Nível " + rw.level + " bloqueado", smallStyle);
                iy += 50f;
            }
        }
        GUI.EndScrollView();
    }

    void DrawEvents(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "EVENTOS", labelStyle);
        y += 36f;
        if (statusLoading)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Carregando...", smallStyle);
            return;
        }
        if (!statusLoaded || statusCache == null)
        {
            GUI.Label(new Rect(r.x, y, r.width, 60f), "Sem conexão com o servidor. Tente de novo.", smallStyle);
            return;
        }
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Temporada: " + (string.IsNullOrEmpty(statusCache.season) ? "—" : statusCache.season), labelStyle);
        y += 34f;
        GUI.Label(new Rect(r.x, y, r.width, 28f), "Jogadores online: " + statusCache.playersOnline, labelStyle);
        y += 34f;
        if (statusCache.maintenance)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "⚠ Manutenção em andamento.", labelStyle);
            y += 34f;
        }
        foreach (string ann in statusCache.announcements)
        {
            GUI.Label(new Rect(r.x, y, r.width, 56f), "• " + ann, smallStyle);
            y += 58f;
        }
    }

    void DrawSettings(Rect r)
    {
        float y = r.y;
        GUI.Label(new Rect(r.x, y, r.width, 30f), "AJUSTES", labelStyle);
        y += 36f;
        if (profile != null && profile.Loaded)
        {
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Conta: " + profile.username, labelStyle);
            y += 32f;
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Nome: " + profile.displayName, labelStyle);
            y += 32f;
            GUI.Label(new Rect(r.x, y, r.width, 28f), "Cargo: " + (string.IsNullOrEmpty(profile.role) ? "jogador" : profile.role), labelStyle);
            y += 40f;
        }
        string host = "battle-royale-2025-online.onrender.com";
        GUI.Label(new Rect(r.x, y, r.width, 56f), "Servidor:\n" + host, smallStyle);
        y += 62f;
        if (GUI.Button(new Rect(r.x, y, 260f, 52f), "SAIR DA CONTA", buttonStyle))
        {
            if (bootstrap != null) bootstrap.Logout();
        }
    }

    // ---- Dados ----

    void LoadShop()
    {
        if (shopLoaded || shopLoading || api == null) return;
        shopLoading = true;
        shopError = null;
        api.GetShop((shop, err) =>
        {
            shopLoading = false;
            if (err != null) { shopError = err; return; }
            shopCache = shop;
            shopLoaded = true;
            if (profile != null) profile.RefreshFrom(shop);
        });
    }

    void LoadPass()
    {
        if (passLoaded || passLoading || api == null) return;
        passLoading = true;
        passError = null;
        api.GetPass((pass, err) =>
        {
            passLoading = false;
            if (err != null) { passError = err; return; }
            passCache = pass;
            passLoaded = true;
        });
    }

    void LoadStatus()
    {
        if (statusLoading || api == null) return;
        statusLoading = true;
        api.GetStatus((st, err) =>
        {
            statusLoading = false;
            if (err != null) { statusLoaded = false; return; }
            statusCache = st;
            statusLoaded = true;
        });
    }

    void Buy(string itemId)
    {
        if (api == null) return;
        api.BuyItem(itemId, (ok, err) =>
        {
            message = ok ? "Item comprado!" : (string.IsNullOrEmpty(err) ? "Não foi possível comprar." : err);
            if (ok) { shopLoaded = false; LoadShop(); if (profile != null) profile.LoadAll(api, null); }
        });
    }

    void Equip(string itemId)
    {
        if (api == null) return;
        api.EquipItem(itemId, (ok, err) =>
        {
            message = ok ? "Item equipado!" : (string.IsNullOrEmpty(err) ? "Não foi possível equipar." : err);
            if (ok && profile != null)
            {
                profile.LoadAll(api, (e) => ApplyAvatarSkin());
                ApplyAvatarSkin();
            }
        });
    }

    void ClaimSeasonReward(SeasonPassDto season, int level)
    {
        if (api == null) return;
        string seasonId = season != null ? season.id : null;
        api.ClaimPassReward(seasonId, level, (ok, err) =>
        {
            message = ok ? "Recompensa resgatada!" : (string.IsNullOrEmpty(err) ? "Não foi possível resgatar." : err);
            if (ok) { passLoaded = false; LoadPass(); if (profile != null) profile.LoadAll(api, null); }
        });
    }

    static PassReward FindReward(SeasonPassDto season, int level)
    {
        if (season == null) return null;
        foreach (var rw in season.rewards)
            if (rw.level == level) return rw;
        return null;
    }

    static string RewardText(PassReward rw, int level)
    {
        if (rw == null) return "—";
        if (!string.IsNullOrEmpty(rw.itemId)) return SkinCatalog.NameOf(rw.itemId, rw.itemId);
        if (rw.type == "diamonds" || rw.type == "diamante") return "💎 " + rw.amount + " diamantes";
        if (rw.type == "xp") return rw.amount + " XP";
        if (!string.IsNullOrEmpty(rw.type)) return rw.type + " " + rw.amount;
        return "—";
    }
}
