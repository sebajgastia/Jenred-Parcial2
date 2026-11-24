# Tied Up — guía del proyecto (Juegos en Red)

Juego cooperativo 2D de puzles y plataformas para 2 a 4 jugadores atados con una soga.
Unity 2021.3.16 + Photon PUN 2.

## 1. Puesta en marcha (una sola vez)

1. **Importar PUN 2 Free** desde el Asset Store (Window > Package Manager > My Assets > PUN 2 - FREE > Import).
2. **Pegar el App ID** en el PUN Wizard (Window > Photon Unity Networking > PUN Wizard, o Alt+P).
3. En el menú de Unity: **Tied Up > Construir proyecto (escenas y prefabs)**.
   Crea los prefabs de red en `Assets/TiedUp/Resources`, las escenas `Menu`, `Level1`, `Level2`
   y deja los Build Settings listos.
4. Abrir la escena `Assets/TiedUp/Scenes/Menu` y darle Play.

Para probar con dos clientes en la misma PC: hacer un build (File > Build And Run) y usar el
build + el Editor, o usar ParrelSync.

Si reconstruís el proyecto con el menú, las escenas y prefabs generados se rehacen desde cero
(se pierden los cambios hechos a mano sobre ellos). Los sprites de `Assets/TiedUp/Art` no se pisan.

## 2. Controles

| Tecla | Acción |
|---|---|
| A / D o flechas | Moverse |
| Espacio / W / flecha arriba | Saltar |
| Enter | Chat |
| Esc | Salir de la partida |
| F3 | Simulador de lag de Photon |
| F5 / F6 (solo Master) | LiveOps manual: habilitar / deshabilitar nivel 1 / 2 |
| F9 (solo Master, Editor o build de desarrollo) | Saltear nivel |

## 3. Qué viaja por la red y quién decide

| Dato | ¿Se sincroniza? | Autoridad | Método |
|---|---|---|---|
| Posición y estado del jugador | Sí, continuo | Dueño del avatar (IsMine) | OnPhotonSerializeView (paquete de 9 bytes con BitConverter + delta sync) |
| Movimiento visto por los demás | No (se calcula) | Local | Interpolación en FixedUpdate |
| Soga | No (se calcula) | Cada dueño sobre su avatar | Límite de distancia con posiciones ya sincronizadas |
| Color / lugar del jugador | Sí | MasterClient | Custom Player Property `slot` |
| Botón pisado | Sí | Dueño avisa, Master decide | RPC a MasterClient → Room Property `btns` |
| Puertas | Sí | MasterClient | Room Property `doors` (botones simultáneos comparados por `info.SentServerTime`) |
| Llave | Sí | MasterClient (el primer aviso gana) | RPC → Room Property `keys` |
| Plataforma temporal | Sí | MasterClient | RPC a All con el momento de caída (timestamp) |
| Trampolín, pinchos, pozo | No | Dueño del avatar | Lógica local; la muerte se avisa por RPC |
| Muerte y respawn del equipo | Sí | MasterClient | RaiseEvent con el momento del respawn |
| Bloque movible | Sí, continuo | Quien lo controla | Room Object + Ownership Transfer (Request) + extrapolación |
| Inicio del nivel / timer | Solo el momento de inicio | MasterClient | Room Property `start` (PhotonNetwork.Time); el contador se calcula local |
| Nivel completado | Sí | MasterClient | RaiseEvent con tipo personalizado `LevelResult` |
| Niveles habilitados (LiveOps) | Sí | MasterClient | Room Property `lvlMask` (Remote Config o F5/F6) |
| Chat | Sí | Cada cliente | RaiseEvent con timestamp de servidor |
| Récords, nickname guardado | No | Local | JSON (Newtonsoft) + XOR en disco |
| Nombre al azar | No pasa por Photon | Local | UnityWebRequest a la PokeAPI |

## 4. Tema de la cursada → dónde está

| Clase | Dónde verlo |
|---|---|
| Primeros pasos / conexión | `PhotonManager` (ConnectUsingSettings → Lobby → Room) |
| Rooms, RoomOptions, lista de salas, Sync Scenes | `PhotonManager` (cachedRoomList, PlayerTtl, AutomaticallySyncScene, LoadLevel) |
| PhotonNetwork.Instantiate / IsMine | `GameManager.SpawnLocalPlayer`, `PlayerController` |
| Room Objects | `LevelNetwork`, `MovableBlock` (InstantiateRoomObject) |
| OnPhotonSerializeView | `PlayerController`, `MovableBlock` |
| RPC (targets, MasterClient, All) | `LevelNetwork` |
| RaiseEvent | `ChatUI`, `LevelNetwork` (respawn, nivel completado), `GameManager.OnEvent` |
| Synchronized timestamp | `GameManager` (inicio), `TemporaryPlatform`, puertas simultáneas |
| Custom Package (RegisterType) | `LevelResult` |
| BitConverter + delta sync | `PlayerController.OnPhotonSerializeView` |
| Nickname | `PhotonManager.SetNickname`, `PlayerController.RefreshIdentity` |
| Master Client y cambio de Master | `LevelNetwork.OnMasterClientSwitched`, `GameManager.OnMasterClientSwitched` |
| Custom Room Properties | `NetKeys`, `RoomProps`, `LevelNetwork` |
| Ownership Transfer | `MovableBlock` |
| Soft / Hard Disconnect, ReconnectAndRejoin | `PhotonManager.OnDisconnected` |
| Lag: ping, latencia, simulador | `NetworkStatsUI`, `PlayerController` |
| Interpolación / Extrapolación / Conciliación | `PlayerController.InterpolateRemote`, `MovableBlock.FixedUpdate`, `PlayerController.Respawn` |
| Serialización JSON + encriptación XOR | `SaveSystem` |
| APIs (UnityWebRequest) | `NicknameApi` |
| LiveOps / Remote Config | `LiveOpsManager` |

## 5. Pendiente

- Probar y ajustar los niveles jugando (saltos, largo de soga, tiempos de las plataformas).
- Reemplazar los sprites provisorios por los assets finales.
- Remote Config real: instalar el paquete, linkear el proyecto y agregar el define `TIEDUP_REMOTE_CONFIG`.
- Opcionales de la idea que faltan: Photon Voice y localización.
