using System.Collections.Generic;
using System.IO;
using Photon.Pun;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Arma TODO el proyecto con un click: sprites provisorios, prefabs de red (carpeta Resources),
// las escenas Menu / Level1 / Level2 y los Build Settings.
//
// Menu de Unity:  Tied Up > Construir proyecto (escenas y prefabs)
//
// Se puede volver a ejecutar cuando quieras: reconstruye las escenas y los prefabs desde cero.
// OJO: si editaste a mano una escena o un prefab generado, esos cambios se pierden al reconstruir.
// Los sprites de Assets/TiedUp/Art NO se pisan (ahi podes reemplazar el arte).
public static class TiedUpProjectBuilder
{
    private const string Root = "Assets/TiedUp";
    private const string ArtFolder = Root + "/Art";
    private const string ResourcesFolder = Root + "/Resources";
    private const string ScenesFolder = Root + "/Scenes";

    private static Sprite square;
    private static Sprite circle;
    private static Sprite triangle;
    private static Font font;
    private static PhysicsMaterial2D noFriction;

    // Contadores de ids por nivel
    private static int nextButtonId;
    private static int nextDoorId;
    private static int nextKeyId;
    private static int nextPlatformId;

    private static readonly Color GroundColor = new Color(0.30f, 0.34f, 0.45f);
    private static readonly Color BackgroundColor = new Color(0.11f, 0.13f, 0.20f);
    private static readonly Color DoorColor = new Color(0.95f, 0.75f, 0.25f);
    private static readonly Color ButtonColor = new Color(0.92f, 0.35f, 0.55f);
    private static readonly Color HazardColor = new Color(0.95f, 0.25f, 0.25f);
    private static readonly Color TrampolineColor = new Color(0.30f, 0.90f, 0.80f);
    private static readonly Color TempPlatformColor = new Color(0.75f, 0.62f, 0.92f);
    private static readonly Color KeyColor = new Color(1f, 0.85f, 0.2f);
    private static readonly Color BlockColor = new Color(0.72f, 0.50f, 0.30f);

    [MenuItem("Tied Up/Construir proyecto (escenas y prefabs)")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Tied Up", "Sali del modo Play antes de construir el proyecto.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolder(Root);
        EnsureFolder(ArtFolder);
        EnsureFolder(ResourcesFolder);
        EnsureFolder(ScenesFolder);

        font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        square = EnsureSprite("Square", 0);
        circle = EnsureSprite("Circle", 1);
        triangle = EnsureSprite("Triangle", 2);
        noFriction = EnsurePhysicsMaterial();

        BuildPlayerPrefab();
        BuildLevelNetworkPrefab();
        BuildBlockPrefab();

        string menuPath = BuildMenuScene();
        string level1Path = BuildLevel1();
        string level2Path = BuildLevel2();

        EditorBuildSettings.scenes = new EditorBuildSettingsScene[]
        {
            new EditorBuildSettingsScene(menuPath, true),
            new EditorBuildSettingsScene(level1Path, true),
            new EditorBuildSettingsScene(level2Path, true)
        };

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.OpenScene(menuPath);

        string appId = "";
        if (PhotonNetwork.PhotonServerSettings != null && PhotonNetwork.PhotonServerSettings.AppSettings != null)
        {
            appId = PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime;
        }

        string message = "Listo: se crearon los prefabs, las escenas Menu, Level1 y Level2, y los Build Settings.\n\n" +
                         "Dale Play desde la escena Menu.";
        if (string.IsNullOrEmpty(appId))
        {
            message += "\n\nATENCION: falta el App ID de Photon. Abri Window > Photon Unity Networking > PUN Wizard (Alt+P) y pegalo.";
        }
        EditorUtility.DisplayDialog("Tied Up", message, "OK");
    }

