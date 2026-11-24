using UnityEngine;

public enum DoorMode
{
    // Abierta mientras los botones esten presionados.
    Hold,
    // Se abre para siempre si TODOS los botones se aprietan casi al mismo tiempo.
    Simultaneous
}

// Puerta activable. No decide nada por si misma: el MasterClient resuelve si esta abierta
// (LevelNetwork) y todos aplican el resultado que llega por Custom Room Property.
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
