using UnityEngine;

// lugar donde el master crea un bloque movible
public class BlockSpawnPoint : MonoBehaviour
{
    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.8f, 0.55f, 0.3f);
        Gizmos.DrawWireCube(transform.position, new Vector3(1.2f, 1.2f, 0f));
    }
}
