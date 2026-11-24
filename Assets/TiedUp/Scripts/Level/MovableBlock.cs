using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

// Bloque movible.
//  - Es un ROOM OBJECT: lo crea el Master con PhotonNetwork.InstantiateRoomObject, no pertenece
//    a ningun jugador y sobrevive si el Master se va.
//  - OWNERSHIP TRANSFER (modo Request): el que lo controla simula la fisica. Cuando otro jugador
//    lo empuja, PIDE el ownership; el controlador actual acepta solo si el no lo esta usando.
//  - Los demas lo ven con EXTRAPOLACION: posicion recibida + velocidad * lag (clase Red-Lag).
//    Sirve aca porque un bloque empujado se mueve de forma predecible.
[RequireComponent(typeof(Rigidbody2D))]
public class MovableBlock : MonoBehaviourPun, IPunObservable, IPunOwnershipCallbacks
{
    public static readonly List<MovableBlock> All = new List<MovableBlock>();

    public float requestCooldown = 0.5f;
    [Tooltip("Tope de lag (segundos) que usamos para extrapolar, para no pasarnos de largo.")]
    public float maxExtrapolationTime = 0.25f;

    private Rigidbody2D rb;
    private Vector2 spawnPosition;
    private bool wasMine;

    // Datos que llegan de la red
    private Vector2 networkPosition;
    private Vector2 networkVelocity;
    private double lastPacketTime;
    private bool hasNetworkData;

    // Envio
    private bool wasMoving;
    private float nextFullSync;

    // Lock de interaccion local
    private float lastLocalTouchTime = -10f;
    private float lastRequestTime = -10f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        spawnPosition = transform.position;
        networkPosition = spawnPosition;
        wasMine = photonView.IsMine;
        rb.isKinematic = !wasMine;
    }

    private void OnEnable()
    {
        All.Add(this);
        // Necesario para recibir OnOwnershipRequest / OnOwnershipTransfered
        PhotonNetwork.AddCallbackTarget(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    private void FixedUpdate()
    {
        bool mine = photonView.IsMine;

        if (mine != wasMine)
        {
            // Cambio el controlador: el nuevo simula la fisica, el resto la apaga.
            wasMine = mine;
            rb.isKinematic = !mine;
            rb.velocity = Vector2.zero;
        }

        if (mine)
        {
            if (GameManager.Instance != null && transform.position.y < GameManager.Instance.killY)
            {
                ResetToSpawn();
            }
            return;
        }

        if (!hasNetworkData) return;

        // Calculamos cuanto tiempo paso desde que el paquete salio del emisor
        float lag = (float)(PhotonNetwork.Time - lastPacketTime);
        lag = Mathf.Clamp(lag, 0f, maxExtrapolationTime);

        // Extrapolamos la posicion: Posicion Recibida + (Velocidad * Tiempo de retraso)
        Vector2 extrapolatedPosition = networkPosition + (networkVelocity * lag);

        // Suavizamos hacia la posicion extrapolada
        rb.MovePosition(Vector2.MoveTowards(rb.position, extrapolatedPosition, Time.fixedDeltaTime * 20f));
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            // Solo mandamos mientras se mueve (y un paquete mas al frenar, con velocidad 0)
            bool moving = rb.velocity.sqrMagnitude > 0.0004f;
            if (moving || wasMoving || Time.time > nextFullSync)
            {
                stream.SendNext(rb.position);
                stream.SendNext(rb.velocity); // Enviamos velocidad obligatoriamente
                nextFullSync = Time.time + 2.0f;
            }
            wasMoving = moving;
        }
        else
        {
            networkPosition = (Vector2)stream.ReceiveNext();
            networkVelocity = (Vector2)stream.ReceiveNext();
            lastPacketTime = info.SentServerTime;
            hasNetworkData = true;
        }
    }

    // ------------------------------------------------------------------ Ownership

    private void OnCollisionStay2D(Collision2D collision)
    {
        PlayerController player = collision.collider.GetComponent<PlayerController>();
        if (player == null || !player.photonView.IsMine) return;

        lastLocalTouchTime = Time.time;

        // Mi avatar esta empujando un bloque que no controlo: pido el ownership.
        if (!photonView.IsMine && Time.time - lastRequestTime > requestCooldown)
        {
            lastRequestTime = Time.time;
            photonView.RequestOwnership();
        }
    }

    // Se dispara en el controlador actual: aca definimos si aceptamos o no.
    public void OnOwnershipRequest(PhotonView targetView, Player requestingPlayer)
    {
        if (targetView != photonView) return;
        if (!photonView.IsMine) return;

        // Lock de interaccion: si mi avatar lo esta tocando ahora, no lo entrego.
        // Asi, si dos jugadores lo quieren al mismo tiempo, hay una unica autoridad que decide.
        bool iAmUsingIt = Time.time - lastLocalTouchTime < 0.3f;
        if (iAmUsingIt) return;

        targetView.TransferOwnership(requestingPlayer);
    }

    public void OnOwnershipTransfered(PhotonView targetView, Player previousOwner)
    {
        if (targetView != photonView) return;
        hasNetworkData = false; // descartamos datos viejos del controlador anterior
        networkPosition = rb.position;
        networkVelocity = Vector2.zero;
    }

    public void OnOwnershipTransferFailed(PhotonView targetView, Player senderOfFailedRequest)
    {
    }

    // ------------------------------------------------------------------ Reset

    public void ResetToSpawn()
    {
        if (!photonView.IsMine) return;
        rb.position = spawnPosition;
        transform.position = spawnPosition;
        rb.velocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }
}
