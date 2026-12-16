using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Simple 2D Tetris prototype. It builds its own board, camera and blocks at runtime.
// Solo or 2-player split screen. Speed goes up as you clear lines.
// Ghost blocks show where the falling piece will land.
// Hold left or right to keep the piece moving.
// Controls solo: Arrows or WASD, Space = hard drop, Esc/P = pause.
// Controls 2 players: P1 = A/D move, W rotate, S drop, Space hard drop.
//                     P2 = Arrows, RightShift hard drop.
public class TetrisGame : MonoBehaviour
{
    const int Width = 10;
    const int Height = 20;
    const string LeaderboardKey = "Tetris.Leaderboard";
    const string ColorPrefsPrefix = "Tetris.Color.";
    const string BlocksCustomKey = "Tetris.BlocksCustom";
    const string MusicVolumeKey = "Tetris.Volume.Music";
    const string SfxVolumeKey = "Tetris.Volume.Sfx";
    const int LeaderboardSize = 5;
    const float RepeatDelay = 0.18f;   // wait before a held key repeats
    const float RepeatRate = 0.055f;   // time between repeats

    enum State { Menu, Difficulty, Settings, Colors, ColorPicker, Leaderboard, Playing, Paused, GameOver }

    // Color slots the player can change in Settings.
    const int ColBackground = 0;
    const int ColButtons = 1;
    const int ColBlocks = 2;
    const int ColTitle = 3;

    class Spark
    {
        public SpriteRenderer sr;
        public Vector3 velocity;
        public float life;
        public float spin;
    }

    // Floating text that pops up when a combo grows.
    class ComboPopup
    {
        public string text;
        public Vector3 world;
        public float age;
        public float life;
        public int combo;
    }

    // Floating glow dot that moves in the background and reacts to the mouse.
    class BgDot
    {
        public SpriteRenderer sr;
        public Vector3 drift;
        public Vector3 kick;
        public float size;
        public Color color;
    }

    readonly List<BgDot> bgDots = new List<BgDot>();
    Sprite bgDotSprite;

    // A key that fires on the first press, then fires again while it is held.
    class HoldKey
    {
        readonly KeyCode[] keys;
        float timer;

        public HoldKey(params KeyCode[] k)
        {
            keys = k;
        }

        public void Reset()
        {
            timer = 0f;
        }

