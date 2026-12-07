// VehicleController — veiculos VISUAIS parados no mapa.
// Nao dirigiveis nesta versao: sao cenario. Nada de fisica de veiculo.
using UnityEngine;

public class VehicleController : MonoBehaviour
{
    public bool IsParked = true;

    void Update()
    {
        // Veiculo parado: nenhum movimento. Mantido para expansao futura
        // (dirigir) sem tocar em outros scripts.
    }
}
