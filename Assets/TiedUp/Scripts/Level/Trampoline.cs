using UnityEngine;

// Trampolin: plataforma para saltar mas alto.
// Logica LOCAL: el impulso se lo aplica cada dueño a su propio avatar; los demas lo ven
// porque la posicion del jugador ya se sincroniza. No hace falta ningun mensaje extra.
public class Trampoline : MonoBehaviour
{
    public float bounceVelocity = 17f;
    public Transform visual;

    private float squash;

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController player = other.GetComponent<PlayerController>();
        if (player == null) return;

        squash = 1f; // animacion local, para cualquier jugador que lo pise
        if (player.photonView.IsMine) player.Bounce(bounceVelocity);
    }

    void Update()
    {
        if (visual == null) return;
        squash = Mathf.MoveTowards(squash, 0f, Time.deltaTime * 4f);
        visual.localScale = new Vector3(1f + squash * 0.15f, 1f - squash * 0.5f, 1f);
    }
}
