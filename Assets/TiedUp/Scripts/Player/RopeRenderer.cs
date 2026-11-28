using System.Collections.Generic;
using UnityEngine;

// Dibuja las sogas entre jugadores vecinos.
// Es 100% LOCAL: no viaja nada por la red. Cada cliente dibuja la soga con las posiciones
// de los jugadores que ya tiene sincronizadas. (No sincronizamos lo que se puede calcular.)
public class RopeRenderer : MonoBehaviour
{
    public int segments = 14;
    public float width = 0.09f;
    public Color looseColor = new Color(0.85f, 0.70f, 0.45f);
    public Color tautColor = new Color(1f, 0.35f, 0.25f);
    public int sortingOrder = 4;

    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private readonly List<PlayerController> sorted = new List<PlayerController>();
    private Material lineMaterial;

    void LateUpdate()
    {
        sorted.Clear();
        for (int i = 0; i < PlayerController.All.Count; i++)
        {
            PlayerController player = PlayerController.All[i];
            if (player.ParticipatesInRope && player.gameObject.scene == gameObject.scene) sorted.Add(player);
        }
        sorted.Sort(PlayerController.CompareRopeOrder);

        int needed = Mathf.Max(0, sorted.Count - 1);
        while (lines.Count < needed) lines.Add(CreateLine());

        for (int i = 0; i < lines.Count; i++)
        {
            bool active = i < needed;
            lines[i].enabled = active;
            if (active) DrawRope(lines[i], sorted[i], sorted[i + 1]);
        }
    }

    private void DrawRope(LineRenderer line, PlayerController a, PlayerController b)
    {
        Vector3 start = a.transform.position;
        Vector3 end = b.transform.position;
        float distance = Vector3.Distance(start, end);
        float ropeLength = a.ropeLength;

        // Cuanto "sobra" de soga: si sobra, cuelga formando una curva.
        float slack = Mathf.Max(0f, ropeLength - distance);
        float sag = slack * 0.45f;

        for (int i = 0; i < segments; i++)
        {
            float t = i / (float)(segments - 1);
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y -= sag * 4f * t * (1f - t);
            line.SetPosition(i, point);
        }

        float tension = Mathf.InverseLerp(ropeLength * 0.85f, ropeLength, distance);
        Color color = Color.Lerp(looseColor, tautColor, tension);
        line.startColor = color;
        line.endColor = color;
    }

    private LineRenderer CreateLine()
    {
        GameObject go = new GameObject("Rope");
        go.transform.SetParent(transform, false);
        LineRenderer line = go.AddComponent<LineRenderer>();

        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));
        line.material = lineMaterial;
        line.positionCount = segments;
        line.startWidth = width;
        line.endWidth = width;
        line.useWorldSpace = true;
        line.numCapVertices = 2;
        line.sortingOrder = sortingOrder;
        return line;
    }
}
