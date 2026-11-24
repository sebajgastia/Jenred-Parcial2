using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

// Datos de red en pantalla (clase Red-Lag):
//  - PhotonNetwork.GetPing() = RTT en milisegundos.
//  - Latencia del ultimo paquete recibido = PhotonNetwork.Time - info.SentServerTime.
//  - F3 muestra el simulador de lag / jitter / perdida de paquetes de Photon.
public class NetworkStatsUI : MonoBehaviour
{
    public Text text;
    [Tooltip("Componente PhotonLagSimulationGui (se prende y apaga con F3).")]
    public Behaviour lagSimulationGui;

    private float nextRefresh;

    void Start()
    {
        if (lagSimulationGui != null) lagSimulationGui.enabled = false;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F3) && lagSimulationGui != null)
        {
            lagSimulationGui.enabled = !lagSimulationGui.enabled;
        }

        if (text == null || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.5f;

        if (!PhotonNetwork.InRoom)
        {
            text.text = "Sin conexion a la sala";
            return;
        }

        string master = PhotonNetwork.MasterClient != null ? PhotonNetwork.MasterClient.NickName : "?";
        text.text = "Ping (RTT): " + PhotonNetwork.GetPing() + " ms\n" +
                    "Latencia ultimo paquete: " + PlayerController.LastPacketLatencyMs.ToString("0") + " ms\n" +
                    "Master: " + master + (PhotonNetwork.IsMasterClient ? " (vos)" : "") + "\n" +
                    "F3: simulador de lag";
    }
}
