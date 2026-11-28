using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

// Avatar de cada jugador.
//  - El dueño activo y controlador de la vista lee input y simula su avatar.
//  - Los demas clientes solo reciben su posicion y la INTERPOLAN (clase Red-Lag).
//  - La soga no es un objeto de red: es un limite de distancia que cada dueño aplica
//    sobre SU avatar usando la posicion (ya sincronizada) de sus vecinos.
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviourPun, IPunObservable
{
    // Lista local de todos los avatares que existen en esta instancia del juego.
    public static readonly List<PlayerController> All = new List<PlayerController>();
    public static PlayerController Local { get; private set; }

    // Latencia del ultimo paquete recibido (para mostrar en la UI de red).
    public static float LastPacketLatencyMs { get; private set; }

    // animaciones related
    [SerializeField] private Animator animator;
    private bool isMoving;
    private bool isRising;
    private const byte FLAG_MOVING = 8;
    private const byte FLAG_RISING = 16;

    [Header("Movimiento")]
    public float moveSpeed = 6f;
    public float jumpVelocity = 12f;
    public float airAcceleration = 40f;
    public float airDrag = 8f;
    public float coyoteTime = 0.1f;
    public float jumpBufferTime = 0.12f;

    [Header("Soga")]
    [Tooltip("Distancia maxima entre dos jugadores atados.")]
    public float ropeLength = 5f;
    [Tooltip("Que tan rapido la soga corrige el exceso de distancia (0-1).")]
    public float ropeStiffness = 0.6f;
    [Tooltip("Velocidad maxima con la que la soga puede arrastrar a un jugador.")]
    public float ropePullMax = 20f;

    [Header("Red")]
    [Tooltip("Velocidad de suavizado para la interpolacion")]
    public float interpolationSpeed = 15f;
    [Tooltip("Si la diferencia es mayor a esto, teletransportamos en vez de interpolar (respawn).")]
    public float snapDistance = 4f;

    [Header("Visual")]
    public SpriteRenderer body;
    public TextMesh nameLabel;

    public int Slot { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool IsDead { get; private set; }
    private bool HasActiveOwner => photonView.Owner != null && !photonView.Owner.IsInactive;
    public bool ParticipatesInRope => !IsDead && HasActiveOwner;
    public bool HasLocalControl => PhotonNetwork.InRoom && photonView.IsMine && HasActiveOwner &&
        photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber;
    public Collider2D Collider { get { return col; } }
    public Vector2 Position { get { return rb.position; } }

    private Rigidbody2D rb;
    private Collider2D col;
    private float localGravityScale;

    // Input (solo dueño)
    private float horizontal;
    private float lastJumpPressedTime = -10f;
    private float lastGroundedTime = -10f;
    private bool facingRight = true;
    private float pendingBounce;

    // Variables para almacenar los datos que llegan de la red
    private Vector2 targetPosition;
    private bool hasNetworkData;

    // Delta sync: solo enviamos cuando algo cambio, o cada X segundos para forzar un sync
    private Vector2 lastSentPosition;
    private byte lastSentFlags = 255;
    private float nextFullSync;

    private const int PACKET_SIZE = 9; // float X (4) + float Y (4) + flags (1)
    private const byte FLAG_GROUNDED = 1;
    private const byte FLAG_FACING_RIGHT = 2;
    private const byte FLAG_DEAD = 4;

    [SerializeField] private SpriteRenderer avatarIcon;
    [SerializeField] private Sprite[] avatarSprites;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<Collider2D>();
        localGravityScale = rb.gravityScale;
        RefreshPhysicsAuthority(HasLocalControl);
    }

    private void RefreshPhysicsAuthority(bool localControl)
    {
        // PUN permite al Master publicar una vista inactiva, pero eso no le entrega su input.
        if (rb.isKinematic == localControl)
        {
            rb.isKinematic = !localControl;
            rb.gravityScale = localControl ? localGravityScale : 0f;
            rb.velocity = Vector2.zero;
            horizontal = 0f;
            pendingBounce = 0f;
            lastJumpPressedTime = -10f;
            lastGroundedTime = -10f;
            hasNetworkData = false;
            nextFullSync = 0f;
        }
        bool simulate = HasActiveOwner && !IsDead &&
            (GameManager.Instance == null || !GameManager.Instance.IsFinalVictory);
        if (rb.simulated != simulate)
        {
            rb.simulated = simulate;
            if (simulate) ColorGate.RefreshAll();
        }

        if (localControl) Local = this;
        else if (Local == this) Local = null;
    }
    private void UpdateAnimation()
    {
        if (animator == null)
            return;

        animator.SetBool("IsGrounded", IsGrounded && !isRising);
        animator.SetBool("IsMoving", isMoving);
        animator.SetBool("IsRising", isRising);
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (Local == this) Local = null;
    }

    private void Start()
    {
        targetPosition = rb.position;
        Slot = -1;
        RefreshIdentity();
        InvokeRepeating("RefreshIdentity", 0.5f, 0.5f);
    }

    // Color y nombre salen de datos que Photon ya sincroniza (Custom Player Properties y NickName),
    // asi que no hace falta mandar nada extra por la red.
    public void ShowNamePlaceholder(string value)
    {
        if (nameLabel != null && photonView.Owner == null) nameLabel.text = value;
    }

    private void RefreshIdentity()
    {
        if (photonView.Owner == null) return;

        int slot = RoomProps.GetSlot(photonView.Owner);
        if (slot != Slot)
        {
            Slot = slot;
            if (body != null)
            {
                Color c = NetKeys.ColorOfSlot(Slot);
                c.a = body.color.a;
                body.color = c;
            }
            ColorGate.RefreshAll();
        }

        if (nameLabel != null) nameLabel.text = photonView.Owner.NickName;
        if (avatarIcon != null && avatarSprites.Length > 0)
        {
            string avatarId = "rana";

            if (photonView.Owner.CustomProperties.TryGetValue(NetKeys.AVATAR_KEY, out object value)
                && value is string selectedId)
            {
                avatarId = selectedId;
            }

            Sprite selectedSprite = System.Array.Find(
                avatarSprites, sprite => sprite != null && sprite.name == avatarId);

            avatarIcon.sprite = selectedSprite ?? avatarSprites[0];
        }
    }

    void Update()
    {
        if (!HasLocalControl)
            return;

        bool canMove = !IsDead && !ChatUI.IsTyping && (GameManager.Instance == null || GameManager.Instance.CanMove);

        if (!canMove)
        {
            horizontal = 0f;
            return;
        }

        horizontal = Input.GetAxisRaw("Horizontal");
        if (horizontal > 0.01f) facingRight = true;
        else if (horizontal < -0.01f) facingRight = false;
        if (body != null) body.flipX = !facingRight;

        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
        {
            lastJumpPressedTime = Time.time;
            Debug.Log("[Player] Tecla de salto. grounded=" + IsGrounded + " sinceGrounded=" + (Time.time - lastGroundedTime) + " vy=" + rb.velocity.y);
        }

        // Pozo sin fondo: si caemos por debajo del limite del nivel, morimos.
        if (GameManager.Instance != null && transform.position.y < GameManager.Instance.killY)
        {
            Die();
        }
    }

    private void FixedUpdate()
    {
        bool localControl = HasLocalControl;
        RefreshPhysicsAuthority(localControl);
        if (!rb.simulated) return;
        if (!localControl)
        {
            InterpolateRemote();
            return;
        }

        if (IsDead) return;

        IsGrounded = CheckGrounded();
        if (IsGrounded) lastGroundedTime = Time.time;

        Vector2 velocity = rb.velocity;

        // Movimiento horizontal
        if (IsGrounded)
        {
            velocity.x = horizontal * moveSpeed;
        }
        else if (Mathf.Abs(horizontal) > 0.01f)
        {
            velocity.x = Mathf.MoveTowards(velocity.x, horizontal * moveSpeed, airAcceleration * Time.fixedDeltaTime);
        }
        else
        {
            // En el aire sin input conservamos impulso (permite balancearse colgado de la soga)
            velocity.x = Mathf.MoveTowards(velocity.x, 0f, airDrag * Time.fixedDeltaTime);
        }

        // Salto (con un poco de tolerancia para que se sienta bien)
        bool wantsJump = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime;
        if (wantsJump && canJump)
        {
            velocity.y = jumpVelocity;
            Debug.Log("[Player] Salto");
            lastJumpPressedTime = -10f;
            lastGroundedTime = -10f;
        }

        // Trampolin
        if (pendingBounce > 0f)
        {
            velocity.y = pendingBounce;
            pendingBounce = 0f;
            lastGroundedTime = -10f;
        }

        ApplyRope(ref velocity);

        rb.velocity = velocity;
        isMoving = Mathf.Abs(velocity.x) > 0.05f;
        isRising = velocity.y > 0.05f;
        UpdateAnimation();
    }

    // ------------------------------------------------------------------ Soga

    // La soga une a cada jugador con el del slot anterior y el del siguiente (una cadena).
    // Es un limite de distancia: si me paso del largo, me saco la velocidad que me aleja
    // y me acerco a mi vecino. Cada cliente corrige SOLO a su propio avatar.
    private void ApplyRope(ref Vector2 velocity)
    {
        if (!ParticipatesInRope) return;
        for (int i = 0; i < All.Count; i++)
        {
            PlayerController other = All[i];
            if (!IsRopeNeighbour(other)) continue;

            Vector2 toMe = rb.position - other.Position;
            float distance = toMe.magnitude;
            if (distance <= ropeLength || distance < 0.001f) continue;

            // Si yo estoy apoyado y mi vecino esta en el aire, yo soy el "ancla":
            // no me frena a mi, y su propia correccion lo arrastra a el (puedo subirlo tirando).
            if (IsGrounded && !other.IsGrounded) continue;

            Vector2 direction = toMe / distance;
            float excess = distance - ropeLength;
            float correction = Mathf.Min(excess / Time.fixedDeltaTime * ropeStiffness, ropePullMax);

            float radial = Vector2.Dot(velocity, direction);
            if (radial > -correction)
            {
                velocity += direction * (-correction - radial);
            }
        }
    }

    // Dos jugadores estan atados si no hay ningun otro jugador con un slot entre los suyos.
    public bool IsRopeNeighbour(PlayerController other)
    {
        if (other == this || !ParticipatesInRope || !other.ParticipatesInRope ||
            gameObject.scene != other.gameObject.scene) return false;
        bool comesBefore = CompareRopeOrder(this, other) < 0;
        PlayerController first = comesBefore ? this : other;
        PlayerController last = comesBefore ? other : this;

        for (int i = 0; i < All.Count; i++)
        {
            PlayerController candidate = All[i];
            if (candidate.ParticipatesInRope && candidate.gameObject.scene == gameObject.scene &&
                CompareRopeOrder(first, candidate) < 0 && CompareRopeOrder(candidate, last) < 0) return false;
        }
        return true;
    }

    public static int CompareRopeOrder(PlayerController first, PlayerController second)
    {
        int slotOrder = first.Slot.CompareTo(second.Slot);
        // El actor desempata si todavía no se confirmó el slot de algún jugador.
        if (slotOrder != 0) return slotOrder;
        int actorOrder = first.photonView.OwnerActorNr.CompareTo(second.photonView.OwnerActorNr);
        return actorOrder != 0 ? actorOrder : first.photonView.ViewID.CompareTo(second.photonView.ViewID);
    }

    // ------------------------------------------------------------------ Acciones

    public void Bounce(float bounceVelocity)
    {
        if (!HasLocalControl || IsDead) return;
        pendingBounce = bounceVelocity;
    }

    // Solo el dueño decide que murio (el es quien simula su avatar) y le avisa al Master.
    public void Die()
    {
        if (!HasLocalControl || IsDead) return;
        if (GameManager.Instance != null && GameManager.Instance.LevelFinished) return;

        SetDead(true);
        rb.velocity = Vector2.zero;
        rb.simulated = false;

        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportDeath();
    }

    // Conciliacion: el Master decide CUANDO reaparece el equipo y cada dueño vuelve a su punto.
    public void Respawn(Vector2 position)
    {
        if (!HasLocalControl) return;

        SetDead(false);
        rb.position = position;
        transform.position = position;
        rb.velocity = Vector2.zero;
        horizontal = 0f;
        lastJumpPressedTime = -10f;
        lastGroundedTime = -10f;
        pendingBounce = 0f;
    }

    private void SetDead(bool dead)
    {
        if (IsDead == dead) return;
        IsDead = dead;

        if (body != null) body.enabled = !dead;
        if (nameLabel != null) nameLabel.gameObject.SetActive(!dead);
        RefreshPhysicsAuthority(HasLocalControl);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // Cada cliente solo detecta los peligros para SU avatar.
        if (!HasLocalControl) return;
        if (other.GetComponent<Hazard>() != null) Die();
    }

    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[8];

    // Esta en el suelo si algun contacto lo empuja hacia arriba (normal.y alta), o si hay algo solido
    // justo debajo de los pies. Se usan las dos formas para que no dependa de medidas exactas.
    private bool CheckGrounded()
    {
        int count = rb.GetContacts(groundContacts);
        for (int i = 0; i < count; i++)
        {
            if (groundContacts[i].collider != null && groundContacts[i].collider.isTrigger) continue;
            if (groundContacts[i].normal.y > 0.5f) return true;
        }

        Bounds bounds = col.bounds;
        Vector2 center = new Vector2(bounds.center.x, bounds.min.y - 0.05f);
        Vector2 size = new Vector2(bounds.size.x * 0.8f, 0.2f);

        Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, 0f);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == col || hits[i].isTrigger) continue;
            if (hits[i].attachedRigidbody != null && hits[i].attachedRigidbody.GetComponent<PlayerController>() != null) continue;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Red

    // 1. EL INTERCAMBIO DE DATOS (Ocurre segun el SerializationRate de Photon)
    // Uso OnPhotonSerializeView porque la posicion cambia todo el tiempo: es estado continuo.
    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            // El dueño del objeto envia los datos reales de su Rigidbody
            Vector2 position = rb.position;
            byte flags = 0;
            if (IsGrounded) flags |= FLAG_GROUNDED;
            if (facingRight) flags |= FLAG_FACING_RIGHT;
            if (IsDead) flags |= FLAG_DEAD;

            if (isMoving) flags |= FLAG_MOVING;
            if (isRising) flags |= FLAG_RISING;

            // Compresion Delta: si no cambio nada, no mandamos nada (salvo un sync cada 2 segundos)
            bool changed = (position - lastSentPosition).sqrMagnitude > 0.0001f || flags != lastSentFlags;
            if (changed || Time.time > nextFullSync)
            {
                // Paquete compacto de 9 bytes armado a mano con BitConverter
                byte[] _writeBuffer = new byte[PACKET_SIZE];
                // Posicion X en los primeros 4 bytes
                System.BitConverter.TryWriteBytes(new System.Span<byte>(_writeBuffer, 0, 4), position.x);
                // Posicion Y en los 4 siguientes
                System.BitConverter.TryWriteBytes(new System.Span<byte>(_writeBuffer, 4, 4), position.y);
                // Los estados (apoyado, direccion, muerto) entran en un solo byte usando una mascara
                _writeBuffer[8] = flags;

                stream.SendNext(_writeBuffer);

                lastSentPosition = position;
                lastSentFlags = flags;
                // Actualizar el tiempo para forzar un sync cada X segundos aunque no cambie nada
                nextFullSync = Time.time + 2.0f;
            }
        }
        else
        {
            // Los clientes remotos reciben la posicion del dueño
            byte[] readBuffer = (byte[])stream.ReceiveNext();
            float x = System.BitConverter.ToSingle(readBuffer, 0);
            float y = System.BitConverter.ToSingle(readBuffer, 4);
            byte flags = readBuffer[8];

            targetPosition = new Vector2(x, y);
            IsGrounded = (flags & FLAG_GROUNDED) != 0;
            isMoving = (flags & FLAG_MOVING) != 0;
            isRising = (flags & FLAG_RISING) != 0;
            UpdateAnimation();
            facingRight = (flags & FLAG_FACING_RIGHT) != 0;
            if (body != null) body.flipX = !facingRight;
            SetDead((flags & FLAG_DEAD) != 0);

            if (!hasNetworkData && rb.simulated)
            {
                hasNetworkData = true;
                rb.position = targetPosition;
                transform.position = targetPosition;
            }

            // info.SentServerTime nos dice CUANDO se envio el paquete segun el reloj de Photon
            double latency = PhotonNetwork.Time - info.SentServerTime;
            LastPacketLatencyMs = (float)latency * 1000f;
        }
    }

    // 2. LA INTERPOLACION (Ocurre en el FixedUpdate para respetar el ciclo de fisicas)
    private void InterpolateRemote()
    {
        if (!hasNetworkData) return;

        // Si la diferencia es muy grande (respawn), teletransportamos en vez de suavizar.
        if ((targetPosition - rb.position).sqrMagnitude > snapDistance * snapDistance)
        {
            rb.position = targetPosition;
            return;
        }

        // Suaviza el movimiento hacia la ultima posicion de red recibida
        Vector2 nextPosition = Vector2.Lerp(rb.position, targetPosition, Time.fixedDeltaTime * interpolationSpeed);
        rb.MovePosition(nextPosition);
    }
}
