// BRGameBootstrap — orquestrador do fluxo do jogo:
// ShowLogin() -> ShowLobby() -> StartMatch(mode) -> ReturnToLobby() / Logout().
// Esconde o jogador no lobby, mostra na partida.
// NAO constroi mundo/jogador (isso e do RuntimeBootstrap).
using UnityEngine;

public class BRGameBootstrap : MonoBehaviour
{
    public ApiClient api;
    public BRProfile profile;
    public BRLoginScreen loginScreen;
    public BRMainLobby lobby;
    public BRRuntimeHUD hud;
    public MatchManager match;
    public GameObject localPlayer;
    public CameraController cameraController;

    public string CurrentScreen { get; private set; }

    public void ShowLogin()
    {
        CurrentScreen = "login";
        if (lobby != null) lobby.Hide();
        if (hud != null) hud.Hide();
        if (localPlayer != null) localPlayer.SetActive(false);
        if (loginScreen != null) loginScreen.Show();
        SetupLobbyCamera();
    }

    public void ShowLobby()
    {
        CurrentScreen = "lobby";
        if (loginScreen != null) loginScreen.Hide();
        if (hud != null) hud.Hide();
        if (localPlayer != null) localPlayer.SetActive(false);
        if (match != null && match.CurrentPhase != MatchManager.Phase.Idle)
            match.LeaveMatch();
        if (lobby != null) lobby.Show();
        SetupLobbyCamera();
    }

    public void StartMatch(string mode)
    {
        try
        {
            CurrentScreen = "match";
            if (loginScreen != null) loginScreen.Hide();
            if (lobby != null) lobby.Hide();
            if (localPlayer != null)
            {
                localPlayer.SetActive(true);
                var health = localPlayer.GetComponent<PlayerHealth>();
                if (health != null) health.ResetHealth();
                var weapon = localPlayer.GetComponent<WeaponController>();
                if (weapon != null) weapon.Reload();
                var para = localPlayer.GetComponent<ParachuteController>();
                if (para != null) para.CloseParachute();
                var controller = localPlayer.GetComponent<ThirdPersonController>();
                if (controller != null && controller.planeTransform != null)
                    controller.StartRidePlane();
                else
                {
                    localPlayer.transform.position = new Vector3(0f, 1f, 0f);
                    localPlayer.transform.rotation = Quaternion.identity;
                }
            }
            if (hud != null) hud.Show();
            SnapCameraToPlayer();
            if (match != null)
            {
                if (profile != null) match.LocalPlayerId = !string.IsNullOrEmpty(profile.id) ? profile.id : profile.username;
                match.StartOnlineMatch(mode);
            }
            else if (hud != null)
                hud.ShowError("Servidor indisponível. Tente de novo.");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[FF25] Falha ao iniciar partida: " + e.Message);
            if (hud != null) hud.ShowError("Não foi possível iniciar a partida. Tente de novo.");
        }
    }

    public void ReturnToLobby()
    {
        if (match != null) match.LeaveMatch();
        ShowLobby();
    }

    public void Logout()
    {
        if (api != null) api.Logout();
        if (profile != null) profile.Clear();
        if (match != null) match.LeaveMatch();
        ShowLogin();
    }

    public void SnapCameraToPlayer()
    {
        // Camera IMEDIATAMENTE atras do jogador ao iniciar a partida.
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam == null || localPlayer == null) return;
        if (cameraController != null)
        {
            cameraController.SnapBehind(localPlayer.transform);
            return;
        }
        Vector3 back = localPlayer.transform.forward * -6f + Vector3.up * 3f;
        cam.transform.position = localPlayer.transform.position + back;
        cam.transform.LookAt(localPlayer.transform.position + Vector3.up * 1.5f);
    }

    void SetupLobbyCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam == null) return;
        cam.transform.position = new Vector3(0f, 3.4f, -10.5f);
        cam.fieldOfView = 52f;
        cam.transform.LookAt(new Vector3(0f, 1.2f, 0f));
    }
}
