// WeaponController — tiro e recarga.
// Validacao local minima: nao atira se estiver morto ou sem municao.
// O acerto (raycast) manda {type:"shoot", targetId, damage} ao servidor;
// o dano e a morte sao decididos pelo servidor, nunca localmente.
using UnityEngine;

public class WeaponController : MonoBehaviour
{
    public int MagazineSize = 30;
    public int Ammo { get; private set; }
    public int Damage = 25;
    public float Range = 60f;
    public MatchManager match;

    void Awake()
    {
        Ammo = MagazineSize;
    }

    public void Shoot()
    {
        var health = GetComponent<PlayerHealth>();
        if (health != null && !health.IsAlive) return;
        if (Ammo <= 0) return;
        Ammo--;

        Camera cam = Camera.main;
        if (cam == null) cam = FindObjectOfType<Camera>();
        if (cam == null) return;

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, Range))
        {
            var np = hit.collider.GetComponent<NetworkPlayer>();
            if (np != null && !string.IsNullOrEmpty(np.playerId) && match != null)
                match.Shoot(np.playerId, Damage);
        }
    }

    public void Reload()
    {
        Ammo = MagazineSize;
    }
}
