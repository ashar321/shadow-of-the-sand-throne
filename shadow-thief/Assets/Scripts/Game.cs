using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shadow Thief - STEP 4: 10 handmade levels + splash/menu/pause/win/caught,
/// stars, save.
/// Gameplay: shadows + drag-only movement + guard + invisible moon drag.
/// Placeholder shapes, flat top-down, portrait. No shop / ads / art yet.
/// Continue button is a disabled placeholder (dummy ad service comes later).
/// Core rule: thief is safe only inside a pillar shadow polygon (the same
/// polygon that is drawn) or on the start/gem platforms. In light for more
/// than LevelData.exposureLimit seconds = caught.
/// </summary>
public class Game : MonoBehaviour
{
    LevelData[] levels;
    LevelData level;
    Camera cam;

    // World objects
    Transform thief;
    Transform destMarker;
    readonly List<GameObject> levelObjects = new List<GameObject>();
    readonly List<GameObject> courtyardObjects = new List<GameObject>();
    bool buildingCourtyard;

    class GuardState
    {
        public GuardPatrol patrol;
        public Transform body;
        public Transform cone;
        public Mesh coneMesh;
        public Vector2 pos;
        public Vector2 facing = Vector2.right;
        public int waypoint;
        public float waitTimer;
    }
    readonly List<GuardState> guardStates = new List<GuardState>();
    LineRenderer warningRing;
    readonly List<Mesh> shadowMeshes = new List<Mesh>();
    Transform gemTransform;
    Sprite statueSprite, lanternSprite;
    // User-uploaded assets (white bg keyed out, trimmed, pivot at base).
    Sprite userGem, userGuard, userWall, userGate, userTree,
           userPedestal, userLantern, userStatue, userFloor;
    float gemBaseScale = 1.95f;
    bool UseUserArt { get { return currentLevel == 1; } }

    // Isometric 2.5D projection (rendering only; gameplay stays in world
    // coords): floor tapers toward top/bottom like a diamond courtyard,
    // slight shear gives diagonal tile edges. Symmetric so the gem/start
    // stay centred. Inverse below converts drags back to world.
    static Vector2 Iso(Vector2 w)
    {
        float taper = 1f - 0.22f * Mathf.Clamp01(Mathf.Abs(w.y) / 5.6f);
        return new Vector2(w.x * 0.92f * taper, w.y * 0.68f - w.x * 0.15f * taper);
    }
    static Vector2 InverseIso(Vector2 s)
    {
        float x = s.x / 0.92f, y = s.y / 0.68f;
        for (int i = 0; i < 4; i++)
        {
            float taper = 1f - 0.22f * Mathf.Clamp01(Mathf.Abs(y) / 5.6f);
            x = s.x / (0.92f * taper);
            y = (s.y + x * 0.15f * taper) / 0.68f;
        }
        return new Vector2(x, y);
    }
    static int DepthOrder(float worldY) { return 30 - Mathf.RoundToInt((worldY + 5.6f) * 2f); }