    // =================================================================== Assets base

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string name = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, name);
    }

    // shape: 0 cuadrado, 1 circulo, 2 triangulo. Si el archivo ya existe NO se pisa.
    private static Sprite EnsureSprite(string name, int shape)
    {
        string path = ArtFolder + "/" + name + ".png";

        if (!File.Exists(path))
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color clear = new Color(1f, 1f, 1f, 0f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool inside = true;
                    if (shape == 1)
                    {
                        float dx = x + 0.5f - size * 0.5f;
                        float dy = y + 0.5f - size * 0.5f;
                        inside = dx * dx + dy * dy <= (size * 0.5f) * (size * 0.5f);
                    }
                    else if (shape == 2)
                    {
                        float halfWidth = (size - y) * 0.5f;
                        inside = Mathf.Abs(x + 0.5f - size * 0.5f) <= halfWidth;
                    }
                    texture.SetPixel(x, y, inside ? Color.white : clear);
                }
            }
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = size;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
        }

        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) Debug.LogError("[Tied Up] No se pudo cargar el sprite " + path + " (revisa que este importado como Sprite, modo Single).");
        return sprite;
    }

    private static PhysicsMaterial2D EnsurePhysicsMaterial()
    {
        string path = Root + "/PlayerNoFriction.physicsMaterial2D";
        PhysicsMaterial2D material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
        if (material == null)
        {
            material = new PhysicsMaterial2D("PlayerNoFriction");
            material.friction = 0f;
            material.bounciness = 0f;
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    // =================================================================== Prefabs de red (Resources)

    private static void SavePrefab(GameObject go, string name)
    {
        PrefabUtility.SaveAsPrefabAsset(go, ResourcesFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(go);
    }

    private static void BuildPlayerPrefab()
    {
        GameObject root = new GameObject("Player");

        Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
        rb.gravityScale = 3f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        // Caja con esquinas redondeadas (0.8 x 0.8 en total) para que no se trabe en los bordes.
        BoxCollider2D box = root.AddComponent<BoxCollider2D>();
        box.size = new Vector2(0.6f, 0.6f);
        box.edgeRadius = 0.1f;
        box.sharedMaterial = noFriction;

        SpriteRenderer body = NewSprite("Body", root.transform, square, Color.white, 10);
        body.transform.localScale = new Vector3(0.8f, 0.8f, 1f);

        TextMesh label = NewWorldText("Name", root.transform, new Vector3(0f, 0.8f, 0f), "Jugador", 0.07f, Color.white);

        PlayerController controller = root.AddComponent<PlayerController>();
        controller.body = body;
        controller.nameLabel = label;

        // La PhotonView va en el objeto raiz y observa al PlayerController (OnPhotonSerializeView).
        PhotonView view = root.AddComponent<PhotonView>();
        view.OwnershipTransfer = OwnershipOption.Fixed;
        view.Synchronization = ViewSynchronization.Unreliable;
        view.ObservedComponents = new List<Component> { controller };

        SavePrefab(root, "Player");
    }

    private static void BuildLevelNetworkPrefab()
    {
        GameObject root = new GameObject("LevelNetwork");
        root.AddComponent<LevelNetwork>();

        // Solo usa RPCs: no observa ningun componente.
        PhotonView view = root.AddComponent<PhotonView>();
        view.OwnershipTransfer = OwnershipOption.Fixed;
        view.Synchronization = ViewSynchronization.Off;
        view.ObservedComponents = new List<Component>();

        SavePrefab(root, "LevelNetwork");
    }

    private static void BuildBlockPrefab()
    {
        GameObject root = new GameObject("MovableBlock");

        Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
        rb.gravityScale = 3f;
        rb.mass = 3f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        BoxCollider2D box = root.AddComponent<BoxCollider2D>();
        box.size = new Vector2(1.2f, 1.2f);

        SpriteRenderer sprite = NewSprite("Visual", root.transform, square, BlockColor, 5);
        sprite.transform.localScale = new Vector3(1.2f, 1.2f, 1f);

        MovableBlock block = root.AddComponent<MovableBlock>();

        PhotonView view = root.AddComponent<PhotonView>();
        view.OwnershipTransfer = OwnershipOption.Request; // Ownership Transfer por pedido
        view.Synchronization = ViewSynchronization.Unreliable;
        view.ObservedComponents = new List<Component> { block };

        SavePrefab(root, "MovableBlock");
    }

    // =================================================================== Helpers de mundo

    private static SpriteRenderer NewSprite(string name, Transform parent, Sprite sprite, Color color, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = order;
        return renderer;
    }

    private static TextMesh NewWorldText(string name, Transform parent, Vector3 localPosition, string text, float characterSize, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;

        TextMesh mesh = go.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.font = font;
        mesh.fontSize = 48;
        mesh.characterSize = characterSize;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = color;

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            if (font != null) renderer.sharedMaterial = font.material;
            renderer.sortingOrder = 20;
        }
        return mesh;
    }

    // Caja solida alineada a los ejes, definida por sus bordes.
    private static GameObject SolidBox(string name, Transform parent, float xMin, float xMax, float yMin, float yMax, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, 0f);

        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(xMax - xMin, yMax - yMin);

        SpriteRenderer visual = NewSprite("Visual", go.transform, square, color, 0);
        visual.transform.localScale = new Vector3(xMax - xMin, yMax - yMin, 1f);
        return go;
    }

    private static void AddSign(Transform parent, float x, float y, string text)
    {
        NewWorldText("Cartel", parent, new Vector3(x, y, 0f), text, 0.075f, new Color(1f, 1f, 1f, 0.85f));
    }

    private static void AddSpikes(Transform parent, float xMin, float xMax, float yFloor)
    {
        GameObject go = new GameObject("Pinchos");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, yFloor + 0.2f, 0f);

        BoxCollider2D trigger = go.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2((xMax - xMin) - 0.2f, 0.35f);
        go.AddComponent<Hazard>();

        int count = Mathf.Max(1, Mathf.RoundToInt((xMax - xMin) / 0.5f));
        float step = (xMax - xMin) / count;
        for (int i = 0; i < count; i++)
        {
            SpriteRenderer spike = NewSprite("Pincho", go.transform, triangle, HazardColor, 2);
            spike.transform.position = new Vector3(xMin + step * (i + 0.5f), yFloor + 0.25f, 0f);
            spike.transform.localScale = new Vector3(step, 0.5f, 1f);
        }
    }

    private static PressureButton AddButton(Transform parent, float x, float yFloor, int requiredSlot)
    {
        GameObject go = new GameObject("Boton " + nextButtonId);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, yFloor + 0.25f, 0f);

        BoxCollider2D trigger = go.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(1.0f, 0.5f);

        SpriteRenderer plate = NewSprite("Base", go.transform, square, new Color(0.15f, 0.15f, 0.2f), 1);
        plate.transform.localPosition = new Vector3(0f, -0.22f, 0f);
        plate.transform.localScale = new Vector3(1.3f, 0.08f, 1f);

        // Pivot abajo: al "apretarse" el script lo aplasta contra el piso.
        GameObject pivot = new GameObject("Pivot");
        pivot.transform.SetParent(go.transform, false);
        pivot.transform.localPosition = new Vector3(0f, -0.2f, 0f);

        SpriteRenderer cap = NewSprite("Tapa", pivot.transform, square, ButtonColor, 2);
        cap.transform.localPosition = new Vector3(0f, 0.11f, 0f);
        cap.transform.localScale = new Vector3(1.0f, 0.22f, 1f);

        PressureButton button = go.AddComponent<PressureButton>();
        button.id = nextButtonId++;
        button.requiredSlot = requiredSlot;
        button.visual = pivot.transform;
        button.visualRenderer = cap;
        return button;
    }

    private static Door AddDoor(Transform parent, float xMin, float xMax, float yMin, float yMax, DoorMode mode, bool requireAll, params PressureButton[] buttons)
    {
        GameObject go = new GameObject("Puerta " + nextDoorId);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, 0f);

        BoxCollider2D blocker = go.AddComponent<BoxCollider2D>();
        blocker.size = new Vector2(xMax - xMin, yMax - yMin);

        SpriteRenderer visual = NewSprite("Visual", go.transform, square, DoorColor, 3);
        visual.transform.localScale = new Vector3(xMax - xMin, yMax - yMin, 1f);

        Door door = go.AddComponent<Door>();
        door.id = nextDoorId++;
        door.mode = mode;
        door.requireAllButtons = requireAll;
        door.blocker = blocker;
        door.visual = visual;

        door.buttonIds = new int[buttons.Length];
        for (int i = 0; i < buttons.Length; i++) door.buttonIds[i] = buttons[i].id;
        return door;
    }

    private static void AddTrampoline(Transform parent, float x, float yFloor, float bounceVelocity)
    {
        GameObject go = new GameObject("Trampolin");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, yFloor, 0f);

        BoxCollider2D trigger = go.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.offset = new Vector2(0f, 0.3f);
        trigger.size = new Vector2(1.8f, 0.3f);

        GameObject pivot = new GameObject("Pivot");
        pivot.transform.SetParent(go.transform, false);

        SpriteRenderer pad = NewSprite("Lona", pivot.transform, square, TrampolineColor, 2);
        pad.transform.localPosition = new Vector3(0f, 0.15f, 0f);
        pad.transform.localScale = new Vector3(2f, 0.3f, 1f);

        Trampoline trampoline = go.AddComponent<Trampoline>();
        trampoline.bounceVelocity = bounceVelocity;
        trampoline.visual = pivot.transform;
    }

    private static void AddTemporaryPlatform(Transform parent, float xMin, float xMax, float yTop, float fallDelay, float respawnDelay)
    {
        const float thickness = 0.4f;
        GameObject go = new GameObject("Plataforma temporal " + nextPlatformId);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, yTop - thickness * 0.5f, 0f);

        BoxCollider2D solid = go.AddComponent<BoxCollider2D>();
        solid.size = new Vector2(xMax - xMin, thickness);

        SpriteRenderer visual = NewSprite("Visual", go.transform, square, TempPlatformColor, 1);
        visual.transform.localScale = new Vector3(xMax - xMin, thickness, 1f);

        TemporaryPlatform platform = go.AddComponent<TemporaryPlatform>();
        platform.id = nextPlatformId++;
        platform.fallDelay = fallDelay;
        platform.respawnDelay = respawnDelay;
        platform.solid = solid;
        platform.visual = visual;
    }

    private static void AddColorGate(Transform parent, float xMin, float xMax, float yMin, float yMax, int slot)
    {
        GameObject go = new GameObject("Barrera " + NetKeys.SLOT_NAMES[slot]);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, 0f);

        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(xMax - xMin, yMax - yMin);

        Color color = NetKeys.ColorOfSlot(slot);
        color.a = 0.45f;
        SpriteRenderer visual = NewSprite("Visual", go.transform, square, color, 3);
        visual.transform.localScale = new Vector3(xMax - xMin, yMax - yMin, 1f);

        ColorGate gate = go.AddComponent<ColorGate>();
        gate.slot = slot;
        gate.visual = visual;
    }

    private static void AddKey(Transform parent, float x, float y)
    {
        GameObject go = new GameObject("Llave " + nextKeyId);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, y, 0f);

        CircleCollider2D trigger = go.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        trigger.radius = 0.7f;

        SpriteRenderer visual = NewSprite("Visual", go.transform, circle, KeyColor, 6);
        visual.transform.localScale = new Vector3(0.6f, 0.6f, 1f);

        KeyPickup key = go.AddComponent<KeyPickup>();
        key.id = nextKeyId++;
        key.visual = visual.gameObject;
    }

    private static void AddExit(Transform parent, float xMin, float xMax, float yMin, float yMax)
    {
        GameObject go = new GameObject("Salida");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, 0f);

        BoxCollider2D trigger = go.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(xMax - xMin, yMax - yMin);

        SpriteRenderer visual = NewSprite("Visual", go.transform, square, new Color(0.4f, 1f, 0.5f, 0.6f), 1);
        visual.transform.localScale = new Vector3(xMax - xMin, yMax - yMin, 1f);

        ExitZone exit = go.AddComponent<ExitZone>();
        exit.visual = visual;

        NewWorldText("Cartel", go.transform, new Vector3(0f, (yMax - yMin) * 0.5f + 0.5f, 0f), "SALIDA", 0.09f, Color.white);
    }

    private static void AddBlockSpawn(Transform parent, float x, float y)
    {
        GameObject go = new GameObject("Spawn de bloque");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, y, 0f);
        go.AddComponent<BlockSpawnPoint>();
    }

    // =================================================================== Helpers de UI

    private static GameObject NewCanvas(string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        go.AddComponent<GraphicRaycaster>();
        return go;
    }

    private static void NewEventSystem()
    {
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    // Ubica un elemento: anchor = punto de referencia en el padre (0..1), pivot igual al anchor.
    private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Text NewText(string name, Transform parent, string content, int fontSize, TextAnchor alignment, Color color)
    {
        RectTransform rect = NewRect(name, parent);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.supportRichText = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static Image NewPanel(string name, Transform parent, Color color)
    {
        RectTransform rect = NewRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static void FixFonts(GameObject root, int fontSize)
    {
        foreach (Text text in root.GetComponentsInChildren<Text>(true))
        {
            text.font = font;
            text.fontSize = fontSize;
        }
    }

    private static Button NewButton(string name, Transform parent, string label, int fontSize, Color color)
    {
        GameObject go = DefaultControls.CreateButton(new DefaultControls.Resources());
        go.name = name;
        go.transform.SetParent(parent, false);
        FixFonts(go, fontSize);

        Image image = go.GetComponent<Image>();
        if (image != null) image.color = color;

        Text text = go.GetComponentInChildren<Text>(true);
        if (text != null)
        {
            text.text = label;
            text.color = new Color(0.1f, 0.1f, 0.15f);
        }
        return go.GetComponent<Button>();
    }

    private static InputField NewInput(string name, Transform parent, string placeholder, int fontSize)
    {
        GameObject go = DefaultControls.CreateInputField(new DefaultControls.Resources());
        go.name = name;
        go.transform.SetParent(parent, false);
        FixFonts(go, fontSize);

        InputField input = go.GetComponent<InputField>();
        input.characterLimit = 24;
        Text hint = input.placeholder as Text;
        if (hint != null) hint.text = placeholder;
        return input;
    }

    private static RectTransform R(Component component)
    {
        return component.GetComponent<RectTransform>();
    }

    // =================================================================== Escena: Menu

    private static Camera NewCamera(float orthographicSize)
    {
        GameObject go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        go.transform.position = new Vector3(0f, 0f, -10f);

        Camera camera = go.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = orthographicSize;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = BackgroundColor;
        go.AddComponent<AudioListener>();
        return camera;
    }

    private static string BuildMenuScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        NewCamera(5f);
        NewEventSystem();

        // Conexion (vive durante todo el juego) + LiveOps
        GameObject photon = new GameObject("PhotonManager");
        photon.AddComponent<PhotonManager>();
        photon.AddComponent<LiveOpsManager>();

        GameObject canvas = NewCanvas("Canvas");
        Transform root = canvas.transform;

        Vector2 top = new Vector2(0.5f, 1f);
        Vector2 center = new Vector2(0.5f, 0.5f);
        Vector2 bottom = new Vector2(0.5f, 0f);
        Color white = Color.white;
        Color soft = new Color(0.8f, 0.85f, 0.95f);
        Color panelColor = new Color(0f, 0f, 0f, 0.35f);
        Color buttonColor = new Color(0.95f, 0.85f, 0.45f);

        Text title = NewText("Titulo", root, "TIED UP", 96, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f));
        title.fontStyle = FontStyle.Bold;
        Place(R(title), top, new Vector2(0f, -40f), new Vector2(1000f, 120f));

        Text subtitle = NewText("Subtitulo", root, "Juegos en Red - cooperativo atados con una soga", 28, TextAnchor.MiddleCenter, soft);
        Place(R(subtitle), top, new Vector2(0f, -150f), new Vector2(1200f, 40f));

        Text status = NewText("Estado", root, "", 26, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.6f));
        Place(R(status), bottom, new Vector2(0f, 30f), new Vector2(1700f, 50f));

        // ---------- Panel: conectando
        RectTransform connecting = NewRect("Panel Conectando", root);
        Stretch(connecting);
        Text connectingText = NewText("Texto", connecting, "Conectando a Photon...", 44, TextAnchor.MiddleCenter, white);
        Place(R(connectingText), center, Vector2.zero, new Vector2(1200f, 100f));

        // ---------- Panel: lobby
        RectTransform lobby = NewRect("Panel Lobby", root);
        Stretch(lobby);

        Text nickLabel = NewText("Label Nombre", lobby, "Tu nombre (Nickname)", 26, TextAnchor.MiddleLeft, soft);
        Place(R(nickLabel), center, new Vector2(-430f, 250f), new Vector2(560f, 40f));
        InputField nickInput = NewInput("Input Nombre", lobby, "Escribi tu nombre...", 28);
        Place(R(nickInput), center, new Vector2(-430f, 195f), new Vector2(560f, 60f));
        Button randomNick = NewButton("Boton Nombre API", lobby, "Nombre al azar (PokeAPI)", 24, new Color(0.7f, 0.85f, 1f));
        Place(R(randomNick), center, new Vector2(-430f, 130f), new Vector2(560f, 50f));

        Text roomLabel = NewText("Label Sala", lobby, "Nombre de la sala", 26, TextAnchor.MiddleLeft, soft);
        Place(R(roomLabel), center, new Vector2(-430f, 50f), new Vector2(560f, 40f));
        InputField roomInput = NewInput("Input Sala", lobby, "Mi sala", 28);
        Place(R(roomInput), center, new Vector2(-430f, -5f), new Vector2(560f, 60f));
        Button createRoom = NewButton("Boton Crear", lobby, "Crear sala", 28, buttonColor);
        Place(R(createRoom), center, new Vector2(-430f, -80f), new Vector2(560f, 64f));
        Button quickPlay = NewButton("Boton Rapida", lobby, "Partida rapida", 28, buttonColor);
        Place(R(quickPlay), center, new Vector2(-430f, -155f), new Vector2(560f, 64f));

        Text saveInfo = NewText("Guardado", lobby, "", 22, TextAnchor.UpperLeft, soft);
        Place(R(saveInfo), center, new Vector2(-430f, -290f), new Vector2(560f, 140f));

        Text listLabel = NewText("Label Lista", lobby, "Salas disponibles (click para entrar)", 26, TextAnchor.MiddleLeft, soft);
        Place(R(listLabel), center, new Vector2(430f, 250f), new Vector2(660f, 40f));
        Image listPanel = NewPanel("Lista de salas", lobby, panelColor);
        Place(R(listPanel), center, new Vector2(430f, -40f), new Vector2(660f, 520f));
        VerticalLayoutGroup listLayout = listPanel.gameObject.AddComponent<VerticalLayoutGroup>();
        listLayout.padding = new RectOffset(12, 12, 12, 12);
        listLayout.spacing = 8f;
        listLayout.childAlignment = TextAnchor.UpperCenter;
        listLayout.childControlWidth = true;
        listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true;
        listLayout.childForceExpandHeight = false;

        // ---------- Panel: sala
        RectTransform room = NewRect("Panel Sala", root);
        Stretch(room);

        Text roomTitle = NewText("Titulo Sala", room, "Sala", 42, TextAnchor.MiddleCenter, white);
        Place(R(roomTitle), center, new Vector2(0f, 300f), new Vector2(1400f, 60f));

        Text playersLabel = NewText("Label Jugadores", room, "Jugadores", 26, TextAnchor.MiddleLeft, soft);
        Place(R(playersLabel), center, new Vector2(-430f, 230f), new Vector2(560f, 40f));
        Image playersPanel = NewPanel("Panel Jugadores", room, panelColor);
        Place(R(playersPanel), center, new Vector2(-430f, 90f), new Vector2(560f, 230f));
        Text players = NewText("Jugadores", playersPanel.transform, "", 30, TextAnchor.UpperLeft, white);
        Stretch(R(players));
        R(players).offsetMin = new Vector2(16f, 12f);
        R(players).offsetMax = new Vector2(-16f, -12f);

        Text levels = NewText("LiveOps", room, "", 22, TextAnchor.UpperLeft, soft);
        Place(R(levels), center, new Vector2(-430f, -85f), new Vector2(560f, 90f));

        Button start = NewButton("Boton Empezar", room, "EMPEZAR PARTIDA", 32, new Color(0.5f, 0.95f, 0.55f));
        Place(R(start), center, new Vector2(-430f, -200f), new Vector2(560f, 80f));
        Button leave = NewButton("Boton Salir", room, "Salir de la sala", 24, new Color(0.95f, 0.6f, 0.6f));
        Place(R(leave), center, new Vector2(-430f, -285f), new Vector2(560f, 50f));

        Text chatLabel = NewText("Label Chat", room, "Chat (Enter para enviar)", 26, TextAnchor.MiddleLeft, soft);
        Place(R(chatLabel), center, new Vector2(430f, 230f), new Vector2(660f, 40f));
        Image chatPanel = NewPanel("Panel Chat", room, panelColor);
        Place(R(chatPanel), center, new Vector2(430f, 20f), new Vector2(660f, 370f));
        Text chatLog = NewText("Chat Log", chatPanel.transform, "", 22, TextAnchor.LowerLeft, white);
        Stretch(R(chatLog));
        R(chatLog).offsetMin = new Vector2(14f, 10f);
        R(chatLog).offsetMax = new Vector2(-14f, -10f);
        InputField chatInput = NewInput("Chat Input", room, "Escribi un mensaje...", 24);
        chatInput.characterLimit = 120;
        Place(R(chatInput), center, new Vector2(430f, -205f), new Vector2(660f, 54f));

        ChatUI chat = room.gameObject.AddComponent<ChatUI>();
        chat.logText = chatLog;
        chat.input = chatInput;
        chat.gameMode = false;
        chat.maxLines = 11;

        // ---------- Controlador de la UI
        GameObject uiObject = new GameObject("MenuUI");
        NicknameApi api = uiObject.AddComponent<NicknameApi>();
        MenuUI menu = uiObject.AddComponent<MenuUI>();
        menu.panelConnecting = connecting.gameObject;
        menu.panelLobby = lobby.gameObject;
        menu.panelRoom = room.gameObject;
        menu.nicknameInput = nickInput;
        menu.randomNicknameButton = randomNick;
        menu.roomNameInput = roomInput;
        menu.createRoomButton = createRoom;
        menu.quickPlayButton = quickPlay;
        menu.roomListContainer = listPanel.transform;
        menu.saveInfoText = saveInfo;
        menu.roomTitleText = roomTitle;
        menu.playersText = players;
        menu.levelsText = levels;
        menu.startButton = start;
        menu.leaveButton = leave;
        menu.statusText = status;
        menu.nicknameApi = api;

        lobby.gameObject.SetActive(false);
        room.gameObject.SetActive(false);

        string path = ScenesFolder + "/" + NetKeys.MENU_SCENE + ".unity";
        EditorSceneManager.SaveScene(scene, path);
        return path;
    }

    // =================================================================== Escenas: niveles

    private static Transform BeginLevel(out Scene scene, float cameraSize, float killY, float[] spawnXs, float spawnY, string helpText)
    {
        nextButtonId = 0;
        nextDoorId = 0;
        nextKeyId = 0;
        nextPlatformId = 0;

        scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Camera camera = NewCamera(cameraSize);
        camera.gameObject.AddComponent<CameraFollow>();
        camera.transform.position = new Vector3(spawnXs[0], spawnY + 1.5f, -10f);
        NewEventSystem();

        GameObject level = new GameObject("Nivel");

        // Puntos de aparicion (uno por slot)
        GameObject spawns = new GameObject("Spawns");
        Transform[] spawnPoints = new Transform[spawnXs.Length];
        for (int i = 0; i < spawnXs.Length; i++)
        {
            GameObject point = new GameObject("Spawn " + NetKeys.SLOT_NAMES[i]);
            point.transform.SetParent(spawns.transform, false);
            point.transform.position = new Vector3(spawnXs[i], spawnY, 0f);
            spawnPoints[i] = point.transform;
        }

        // ---------- HUD
        GameObject canvas = NewCanvas("HUD");
        Transform root = canvas.transform;
        Vector2 top = new Vector2(0.5f, 1f);
        Vector2 center = new Vector2(0.5f, 0.5f);
        Vector2 bottom = new Vector2(0.5f, 0f);
        Vector2 topLeft = new Vector2(0f, 1f);
        Vector2 bottomLeft = new Vector2(0f, 0f);
        Vector2 bottomRight = new Vector2(1f, 0f);

        Text timer = NewText("Timer", root, "00:00.00", 46, TextAnchor.MiddleCenter, Color.white);
        timer.fontStyle = FontStyle.Bold;
        Place(R(timer), top, new Vector2(0f, -20f), new Vector2(500f, 60f));

        Text info = NewText("Info", root, "", 24, TextAnchor.MiddleCenter, new Color(0.85f, 0.9f, 1f));
        Place(R(info), top, new Vector2(0f, -80f), new Vector2(1200f, 40f));

        Text centerText = NewText("Centro", root, "", 64, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.4f));
        centerText.fontStyle = FontStyle.Bold;
        Place(R(centerText), center, new Vector2(0f, 120f), new Vector2(1500f, 320f));

        Text status = NewText("Estado", root, "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.6f, 0.5f));
        Place(R(status), bottom, new Vector2(0f, 140f), new Vector2(1500f, 50f));

        Text stats = NewText("Red", root, "", 20, TextAnchor.UpperLeft, new Color(0.7f, 1f, 0.8f));
        Place(R(stats), topLeft, new Vector2(20f, -20f), new Vector2(520f, 120f));

        Text help = NewText("Ayuda", root, helpText, 20, TextAnchor.LowerRight, new Color(1f, 1f, 1f, 0.6f));
        Place(R(help), bottomRight, new Vector2(-20f, 20f), new Vector2(700f, 90f));

        Image chatPanel = NewPanel("Panel Chat", root, new Color(0f, 0f, 0f, 0.25f));
        Place(R(chatPanel), bottomLeft, new Vector2(20f, 76f), new Vector2(640f, 210f));
        chatPanel.raycastTarget = false;
        Text chatLog = NewText("Chat Log", chatPanel.transform, "", 20, TextAnchor.LowerLeft, Color.white);
        Stretch(R(chatLog));
        R(chatLog).offsetMin = new Vector2(10f, 8f);
        R(chatLog).offsetMax = new Vector2(-10f, -8f);
        InputField chatInput = NewInput("Chat Input", root, "Enter para chatear...", 20);
        chatInput.characterLimit = 120;
        Place(R(chatInput), bottomLeft, new Vector2(20f, 20f), new Vector2(640f, 46f));

        ChatUI chat = canvas.AddComponent<ChatUI>();
        chat.logText = chatLog;
        chat.input = chatInput;
        chat.gameMode = true;
        chat.maxLines = 7;

        // ---------- Managers
        GameObject managers = new GameObject("GameManager");
        GameManager game = managers.AddComponent<GameManager>();
        game.spawnPoints = spawnPoints;
        game.killY = killY;
        game.timerText = timer;
        game.infoText = info;
        game.centerText = centerText;
        game.statusText = status;
        game.chat = chat;

        managers.AddComponent<RopeRenderer>();

        NetworkStatsUI netStats = managers.AddComponent<NetworkStatsUI>();
        netStats.text = stats;

        // Simulador de lag de Photon (Network Simulation GUI). Se busca por nombre para no
        // depender de la version exacta de PUN.
        System.Type lagGuiType = FindType("Photon.Pun.UtilityScripts.PhotonLagSimulationGui");
        if (lagGuiType != null)
        {
            Behaviour lagGui = managers.AddComponent(lagGuiType) as Behaviour;
            if (lagGui != null)
            {
                lagGui.enabled = false;
                netStats.lagSimulationGui = lagGui;
            }
        }

        return level.transform;
    }

    private static System.Type FindType(string fullName)
    {
        foreach (System.Reflection.Assembly assembly in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            System.Type type = assembly.GetType(fullName);
            if (type != null) return type;
        }
        return null;
    }

    private static string SaveLevel(Scene scene, int levelIndex)
    {
        string path = ScenesFolder + "/" + NetKeys.LEVEL_SCENES[levelIndex] + ".unity";
        EditorSceneManager.SaveScene(scene, path);
        return path;
    }

    private const string HelpText = "A / D o flechas: moverse     Espacio / W: saltar\nEnter: chat     F3: simulador de lag     Esc: salir";

    // ---------------------------------------------------------------- Nivel 1: lo basico
    // Pozo sin fondo, pinchos, puerta de botones simultaneos y puerta de boton mantenido.
    private static string BuildLevel1()
    {
        Scene scene;
        Transform level = BeginLevel(out scene, 7.5f, -8f, new float[] { -13f, -12f, -11f, -10f }, 0.6f, HelpText);

        SolidBox("Pared izquierda", level, -17f, -16f, -12f, 14f, GroundColor);
        SolidBox("Piso A", level, -16f, -2f, -12f, 0f, GroundColor);
        // Pozo sin fondo entre x = -2 y x = 1
        SolidBox("Piso B", level, 1f, 27f, -12f, 0f, GroundColor);
        SolidBox("Pared derecha", level, 27f, 28f, -12f, 14f, GroundColor);

        AddSign(level, -11.5f, 3.2f, "Estan atados: no se pueden separar\nmas que el largo de la soga");
        AddSign(level, -0.5f, 3.0f, "Pozo sin fondo\n¡salten!");

        AddSpikes(level, 4f, 6f, 0f);

        PressureButton b0 = AddButton(level, 8.5f, 0f, -1);
        PressureButton b1 = AddButton(level, 11.5f, 0f, -1);
        AddDoor(level, 13f, 13.6f, 0f, 7f, DoorMode.Simultaneous, true, b0, b1);
        AddSign(level, 10f, 3.0f, "Aprieten los dos botones\nAL MISMO TIEMPO");

        PressureButton b2 = AddButton(level, 17f, 0f, -1);
        PressureButton b3 = AddButton(level, 21f, 0f, -1);
        AddDoor(level, 19f, 19.6f, 0f, 7f, DoorMode.Hold, false, b2, b3);
        AddSign(level, 17f, 3.0f, "Esta puerta se abre\nmientras alguien pise un boton");

        AddExit(level, 23.5f, 26f, 0f, 3f);

        return SaveLevel(scene, 0);
    }

    // ---------------------------------------------------------------- Nivel 2: trabajo en equipo
    // Bloque movible, plataformas temporales, trampolin, zona de color y llave colgando.
    private static string BuildLevel2()
    {
        Scene scene;
        Transform level = BeginLevel(out scene, 7.5f, -6f, new float[] { -13f, -12f, -11f, -10f }, 0.6f, HelpText);

        SolidBox("Pared izquierda", level, -17f, -16f, -12f, 16f, GroundColor);
        SolidBox("Piso A", level, -16f, -4f, -12f, 0f, GroundColor);

        // Escalon de 3 de alto: no se llega saltando, hace falta el bloque.
        SolidBox("Escalon B", level, -4f, 2f, -12f, 3f, GroundColor);
        AddBlockSpawn(level, -8f, 0.7f);
        AddSign(level, -8f, 3.2f, "Empujen el bloque hasta el escalon\ny usenlo para subir");

        // Pozo entre x = 2 y x = 9 con dos plataformas que se caen.
        AddTemporaryPlatform(level, 2.9f, 5.1f, 3f, 1.5f, 2.5f);
        AddTemporaryPlatform(level, 6.2f, 8.4f, 3f, 1.5f, 2.5f);
        AddSign(level, 5.6f, 5.6f, "Estas plataformas se caen\n¡crucen juntos y rapido!");

        SolidBox("Piso C", level, 9f, 14f, -12f, 3f, GroundColor);
        AddTrampoline(level, 12f, 3f, 17f);
        AddSign(level, 11.5f, 5.4f, "Trampolin");

        // Plataforma alta D (se sube con el trampolin).
        SolidBox("Bloque D", level, 14f, 24f, -12f, 6.5f, GroundColor);

        AddExit(level, 16.5f, 19f, 6.5f, 9.5f);
        AddSign(level, 17.75f, 11.3f, "La salida necesita la llave");

        // Zona roja: solo pasa el jugador rojo. Su compañero lo sostiene con la soga.
        AddColorGate(level, 21.5f, 21.8f, 6.5f, 12f, 0);
        AddSign(level, 21.6f, 13f, "Zona ROJA: solo pasa el rojo.\nSostenelo con la soga mientras\nse cuelga a buscar la llave");

        // Objeto colgando: hay que tirarse del borde atado a un compañero.
        AddKey(level, 24.9f, 4.0f);

        return SaveLevel(scene, 1);
    }
}