        public bool Trigger()
        {
            bool down = false;
            bool held = false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (Input.GetKeyDown(keys[i])) down = true;
                if (Input.GetKey(keys[i])) held = true;
            }
            if (down)
            {
                timer = 0f;
                return true;
            }
            if (!held)
            {
                timer = 0f;
                return false;
            }
            timer += Time.deltaTime;
            if (timer >= RepeatDelay)
            {
                timer -= RepeatRate;
                return true;
            }
            return false;
        }
    }

    class Player
    {
        public Transform root;
        public SpriteRenderer[,] cells;
        public SpriteRenderer[] pieceBlocks = new SpriteRenderer[4];
        public SpriteRenderer[] ghostBlocks = new SpriteRenderer[4];
        public SpriteRenderer[] nextBlocks = new SpriteRenderer[4];
        public int[,] board = new int[Width, Height];
        public int[,] shape;
        public int shapeSize;
        public int shapeColour;
        public Vector2Int pos;
        public int nextIndex;
        public float fallTimer;
        public int score;
        public int lines;
        public int combo;
        public bool dead;
        public float panelX;
    }

    static readonly string[] ColorNames = { "BACKGROUND", "BUTTONS", "BLOCKS", "TITLE" };
    static readonly Color[] DefaultColors =
    {
        new Color(0.05f, 0.05f, 0.07f),   // background
        new Color(0.20f, 0.21f, 0.25f),   // buttons
        new Color(0.95f, 0.60f, 0.25f),   // blocks
        new Color(1f, 0.85f, 0.35f)       // title
    };
    static readonly Color[] PresetColors =
    {
        new Color(0.90f, 0.22f, 0.22f), new Color(0.95f, 0.55f, 0.15f),
        new Color(0.95f, 0.85f, 0.20f), new Color(0.30f, 0.80f, 0.35f),
        new Color(0.20f, 0.80f, 0.85f), new Color(0.30f, 0.50f, 0.95f),
        new Color(0.65f, 0.35f, 0.90f), new Color(0.95f, 0.45f, 0.70f),
        new Color(0.95f, 0.95f, 0.95f), new Color(0.06f, 0.06f, 0.08f)
    };
    // Brightness steps that keep the 7 pieces different when one block color is used.
    static readonly float[] BlockShades = { 1.0f, 0.80f, 0.90f, 1.12f, 0.72f, 0.86f, 0.98f };

    static readonly string[] DifficultyNames = { "EASY", "MEDIUM", "HARD", "INSANE" };
    static readonly float[] DifficultyIntervals = { 0.85f, 0.55f, 0.35f, 0.01f };
    // Picture names match the Shapes order: I, O, T, S, Z, J, L.
    static readonly string[] PieceNames = { "I", "O", "T", "S", "Z", "J", "L" };

    State state = State.Menu;
    bool multiplayer;

    Camera cam;
    Sprite blockSprite;
    readonly Sprite[] pieceSprites = new Sprite[7];
    Color[] palette;
    Color[] basePalette;
    readonly Color[] customColors = new Color[4];
    bool blocksCustom;
    int pickerIndex;

    float baseFallInterval = DifficultyIntervals[1];
    int difficultyIndex = 1;

    readonly List<Player> players = new List<Player>();
    readonly List<Spark> sparks = new List<Spark>();
    readonly List<ComboPopup> comboPopups = new List<ComboPopup>();
    readonly List<int> leaderboard = new List<int>();

    bool particlesEnabled = true;
    float musicVolume = 0.5f;
    float sfxVolume = 0.7f;
    float shakeTime;
    float shakeDuration;
    float shakeStrength;
    string resultText = string.Empty;
    bool scoreSaved;

    AudioSource musicSource;
    AudioSource sfxSource;
    AudioClip clickClip;
    AudioClip destroyClip;

    Font gameFont;
    GUIStyle labelStyle;
    GUIStyle titleStyle;
    GUIStyle bigStyle;
    GUIStyle comboStyle;
    GUIStyle buttonStyle;
    GUIStyle smallStyle;
    GUIStyle centerStyle;
    GUIStyle panelStyle;
    GUIStyle blankButtonStyle;
    GUIStyle hudValueStyle;
    GUIStyle hintStyle;
    Texture2D whiteTex;
    Texture2D glowTex;
    Texture2D panelBg;
    Texture2D previewBg;
    GUIStyle previewPanelStyle;
    Texture2D buttonBg;
    Texture2D buttonHoverBg;
    Texture2D buttonActiveBg;

    readonly HoldKey soloLeft = new HoldKey(KeyCode.LeftArrow, KeyCode.A);
    readonly HoldKey soloRight = new HoldKey(KeyCode.RightArrow, KeyCode.D);
    readonly HoldKey p1Left = new HoldKey(KeyCode.A);
    readonly HoldKey p1Right = new HoldKey(KeyCode.D);
    readonly HoldKey p2Left = new HoldKey(KeyCode.LeftArrow);
    readonly HoldKey p2Right = new HoldKey(KeyCode.RightArrow);

    static readonly int[][,] Shapes = new int[][,]
    {
        new int[,] { {0,1},{1,1},{2,1},{3,1} }, // I
        new int[,] { {0,0},{1,0},{0,1},{1,1} }, // O
        new int[,] { {0,1},{1,1},{2,1},{1,2} }, // T
        new int[,] { {1,1},{2,1},{0,2},{1,2} }, // S
        new int[,] { {0,1},{1,1},{1,2},{2,2} }, // Z
        new int[,] { {0,2},{0,1},{1,1},{2,1} }, // J
        new int[,] { {2,2},{0,1},{1,1},{2,1} }  // L
    };
    static readonly int[] ShapeSizes = { 4, 2, 3, 3, 3, 3, 3 };

    void Awake()
    {
        palette = new[]
        {
            new Color(0.10f, 0.10f, 0.13f),   // background cell
            new Color(0.20f, 0.85f, 0.90f),   // I
            new Color(0.95f, 0.85f, 0.20f),   // O
            new Color(0.70f, 0.40f, 0.95f),   // T
            new Color(0.40f, 0.90f, 0.40f),   // S
            new Color(0.95f, 0.35f, 0.35f),   // Z
            new Color(0.35f, 0.55f, 0.95f),   // J
            new Color(0.95f, 0.60f, 0.25f)    // L
        };

        gameFont = Resources.Load<Font>("Fonts/GameFont");
        if (gameFont == null)
        {
            gameFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        basePalette = new Color[7];
        for (int i = 0; i < 7; i++) basePalette[i] = palette[i + 1];

        LoadLeaderboard();
        LoadColors();
        blockSprite = LoadBlockSprite();
        LoadPieceSprites();
        SetupMusic();
        SetupCamera();
        ClearLeftovers();
        SetupBackground();
        state = State.Menu;
    }

    // Removes objects left by an earlier run, so a saved scene starts clean.
    void ClearLeftovers()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Destroy(transform.GetChild(i).gameObject);
        }
        players.Clear();
        sparks.Clear();
    }

    // Uses the block image asset when it exists. Falls back to a plain square.
    Sprite LoadBlockSprite()
    {
        Texture2D tex = Resources.Load<Texture2D>("Textures/BlockTile");
        if (tex == null)
        {
            return MakeSquareSprite();
        }
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
    }

    // Loads the uploaded picture of each piece for its blocks.
    void LoadPieceSprites()
    {
        for (int i = 0; i < PieceNames.Length; i++)
        {
            Texture2D tex = Resources.Load<Texture2D>("Textures/Piece" + PieceNames[i]);
            if (tex == null) continue;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            pieceSprites[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
        }
    }

    // Plays the background music in a loop for the whole session.
    void SetupMusic()
    {
        AudioClip clip = Resources.Load<AudioClip>("Music/Tetris BGM");
        if (clip == null) return;

        // Sound needs a listener in the scene.
        if (FindObjectOfType<AudioListener>() == null)
        {
            gameObject.AddComponent<AudioListener>();
        }

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.clip = clip;
        musicSource.loop = true;
        musicSource.playOnAwake = false;
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 0.5f));
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, 0.7f));
        musicSource.volume = musicVolume;
        musicSource.spatialBlend = 0f;
        musicSource.Play();

        // One extra source plays the short sound effects.
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0f;
        clickClip = Resources.Load<AudioClip>("Music/Button click");
        destroyClip = Resources.Load<AudioClip>("Music/Destroy sfx");
    }

    void PlaySfx(AudioClip clip, float volume)
    {
        if (sfxSource == null || clip == null) return;
        sfxSource.PlayOneShot(clip, volume * sfxVolume);
    }

    // Button that also plays the click sound when pressed.
    bool UiButton(Rect r, string text, GUIStyle style)
    {
        if (!GUI.Button(r, text, style)) return false;
        PlaySfx(clickClip, 0.7f);
        return true;
    }

    // Uses the piece picture unless the player picked a custom block color.
    Sprite CellSprite(int value)
    {
        int i = value - 1;
        if (!blocksCustom && i >= 0 && i < pieceSprites.Length && pieceSprites[i] != null) return pieceSprites[i];
        return blockSprite;
    }

    Color CellColor(int value)
    {
        int i = value - 1;
        if (!blocksCustom && i >= 0 && i < pieceSprites.Length && pieceSprites[i] != null) return Color.white;
        return palette[value];
    }

    Sprite MakeSquareSprite()
    {
        Texture2D tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        Color[] px = new Color[64];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        tex.SetPixels(px);
        tex.filterMode = FilterMode.Point;
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 8f);
    }

    void SetupCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            // The scene camera may be untagged, so look for any camera first.
            cam = FindObjectOfType<Camera>();
        }
        if (cam == null)
        {
            GameObject go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            cam = go.AddComponent<Camera>();
        }
        cam.orthographic = true;
        cam.orthographicSize = 11f;
        cam.transform.position = new Vector3(-1.5f, 0f, -10f);
        cam.transform.rotation = Quaternion.identity;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.05f, 0.07f);
    }

    // Interactive background: soft glow dots that float, run away from the mouse and burst on click.
    void SetupBackground()
    {
        bgDots.Clear();
        bgDotSprite = MakeSoftDotSprite();
        for (int i = 0; i < 70; i++)
        {
            GameObject go = new GameObject("BgDot" + i);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(Random.Range(-24f, 24f), Random.Range(-14f, 14f), 0f);
            float size = Random.Range(0.14f, 0.6f);
            go.transform.localScale = new Vector3(size, size, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = bgDotSprite;
            sr.sortingOrder = -10;
            Color c = palette[Random.Range(1, palette.Length)];
            c.a = Random.Range(0.08f, 0.22f);
            sr.color = c;

            BgDot dot = new BgDot();
            dot.sr = sr;
            dot.size = size;
            dot.color = c;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float speed = Random.Range(0.12f, 0.42f);
            dot.drift = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * speed;
            bgDots.Add(dot);
        }
    }

    Sprite MakeSoftDotSprite()
    {
        int n = 64;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
    }

    void UpdateBackground()
    {
        if (cam == null || bgDots.Count == 0) return;
        float dt = Time.deltaTime;
        float halfW = cam.orthographicSize * cam.aspect + 1.5f;
        float halfH = cam.orthographicSize + 1.5f;

        Vector3 mouse = cam.ScreenToWorldPoint(new Vector3(Input.mousePosition.x, Input.mousePosition.y, -cam.transform.position.z));
        mouse.z = 0f;
        bool clicked = Input.GetMouseButtonDown(0);
        const float touchRadius = 4.5f;
        const float burstRadius = 10f;

        for (int i = 0; i < bgDots.Count; i++)
        {
            BgDot d = bgDots[i];
            if (d.sr == null) continue;

            Vector3 pos = d.sr.transform.localPosition;
            Vector3 diff = pos - mouse;
            float dist = diff.magnitude;
            if (dist > 0.001f)
            {
                Vector3 dir = diff / dist;
                // Push away while the mouse is near.
                if (dist < touchRadius)
                {
                    d.kick += dir * (1f - dist / touchRadius) * 26f * dt;
                }
                // Click makes a shock wave across the background.
                if (clicked && dist < burstRadius)
                {
                    d.kick += dir * (1f - dist / burstRadius) * 14f;
                }
            }

            d.kick *= 1f - Mathf.Min(1f, 2.4f * dt);
            pos += (d.drift + d.kick) * dt;

            // Wrap around the screen edge.
            if (pos.x > halfW) pos.x -= halfW * 2f;
            if (pos.x < -halfW) pos.x += halfW * 2f;
            if (pos.y > halfH) pos.y -= halfH * 2f;
            if (pos.y < -halfH) pos.y += halfH * 2f;
            d.sr.transform.localPosition = pos;

            // Grow and glow when the mouse is close.
            float react = Mathf.Clamp01(1f - dist / touchRadius);
            float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 2f + i) + 0.9f * react;
            d.sr.transform.localScale = new Vector3(d.size * pulse, d.size * pulse, 1f);
            Color c = d.color;
            c.a = Mathf.Clamp01(d.color.a * (1f + 1.6f * react));
            d.sr.color = c;
        }
    }

    // Keeps all boards in view, also after a window resize.
    void UpdateCameraView()
    {
        if (cam == null) return;
        float needHalf = multiplayer ? 17.5f : 8.5f;
        cam.orthographicSize = Mathf.Max(11f, needHalf / Mathf.Max(0.2f, cam.aspect));

        // Screen shake after a line clear. It gets weaker as time passes.
        Vector3 pos = new Vector3(multiplayer ? 0f : -1.5f, 0f, -10f);
        if (shakeTime > 0f && shakeDuration > 0.0001f)
        {
            float amp = shakeStrength * (shakeTime / shakeDuration);
            pos.x += Random.Range(-amp, amp);
            pos.y += Random.Range(-amp, amp);
        }
        cam.transform.position = pos;
    }

    void StartShake(float strength, float duration)
    {
        shakeStrength = strength;
        shakeDuration = duration;
        shakeTime = duration;
    }

    Vector3 CellLocal(int x, int y)
    {
        return new Vector3(-Width * 0.5f + x + 0.5f, -Height * 0.5f + y + 0.5f, 0f);
    }

    // --- Game start -------------------------------------------------------

    void StartGame(int difficulty, bool twoPlayers)
    {
        multiplayer = twoPlayers;
        difficultyIndex = Mathf.Clamp(difficulty, 0, DifficultyNames.Length - 1);
        baseFallInterval = DifficultyIntervals[difficultyIndex];
        resultText = string.Empty;
        scoreSaved = false;
        comboPopups.Clear();
        ResetRepeats();

        foreach (Player old in players)
        {
            if (old.root != null) Destroy(old.root.gameObject);
        }
        players.Clear();

        int count = multiplayer ? 2 : 1;
        for (int i = 0; i < count; i++) players.Add(BuildPlayer(i));

        UpdateCameraView();
        foreach (Player p in players)
        {
            SpawnNext(p);
            Draw(p);
        }

        bool anyDead = players.Exists(p => p.dead);
        if (anyDead) EndGame(); else state = State.Playing;
    }

    Player BuildPlayer(int index)
    {
        Player p = new Player();
        float offsetX = multiplayer ? (index == 0 ? -10.5f : 10.5f) : -1.5f;
        // Next-piece preview sits outside the board edge, also for the wide I piece.
        p.panelX = multiplayer ? (index == 0 ? 7.2f : -7.2f) : 7.2f;

        GameObject root = new GameObject("Board_" + index);
        root.transform.SetParent(transform, false);
        root.transform.position = new Vector3(offsetX, 0f, 0f);
        p.root = root.transform;
        p.cells = new SpriteRenderer[Width, Height];

        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                GameObject cell = new GameObject("Cell_" + x + "_" + y);
                cell.transform.SetParent(p.root, false);
                cell.transform.localPosition = CellLocal(x, y);
                cell.transform.localScale = new Vector3(0.92f, 0.92f, 1f);
                SpriteRenderer sr = cell.AddComponent<SpriteRenderer>();
                sr.sprite = blockSprite;
                sr.color = palette[0];
                sr.sortingOrder = 0;
                p.cells[x, y] = sr;
            }
        }

        p.ghostBlocks = MakeBlocks(p.root, "Ghost", 4, 0.9f, 1);
        p.pieceBlocks = MakeBlocks(p.root, "Piece", 4, 0.98f, 3);
        p.nextBlocks = MakeBlocks(p.root, "Next", 4, 0.8f, 2);
        return p;
    }

    SpriteRenderer[] MakeBlocks(Transform parent, string name, int count, float scale, int order)
    {
        SpriteRenderer[] result = new SpriteRenderer[count];
        for (int i = 0; i < count; i++)
        {
            GameObject b = new GameObject(name + i);
            b.transform.SetParent(parent, false);
            b.transform.localScale = new Vector3(scale, scale, 1f);
            SpriteRenderer sr = b.AddComponent<SpriteRenderer>();
            sr.sprite = blockSprite;
            sr.sortingOrder = order;
            sr.enabled = false;
            result[i] = sr;
        }
        return result;
    }

    float CurrentInterval(Player p)
    {
        float interval = baseFallInterval / (1f + p.lines * 0.05f);
        return Mathf.Max(baseFallInterval * 0.15f, interval);
    }

    float SpeedFactor(Player p)
    {
        return baseFallInterval / CurrentInterval(p);
    }

    void GoMenu()
    {
        foreach (Player p in players)
        {
            if (p.root != null) Destroy(p.root.gameObject);
        }
        players.Clear();
        comboPopups.Clear();
        state = State.Menu;
    }

    // --- Piece logic ------------------------------------------------------

    void SpawnNext(Player p)
    {
        if (p.nextIndex < 0 || p.nextIndex >= Shapes.Length) p.nextIndex = Random.Range(0, Shapes.Length);
        int index = p.nextIndex;
        p.nextIndex = Random.Range(0, Shapes.Length);

        p.shape = (int[,])Shapes[index].Clone();
        p.shapeSize = ShapeSizes[index];
        p.shapeColour = index + 1;
        p.pos = new Vector2Int((Width - p.shapeSize) / 2, Height - p.shapeSize);
        p.fallTimer = 0f;

        if (!Fits(p, p.pos.x, p.pos.y, p.shape))
        {
            p.shape = null;
            p.dead = true;
            EndGame();
        }
    }

    bool Fits(Player p, int px, int py, int[,] cells)
    {
        if (cells == null) return false;
        for (int i = 0; i < cells.GetLength(0); i++)
        {
            int x = px + cells[i, 0];
            int y = py + cells[i, 1];
            if (x < 0 || x >= Width || y < 0 || y >= Height) return false;
            if (p.board[x, y] != 0) return false;
        }
        return true;
    }

    void RotatePiece(Player p)
    {
        if (p.shape == null) return;
        int[,] rotated = new int[p.shape.GetLength(0), 2];
        for (int i = 0; i < rotated.GetLength(0); i++)
        {
            rotated[i, 0] = p.shape[i, 1];
            rotated[i, 1] = p.shapeSize - 1 - p.shape[i, 0];
        }
        // Fit rotation: if the rotated piece does not fit here, try moving it
        // a little sideways, up or down until it fits in the gap.
        Vector2Int bestOffset = Vector2Int.zero;
        bool found = false;
        int bestCost = int.MaxValue;
        for (int dy = -2; dy <= 3; dy++)
        {
            for (int dx = -3; dx <= 3; dx++)
            {
                if (!Fits(p, p.pos.x + dx, p.pos.y + dy, rotated)) continue;
                // Prefer small moves. Prefer not moving down into the stack.
                int cost = Mathf.Abs(dx) * 2 + Mathf.Abs(dy) * 3 + (dy < 0 ? 2 : 0) + (dy > 0 ? 1 : 0);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestOffset = new Vector2Int(dx, dy);
                    found = true;
                }
            }
        }
        if (found)
        {
            p.pos += bestOffset;
            p.shape = rotated;
        }
    }

    void MovePiece(Player p, int dx, int dy)
    {
        if (p.shape == null) return;
        if (Fits(p, p.pos.x + dx, p.pos.y + dy, p.shape)) p.pos += new Vector2Int(dx, dy);
    }

    void StepPiece(Player p)
    {
        if (p.shape == null) return;
        if (Fits(p, p.pos.x, p.pos.y - 1, p.shape)) p.pos.y -= 1;
        else LockPiece(p);
    }

    void HardDrop(Player p)
    {
        if (p.shape == null) return;
        while (Fits(p, p.pos.x, p.pos.y - 1, p.shape)) p.pos.y -= 1;
        LockPiece(p);
    }

    void LockPiece(Player p)
    {
        for (int i = 0; i < p.shape.GetLength(0); i++)
        {
            int x = p.pos.x + p.shape[i, 0];
            int y = p.pos.y + p.shape[i, 1];
            if (x >= 0 && x < Width && y >= 0 && y < Height) p.board[x, y] = p.shapeColour;
        }

        ClearLines(p);
        SpawnNext(p);
    }

    void ClearLines(Player p)
    {
        int cleared = 0;
        for (int y = 0; y < Height; y++)
        {
            bool full = true;
            for (int x = 0; x < Width; x++)
            {
                if (p.board[x, y] == 0) { full = false; break; }
            }
            if (!full) continue;

            if (particlesEnabled) SpawnLineSparks(p, y);
            cleared++;

            for (int yy = y; yy < Height - 1; yy++)
            {
                for (int x = 0; x < Width; x++) p.board[x, yy] = p.board[x, yy + 1];
            }
            for (int x = 0; x < Width; x++) p.board[x, Height - 1] = 0;
            y--;
        }

        if (cleared > 0)
        {
            PlaySfx(destroyClip, 0.8f);
            // More lines cleared gives a bigger and longer shake.
            StartShake(0.45f + 0.25f * (cleared - 1), 0.34f + 0.07f * (cleared - 1));
            p.lines += cleared;
            p.combo++;
            // Clear 2 rows or more at once to get a score multiplier: x2, x4, x8.
            int multiplier = 1 << (cleared - 1);
            int gained = cleared * 100 * multiplier;
            if (p.combo > 1)
            {
                gained += (p.combo - 1) * 50 * cleared * multiplier;
                SpawnComboPopup(p);
            }
            p.score += gained;
            if (multiplier > 1) SpawnMultiplierPopup(p, multiplier);
        }
        else
        {
            p.combo = 0;
        }
    }

    void SpawnComboPopup(Player p)
    {
        SpawnPopup(p, "COMBO x" + p.combo, 7f, 0.9f);
    }

    void SpawnMultiplierPopup(Player p, int multiplier)
    {
        SpawnPopup(p, "SCORE x" + multiplier, 5.2f, 1.1f);
    }

    void SpawnPopup(Player p, string text, float yOffset, float life)
    {
        ComboPopup popup = new ComboPopup();
        popup.text = text;
        popup.world = p.root.position + new Vector3(0f, yOffset, 0f);
        popup.life = life;
        popup.combo = p.combo;
        comboPopups.Add(popup);
    }

    void UpdateComboPopups()
    {
        for (int i = comboPopups.Count - 1; i >= 0; i--)
        {
            comboPopups[i].age += Time.deltaTime;
            if (comboPopups[i].age >= comboPopups[i].life) comboPopups.RemoveAt(i);
        }
    }

    // Big particle burst across the cleared row.
    void SpawnLineSparks(Player p, int rowY)
    {
        for (int x = 0; x < Width; x++)
        {
            int cellValue = p.board[x, rowY];
            Color cellColour = palette[cellValue == 0 ? 1 : cellValue];
            Vector3 centre = p.root.TransformPoint(CellLocal(x, rowY));
            for (int n = 0; n < 8; n++)
            {
                GameObject go = new GameObject("Spark");
                go.transform.SetParent(transform, false);
                go.transform.position = centre + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.35f, 0.35f), 0f);
                float size = Random.Range(0.26f, 0.52f);
                go.transform.localScale = new Vector3(size, size, 1f);
                go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = blockSprite;
                sr.color = cellColour;
                sr.sortingOrder = 4;

                Spark spark = new Spark();
                spark.sr = sr;
                spark.velocity = new Vector3(Random.Range(-7f, 7f), Random.Range(2.5f, 11f), 0f);
                spark.life = Random.Range(0.55f, 1.05f);
                spark.spin = Random.Range(-360f, 360f);
                sparks.Add(spark);
            }
        }
    }

    void UpdateSparks()
    {
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark s = sparks[i];
            if (s.sr == null)
            {
                sparks.RemoveAt(i);
                continue;
            }
            s.life -= Time.deltaTime;
            if (s.life <= 0f)
            {
                Destroy(s.sr.gameObject);
                sparks.RemoveAt(i);
                continue;
            }
            s.velocity.y -= 18f * Time.deltaTime;
            s.sr.transform.position += s.velocity * Time.deltaTime;
            s.sr.transform.Rotate(0f, 0f, s.spin * Time.deltaTime);
            s.sr.transform.localScale *= 1f - 0.85f * Time.deltaTime;
            Color c = s.sr.color;
            c.a = Mathf.Clamp01(s.life * 1.6f);
            s.sr.color = c;
        }
    }

    // --- Drawing ----------------------------------------------------------

    void Draw(Player p)
    {
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                int v = p.board[x, y];
                p.cells[x, y].sprite = CellSprite(v);
                p.cells[x, y].color = CellColor(v);
            }
        }

        // Ghost: the place where the current piece will land.
        if (p.shape != null)
        {
            int landY = p.pos.y;
            while (Fits(p, p.pos.x, landY - 1, p.shape)) landY--;

            for (int i = 0; i < 4; i++)
            {
                SpriteRenderer g = p.ghostBlocks[i];
                if (i >= p.shape.GetLength(0))
                {
                    g.enabled = false;
                    continue;
                }
                g.enabled = true;
                g.sprite = CellSprite(p.shapeColour);
                Color gc = CellColor(p.shapeColour);
                gc.a = 0.22f;
                g.color = gc;
                g.transform.localPosition = CellLocal(p.pos.x + p.shape[i, 0], landY + p.shape[i, 1]);
            }

            for (int i = 0; i < 4; i++)
            {
                SpriteRenderer s = p.pieceBlocks[i];
                if (i >= p.shape.GetLength(0))
                {
                    s.enabled = false;
                    continue;
                }
                s.enabled = true;
                s.sprite = CellSprite(p.shapeColour);
                s.color = CellColor(p.shapeColour);
                s.transform.localPosition = CellLocal(p.pos.x + p.shape[i, 0], p.pos.y + p.shape[i, 1]);
            }
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                p.ghostBlocks[i].enabled = false;
                p.pieceBlocks[i].enabled = false;
            }
        }

        // Next piece preview. Tiles sit close together and center on the shape center.
        int[,] nextShape = Shapes[Mathf.Clamp(p.nextIndex, 0, Shapes.Length - 1)];
        int nextColour = Mathf.Clamp(p.nextIndex, 0, Shapes.Length - 1) + 1;
        const float spacing = 0.8f;
        int minX = 99, maxX = -99, minY = 99, maxY = -99;
        for (int i = 0; i < nextShape.GetLength(0); i++)
        {
            minX = Mathf.Min(minX, nextShape[i, 0]);
            maxX = Mathf.Max(maxX, nextShape[i, 0]);
            minY = Mathf.Min(minY, nextShape[i, 1]);
            maxY = Mathf.Max(maxY, nextShape[i, 1]);
        }
        float offX = (minX + maxX) * 0.5f;
        float offY = (minY + maxY) * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            SpriteRenderer nb = p.nextBlocks[i];
            if (i >= nextShape.GetLength(0))
            {
                nb.enabled = false;
                continue;
            }
            nb.enabled = true;
            nb.sprite = CellSprite(nextColour);
            nb.color = CellColor(nextColour);
            float cx = p.panelX + (nextShape[i, 0] - offX) * spacing;
            float cy = 5f + (nextShape[i, 1] - offY) * spacing;
            nb.transform.localPosition = new Vector3(cx, cy, 0f);
        }
    }

    // --- Input and loop ---------------------------------------------------

    void Update()
    {
        UpdateSparks();
        UpdateBackground();
        if (state == State.Playing) UpdateComboPopups();
        if (shakeTime > 0f) shakeTime = Mathf.Max(0f, shakeTime - Time.deltaTime);
        UpdateCameraView();

        if (state == State.Playing)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                state = State.Paused;
                ResetRepeats();
                return;
            }

            if (multiplayer) HandleInputTwoPlayers();
            else HandleInputSolo();

            foreach (Player p in players)
            {
                if (p.dead || p.shape == null) continue;
                p.fallTimer += Time.deltaTime;

                int steps = 0;
                while (state == State.Playing && !p.dead && p.fallTimer >= CurrentInterval(p) && steps < 6)
                {
                    p.fallTimer -= CurrentInterval(p);
                    StepPiece(p);
                    steps++;
                }
            }

            foreach (Player p in players) Draw(p);

            if (state == State.Playing && players.Exists(p => p.dead)) EndGame();
            return;
        }

        if (state == State.Paused)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                state = State.Playing;
                ResetRepeats();
            }
            return;
        }

        if (state == State.GameOver && Input.GetKeyDown(KeyCode.R))
        {
            StartGame(difficultyIndex, multiplayer);
        }
    }

    void ResetRepeats()
    {
        soloLeft.Reset();
        soloRight.Reset();
        p1Left.Reset();
        p1Right.Reset();
        p2Left.Reset();
        p2Right.Reset();
    }

    void HandleInputSolo()
    {
        Player p = players[0];
        if (soloLeft.Trigger()) MovePiece(p, -1, 0);
        if (soloRight.Trigger()) MovePiece(p, 1, 0);
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) RotatePiece(p);
        if (Input.GetKeyDown(KeyCode.Space)) HardDrop(p);
        if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) p.fallTimer += Time.deltaTime * 6f;
    }

    void HandleInputTwoPlayers()
    {
        Player p1 = players[0];
        Player p2 = players[1];

        if (p1Left.Trigger()) MovePiece(p1, -1, 0);
        if (p1Right.Trigger()) MovePiece(p1, 1, 0);
        if (Input.GetKeyDown(KeyCode.W)) RotatePiece(p1);
        if (Input.GetKeyDown(KeyCode.Space)) HardDrop(p1);
        if (Input.GetKey(KeyCode.S)) p1.fallTimer += Time.deltaTime * 6f;

        if (p2Left.Trigger()) MovePiece(p2, -1, 0);
        if (p2Right.Trigger()) MovePiece(p2, 1, 0);
        if (Input.GetKeyDown(KeyCode.UpArrow)) RotatePiece(p2);
        if (Input.GetKeyDown(KeyCode.RightShift)) HardDrop(p2);
        if (Input.GetKey(KeyCode.DownArrow)) p2.fallTimer += Time.deltaTime * 6f;
    }

    void EndGame()
    {
        if (state == State.GameOver) return;
        state = State.GameOver;
        comboPopups.Clear();

        if (multiplayer && players.Count > 1)
        {
            bool p1Dead = players[0].dead;
            bool p2Dead = players[1].dead;
            if (p1Dead && p2Dead) resultText = "TIE";
            else if (p1Dead) resultText = "PLAYER 2 WINS";
            else if (p2Dead) resultText = "PLAYER 1 WINS";
            else resultText = "GAME OVER";
        }
        else
        {
            resultText = "GAME OVER";
        }

        if (!scoreSaved)
        {
            foreach (Player p in players)
            {
                AddScore(p.score);
            }
            SaveLeaderboard();
            scoreSaved = true;
        }
    }

    // --- Leaderboard ------------------------------------------------------

    void LoadLeaderboard()
    {
        leaderboard.Clear();
        string raw = PlayerPrefs.GetString(LeaderboardKey, string.Empty);
        if (string.IsNullOrEmpty(raw)) return;
        string[] parts = raw.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int value;
            if (int.TryParse(parts[i], out value) && i < LeaderboardSize) leaderboard.Add(value);
        }
    }

    void AddScore(int score)
    {
        if (score <= 0) return;
        leaderboard.Add(score);
        leaderboard.Sort((a, b) => b.CompareTo(a));
        if (leaderboard.Count > LeaderboardSize)
        {
            leaderboard.RemoveRange(LeaderboardSize, leaderboard.Count - LeaderboardSize);
        }
    }

    void SaveLeaderboard()
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < leaderboard.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(leaderboard[i]);
        }
        PlayerPrefs.SetString(LeaderboardKey, sb.ToString());
        PlayerPrefs.Save();
    }

    // --- UI ---------------------------------------------------------------

    void UiLabel(Rect rect, string text, GUIStyle style)
    {
        if (text == null || style == null) return;
        GUI.Label(rect, text, style);
    }

    void EnsureStyles()
    {
        if (labelStyle != null && centerStyle != null && buttonStyle != null) return;

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.font = gameFont;
        labelStyle.fontStyle = FontStyle.Bold;
        labelStyle.fontSize = 20;
        labelStyle.normal.textColor = Color.white;

        smallStyle = new GUIStyle(labelStyle);
        smallStyle.fontSize = 16;
        smallStyle.normal.textColor = new Color(0.75f, 0.78f, 0.85f);

        titleStyle = new GUIStyle(labelStyle);
        titleStyle.fontSize = 24;
        titleStyle.alignment = TextAnchor.MiddleCenter;
        titleStyle.normal.textColor = new Color(0.75f, 0.85f, 1f);

        bigStyle = new GUIStyle(labelStyle);
        bigStyle.fontSize = 52;
        bigStyle.alignment = TextAnchor.MiddleCenter;
        bigStyle.normal.textColor = new Color(1f, 0.85f, 0.35f);

        comboStyle = new GUIStyle(bigStyle);
        comboStyle.fontSize = 48;

        centerStyle = new GUIStyle(labelStyle);
        centerStyle.alignment = TextAnchor.MiddleCenter;

        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.font = gameFont;
        buttonStyle.fontStyle = FontStyle.Bold;
        buttonStyle.fontSize = 22;
        buttonStyle.alignment = TextAnchor.MiddleCenter;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.hover.textColor = new Color(1f, 0.9f, 0.4f);
        buttonStyle.active.textColor = new Color(0.4f, 0.9f, 1f);

        panelStyle = new GUIStyle();
        panelStyle.border = new RectOffset(12, 12, 12, 12);
        previewPanelStyle = new GUIStyle(panelStyle);
        buttonStyle.border = new RectOffset(10, 10, 10, 10);

        blankButtonStyle = new GUIStyle(GUI.skin.button);
        blankButtonStyle.normal.background = null;
        blankButtonStyle.hover.background = null;
        blankButtonStyle.active.background = null;
        blankButtonStyle.border = new RectOffset();

        hudValueStyle = new GUIStyle(labelStyle);
        hudValueStyle.fontSize = 36;
        hudValueStyle.normal.textColor = new Color(1f, 0.85f, 0.35f);

        hintStyle = new GUIStyle(labelStyle);
        hintStyle.fontSize = 18;
        hintStyle.alignment = TextAnchor.MiddleCenter;
        hintStyle.wordWrap = false;
        hintStyle.clipping = TextClipping.Overflow;
        hudValueStyle.wordWrap = false;
        hudValueStyle.clipping = TextClipping.Overflow;
        labelStyle.wordWrap = false;
        labelStyle.clipping = TextClipping.Overflow;
        smallStyle.wordWrap = false;
        smallStyle.clipping = TextClipping.Overflow;
        titleStyle.wordWrap = false;
        titleStyle.clipping = TextClipping.Overflow;

        whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        whiteTex.SetPixel(0, 0, Color.white);
        whiteTex.Apply();
        whiteTex.hideFlags = HideFlags.HideAndDontSave;

        ApplyColors();
    }

    float Luminance(Color c)
    {
        return 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
    }

    void LoadColors()
    {
        for (int i = 0; i < customColors.Length; i++)
        {
            Color c;
            string hex = PlayerPrefs.GetString(ColorPrefsPrefix + i, string.Empty);
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex, out c))
            {
                customColors[i] = c;
            }
            else
            {
                customColors[i] = DefaultColors[i];
            }
        }
        blocksCustom = PlayerPrefs.GetInt(BlocksCustomKey, 0) == 1;
    }

    // Applies the chosen colors to the scene, board, blocks and menu.
    void ApplyColors()
    {
        Color bg = customColors[ColBackground];
        Color btn = customColors[ColButtons];
        Color title = customColors[ColTitle];
        bool bgLight = Luminance(bg) > 0.55f;
        Color contrast = bgLight ? new Color(0.08f, 0.09f, 0.13f) : Color.white;

        if (cam != null)
        {
            cam.backgroundColor = bg;
        }
        if (palette != null)
        {
            palette[0] = Color.Lerp(bg, contrast, 0.08f);
            ApplyBlockPalette();
        }

        labelStyle.normal.textColor = contrast;
        smallStyle.normal.textColor = Color.Lerp(contrast, bg, 0.30f);
        titleStyle.normal.textColor = Color.Lerp(title, contrast, 0.30f);
        bigStyle.normal.textColor = title;
        if (comboStyle != null) comboStyle.normal.textColor = title;
        centerStyle.normal.textColor = contrast;
        if (hudValueStyle != null) hudValueStyle.normal.textColor = title;
        if (hintStyle != null) hintStyle.normal.textColor = smallStyle.normal.textColor;

        bool btnLight = Luminance(btn) > 0.55f;
        Color btnText = btnLight ? new Color(0.08f, 0.09f, 0.12f) : Color.white;
        buttonStyle.normal.textColor = btnText;
        buttonStyle.hover.textColor = btnText;
        buttonStyle.active.textColor = btnText;

        DestroyThemeTextures();
        panelBg = MakeRoundedFill(64, 8,
            Color.Lerp(bg, contrast, 0.06f), Color.Lerp(bg, Color.black, 0.20f),
            Color.Lerp(bg, contrast, 0.20f), 1.2f);
        buttonBg = MakeGlossButton(64, 8, btn, 0f);
        buttonHoverBg = MakeGlossButton(64, 8, btn, 0.22f);
        buttonActiveBg = MakeGlossButton(64, 8, btn, -0.25f);
        glowTex = MakeGlow(64, title);
        panelStyle.normal.background = panelBg;
        previewBg = MakeRoundedFill(64, 8,
            Color.Lerp(bg, contrast, 0.06f), Color.Lerp(bg, Color.black, 0.20f),
            Color.Lerp(bg, contrast, 0.20f), 1.2f, 0.55f);
        previewPanelStyle.normal.background = previewBg;
        buttonStyle.normal.background = buttonBg;
        buttonStyle.hover.background = buttonHoverBg;
        buttonStyle.active.background = buttonActiveBg;
    }

    // Uses the chosen block color, with a small shade change for each piece.
    void ApplyBlockPalette()
    {
        if (basePalette == null) return;
        if (!blocksCustom)
        {
            for (int i = 0; i < 7; i++) palette[i + 1] = basePalette[i];
            return;
        }
        Color blocks = customColors[ColBlocks];
        for (int i = 0; i < 7; i++)
        {
            float s = BlockShades[i];
            palette[i + 1] = new Color(
                Mathf.Clamp01(blocks.r * s), Mathf.Clamp01(blocks.g * s), Mathf.Clamp01(blocks.b * s), 1f);
        }
    }

    void OnColorChanged()
    {
        if (pickerIndex == ColBlocks)
        {
            blocksCustom = true;
            PlayerPrefs.SetInt(BlocksCustomKey, 1);
        }
        PlayerPrefs.SetString(ColorPrefsPrefix + pickerIndex, ColorUtility.ToHtmlStringRGB(customColors[pickerIndex]));
        PlayerPrefs.Save();
        ApplyColors();
    }

    void ResetColors()
    {
        for (int i = 0; i < customColors.Length; i++)
        {
            customColors[i] = DefaultColors[i];
            PlayerPrefs.DeleteKey(ColorPrefsPrefix + i);
        }
        blocksCustom = false;
        PlayerPrefs.DeleteKey(BlocksCustomKey);
        PlayerPrefs.Save();
        ApplyColors();
    }

    void DestroyThemeTextures()
    {
        if (panelBg != null) Destroy(panelBg);
        if (previewBg != null) Destroy(previewBg);
        if (buttonBg != null) Destroy(buttonBg);
        if (buttonHoverBg != null) Destroy(buttonHoverBg);
        if (buttonActiveBg != null) Destroy(buttonActiveBg);
        if (glowTex != null) Destroy(glowTex);
        panelBg = null;
        previewBg = null;
        buttonBg = null;
        buttonHoverBg = null;
        buttonActiveBg = null;
        glowTex = null;
    }

    // Glossy rounded button that matches the neon block pictures.
    Texture2D MakeGlossButton(int size, int radius, Color color, float lift)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        float inner = half - radius - 0.5f;
        Color baseCol = Color.Lerp(color, Color.white, 0.15f);
        if (lift > 0f) baseCol = Color.Lerp(baseCol, Color.white, lift);
        if (lift < 0f) baseCol = Color.Lerp(baseCol, Color.black, -lift);
        Color top = Color.Lerp(baseCol, Color.white, 0.42f);
        Color bottom = Color.Lerp(baseCol, Color.black, 0.40f);
        Color rim = Color.Lerp(baseCol, Color.white, 0.75f);
        Color shine = Color.Lerp(baseCol, Color.white, 0.70f);
        for (int y = 0; y < size; y++)
        {
            float fy = (y + 0.5f) / size;
            Color fill = Color.Lerp(bottom, top, fy);
            // Soft gloss band on the upper half.
            float gloss = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 0.60f, fy)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.42f, fy));
            fill = Color.Lerp(fill, shine, gloss * 0.30f);
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - inner, 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - inner, 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - radius;
                Color c = d > -3f ? rim : fill;
                c.a = Mathf.Clamp01(0.5f - d);
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Rounded box with a vertical gradient and a thin border.
    Texture2D MakeRoundedFill(int size, int radius, Color top, Color bottom, Color border, float borderPx, float alpha = 1f)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        float inner = half - radius - 0.5f;
        for (int y = 0; y < size; y++)
        {
            Color fill = Color.Lerp(bottom, top, (y + 0.5f) / size);
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - inner, 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - inner, 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - radius;
                Color c = d > -borderPx ? border : fill;
                c.a = Mathf.Clamp01(0.5f - d) * alpha;
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Soft round glow used behind the title.
    Texture2D MakeGlow(int size, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                color.a = r * r * 0.45f;
                px[y * size + x] = color;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Turns a world point into a screen rect for GUI labels.
    Vector2 WorldToGui(Vector3 world)
    {
        if (cam == null) return Vector2.zero;
        Vector3 s = cam.WorldToScreenPoint(world);
        return new Vector2(s.x, Screen.height - s.y);
    }

    // Rounded panel with a soft neon glow behind it.
    void DrawPanel(Rect r)
    {
        if (glowTex != null)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.40f);
            GUI.DrawTexture(new Rect(r.x - 40f, r.y - 40f, r.width + 80f, r.height + 80f), glowTex);
            GUI.color = Color.white;
        }
        GUI.Box(r, GUIContent.none, panelStyle);
    }

    // Thin title-colored line under a heading.
    void DrawTitleLine(float centreX, float y, float width)
    {
        if (whiteTex == null) return;
        Color c = titleStyle.normal.textColor;
        GUI.color = new Color(c.r, c.g, c.b, 0.85f);
        GUI.DrawTexture(new Rect(centreX - width * 0.5f, y, width, 3f), whiteTex);
        GUI.color = Color.white;
    }

    void DrawTitle(float px, float py, float panelW, string text)
    {
        UiLabel(new Rect(px, py, panelW, 38f), text, titleStyle);
        DrawTitleLine(px + panelW * 0.5f, py + 40f, 96f);
    }

    // Score, lines and combo card for each player, kept inside the screen.
    void DrawHudCards()
    {
        if (cam == null) return;
        float ppu = Screen.height / (2f * cam.orthographicSize);
        for (int i = 0; i < players.Count; i++)
        {
            Player p = players[i];
            float w;
            float x;
            float y = 18f;
            if (players.Count > 1)
            {
                // Two cards side by side in the free space between the boards, near the bottom.
                // This keeps them off both grids at every window size.
                float maxW = (11f * ppu - 30f) * 0.5f;
                w = Mathf.Clamp(Mathf.Min(264f, maxW), 150f, 290f);
                float gap = 16f;
                float totalW = w * 2f + gap;
                x = Screen.width * 0.5f - totalW * 0.5f + i * (w + gap);
                y = Screen.height - 60f - 14f - 212f;
            }
            else
            {
                // Solo: keep the card in the free space to the left of the board.
                float boardLeft = Screen.width * 0.5f - 5f * ppu;
                w = Mathf.Clamp(Mathf.Min(264f, boardLeft - 40f), 190f, 290f);
                x = 18f;
            }
            const float h = 212f;
            Rect r = new Rect(x, y, w, h);
            if (glowTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.45f);
                GUI.DrawTexture(new Rect(x - 22f, y - 22f, w + 44f, h + 44f), glowTex);
                GUI.color = Color.white;
            }
            GUI.Box(r, GUIContent.none, panelStyle);

            Color tc = titleStyle.normal.textColor;
            GUI.color = new Color(tc.r, tc.g, tc.b, 0.9f);
            GUI.DrawTexture(new Rect(x + 14f, y + 16f, 4f, h - 32f), whiteTex);
            Color cc = labelStyle.normal.textColor;
            GUI.color = new Color(cc.r, cc.g, cc.b, 0.25f);
            GUI.DrawTexture(new Rect(x + 30f, y + 134f, w - 46f, 1f), whiteTex);
            GUI.color = Color.white;

            string tag = players.Count > 1 ? (i == 0 ? "PLAYER 1" : "PLAYER 2") : "SOLO";
            if (p.dead) tag += "  - OUT";
            UiLabel(new Rect(x + 30f, y + 12f, w - 44f, 26f), tag, smallStyle);
            UiLabel(new Rect(x + 30f, y + 42f, w - 44f, 26f), "SCORE", smallStyle);
            UiLabel(new Rect(x + 30f, y + 70f, w - 44f, 54f), p.score.ToString(), hudValueStyle);

            float col2 = x + w * 0.55f;
            float colW = w * 0.45f;
            UiLabel(new Rect(x + 30f, y + 144f, col2 - x - 34f, 26f), "LINES", smallStyle);
            UiLabel(new Rect(x + 30f, y + 172f, col2 - x - 34f, 32f), p.lines.ToString(), labelStyle);
            UiLabel(new Rect(col2, y + 144f, colW, 26f), "COMBO", smallStyle);
            UiLabel(new Rect(col2, y + 172f, colW, 32f), "x" + p.combo, labelStyle);
        }
    }

    void OnGUI()
    {
        EnsureStyles();
        float cx = Screen.width * 0.5f;

        switch (state)
        {
            case State.Menu:
            {
                float panelW = 440f;
                float panelH = 486f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                if (glowTex != null) GUI.DrawTexture(new Rect(px + panelW * 0.5f - 150f, py + 4f, 300f, 104f), glowTex);
                UiLabel(new Rect(px, py + 22, panelW, 70), "TETRIS", bigStyle);
                UiLabel(new Rect(px, py + 92, panelW, 26), "Creator: Tams", titleStyle);
                DrawTitleLine(px + panelW * 0.5f, py + 124f, 140f);

                float bw = panelW - 130f;
                float bx = px + 65f;
                float by = py + 156f;

                if (UiButton(new Rect(bx, by, bw, 54), "PLAY", buttonStyle)) state = State.Difficulty;
                if (UiButton(new Rect(bx, by + 70, bw, 54), "SETTINGS", buttonStyle)) state = State.Settings;
                if (UiButton(new Rect(bx, by + 140, bw, 54), "LEADERBOARDS", buttonStyle)) state = State.Leaderboard;
                if (UiButton(new Rect(bx, by + 210, bw, 54), "QUIT", buttonStyle)) QuitGame();
                break;
            }

            case State.Difficulty:
            {
                float panelW = 500f;
                float panelH = 540f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                DrawTitle(px, py + 12f, panelW, "SELECT DIFFICULTY");

                // Mode switch.
                float mw = (panelW - 120f) * 0.5f;
                float mx = px + 50f;
                string soloText = multiplayer ? "SOLO" : "[ SOLO ]";
                string duoText = multiplayer ? "[ 2 PLAYERS ]" : "2 PLAYERS";
                if (UiButton(new Rect(mx, py + 68, mw, 44), soloText, buttonStyle)) multiplayer = false;
                if (UiButton(new Rect(mx + mw + 20, py + 68, mw, 44), duoText, buttonStyle)) multiplayer = true;

                float bw = panelW - 100f;
                float bx = px + 50f;
                float by = py + 124f;

                for (int i = 0; i < DifficultyNames.Length; i++)
                {
                    string text = DifficultyNames[i];
                    if (UiButton(new Rect(bx, by + i * 68f, bw, 56f), text, buttonStyle))
                    {
                        StartGame(i, multiplayer);
                    }
                }

                if (UiButton(new Rect(bx, py + panelH - 62f, bw, 44f), "BACK", buttonStyle)) state = State.Menu;
                break;
            }

            case State.Settings:
            {
                float panelW = 460f;
                float panelH = 520f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                DrawTitle(px, py + 12f, panelW, "SETTINGS");

                float bw = panelW - 100f;
                float bx = px + 50f;

                // Volume sliders for music and sound effects.
                UiLabel(new Rect(bx, py + 70, bw, 26), "MUSIC VOLUME: " + Mathf.RoundToInt(musicVolume * 100f) + "%", labelStyle);
                float mv = GUI.HorizontalSlider(new Rect(bx, py + 102, bw, 24), musicVolume, 0f, 1f);
                if (Mathf.Abs(mv - musicVolume) > 0.0005f)
                {
                    musicVolume = mv;
                    if (musicSource != null) musicSource.volume = musicVolume;
                    PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
                    PlayerPrefs.Save();
                }

                UiLabel(new Rect(bx, py + 142, bw, 26), "SFX VOLUME: " + Mathf.RoundToInt(sfxVolume * 100f) + "%", labelStyle);
                float sv = GUI.HorizontalSlider(new Rect(bx, py + 174, bw, 24), sfxVolume, 0f, 1f);
                if (Mathf.Abs(sv - sfxVolume) > 0.0005f)
                {
                    sfxVolume = sv;
                    PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
                    PlayerPrefs.Save();
                }

                string particlesText = "LINE PARTICLES: " + (particlesEnabled ? "ON" : "OFF");
                if (UiButton(new Rect(bx, py + 226f, bw, 46f), particlesText, buttonStyle))
                {
                    particlesEnabled = !particlesEnabled;
                }

                if (UiButton(new Rect(bx, py + 282f, bw, 46f), "CUSTOMIZE COLORS", buttonStyle))
                {
                    state = State.Colors;
                }

                if (UiButton(new Rect(bx, py + 338f, bw, 46f), "RESET LEADERBOARD", buttonStyle))
                {
                    leaderboard.Clear();
                    PlayerPrefs.DeleteKey(LeaderboardKey);
                    PlayerPrefs.Save();
                }

                if (UiButton(new Rect(bx, py + panelH - 68f, bw, 44f), "BACK", buttonStyle)) state = State.Menu;
                break;
            }

            case State.Colors:
            {
                float panelW = 460f;
                float panelH = 500f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                DrawTitle(px, py + 12f, panelW, "CUSTOMIZE COLORS");

                float bw = panelW - 100f;
                float bx = px + 50f;
                for (int i = 0; i < ColorNames.Length; i++)
                {
                    if (UiButton(new Rect(bx, py + 72f + i * 62f, bw, 50f), ColorNames[i], buttonStyle))
                    {
                        pickerIndex = i;
                        state = State.ColorPicker;
                    }
                }

                if (UiButton(new Rect(bx, py + 326f, bw, 48f), "RESET COLORS", buttonStyle)) ResetColors();
                if (UiButton(new Rect(bx, py + panelH - 68f, bw, 46f), "BACK", buttonStyle)) state = State.Settings;
                break;
            }

            case State.ColorPicker:
            {
                float panelW = 520f;
                float panelH = 480f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                DrawTitle(px, py + 12f, panelW, ColorNames[pickerIndex]);

                Color c = customColors[pickerIndex];

                // Preview swatch.
                GUI.color = c;
                GUI.DrawTexture(new Rect(px + 60, py + 66, panelW - 120, 64), whiteTex);
                GUI.color = Color.white;

                // Red, green and blue sliders.
                string[] channel = { "R", "G", "B" };
                for (int k = 0; k < 3; k++)
                {
                    float y = py + 146f + k * 54f;
                    float val = k == 0 ? c.r : (k == 1 ? c.g : c.b);
                    UiLabel(new Rect(px + 60, y, 30, 30), channel[k], labelStyle);
                    float nv = GUI.HorizontalSlider(new Rect(px + 100, y + 8f, panelW - 230, 20), val, 0f, 1f);
                    if (Mathf.Abs(nv - val) > 0.0005f)
                    {
                        if (k == 0) c.r = nv; else if (k == 1) c.g = nv; else c.b = nv;
                        c.a = 1f;
                        customColors[pickerIndex] = c;
                        OnColorChanged();
                    }
                    UiLabel(new Rect(px + panelW - 110, y, 60, 30), Mathf.RoundToInt(val * 255f).ToString(), labelStyle);
                }

                // Quick color choices.
                float sw = 34f;
                float gap = 6f;
                float total = PresetColors.Length * sw + (PresetColors.Length - 1) * gap;
                float sx = px + (panelW - total) * 0.5f;
                float sy = py + 322f;
                for (int i = 0; i < PresetColors.Length; i++)
                {
                    Rect r = new Rect(sx + i * (sw + gap), sy, sw, 30f);
                    GUI.color = c;
                    GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), whiteTex);
                    GUI.color = PresetColors[i];
                    GUI.DrawTexture(r, whiteTex);
                    GUI.color = Color.white;
                    if (GUI.Button(r, GUIContent.none, blankButtonStyle))
                    {
                        PlaySfx(clickClip, 0.7f);
                        customColors[pickerIndex] = PresetColors[i];
                        c = PresetColors[i];
                        OnColorChanged();
                    }
                }

                if (UiButton(new Rect(px + 60, py + panelH - 70f, panelW - 120, 46f), "BACK", buttonStyle)) state = State.Colors;
                break;
            }

            case State.Leaderboard:
            {
                float panelW = 420f;
                float panelH = 460f;
                float px = cx - panelW * 0.5f;
                float py = Screen.height * 0.5f - panelH * 0.5f;
                DrawPanel(new Rect(px, py, panelW, panelH));
                DrawTitle(px, py + 14f, panelW, "BEST SCORES");

                if (leaderboard.Count == 0)
                {
                    UiLabel(new Rect(px, py + 90, panelW, 26), "- no scores yet -", centerStyle);
                }
                for (int i = 0; i < leaderboard.Count; i++)
                {
                    UiLabel(new Rect(px + 90, py + 90 + i * 34, panelW - 180, 30),
                        (i + 1) + ".    " + leaderboard[i], labelStyle);
                }

                float bw = panelW - 120f;
                if (UiButton(new Rect(px + 60, py + panelH - 76f, bw, 46f), "BACK", buttonStyle)) state = State.Menu;
                break;
            }

            case State.Playing:
            case State.Paused:
            case State.GameOver:
            {
                DrawHudCards();
                DrawPlayerLabels();
                DrawComboPopups();

                if (state == State.Playing)
                {
                    string hint = multiplayer
                        ? "P1: A/D, W rotate, S drop, Space   P2: Arrows, RightShift   Esc/P pause"
                        : "Arrows/WASD move  |  Up rotate  |  Space drop  |  Esc/P pause";
                    // Hint bar sits in the free space above the grid, centered at the top.
                    float ppuHint = cam != null ? Screen.height / (2f * cam.orthographicSize) : 1f;
                    float topFree = Mathf.Max(0f, Screen.height * 0.5f - 10f * ppuHint);
                    float hintH = Mathf.Clamp(topFree - 10f, 30f, 40f);
                    float hintY = Mathf.Max(2f, (topFree - hintH) * 0.5f);
                    float hintW = Mathf.Min(820f, Screen.width - 24f);
                    GUI.Box(new Rect(cx - hintW * 0.5f, hintY, hintW, hintH), GUIContent.none, panelStyle);
                    UiLabel(new Rect(cx - hintW * 0.5f + 10f, hintY + 2f, hintW - 20f, hintH - 4f), hint, hintStyle);
                }

                if (state == State.Paused)
                {
                    float panelW = 440f;
                    float panelH = 300f;
                    float px = cx - panelW * 0.5f;
                    float py = Screen.height * 0.5f - panelH * 0.5f;
                    DrawPanel(new Rect(px, py, panelW, panelH));
                    if (glowTex != null)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0.7f);
                        GUI.DrawTexture(new Rect(px + panelW * 0.5f - 130f, py + 10f, 260f, 76f), glowTex);
                        GUI.color = Color.white;
                    }
                    UiLabel(new Rect(px, py + 20, panelW, 50), "PAUSED", bigStyle);
                    DrawTitleLine(px + panelW * 0.5f, py + 76f, 120f);

                    float bw = panelW - 120f;
                    float bx = px + 60f;
                    if (UiButton(new Rect(bx, py + 96, bw, 52), "RESUME", buttonStyle)) state = State.Playing;
                    if (UiButton(new Rect(bx, py + 162, bw, 52), "MENU", buttonStyle)) GoMenu();
                }

                if (state == State.GameOver)
                {
                    float panelW = 460f;
                    float panelH = 440f;
                    float px = cx - panelW * 0.5f;
                    float py = Screen.height * 0.5f - panelH * 0.5f;
                    DrawPanel(new Rect(px, py, panelW, panelH));
                    if (glowTex != null)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0.7f);
                        GUI.DrawTexture(new Rect(px + panelW * 0.5f - 140f, py + 6f, 280f, 84f), glowTex);
                        GUI.color = Color.white;
                    }
                    UiLabel(new Rect(px, py + 18, panelW, 56), resultText, bigStyle);
                    DrawTitleLine(px + panelW * 0.5f, py + 78f, 130f);

                    string scoreLine = string.Empty;
                    if (multiplayer && players.Count > 1)
                    {
                        scoreLine = "P1 " + players[0].score + "    P2 " + players[1].score;
                    }
                    else if (players.Count > 0)
                    {
                        scoreLine = "SCORE: " + players[0].score;
                    }
                    UiLabel(new Rect(px, py + 90, panelW, 30), scoreLine, titleStyle);

                    float bw = panelW - 120f;
                    float bx = px + 60f;
                    if (UiButton(new Rect(bx, py + 136, bw, 52), "PLAY AGAIN", buttonStyle)) StartGame(difficultyIndex, multiplayer);
                    if (UiButton(new Rect(bx, py + 202, bw, 52), "MENU", buttonStyle)) GoMenu();
                    UiLabel(new Rect(px, py + panelH - 56, panelW, 24), "press R to play again", smallStyle);
                }
                break;
            }
        }
    }

    // Combo text pops in, floats up and fades out.
    void DrawComboPopups()
    {
        if (comboStyle == null) return;
        for (int i = 0; i < comboPopups.Count; i++)
        {
            ComboPopup popup = comboPopups[i];
            float t = Mathf.Clamp01(popup.age / popup.life);
            Vector2 screen = WorldToGui(popup.world);

            float grow = Mathf.Clamp01(t / 0.18f);
            float overshoot = 1f + 0.35f * Mathf.Sin(grow * Mathf.PI);
            comboStyle.fontSize = Mathf.RoundToInt(Mathf.Lerp(24f, 50f, grow) * overshoot);
            float alpha = t < 0.65f ? 1f : Mathf.Clamp01(1f - (t - 0.65f) / 0.35f);
            float y = screen.y - 30f - t * 52f;
            Rect r = new Rect(screen.x - 220f, y, 440f, 74f);

            Color col = Color.Lerp(customColors[ColTitle], customColors[ColBlocks], 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f));
            comboStyle.normal.textColor = new Color(0.05f, 0.05f, 0.08f, alpha);
            GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), popup.text, comboStyle);
            comboStyle.normal.textColor = new Color(col.r, col.g, col.b, alpha);
            GUI.Label(r, popup.text, comboStyle);
        }
    }

    // Rounded card behind the next piece preview with a NEXT label.
    void DrawPlayerLabels()
    {
        if (cam == null) return;
        float ppu = Screen.height / (2f * cam.orthographicSize);
        for (int i = 0; i < players.Count; i++)
        {
            Player p = players[i];
            Vector2 centre = WorldToGui(p.root.position + new Vector3(p.panelX, 5f, 0f));
            float hw = 2.2f * ppu;
            float hh = 2.4f * ppu;
            Rect r = new Rect(centre.x - hw, centre.y - hh, hw * 2f, hh * 2f);
            if (glowTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                GUI.DrawTexture(new Rect(r.x - 20f, r.y - 20f, r.width + 40f, r.height + 40f), glowTex);
                GUI.color = Color.white;
            }
            GUI.Box(r, GUIContent.none, previewPanelStyle);
            UiLabel(new Rect(r.x, r.y + 6f, r.width, 24f), "NEXT", titleStyle);
        }
    }

    void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
