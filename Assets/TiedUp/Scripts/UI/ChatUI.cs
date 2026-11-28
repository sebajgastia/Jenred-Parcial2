using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

// Chat de texto hecho con RaiseEvent (clase RPCs).
// Uso RaiseEvent y no RPC porque el chat no pertenece a ningun objeto de red:
// los eventos no dependen de una PhotonView, asi que funciona igual en el menu y en el nivel.
public class ChatUI : MonoBehaviour, IOnEventCallback
{
    public Text logText;
    public InputField input;
    [Tooltip("En el nivel: Enter abre/cierra el chat y se bloquea el movimiento mientras se escribe.")]
    public bool gameMode = false;
    public int maxLines = 7;

    // Mientras se escribe, el PlayerController ignora el input.
    public static bool IsTyping { get; private set; }

    private struct ChatLine
    {
        public double Time;
        public string Text;
        public string SystemKey;
    }

    private readonly List<ChatLine> lines = new List<ChatLine>();
    private int lastFocusFrame = -10;

    private void OnEnable()
    {
        PhotonNetwork.AddCallbackTarget(this);
        LocalizationSettings.SelectedLocaleChanged += RefreshLanguage;
    }

    private void OnDisable()
    {
        PhotonNetwork.RemoveCallbackTarget(this);
        LocalizationSettings.SelectedLocaleChanged -= RefreshLanguage;
        IsTyping = false;
    }

    void Start()
    {
        if (input != null) input.onEndEdit.AddListener(OnEndEdit);
        Refresh();
    }

    void Update()
    {
        if (input == null) return;

        // Dejamos un par de frames de margen para que la misma tecla (Enter / Esc) que cierra
        // el chat no la tome tambien el juego.
        if (input.isFocused) lastFocusFrame = Time.frameCount;
        IsTyping = Time.frameCount - lastFocusFrame <= 2;

        if (gameMode && !IsTyping && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            input.ActivateInputField();
        }
    }

    private void OnEndEdit(string text)
    {
        // onEndEdit tambien se dispara al perder el foco: solo enviamos si fue con Enter.
        lastFocusFrame = Time.frameCount;
        if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
        SendChat(text);
        input.text = "";
        if (!gameMode) input.ActivateInputField();
    }

    public void SendChat(string text)
    {
        if (string.IsNullOrEmpty(text) || !PhotonNetwork.InRoom) return;
        if (text.Length > 120) text = text.Substring(0, 120);

        // Contenido: un solo parametro, asi que agrupamos varios datos en un object[].
        // Mandamos el Synchronized Server Time del envio para poder ordenar los mensajes.
        object[] content = new object[] { text, PhotonNetwork.Time };
        RaiseEventOptions raiseEventOptions = new RaiseEventOptions
            { Receivers = ReceiverGroup.All };

        PhotonNetwork.RaiseEvent(
            NetKeys.ChatMessageEventCode,
            content,
            raiseEventOptions,
            SendOptions.SendReliable);
    }

    public void OnEvent(EventData photonEvent)
    {
        byte eventCode = photonEvent.Code;
        if (eventCode == NetKeys.ChatMessageEventCode)
        {
            object[] data = (object[])photonEvent.CustomData;
            string text = (string)data[0];
            double sentTime = (double)data[1];

            // El emisor lo sacamos del evento (photonEvent.Sender), no del contenido:
            // asi nadie puede mandar un mensaje haciendose pasar por otro.
            Player sender = PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.GetPlayer(photonEvent.Sender) : null;
            string nick = sender != null ? sender.NickName : "?";
            string color = ColorUtility.ToHtmlStringRGB(NetKeys.ColorOfSlot(RoomProps.GetSlot(sender)));

            TimeSpan stamp = TimeSpan.FromSeconds(sentTime);
            string line = string.Format("<color=#999999>[{0:00}:{1:00}:{2:00}]</color> <color=#{3}>{4}:</color> {5}",
                stamp.Hours, stamp.Minutes, stamp.Seconds, color, nick, text);

            AddLine(sentTime, line);
        }
    }

    public void AddSystemLine(string key, string nickname)
    {
        AddLine(PhotonNetwork.Time, nickname, key);
    }

    private void RefreshLanguage(Locale locale) => Refresh();

    private void AddLine(double time, string text, string systemKey = null)
    {
        ChatLine newLine = new ChatLine { Time = time, Text = text, SystemKey = systemKey };

        // Insertamos en orden segun el timestamp de envio (no segun el orden de llegada).
        int index = lines.Count;
        while (index > 0 && lines[index - 1].Time > time) index--;
        lines.Insert(index, newLine);

        while (lines.Count > maxLines) lines.RemoveAt(0);
        Refresh();
    }

    private void Refresh()
    {
        if (logText == null) return;
        string all = "";
        for (int i = 0; i < lines.Count; i++)
        {
            ChatLine line = lines[i];
            all += line.SystemKey == null ? line.Text :
                "<color=#cccc66>" + LocalizedUi.Text("Network", line.SystemKey, "nickname", line.Text) + "</color>";
            if (i < lines.Count - 1) all += "\n";
        }
        logText.text = all;
    }
}
