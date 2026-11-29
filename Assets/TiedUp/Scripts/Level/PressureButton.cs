using System.Collections.Generic;
using UnityEngine;

// cada cliente avisa si SU jugador lo pisa, el master decide que pasa con la puerta
public class PressureButton : MonoBehaviour
{
    [Tooltip("Identificador unico del boton dentro del nivel (0, 1, 2...).")]
    public int id;
    [Tooltip("-1 = lo puede apretar cualquiera. 0..3 = solo el jugador de ese color.")]
    public int requiredSlot = -1;
    public Transform visual;
    public SpriteRenderer visualRenderer;

    public static readonly List<PressureButton> All = new List<PressureButton>();

    private bool localPressing;
    private bool pressedVisual;
    private Color baseColor = Color.white;

    void OnEnable()
    {
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    void Start()
    {
        if (visualRenderer != null)
        {
            if (requiredSlot >= 0) visualRenderer.color = NetKeys.ColorOfSlot(requiredSlot);
            baseColor = visualRenderer.color;
        }
    }

    private bool IsValidLocalPlayer(Collider2D other)
    {
        PlayerController player = other.GetComponent<PlayerController>();
        if (player == null || !player.HasLocalControl) return false;
        return requiredSlot < 0 || player.Slot == requiredSlot;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsValidLocalPlayer(other) || localPressing) return;
        localPressing = true;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportButton(id, true);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!IsValidLocalPlayer(other) || !localPressing) return;
        localPressing = false;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportButton(id, false);
    }

    // despues de un cambio de master se vuelve a informar
    public static void ResendLocalState()
    {
        if (LevelNetwork.Instance == null) return;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i].localPressing) LevelNetwork.Instance.ReportButton(All[i].id, true);
        }
    }

    // suelta el boton (por ejemplo cuando el jugador muere)
    public static void ForceReleaseLocal()
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (!All[i].localPressing) continue;
            All[i].localPressing = false;
            if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportButton(All[i].id, false);
        }
    }

    // solo cambia el aspecto
    public void SetPressedVisual(bool pressed)
    {
        pressedVisual = pressed;
        if (visual != null) visual.localScale = new Vector3(1f, pressed ? 0.35f : 1f, 1f);
        if (visualRenderer != null) visualRenderer.color = pressed ? Color.Lerp(baseColor, Color.white, 0.6f) : baseColor;
    }

    public bool IsPressedVisual { get { return pressedVisual; } }
}
