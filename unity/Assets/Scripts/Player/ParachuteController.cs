// ParachuteController — paraquedas: abre um dossel visual sobre o
// jogador e deixa a queda lenta (a velocidade e do ThirdPersonController).
using UnityEngine;

public class ParachuteController : MonoBehaviour
{
    public bool IsOpen { get; private set; }
    GameObject canopy;

    public void OpenParachute()
    {
        if (IsOpen) return;
        IsOpen = true;
        canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
        canopy.name = "ParachuteCanopy";
        canopy.transform.SetParent(transform, false);
        canopy.transform.localPosition = new Vector3(0f, 1.8f, 0f);
        canopy.transform.localScale = new Vector3(3f, 0.15f, 3f);
        FF25Materials.ApplyColor(canopy, new Color(0.9f, 0.2f, 0.2f));
    }

    public void CloseParachute()
    {
        IsOpen = false;
        if (canopy != null) Destroy(canopy);
        canopy = null;
    }
}
