using UnityEngine;

public enum DoorMode
{
    // abierta mientras alguien mantenga el boton
    Hold,

    // se abre si los botones se pisan casi a la vez
    Simultaneous
}

// la puerta la decide el master, aca solo se muestra
public class Door : MonoBehaviour
{
    [Tooltip("Identificador unico de la puerta dentro del nivel (0, 1, 2...).")]
    public int id;
    public DoorMode mode = DoorMode.Hold;
    [Tooltip("Ids de los PressureButton que controlan esta puerta.")]
    public int[] buttonIds = new int[0];
    [Tooltip("Modo Hold: true = hacen falta todos los botones, false = alcanza con uno.")]
    public bool requireAllButtons = false;
    [Tooltip("Modo Simultaneous: diferencia maxima (en segundos) entre las pulsaciones.")]
    public float simultaneousWindow = 0.6f;

    public Collider2D blocker;
    public SpriteRenderer visual;

    public bool IsOpen { get; private set; }

    public void SetOpen(bool open)
    {
        // abierta: sin collider y semitransparente
        IsOpen = open;
        if (blocker != null) blocker.enabled = !open;
        if (visual != null)
        {
            Color c = visual.color;
            c.a = open ? 0.15f : 1f;
            visual.color = c;
        }
    }
}