    // Flat polygon mesh (floor tiles, shadows, torch cone, walls).
    // Winding is forced CCW so it is never backface-culled.
    Mesh PolyMesh(Vector2[] pts, Color color, int sorting, string name)
    {
        var go = new GameObject(name);
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        mat.color = color;
        mr.material = mat;
        mr.sortingOrder = sorting;
        var mesh = new Mesh();
        mf.mesh = mesh;
        SetPoly(mesh, pts);
        (buildingCourtyard ? courtyardObjects : levelObjects).Add(go);
        return mesh;
    }
    static void SetPoly(Mesh mesh, Vector2[] pts)
    {
        float area = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            var a = pts[i]; var b = pts[(i + 1) % pts.Length];
            area += a.x * b.y - b.x * a.y;
        }
        var verts = new Vector3[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            var q = area >= 0f ? pts[i] : pts[pts.Length - 1 - i];
            verts[i] = new Vector3(q.x, q.y, 0f);
        }
        var tris = new int[(pts.Length - 2) * 3];
        for (int i = 0; i < pts.Length - 2; i++)
        { tris[i*3] = 0; tris[i*3+1] = i + 1; tris[i*3+2] = i + 2; }
        mesh.Clear();
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
    }
    static Vector2[] IsoPoly(Vector2[] world)
    {
        var r = new Vector2[world.Length];
        for (int i = 0; i < world.Length; i++) r[i] = Iso(world[i]);
        return r;
    }
    Vector2[][] shadowPolys;               // current polygons: drawn AND collided

    // State
    Vector2 thiefPos;
    Vector2? destination;
    float moonAngle;
    float exposureTimer;
    float elapsed;
    int moonMoves;
    bool finished;                          // win or caught overlay shown
    float moonDragStartAngle;
    float moonDragStartX;
    bool moonDragging;
    int moonFingerId = -2;
    bool dragMoving;
    bool dragActive; // true only after finger moved past threshold (taps never move thief)
    Vector2 dragStartPos;
    const float DragThresholdPx = 28f;
    int dragFingerId = -1;

    // Screen flow (Step 3)
    enum GameScreen { Splash, Menu, Levels, Settings, Playing, Paused, Complete, Caught }
    GameScreen screen = GameScreen.Splash;
    float splashTimer;
    const int TotalLevels = 10;            // Step 4: 10 handmade levels
    int currentLevel = 1;
    int unlockedLevel = 1;
    bool musicOn = true;
    bool soundOn = true;

    // UI
    RectTransform moonIcon;
    Image moonGlow;
    Text hudText;
    RectTransform panelRect;
    RectTransform hudRect;
    GameObject hudBarObj;
    GameObject canvasGoRef;
    GameObject moonZoneObj;
    GameObject pauseButtonObj;
    GameObject splashScreen, menuScreen, levelsScreen, settingsScreen;
    GameObject pauseScreen, completeScreen, caughtScreen;
    Text completeStars, completeStats, caughtReason, completeTitle, hintText;
    Button nextButton;
    Text nextButtonText;
    Text musicToggleText, soundToggleText;
    readonly List<Button> levelButtons = new List<Button>();
    readonly List<Text> levelButtonTexts = new List<Text>();

    static readonly Color FloorColor = new Color(0.24f, 0.22f, 0.40f);
    static readonly Color ShadowColor = new Color(0.03f, 0.02f, 0.09f, 1f);
    static readonly Color PillarColor = new Color(0.62f, 0.60f, 0.72f);
    static readonly Color SafeColor = new Color(0.20f, 0.45f, 0.38f, 0.85f);
    static readonly Color ThiefColor = new Color(0.45f, 0.25f, 0.85f);
    static readonly Color GemColor = new Color(0.15f, 0.95f, 0.85f);
    static readonly Color GoldColor = new Color(0.95f, 0.75f, 0.25f);

    void Awake()
    {
        LoadSave();
        levels = LevelData.CreateLevels();
        level = levels[Mathf.Clamp(currentLevel, 1, TotalLevels) - 1];
        BuildCamera();
        BuildWorld();
        UpdateShadows();
        SyncThief();
        try { BuildUI(); }
        catch (System.Exception e) { Debug.LogException(e); }
        ResetLevel();
        ShowSplash();
    }

    // ---------- save (PlayerPrefs) ----------

    void LoadSave()
    {
        unlockedLevel = Mathf.Clamp(PlayerPrefs.GetInt("unlockedLevel", 1), 1, TotalLevels);
        currentLevel = unlockedLevel;
        musicOn = PlayerPrefs.GetInt("musicOn", 1) == 1;
        soundOn = PlayerPrefs.GetInt("soundOn", 1) == 1;
        ApplyAudioSettings();
    }

    int BestStars(int lvl) { return PlayerPrefs.GetInt("bestStars" + lvl, 0); }

    void SaveWin(int stars)
    {
        if (stars > BestStars(currentLevel))
            PlayerPrefs.SetInt("bestStars" + currentLevel, stars);
        unlockedLevel = Mathf.Max(unlockedLevel,
                                  Mathf.Min(TotalLevels, currentLevel + 1));
        PlayerPrefs.SetInt("unlockedLevel", unlockedLevel);
        PlayerPrefs.Save();
    }

    void ApplyAudioSettings()
    {
        // No audio assets yet; sound toggle already drives the listener so
        // it takes effect the moment sounds land. Music flag is saved for
        // the audio step.
        AudioListener.volume = soundOn ? 1f : 0f;
    }

    void OnApplicationPause(bool paused)
    {
        if (paused && screen == GameScreen.Playing) PauseGame();
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && screen == GameScreen.Playing) PauseGame();
    }

    // ---------- construction ----------

    void BuildCamera()
    {
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.06f, 0.16f);
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        // Fit the iso courtyard between HUD (top) and moon zone (bottom).
        float halfH = Mathf.Max(6.3f, 3.05f / aspect);
        cam.orthographicSize = halfH;
        go.transform.position = new Vector3(0f, -0.10f, -10f);
        if (go.GetComponent<AudioListener>() == null) go.AddComponent<AudioListener>();
    }

    static Sprite MakeSprite(bool circle)
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f);
            float dy = (y - size / 2f) / (size / 2f);
            bool inside = !circle || dx * dx + dy * dy <= 1f;
            pixels[y * size + x] = inside
                ? new Color32(255, 255, 255, 255)
                : new Color32(255, 255, 255, 0);
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    static Sprite MakeConeSprite()
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f);
            float dy = (y - size / 2f) / (size / 2f);
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(Mathf.Abs(dx), dy) * Mathf.Rad2Deg;
            float a = 0f;
            if (r <= 1f && dy > 0f && ang <= 30f)
                a = Mathf.Clamp01((30f - ang) / 6f) * Mathf.Clamp01((1f - r) / 0.15f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    Sprite circleSprite, quadSprite, coneSprite;
    Sprite thiefSprite, guardSprite, pillarSprite, gemSprite, floorSprite, menuBgSprite;
    SpriteRenderer thiefRenderer;
    float thiefFacing = 1f;

    // Concept-art sprites from Resources/Sprites (AI-generated, chroma-keyed).
    // Pivot near the feet/base so world position = ground position; collision
    // is unchanged, visuals simply extend above the base like the concept.
    static Sprite LoadArt(string name, float pivotY)
    {
        // Sprites ship as base64 TextAssets (GitHub connector is text-only);
        // decoded at runtime into textures.
        var asset = Resources.Load<TextAsset>("Sprites/" + name);
        if (asset == null) return null;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        string b64 = asset.text;
        var part2 = Resources.Load<TextAsset>("Sprites/" + name + "2");
        if (part2 != null) b64 += part2.text;
        if (!tex.LoadImage(System.Convert.FromBase64String(b64))) return null;
        tex.wrapMode = name == "user_floor" ? TextureWrapMode.Mirror
            : name == "floor" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                             new Vector2(0.5f, pivotY), tex.height);
    }

    GameObject Shape(string name, Sprite sprite, Color color, Vector2 pos, Vector2 scale, int sorting)
    {
        var go = new GameObject(name);
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = sorting;
        return go;
    }

    void BuildWorld()
    {
        circleSprite = MakeSprite(true);
        quadSprite = MakeSprite(false);
        thiefSprite = LoadArt("thief", 0.04f);
        guardSprite = LoadArt("guard", 0.04f);
        pillarSprite = LoadArt("pillar", 0.03f);
        gemSprite = LoadArt("gem", 0.03f);
        floorSprite = LoadArt("floor", 0.5f);
        menuBgSprite = LoadArt("menu_bg", 0.5f);
        statueSprite = LoadArt("statue", 0.03f);
        lanternSprite = LoadArt("lantern", 0.03f);
        userGem = LoadArt("user_gem", 0.02f);
        userGuard = LoadArt("user_guard", 0.02f);
        userWall = LoadArt("user_wall", 0.02f);
        userGate = LoadArt("user_gate", 0.02f);
        userTree = LoadArt("user_tree", 0.02f);
        userPedestal = LoadArt("user_pedestal", 0.02f);
        userLantern = LoadArt("user_lantern", 0.02f);
        userStatue = LoadArt("user_statue", 0.02f);
        userFloor = LoadArt("user_floor", 0.5f);

        buildingCourtyard = true;
        BuildCourtyard();
        buildingCourtyard = false;
        coneSprite = MakeConeSprite();
        BuildLevelObjects();

        destMarker = Shape("Destination", circleSprite,
                           new Color(1f, 1f, 1f, 0.55f), Vector2.zero,
                           Vector2.one * 0.22f, 2).transform;
        destMarker.gameObject.SetActive(false);

        thief = Shape("Thief", thiefSprite ?? circleSprite,
                      thiefSprite != null ? Color.white : ThiefColor, level.startPos,
                      Vector2.one * (thiefSprite != null ? 1.5f : level.thiefRadius * 2f), 20).transform;
        thiefRenderer = thief.GetComponent<SpriteRenderer>();
        // Soft contact shadow under the thief.
        var tShadow = Shape("ThiefShadow", circleSprite,
                            new Color(0f, 0f, 0f, 0.35f), Vector2.zero,
                            new Vector2(0.75f, 0.22f), -1);
        tShadow.transform.SetParent(thief, false);
        tShadow.transform.localPosition = new Vector3(0f, 0.02f, 0f);

        // Warning ring while exposed
        var ringGo = new GameObject("WarningRing");
        warningRing = ringGo.AddComponent<LineRenderer>();
        var ringShader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
        warningRing.material = new Material(ringShader);
        warningRing.widthMultiplier = 0.07f;
        warningRing.loop = true;
        warningRing.positionCount = 40;
        warningRing.sortingOrder = 5;
        warningRing.enabled = false;
    }

    // Mirrored-tiling floor quad (user floor.png): UVs repeat past 1 and
    // the texture wrap mode is Mirror, so tiles flip at every seam.
    void FloorMesh()
    {
        var corners = new[] { new Vector2(-3.02f,-5.82f), new Vector2(3.02f,-5.82f),
                              new Vector2(3.02f,5.82f), new Vector2(-3.02f,5.82f) };
        var pts = IsoPoly(corners);
        var uvs = new[] { new Vector2(0f,0f), new Vector2(3f,0f),
                          new Vector2(3f,6f), new Vector2(0f,6f) };
        float area = 0f;
        for (int i = 0; i < 4; i++)
        { var a = pts[i]; var b = pts[(i+1)%4]; area += a.x*b.y - b.x*a.y; }
        if (area < 0f) { System.Array.Reverse(pts); System.Array.Reverse(uvs); }
        var go = new GameObject("UserFloor");
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Sprites/Default"));
        mat.mainTexture = userFloor.texture;
        mr.material = mat;
        mr.sortingOrder = -11;
        var verts = new Vector3[4];
        for (int i = 0; i < 4; i++) verts[i] = new Vector3(pts[i].x, pts[i].y, 0f);
        var mesh = new Mesh();
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = new[] { 0,1,2, 0,2,3 };
        mesh.RecalculateBounds();
        mf.mesh = mesh;
        courtyardObjects.Add(go);
    }

    // Standing prop: pivot at base, Y-sorted so the thief passes behind
    // anything whose base is above him on screen.
    void Prop(Sprite sprite, Vector2 worldPos, float height, bool flip = false)
    {
        if (sprite == null) return;
        var go = Shape("Prop", sprite, Color.white, Iso(worldPos),
                       Vector2.one * height, DepthOrder(worldPos.y));
        if (flip) go.GetComponent<SpriteRenderer>().flipX = true;
        courtyardObjects.Add(go);
    }

    // Isometric museum courtyard: large diamond tiles, centre carpet,
    // back/side walls with arches, statues and lanterns at the edges.
    // Level 1 uses the user-uploaded assets as separate props instead.
    void BuildCourtyard()
    {
        // Dark surround + gold-edged courtyard slab.
        var slab = new[] { new Vector2(-3.05f,-5.85f), new Vector2(3.05f,-5.85f),
                           new Vector2(3.05f,5.85f), new Vector2(-3.05f,5.85f) };
        PolyMesh(IsoPoly(slab), new Color(0.55f,0.40f,0.14f), -12, "CourtyardSlab");
        if (UseUserArt && userFloor != null)
        {
            FloorMesh();
            BuildUserProps();
            return;
        }
        // Large diamond tiles (1.4 world units each), alternating indigo.
        for (int gx = 0; gx < 4; gx++)
        for (int gy = 0; gy < 8; gy++)
        {
            float cx = -2.1f + gx * 1.4f, cy = -4.9f + gy * 1.4f;
            float h = 0.66f;
            var tile = new[] { new Vector2(cx-h,cy-h), new Vector2(cx+h,cy-h),
                               new Vector2(cx+h,cy+h), new Vector2(cx-h,cy+h) };
            bool alt = (gx + gy) % 2 == 0;
            PolyMesh(IsoPoly(tile), alt ? new Color(0.20f,0.18f,0.42f)
                                        : new Color(0.26f,0.23f,0.52f), -11, "Tile");
            // tiny gold diamond inlay at tile centre
            var c = Iso(new Vector2(cx, cy));
            var inlay = new[] { c + new Vector2(0f,-0.09f), c + new Vector2(0.13f,0f),
                                c + new Vector2(0f,0.09f), c + new Vector2(-0.13f,0f) };
            PolyMesh(inlay, new Color(0.85f,0.65f,0.25f,0.55f), -10, "Inlay");
        }
        // Centre carpet aisle to the gem, gold edges.
        var carpet = new[] { new Vector2(-0.62f,-5.5f), new Vector2(0.62f,-5.5f),
                             new Vector2(0.62f,5.5f), new Vector2(-0.62f,5.5f) };
        PolyMesh(IsoPoly(carpet), new Color(0.30f,0.12f,0.38f,0.85f), -9, "Carpet");
        foreach (float ex in new[] { -0.62f, 0.62f })
        {
            var edge = new[] { new Vector2(ex-0.035f,-5.5f), new Vector2(ex+0.035f,-5.5f),
                               new Vector2(ex+0.035f,5.5f), new Vector2(ex-0.035f,5.5f) };
            PolyMesh(IsoPoly(edge), new Color(0.90f,0.68f,0.28f,0.9f), -8, "CarpetEdge");
        }
        // Back wall with arches + gold trim (screen-space lift above top edge).
        var tl = Iso(new Vector2(-3.05f, 5.85f)); var tr = Iso(new Vector2(3.05f, 5.85f));
        PolyMesh(new[] { tl, tr, tr + new Vector2(0f,0.95f), tl + new Vector2(0f,0.95f) },
                 new Color(0.13f,0.11f,0.30f), -7, "BackWall");
        PolyMesh(new[] { tl + new Vector2(0f,0.88f), tr + new Vector2(0f,0.88f),
                         tr + new Vector2(0f,1.0f), tl + new Vector2(0f,1.0f) },
                 new Color(0.85f,0.65f,0.25f), -6, "WallTrim");
        for (int i = 0; i < 5; i++)
        {
            float t = 0.12f + i * 0.19f;
            var basePt = Vector2.Lerp(tl, tr, t);
            var arch = Shape("Arch", quadSprite, new Color(0.07f,0.06f,0.20f),
                             basePt + new Vector2(0f,0.38f), new Vector2(0.42f,0.72f), -6);
            courtyardObjects.Add(arch);
            var archTop = Shape("ArchTop", circleSprite, new Color(0.07f,0.06f,0.20f),
                             basePt + new Vector2(0f,0.74f), new Vector2(0.42f,0.42f), -6);
            courtyardObjects.Add(archTop);
            var lamp = Shape("WallLamp", circleSprite, new Color(1f,0.80f,0.35f,0.9f),
                             basePt + new Vector2(0f,0.55f), Vector2.one * 0.13f, -5);
            courtyardObjects.Add(lamp);
        }
        // Side walls.
        foreach (float side in new[] { -1f, 1f })
        {
            var b = Iso(new Vector2(side*3.05f,-5.85f));
            var t2 = Iso(new Vector2(side*3.05f,5.85f));
            var off = new Vector2(side*0.34f, 0.30f);
            PolyMesh(new[] { b, t2, t2+off, b+off },
                     new Color(0.16f,0.13f,0.36f), -7, "SideWall");
        }
        // Statues flanking the gem end, lanterns along the sides.
        if (statueSprite != null)
            foreach (float sx in new[] { -2.35f, 2.35f })
            {
                var st = Shape("Statue", statueSprite, Color.white,
                               Iso(new Vector2(sx, 4.85f)), new Vector2(1.9f,1.9f),
                               DepthOrder(4.85f));
                courtyardObjects.Add(st);
            }
        if (lanternSprite != null)
            foreach (var lp in new[] { new Vector2(-2.5f,0.4f), new Vector2(2.5f,0.4f),
                                       new Vector2(-2.5f,-4.4f), new Vector2(2.5f,-4.4f) })
            {
                var glow = Shape("LanternGlow", circleSprite,
                                 new Color(1f,0.78f,0.32f,0.22f),
                                 Iso(lp) + new Vector2(0f,1.25f), Vector2.one*1.15f, -4);
                courtyardObjects.Add(glow);
                var ln = Shape("Lantern", lanternSprite, Color.white,
                               Iso(lp), new Vector2(1.75f,1.75f), DepthOrder(lp.y));
                courtyardObjects.Add(ln);
            }
    }

    // Level 1 dressing from user assets: gate + wall corners at the back,
    // statues flanking the gem, lanterns and potted trees along the edges.
    // Props sit at the playfield edges; they have no collision (only the
    // pedestal pillars collide / cast shadows, matching their bases).
    void BuildUserProps()
    {
        Prop(userGate, new Vector2(0f, 5.45f), 2.3f);
        Prop(userWall, new Vector2(-2.45f, 5.15f), 2.05f);
        Prop(userWall, new Vector2(2.45f, 5.15f), 2.05f, flip: true);
        Prop(userStatue, new Vector2(-2.30f, 4.35f), 1.95f);
        Prop(userStatue, new Vector2(2.30f, 4.35f), 1.95f, flip: true);
        foreach (float ly in new[] { 2.2f, -0.6f, -3.4f })
        {
            Prop(userLantern, new Vector2(-2.62f, ly), 1.15f);
            Prop(userLantern, new Vector2(2.62f, ly), 1.15f, flip: true);
            var glowL = Shape("LanternGlow", circleSprite,
                new Color(1f,0.78f,0.32f,0.20f),
                Iso(new Vector2(-2.62f, ly)) + new Vector2(0f,0.75f),
                Vector2.one*1.0f, -4);
            courtyardObjects.Add(glowL);
            var glowR = Shape("LanternGlow", circleSprite,
                new Color(1f,0.78f,0.32f,0.20f),
                Iso(new Vector2(2.62f, ly)) + new Vector2(0f,0.75f),
                Vector2.one*1.0f, -4);
            courtyardObjects.Add(glowR);
        }
        Prop(userTree, new Vector2(-2.45f, -4.75f), 1.75f);
        Prop(userTree, new Vector2(2.45f, -4.75f), 1.75f, flip: true);
        Prop(userTree, new Vector2(-2.55f, 0.9f), 1.45f);
        Prop(userTree, new Vector2(2.55f, 0.9f), 1.45f, flip: true);
    }

    // Per-level objects (platforms, gem, shadows, pillars, guards) are
    // rebuilt whenever the level changes; floor/thief/UI stay static.
    void BuildLevelObjects()
    {
        foreach (var go in levelObjects) Destroy(go);
        levelObjects.Clear();
        shadowMeshes.Clear();
        guardStates.Clear();

        // Safe zones as glowing teal iso ellipses on the courtyard floor.
        foreach (var sp in new[] { level.startPos, level.gemPos })
        {
            levelObjects.Add(Shape("SafeZone", circleSprite,
                  new Color(0.15f, 0.85f, 0.75f, 0.30f), Iso(sp),
                  new Vector2(level.safeRadius * 2.5f, level.safeRadius * 1.05f), -4));
            levelObjects.Add(Shape("SafeRing", circleSprite,
                  new Color(0.20f, 0.95f, 0.85f, 0.35f), Iso(sp),
                  new Vector2(level.safeRadius * 2.1f, level.safeRadius * 0.85f), -3));
        }
        // Gem goal. Level 1: user pedestal sprite with the user gem as a
        // SEPARATE object floating on top of it. Other levels keep the
        // combined gem-on-pedestal art.
        bool userGoal = UseUserArt && userPedestal != null && userGem != null;
        var gemGlow = Shape("GemGlow", circleSprite,
                            new Color(0.15f, 0.95f, 0.85f, 0.28f),
                            Iso(level.gemPos) + new Vector2(0f, userGoal ? 1.55f : 0.85f),
                            Vector2.one * 2.3f, -2);
        levelObjects.Add(gemGlow);
        if (userGoal)
        {
            var ped = Shape("GemPedestal", userPedestal, Color.white,
                            Iso(level.gemPos), Vector2.one * 1.25f,
                            DepthOrder(level.gemPos.y));
            levelObjects.Add(ped);
            gemBaseScale = 0.80f;
            var gemOnly = Shape("Gem", userGem, Color.white,
                                Iso(level.gemPos) + new Vector2(0f, 1.18f),
                                Vector2.one * gemBaseScale,
                                DepthOrder(level.gemPos.y) + 1);
            gemTransform = gemOnly.transform;
            levelObjects.Add(gemOnly);
        }
        else
        {
            gemBaseScale = gemSprite != null ? 1.95f : 0.62f;
            var gem = Shape("GemPedestal", gemSprite ?? quadSprite,
                            gemSprite != null ? Color.white : GemColor, Iso(level.gemPos),
                            Vector2.one * gemBaseScale,
                            DepthOrder(level.gemPos.y));
            if (gemSprite == null) gem.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            gemTransform = gem.transform;
            levelObjects.Add(gem);
        }

        // Shadows: iso-projected polygon meshes of the exact collision
        // polygon (purple edge glow under dark core).
        shadowPolys = new Vector2[level.pillars.Length][];
        for (int i = 0; i < level.pillars.Length; i++)
        {
            shadowMeshes.Add(PolyMesh(new Vector2[4],
                new Color(0.78f, 0.28f, 1.00f, 1f), -6, "ShadowEdge" + i));
            shadowMeshes.Add(PolyMesh(new Vector2[4],
                new Color(0.005f, 0.000f, 0.025f, 1f), -5, "Shadow" + i));
        }
        for (int i = 0; i < level.pillars.Length; i++)
        {
            // Level 1: user pedestal as the pillar. Its picture aspect is
            // 395/512 = 0.77, so height = collision diameter / 0.77 makes
            // the visible BASE exactly as wide as the collision circle
            // (and the shadow quad) - shadow/collision match the base,
            // not the whole picture. Pivot is at the base, Y-sorted.
            if (UseUserArt && userPedestal != null)
            {
                float h = level.pillarRadius * 2f / 0.771f;
                levelObjects.Add(Shape("Pillar" + i, userPedestal, Color.white,
                      Iso(level.pillars[i]), Vector2.one * h,
                      DepthOrder(level.pillars[i].y)));
            }
            else
            {
                // Ornate column sprite; base sits on the collision circle.
                levelObjects.Add(Shape("Pillar" + i, pillarSprite ?? circleSprite,
                      pillarSprite != null ? Color.white : PillarColor,
                      Iso(level.pillars[i]) + new Vector2(0f, -0.12f),
                      pillarSprite != null ? new Vector2(2.05f, 1.55f)
                                           : Vector2.one * level.pillarRadius * 2f,
                      DepthOrder(level.pillars[i].y)));
            }
        }

        // Guards (0, 1 or 2): red placeholder + torch cone fan sprite.
        // Cone sprite is a 60-degree fan (apex at centre, pointing +Y);
        // scaled to 2*range, centred on the guard, rotated to facing.
        foreach (var patrol in level.guards)
        {
            var gs = new GuardState { patrol = patrol };
            gs.coneMesh = PolyMesh(new Vector2[3],
                new Color(1f, 0.82f, 0.30f, 0.40f), -3, "TorchCone");
            // User guard asset from level 3 onward (first guard level).
            var gSprite = (currentLevel >= 3 && userGuard != null)
                          ? userGuard : guardSprite;
            float gHeight = gSprite == userGuard ? 1.55f
                          : gSprite != null ? 1.7f : level.guardRadius * 2f;
            var body = Shape("Guard", gSprite ?? circleSprite,
                      gSprite != null ? Color.white : new Color(0.85f, 0.20f, 0.20f),
                      patrol.waypoints[0],
                      Vector2.one * gHeight, 20);
            gs.body = body.transform;
            levelObjects.Add(body);
            var gShadow = Shape("GuardShadow", circleSprite,
                                new Color(0f, 0f, 0f, 0.35f), Vector2.zero,
                                new Vector2(0.8f, 0.24f), -1);
            gShadow.transform.SetParent(gs.body, false);
            gShadow.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            guardStates.Add(gs);
        }
    }

    Font UiFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    // Every UI element is created WITH a RectTransform in the constructor.
    // (Adding UI components to a plain GameObject and hoping Unity converts
    // the Transform is how the previous build ended up with collapsed
    // slider/HUD rects on device.)
    static GameObject UIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static RectTransform Rect(GameObject go, Vector2 anchorMin, Vector2 anchorMax,
                              Vector2 offsetMin, Vector2 offsetMax)
    {
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        rt.localScale = Vector3.one;
        return rt;
    }

    Image MakeImage(Transform parent, string name, Sprite sprite, Color color,
                    Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
                    bool raycast = false)
    {
        var go = UIObject(name, parent);
        Rect(go, anchorMin, anchorMax, offsetMin, offsetMax);
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    Text MakeText(Transform parent, string text, int size, Color color,
                  Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
                  TextAnchor align = TextAnchor.MiddleCenter)
    {
        var go = UIObject("Text", parent);
        Rect(go, anchorMin, anchorMax, offsetMin, offsetMax);
        var t = go.AddComponent<Text>();
        t.font = UiFont();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    void BuildUI()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        canvasGoRef = canvasGo;
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // HUD bar: anchored top, stretch width, 150 tall. raycastTarget=false
        // so it can never block taps.
        var hudBar = UIObject("HudBar", canvasGo.transform);
        hudBarObj = hudBar;
        hudRect = Rect(hudBar, new Vector2(0f, 1f), new Vector2(1f, 1f),
                       new Vector2(0f, -150f), Vector2.zero);
        var hudImg = hudBar.AddComponent<Image>();
        hudImg.sprite = quadSprite;
        hudImg.color = new Color(0.08f, 0.06f, 0.20f, 0.92f);
        hudImg.raycastTarget = false;
        hudText = MakeText(hudBar.transform, "LEVEL 1    STEAL THE GEM!", 44, Color.white,
                           new Vector2(0f, 0.5f), new Vector2(1f, 1f),
                           new Vector2(16f, 0f), new Vector2(-150f, 0f));
        hintText = MakeText(hudBar.transform, "Tap to move", 38,
                 new Color(0.85f, 0.82f, 1f),
                 new Vector2(0f, 0f), new Vector2(1f, 0.5f),
                 new Vector2(16f, 0f), new Vector2(-150f, 0f));

        // Invisible moon-drag zone: no visible slider bar/panel. Only a
        // faint dotted arc, a glowing crescent that travels along it, and
        // a hint. Dragging horizontally anywhere in this bottom zone
        // rotates the moon (handled in HandleDrag, not by a Slider).
        var panel = UIObject("MoonZone", canvasGo.transform);
        moonZoneObj = panel;
        panelRect = Rect(panel, new Vector2(0f, 0f), new Vector2(1f, 0f),
                         Vector2.zero, new Vector2(0f, 360f));
        var panelImg = panel.AddComponent<Image>();
        panelImg.sprite = quadSprite;
        panelImg.color = new Color(0.10f, 0.08f, 0.24f, 0.35f);
        panelImg.raycastTarget = false;

        MakeText(panel.transform, "<   drag to move moon   >", 40,
                 new Color(0.95f, 0.85f, 0.55f, 0.85f),
                 new Vector2(0f, 1f), new Vector2(1f, 1f),
                 new Vector2(0f, -72f), new Vector2(0f, -8f));

        // Faint dotted arc the crescent travels along.
        for (int i = 0; i <= 14; i++)
        {
            float t = -1f + i * (2f / 14f);
            var dot = MakeImage(panel.transform, "ArcDot", circleSprite,
                                new Color(1f, 0.90f, 0.60f, 0.35f),
                                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                                Vector2.zero, Vector2.zero);
            dot.rectTransform.sizeDelta = new Vector2(12f, 12f);
            dot.rectTransform.anchoredPosition = new Vector2(
                t * 420f, 120f + 70f * (1f - t * t));
        }

        // Glowing crescent: glow disc + gold disc + dark offset cut-out.
        var iconGo = UIObject("MoonIcon", panel.transform);
        moonIcon = (RectTransform)iconGo.transform;
        moonIcon.anchorMin = new Vector2(0.5f, 0f);
        moonIcon.anchorMax = new Vector2(0.5f, 0f);
        moonIcon.pivot = new Vector2(0.5f, 0.5f);
        moonIcon.sizeDelta = new Vector2(180f, 180f);
        moonGlow = MakeImage(iconGo.transform, "MoonGlow", circleSprite,
                             new Color(1f, 0.85f, 0.40f, 0.28f),
                             Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var moonDisc = MakeImage(iconGo.transform, "MoonDisc", circleSprite,
                                 new Color(1f, 0.88f, 0.50f, 1f),
                                 new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                 Vector2.zero, Vector2.zero);
        moonDisc.rectTransform.sizeDelta = new Vector2(104f, 104f);
        var moonCut = MakeImage(iconGo.transform, "MoonCut", circleSprite,
                                new Color(0.10f, 0.08f, 0.24f, 1f),
                                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                Vector2.zero, Vector2.zero);
        moonCut.rectTransform.sizeDelta = new Vector2(92f, 92f);
        moonCut.rectTransform.anchoredPosition = new Vector2(30f, 14f);
        UpdateMoonIcon();

        BuildScreens(canvasGo.transform);
    }

    static void Stretch(RectTransform rt, float minX, float minY, float maxX, float maxY)
    {
        rt.anchorMin = new Vector2(minX, minY);
        rt.anchorMax = new Vector2(maxX, maxY);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // ---------- screens (Step 3) ----------
    // Every screen is a full-screen Image with raycastTarget=true, so it
    // blocks gameplay input underneath; gameplay also only runs in the
    // Playing state. Purple/gold placeholder style matching the concept.

    GameObject MakeScreen(Transform parent, string name, float alpha = 0.96f)
    {
        var go = UIObject(name, parent);
        var img = go.AddComponent<Image>();
        img.sprite = quadSprite;
        img.color = new Color(0.10f, 0.07f, 0.24f, alpha);
        img.raycastTarget = true;               // block input below
        Stretch(img.rectTransform, 0f, 0f, 1f, 1f);
        go.SetActive(false);
        return go;
    }

    Button MakeButton(Transform parent, string label, float yMin, float yMax,
                      UnityEngine.Events.UnityAction onClick,
                      float xMin = 0.22f, float xMax = 0.78f, bool gold = true)
    {
        var go = UIObject("Button_" + label, parent);
        var img = go.AddComponent<Image>();
        img.sprite = quadSprite;
        img.color = gold ? GoldColor : new Color(0.30f, 0.22f, 0.55f, 1f);
        img.raycastTarget = true;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(xMin, yMin);
        rt.anchorMax = new Vector2(xMax, yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(onClick);
        MakeText(go.transform, label, 52,
                 gold ? new Color(0.15f, 0.10f, 0.02f) : Color.white,
                 Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return btn;
    }

    void BuildScreens(Transform parent)
    {
        // Pause button (top-right, over HUD) - only visible while playing.
        pauseButtonObj = UIObject("PauseButton", parent);
        var pImg = pauseButtonObj.AddComponent<Image>();
        pImg.sprite = circleSprite;
        pImg.color = new Color(0.30f, 0.22f, 0.55f, 0.95f);
        pImg.raycastTarget = true;
        var prt = pImg.rectTransform;
        prt.anchorMin = new Vector2(1f, 1f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.pivot = new Vector2(1f, 1f);
        prt.anchoredPosition = new Vector2(-16f, -16f);
        prt.sizeDelta = new Vector2(96f, 96f);
        var pBtn = pauseButtonObj.AddComponent<Button>();
        pBtn.targetGraphic = pImg;
        pBtn.onClick.AddListener(PauseGame);
        MakeText(pauseButtonObj.transform, "II", 54, GoldColor,
                 Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // Splash: NOVA STUDIO, auto-advances, tap to skip.
        splashScreen = MakeScreen(parent, "Splash", 1f);
        MakeText(splashScreen.transform, "NOVA STUDIO", 92, GoldColor,
                 new Vector2(0f, 0.45f), new Vector2(1f, 0.60f),
                 Vector2.zero, Vector2.zero);
        MakeText(splashScreen.transform, "presents", 40,
                 new Color(0.85f, 0.82f, 1f),
                 new Vector2(0f, 0.38f), new Vector2(1f, 0.45f),
                 Vector2.zero, Vector2.zero);
        var splashBtn = splashScreen.AddComponent<Button>();
        splashBtn.targetGraphic = splashScreen.GetComponent<Image>();
        splashBtn.onClick.AddListener(ShowMenu);

        // Main menu over concept rooftop/moon background art.
        menuScreen = MakeScreen(parent, "Menu", 1f);
        if (menuBgSprite != null)
        {
            var bg = MakeImage(menuScreen.transform, "MenuBg", menuBgSprite,
                               Color.white, Vector2.zero, Vector2.one,
                               Vector2.zero, Vector2.zero);
            bg.preserveAspect = false;
            var dim = MakeImage(menuScreen.transform, "MenuDim", quadSprite,
                                new Color(0.08f, 0.05f, 0.22f, 0.35f),
                                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }
        if (thiefSprite != null)
        {
            var hero = MakeImage(menuScreen.transform, "MenuThief", thiefSprite,
                                 Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                 Vector2.zero, Vector2.zero);
            hero.preserveAspect = true;
            hero.rectTransform.sizeDelta = new Vector2(360f, 540f);
            hero.rectTransform.anchoredPosition = new Vector2(0f, -680f);
        }
        MakeText(menuScreen.transform, "SHADOW", 118, GoldColor,
                 new Vector2(0f, 0.74f), new Vector2(1f, 0.86f),
                 Vector2.zero, Vector2.zero);
        MakeText(menuScreen.transform, "THIEF", 118, Color.white,
                 new Vector2(0f, 0.64f), new Vector2(1f, 0.76f),
                 Vector2.zero, Vector2.zero);
        MakeText(menuScreen.transform, "Stay in shadow. Steal the gem.", 40,
                 new Color(0.85f, 0.82f, 1f),
                 new Vector2(0f, 0.58f), new Vector2(1f, 0.64f),
                 Vector2.zero, Vector2.zero);
        MakeButton(menuScreen.transform, "PLAY", 0.50f, 0.585f,
                   () => StartLevel(currentLevel));
        MakeButton(menuScreen.transform, "3D PROTOTYPE", 0.405f, 0.49f,
                   Start3DPrototype, gold: false);
        MakeButton(menuScreen.transform, "LEVELS", 0.31f, 0.395f,
                   ShowLevels, gold: false);
        MakeButton(menuScreen.transform, "SETTINGS", 0.215f, 0.30f,
                   ShowSettings, gold: false);

        // Level select: 10 handmade levels, locked beyond unlocks.
        levelsScreen = MakeScreen(parent, "Levels");
        MakeText(levelsScreen.transform, "SELECT LEVEL", 72, GoldColor,
                 new Vector2(0f, 0.84f), new Vector2(1f, 0.93f),
                 Vector2.zero, Vector2.zero);
        for (int i = 0; i < TotalLevels; i++)
        {
            int lvl = i + 1;
            int col = i % 5, row = i / 5;
            float xMin = 0.06f + col * 0.18f;
            float yMax = 0.78f - row * 0.20f;
            var b = MakeButton(levelsScreen.transform, lvl.ToString(),
                               yMax - 0.15f, yMax,
                               () => StartLevel(lvl),
                               xMin, xMin + 0.15f, gold: false);
            levelButtons.Add(b);
            levelButtonTexts.Add(b.GetComponentInChildren<Text>());
        }
        MakeButton(levelsScreen.transform, "BACK", 0.10f, 0.19f, ShowMenu);

        // Settings: mute toggles, saved.
        settingsScreen = MakeScreen(parent, "Settings");
        MakeText(settingsScreen.transform, "SETTINGS", 72, GoldColor,
                 new Vector2(0f, 0.78f), new Vector2(1f, 0.88f),
                 Vector2.zero, Vector2.zero);
        var musicBtn = MakeButton(settingsScreen.transform, "", 0.58f, 0.68f,
                                  ToggleMusic, gold: false);
        musicToggleText = musicBtn.GetComponentInChildren<Text>();
        var soundBtn = MakeButton(settingsScreen.transform, "", 0.44f, 0.54f,
                                  ToggleSound, gold: false);
        soundToggleText = soundBtn.GetComponentInChildren<Text>();
        MakeButton(settingsScreen.transform, "BACK", 0.24f, 0.335f, ShowMenu);
        RefreshSettings();

        // Pause.
        pauseScreen = MakeScreen(parent, "Pause", 0.88f);
        MakeText(pauseScreen.transform, "PAUSED", 88, GoldColor,
                 new Vector2(0f, 0.66f), new Vector2(1f, 0.78f),
                 Vector2.zero, Vector2.zero);
        MakeButton(pauseScreen.transform, "RESUME", 0.50f, 0.595f, ResumeGame);
        MakeButton(pauseScreen.transform, "RETRY", 0.385f, 0.475f,
                   () => StartLevel(currentLevel), gold: false);
        MakeButton(pauseScreen.transform, "MENU", 0.27f, 0.36f,
                   ShowMenu, gold: false);

        // Level complete: stars + stats + Replay/Next/Menu.
        completeScreen = MakeScreen(parent, "Complete", 0.92f);
        completeTitle = MakeText(completeScreen.transform, "LEVEL COMPLETE!", 76, GoldColor,
                 new Vector2(0f, 0.76f), new Vector2(1f, 0.87f),
                 Vector2.zero, Vector2.zero);
        if (gemSprite != null)
        {
            var cg = MakeImage(completeScreen.transform, "CompleteGem", gemSprite,
                               Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                               Vector2.zero, Vector2.zero);
            cg.preserveAspect = true;
            cg.rectTransform.sizeDelta = new Vector2(360f, 560f);
            cg.rectTransform.anchoredPosition = new Vector2(0f, 620f);
        }
        completeStars = MakeText(completeScreen.transform, "", 140, GoldColor,
                 new Vector2(0f, 0.63f), new Vector2(1f, 0.76f),
                 Vector2.zero, Vector2.zero);
        completeStats = MakeText(completeScreen.transform, "", 46, Color.white,
                 new Vector2(0f, 0.53f), new Vector2(1f, 0.63f),
                 Vector2.zero, Vector2.zero);
        nextButton = MakeButton(completeScreen.transform, "NEXT", 0.38f, 0.475f,
                   OnNextPressed);
        nextButtonText = nextButton.GetComponentInChildren<Text>();
        MakeButton(completeScreen.transform, "REPLAY", 0.265f, 0.355f,
                   () => StartLevel(currentLevel), gold: false);
        MakeButton(completeScreen.transform, "MENU", 0.15f, 0.24f,
                   ShowMenu, gold: false);

        // Caught: reason + Retry/Menu + disabled Continue placeholder.
        caughtScreen = MakeScreen(parent, "Caught", 0.92f);
        MakeText(caughtScreen.transform, "CAUGHT!", 96,
                 new Color(0.95f, 0.35f, 0.30f),
                 new Vector2(0f, 0.72f), new Vector2(1f, 0.85f),
                 Vector2.zero, Vector2.zero);
        if (guardSprite != null)
        {
            var cg2 = MakeImage(caughtScreen.transform, "CaughtGuard", guardSprite,
                                Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                Vector2.zero, Vector2.zero);
            cg2.preserveAspect = true;
            cg2.rectTransform.sizeDelta = new Vector2(420f, 560f);
            cg2.rectTransform.anchoredPosition = new Vector2(0f, 600f);
        }
        caughtReason = MakeText(caughtScreen.transform, "", 46, Color.white,
                 new Vector2(0f, 0.62f), new Vector2(1f, 0.72f),
                 Vector2.zero, Vector2.zero);
        var contBtn = MakeButton(caughtScreen.transform,
                                 "CONTINUE (AD - SOON)", 0.46f, 0.555f, null,
                                 gold: false);
        contBtn.interactable = false;   // dummy ad service arrives later
        MakeButton(caughtScreen.transform, "RETRY", 0.345f, 0.44f,
                   () => StartLevel(currentLevel));
        MakeButton(caughtScreen.transform, "MENU", 0.23f, 0.32f,
                   ShowMenu, gold: false);
    }

    // ---------- screen flow ----------

    void SetScreen(GameScreen next)
    {
        screen = next;
        bool inGame = next == GameScreen.Playing || next == GameScreen.Paused ||
                      next == GameScreen.Complete || next == GameScreen.Caught;
        if (splashScreen != null) splashScreen.SetActive(next == GameScreen.Splash);
        if (menuScreen != null) menuScreen.SetActive(next == GameScreen.Menu);
        if (levelsScreen != null) levelsScreen.SetActive(next == GameScreen.Levels);
        if (settingsScreen != null) settingsScreen.SetActive(next == GameScreen.Settings);
        if (pauseScreen != null) pauseScreen.SetActive(next == GameScreen.Paused);
        if (completeScreen != null) completeScreen.SetActive(next == GameScreen.Complete);
        if (caughtScreen != null) caughtScreen.SetActive(next == GameScreen.Caught);
        if (hudBarObj != null) hudBarObj.SetActive(inGame);
        if (moonZoneObj != null) moonZoneObj.SetActive(inGame);
        if (pauseButtonObj != null) pauseButtonObj.SetActive(next == GameScreen.Playing);
    }

    // 3D level-1 prototype (visual comparison). 2D game stays intact:
    // hide its canvas/camera AND every 2D world object, disable its
    // Update, restore on exit. The 3D camera renders the whole scene,
    // so hiding only the canvas/camera left the 2D sprites (walls,
    // statues, gate, lanterns, pedestals, gem) drawn over the 3D scene.
    readonly List<GameObject> hiddenFor3D = new List<GameObject>();
    readonly List<bool> hiddenFor3DWasActive = new List<bool>();

    void Set2DWorldVisible(bool visible)
    {
        if (!visible)
        {
            hiddenFor3D.Clear();
            hiddenFor3DWasActive.Clear();
            // Everything that can draw in the 2D world right now: sprite,
            // mesh (floor/shadows/cones) and line (warning ring) renderers.
            // Collected before the 3D prototype creates any objects, so
            // nothing 3D is ever caught by this.
            var seen = new HashSet<GameObject>();
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                if (r == null || r.gameObject == null) continue;
                var top = r.transform.root.gameObject;
                if (!seen.Add(top)) continue;
                hiddenFor3D.Add(top);
                hiddenFor3DWasActive.Add(top.activeSelf);
                top.SetActive(false);
            }
            // Belt and braces: known 2D roots even if a renderer is missing.
            foreach (var go in levelObjects) HideFor3D(go);
            foreach (var go in courtyardObjects) HideFor3D(go);
            if (thief != null) HideFor3D(thief.gameObject);
            if (destMarker != null) HideFor3D(destMarker.gameObject);
            if (warningRing != null) HideFor3D(warningRing.gameObject);
            if (gemTransform != null) HideFor3D(gemTransform.gameObject);
            foreach (var g in guardStates)
            {
                if (g.body != null) HideFor3D(g.body.gameObject);
                if (g.cone != null) HideFor3D(g.cone.gameObject);
            }
        }
        else
        {
            for (int i = 0; i < hiddenFor3D.Count; i++)
                if (hiddenFor3D[i] != null)
                    hiddenFor3D[i].SetActive(hiddenFor3DWasActive[i]);
            hiddenFor3D.Clear();
            hiddenFor3DWasActive.Clear();
        }
    }

    void HideFor3D(GameObject go)
    {
        if (go == null) return;
        var top = go.transform.root.gameObject;
        if (hiddenFor3D.Contains(top)) return;
        hiddenFor3D.Add(top);
        hiddenFor3DWasActive.Add(top.activeSelf);
        top.SetActive(false);
    }

    void Start3DPrototype()
    {
        if (canvasGoRef != null) canvasGoRef.SetActive(false);
        if (cam != null) cam.enabled = false;
        Set2DWorldVisible(false);
        enabled = false;
        var go = new GameObject("ShadowThief3DPrototype");
        var proto = go.AddComponent<Game3D>();
        proto.onExitToMenu = () =>
        {
            Set2DWorldVisible(true);
            if (canvasGoRef != null) canvasGoRef.SetActive(true);
            if (cam != null) cam.enabled = true;
            enabled = true;
            ShowMenu();
        };
        proto.Init();
    }

    void ShowSplash() { splashTimer = 0f; SetScreen(GameScreen.Splash); }
    void ShowMenu() { ResetLevel(); SetScreen(GameScreen.Menu); }
    void ShowSettings() { RefreshSettings(); SetScreen(GameScreen.Settings); }

    void ShowLevels()
    {
        for (int i = 0; i < levelButtons.Count; i++)
        {
            int lvl = i + 1;
            bool unlocked = lvl <= unlockedLevel;
            levelButtons[i].interactable = unlocked;
            int stars = BestStars(lvl);
            levelButtonTexts[i].text = unlocked
                ? lvl + "\n" + new string('\u2605', stars) + new string('\u2606', 3 - stars)
                : lvl + "\nLOCKED";
            levelButtonTexts[i].fontSize = unlocked ? 48 : 34;
        }
        SetScreen(GameScreen.Levels);
    }

    void RefreshSettings()
    {
        if (musicToggleText != null)
            musicToggleText.text = "MUSIC: " + (musicOn ? "ON" : "OFF");
        if (soundToggleText != null)
            soundToggleText.text = "SOUND: " + (soundOn ? "ON" : "OFF");
    }

    void ToggleMusic()
    {
        musicOn = !musicOn;
        PlayerPrefs.SetInt("musicOn", musicOn ? 1 : 0);
        PlayerPrefs.Save();
        RefreshSettings();
    }

    void ToggleSound()
    {
        soundOn = !soundOn;
        PlayerPrefs.SetInt("soundOn", soundOn ? 1 : 0);
        PlayerPrefs.Save();
        ApplyAudioSettings();
        RefreshSettings();
    }

    void StartLevel(int lvl)
    {
        currentLevel = Mathf.Clamp(lvl, 1, TotalLevels);
        level = levels[currentLevel - 1];
        // Courtyard dressing differs on level 1 (user assets): rebuild it.
        foreach (var go in courtyardObjects) Destroy(go);
        courtyardObjects.Clear();
        buildingCourtyard = true;
        BuildCourtyard();
        buildingCourtyard = false;
        BuildLevelObjects();
        if (hintText != null) hintText.text = "Tap to move";
        ResetLevel();
        SetScreen(GameScreen.Playing);
    }

    void OnNextPressed()
    {
        if (currentLevel >= TotalLevels) ShowMenu();   // finished the game
        else StartLevel(currentLevel + 1);
    }

    void PauseGame()
    {
        if (screen != GameScreen.Playing) return;
        EndDrag();
        if (moonDragging) EndMoonDrag();
        SetScreen(GameScreen.Paused);   // Update() freezes gameplay + timers
    }

    void ResumeGame()
    {
        if (screen == GameScreen.Paused) SetScreen(GameScreen.Playing);
    }

    // ---------- gameplay ----------

    void ResetLevel()
    {
        thiefPos = level.startPos;
        destination = null;
        dragMoving = false;
        dragActive = false;
        dragFingerId = -1;
        moonAngle = level.moonStartAngle;
        exposureTimer = 0f;
        elapsed = 0f;
        moonMoves = 0;
        finished = false;
        moonDragging = false;
        moonFingerId = -2;
        foreach (var gs in guardStates)
        {
            gs.pos = gs.patrol.waypoints[0];
            gs.waypoint = 1 % gs.patrol.waypoints.Length;
            gs.waitTimer = 0f;
            gs.facing = (gs.patrol.waypoints[gs.waypoint] - gs.pos).normalized;
        }
        SyncGuards();
        UpdateShadows();
        SyncThief();
    }

    void UpdateShadows()
    {
        for (int i = 0; i < level.pillars.Length; i++)
        {
            shadowPolys[i] = ShadowMath.PillarShadowPolygon(
                level.pillars[i], level.pillarRadius, moonAngle, level.shadowLength);
            var iso = IsoPoly(shadowPolys[i]);
            // Edge glow: same polygon expanded slightly from its centroid.
            var c = Vector2.zero;
            foreach (var q in iso) c += q;
            c /= iso.Length;
            var edge = new Vector2[iso.Length];
            for (int k = 0; k < iso.Length; k++)
            {
                var outward = iso[k] - c;
                if (outward.sqrMagnitude > 0.0001f) outward.Normalize();
                edge[k] = iso[k] + outward * 0.085f;
            }
            if (i * 2 + 1 < shadowMeshes.Count)
            {
                SetPoly(shadowMeshes[i * 2], edge);
                SetPoly(shadowMeshes[i * 2 + 1], iso);
            }
        }
        UpdateMoonIcon();
    }

    void UpdateMoonIcon()
    {
        if (moonIcon == null) return;
        float t = Mathf.Clamp(moonAngle / 70f, -1f, 1f);
        moonIcon.anchoredPosition = new Vector2(t * 420f, 120f + 70f * (1f - t * t));
    }

    void SyncGuards()
    {
        foreach (var gs in guardStates)
        {
            if (gs.body == null) continue;
            float gbob = gs.waitTimer > 0f ? 0f
                : Mathf.Abs(Mathf.Sin(Time.time * 8f + gs.pos.x)) * 0.06f;
            var gp = Iso(gs.pos);
            gs.body.position = new Vector3(gp.x, gp.y + gbob, 0f);
            var gsr = gs.body.GetComponent<SpriteRenderer>();
            if (gsr != null)
            {
                gsr.sortingOrder = DepthOrder(gs.pos.y);
                if (Mathf.Abs(gs.facing.x) > 0.1f) gsr.flipX = gs.facing.x < 0f;
            }
            // Iso-projected torch fan: arc points computed in world space.
            if (gs.coneMesh != null)
            {
                const int seg = 10;
                var pts = new Vector2[seg + 2];
                pts[0] = gp + new Vector2(0f, 0.55f);
                float baseAng = Mathf.Atan2(gs.facing.y, gs.facing.x);
                float half = gs.patrol.torchAngle * 0.5f * Mathf.Deg2Rad;
                for (int k = 0; k <= seg; k++)
                {
                    float a = baseAng - half + 2f * half * k / seg;
                    var wp = gs.pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * gs.patrol.torchRange;
                    pts[k + 1] = Iso(wp);
                }
                SetPoly(gs.coneMesh, pts);
            }
        }
    }

    void UpdateGuards()
    {
        foreach (var gs in guardStates)
        {
            if (gs.waitTimer > 0f) { gs.waitTimer -= Time.deltaTime; continue; }
            Vector2 target = gs.patrol.waypoints[gs.waypoint];
            Vector2 to = target - gs.pos;
            float step = gs.patrol.speed * Time.deltaTime;
            if (to.magnitude <= step)
            {
                gs.pos = target;
                gs.waitTimer = gs.patrol.waitTime;
                gs.waypoint = (gs.waypoint + 1) % gs.patrol.waypoints.Length;
            }
            else
            {
                gs.facing = to.normalized;
                gs.pos += gs.facing * step;
            }
        }
        SyncGuards();
    }

    bool TorchCatchesThief()
    {
        foreach (var gs in guardStates)
        {
            Vector2 to = thiefPos - gs.pos;
            if (to.magnitude > gs.patrol.torchRange || to.magnitude < 0.0001f) continue;
            if (Vector2.Angle(gs.facing, to) > gs.patrol.torchAngle * 0.5f) continue;
            // Pillar blocks line of sight: segment-circle test.
            bool blocked = false;
            foreach (var pillar in level.pillars)
            {
                float t = Mathf.Clamp01(Vector2.Dot(pillar - gs.pos, to) / to.sqrMagnitude);
                Vector2 closest = gs.pos + to * t;
                if (Vector2.Distance(closest, pillar) < level.pillarRadius)
                { blocked = true; break; }
            }
            if (!blocked) return true;
        }
        return false;
    }

    bool IsSafe(Vector2 pos)
    {
        if (Vector2.Distance(pos, level.startPos) <= level.safeRadius) return true;
        if (Vector2.Distance(pos, level.gemPos) <= level.safeRadius) return true;
        for (int i = 0; i < shadowPolys.Length; i++)
            if (ShadowMath.PointInPolygon(pos, shadowPolys[i])) return true;
        return false;
    }

    void Update()
    {
        if (screen == GameScreen.Splash)
        {
            splashTimer += Time.deltaTime;
            if (splashTimer >= 1.6f) ShowMenu();
        }
        if (screen == GameScreen.Playing && !finished)
        {
            elapsed += Time.deltaTime;
            HandleDrag();
            MoveThief();
            UpdateGuards();
            CheckExposureAndWin();
        }
        if (moonGlow != null)
        {
            float pulse = 0.22f + 0.10f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3f));
            moonGlow.color = new Color(1f, 0.85f, 0.40f, pulse);
        }
        if (gemTransform != null && screen == GameScreen.Playing)
        {
            float pulse = gemBaseScale * (1f + 0.045f * Mathf.Sin(Time.time * 3.2f));
            gemTransform.localScale = Vector3.one * pulse;
        }
        UpdateHud();
        UpdateWarningRing();
    }

    // Modern drag gesture: touch anywhere on the playfield and drag;
    // the thief follows the finger (target offset above the fingertip so
    // the thief stays visible), stops on release. Drags that start on the
    // moon panel / HUD / slider never move the thief.
    void HandleDrag()
    {
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (moonDragging && touch.fingerId == moonFingerId)
                {
                    if (touch.phase == TouchPhase.Moved ||
                        touch.phase == TouchPhase.Stationary)
                        DragMoon(touch.position.x);
                    else if (touch.phase == TouchPhase.Ended ||
                             touch.phase == TouchPhase.Canceled)
                        EndMoonDrag();
                    continue;
                }
                if (touch.phase == TouchPhase.Began && InMoonZone(touch.position))
                {
                    if (!moonDragging) BeginMoonDrag(touch.position.x, touch.fingerId);
                    continue;
                }
                if (!dragMoving && touch.phase == TouchPhase.Began)
                {
                    if (IsOnUi(touch.position, touch.fingerId)) continue;
                    dragMoving = true;
                    dragActive = false;
                    dragStartPos = touch.position;
                    dragFingerId = touch.fingerId;
                    // No target on touch-down: a tap must not move the thief.
                }
                else if (dragMoving && touch.fingerId == dragFingerId)
                {
                    if (touch.phase == TouchPhase.Moved)
                    {
                        if (!dragActive &&
                            Vector2.Distance(touch.position, dragStartPos) >= DragThresholdPx)
                            dragActive = true;
                        if (dragActive) SetDragTarget(touch.position);
                    }
                    else if (touch.phase == TouchPhase.Ended ||
                             touch.phase == TouchPhase.Canceled)
                        EndDrag();
                }
            }
            return;
        }

        // Mouse fallback (editor / desktop testing).
        if (Input.GetMouseButtonDown(0) && InMoonZone(Input.mousePosition))
        {
            BeginMoonDrag(Input.mousePosition.x, -1);
        }
        else if (moonDragging && Input.GetMouseButton(0))
        {
            DragMoon(Input.mousePosition.x);
        }
        else if (moonDragging && Input.GetMouseButtonUp(0))
        {
            EndMoonDrag();
        }
        else if (Input.GetMouseButtonDown(0) && !IsOnUi(Input.mousePosition, -1))
        {
            dragMoving = true;
            dragActive = false;
            dragStartPos = Input.mousePosition;
            dragFingerId = -1;
        }
        else if (dragMoving && Input.GetMouseButton(0))
        {
            if (!dragActive &&
                Vector2.Distance(Input.mousePosition, dragStartPos) >= DragThresholdPx)
                dragActive = true;
            if (dragActive) SetDragTarget(Input.mousePosition);
        }
        else if (dragMoving && Input.GetMouseButtonUp(0))
        {
            EndDrag();
        }
    }

    bool InMoonZone(Vector2 screenPos)
    {
        return panelRect != null &&
               RectTransformUtility.RectangleContainsScreenPoint(panelRect, screenPos);
    }

    void BeginMoonDrag(float screenX, int fingerId)
    {
        moonDragging = true;
        moonFingerId = fingerId;
        moonDragStartX = screenX;
        moonDragStartAngle = moonAngle;
    }

    void DragMoon(float screenX)
    {
        // Full screen-width drag sweeps the whole -70..+70 range.
        float delta = (screenX - moonDragStartX) / Mathf.Max(1f, Screen.width) * 140f;
        moonAngle = Mathf.Clamp(moonDragStartAngle + delta,
                                level.moonMinAngle, level.moonMaxAngle);
        UpdateShadows();
    }

    void EndMoonDrag()
    {
        if (moonDragging && Mathf.Abs(moonAngle - moonDragStartAngle) > 0.5f)
            moonMoves++;
        moonDragging = false;
        moonFingerId = -2;
    }

    bool IsOnUi(Vector2 screenPos, int pointerId)
    {
        if (hudRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(hudRect, screenPos)) return true;
        if (EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject(pointerId)) return true;
        return false;
    }

    void SetDragTarget(Vector2 screenPos)
    {
        Vector3 scr = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 10f));
        // Offset above the fingertip (screen space), then inverse-iso so
        // drag direction on screen matches thief movement on screen.
        var world = InverseIso(new Vector2(scr.x, scr.y + 0.75f));
        var target = new Vector2(
            Mathf.Clamp(world.x, -level.playfieldHalf.x, level.playfieldHalf.x),
            Mathf.Clamp(world.y, -level.playfieldHalf.y, level.playfieldHalf.y));
        destination = target;
        var ip = Iso(target);
        destMarker.position = new Vector3(ip.x, ip.y, 0f);
        destMarker.gameObject.SetActive(true);
    }

    void EndDrag()
    {
        dragMoving = false;
        dragActive = false;
        dragFingerId = -1;
        destination = null;   // stop on release
        destMarker.gameObject.SetActive(false);
    }

    void MoveThief()
    {
        if (destination == null) return;
        Vector2 to = destination.Value - thiefPos;
        float step = level.moveSpeed * Time.deltaTime;
        if (to.magnitude <= Mathf.Max(step, 0.12f))
        {
            // Arrived (or within deadzone of the finger target): settle.
            // While dragging, keep the destination so small finger moves
            // resume movement smoothly; on release EndDrag clears it.
            if (!dragMoving)
            {
                destination = null;
                destMarker.gameObject.SetActive(false);
            }
            SyncThief();
            return;
        }
        else
        {
            thiefPos += to.normalized * step;
        }

        // Pillars block movement: push out, which slides the thief around them.
        foreach (var pillar in level.pillars)
        {
            Vector2 away = thiefPos - pillar;
            float minDist = level.pillarRadius + level.thiefRadius;
            if (away.magnitude < minDist && away.magnitude > 0.0001f)
                thiefPos = pillar + away.normalized * minDist;
        }
        thiefPos = new Vector2(
            Mathf.Clamp(thiefPos.x, -level.playfieldHalf.x, level.playfieldHalf.x),
            Mathf.Clamp(thiefPos.y, -level.playfieldHalf.y, level.playfieldHalf.y));
        SyncThief();
    }

    void SyncThief()
    {
        float bob = dragMoving ? Mathf.Abs(Mathf.Sin(Time.time * 10f)) * 0.07f : 0f;
        var ip = Iso(thiefPos);
        thief.position = new Vector3(ip.x, ip.y + bob, 0f);
        if (thiefRenderer != null) thiefRenderer.sortingOrder = DepthOrder(thiefPos.y);
        if (destination != null && Mathf.Abs(destination.Value.x - thiefPos.x) > 0.05f)
            thiefFacing = destination.Value.x > thiefPos.x ? 1f : -1f;
        if (thiefRenderer != null) thiefRenderer.flipX = thiefFacing < 0f;
    }

    void CheckExposureAndWin()
    {
        if (Vector2.Distance(thiefPos, level.gemPos) <= 0.55f)
        {
            finished = true;
            int stars = 1
                + (moonMoves <= level.starMoonMoves ? 1 : 0)
                + (elapsed <= level.starTimeSeconds ? 1 : 0);
            SaveWin(stars);
            if (completeStars != null)
                completeStars.text = new string('\u2605', stars) +
                                     new string('\u2606', 3 - stars);
            bool lastLevel = currentLevel >= TotalLevels;
            if (completeTitle != null)
                completeTitle.text = lastLevel ? "YOU STOLE THEM ALL!" : "LEVEL COMPLETE!";
            if (nextButtonText != null)
                nextButtonText.text = lastLevel ? "MENU" : "NEXT";
            if (completeStats != null)
                completeStats.text = (lastLevel
                    ? "All 10 gems stolen. Master thief!\n" : "")
                    + "Level " + currentLevel + " - " + level.levelTitle +
                    "   Time " + elapsed.ToString("0.0") + "s" +
                    "   Moon moves " + moonMoves;
            destMarker.gameObject.SetActive(false);
            SetScreen(GameScreen.Complete);
            return;
        }
        if (TorchCatchesThief())
        {
            finished = true;
            ShowCaught("The guard's torch found you!");
            return;
        }
        if (IsSafe(thiefPos))
        {
            exposureTimer = 0f;
        }
        else
        {
            exposureTimer += Time.deltaTime;
            if (exposureTimer > level.exposureLimit)
            {
                finished = true;
                ShowCaught("You stood in the light too long.");
            }
        }
    }

    void ShowCaught(string reason)
    {
        if (caughtReason != null) caughtReason.text = reason;
        destMarker.gameObject.SetActive(false);
        SetScreen(GameScreen.Caught);
    }

    void UpdateHud()
    {
        if (hudText == null) return;
        int stars = BestStars(currentLevel);
        hudText.text = "LEVEL " + currentLevel + "  " +
                       new string('\u2605', stars) + new string('\u2606', 3 - stars) +
                       "    STEAL THE GEM!";
        if (hintText != null)
            hintText.text = "Tap to move";
    }

    void UpdateWarningRing()
    {
        bool exposed = !finished && exposureTimer > 0f;
        warningRing.enabled = exposed;
        if (!exposed) return;
        float frac = Mathf.Clamp01(exposureTimer / level.exposureLimit);
        var color = Color.Lerp(Color.yellow, Color.red, frac);
        warningRing.startColor = color;
        warningRing.endColor = color;
        float radius = level.thiefRadius + 0.16f + 0.05f * Mathf.Sin(Time.time * 18f);
        for (int i = 0; i < warningRing.positionCount; i++)
        {
            float a = i / (float)warningRing.positionCount * Mathf.PI * 2f;
            var rp = Iso(thiefPos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            warningRing.SetPosition(i, new Vector3(rp.x, rp.y + 0.05f, 0f));
        }
    }
}
