using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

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

    private void OnEnable() => LocalizationSettings.SelectedLocaleChanged += RefreshLanguage;
    private void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= RefreshLanguage;
    private void RefreshLanguage(Locale locale) => RefreshStats();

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
        RefreshStats();
    }

    private void RefreshStats()
    {
        if (text == null) return;
        nextRefresh = Time.unscaledTime + 0.5f;

        if (!PhotonNetwork.InRoom)
        {
            text.text = LocalizedUi.Text("Network", "stats.not_in_room");
            return;
        }

        string master = PhotonNetwork.MasterClient != null ? PhotonNetwork.MasterClient.NickName : "?";
        text.text = LocalizedUi.Text("Network", "stats.rtt", "milliseconds", PhotonNetwork.GetPing()) + "\n" +
                    LocalizedUi.Text("Network", "stats.packet_latency", "milliseconds", Mathf.RoundToInt((float)PlayerController.LastPacketLatencyMs)) + "\n" +
                    LocalizedUi.Text("Network", "stats.master", "nickname", master) +
                    (PhotonNetwork.IsMasterClient ? " " + LocalizedUi.Text("Lobby", "players.local") : "") + "\n" +
                    LocalizedUi.Text("Network", "stats.simulator_hint");
    }
}
