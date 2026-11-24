using System.Collections.Generic;
using UnityEngine;

// Area individual por jugador: una barrera que solo deja pasar al jugador de su color.
// No necesita red propia: el color sale del slot (Custom Player Property que reparte el Master),
// asi que todos los clientes llegan al mismo resultado.
public class ColorGate : MonoBehaviour
{
    [Tooltip("Slot (color) que puede atravesar esta barrera. 0 rojo, 1 azul, 2 verde, 3 amarillo.")]
    public int slot = 0;
    public SpriteRenderer visual;

    private static readonly List<ColorGate> all = new List<ColorGate>();
    private Collider2D col;

    void Awake()
    {
        col = GetComponent<Collider2D>();
    }

    void OnEnable()
    {
        all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    void Start()
    {
        if (visual != null)
        {
            Color c = NetKeys.ColorOfSlot(slot);
            c.a = 0.45f;
            visual.color = c;
        }
        Refresh();
    }

    // Se llama cuando aparece un jugador o cambia su slot.
    public static void RefreshAll()
    {
        for (int i = 0; i < all.Count; i++) all[i].Refresh();
    }

    private void Refresh()
    {
        if (col == null) return;
        for (int i = 0; i < PlayerController.All.Count; i++)
        {
            PlayerController player = PlayerController.All[i];
            if (player.Collider == null) continue;
            Physics2D.IgnoreCollision(col, player.Collider, player.Slot == slot);
        }
    }
}
