using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shadow Thief - STEP 2: shadows + drag movement + guard + invisible moon drag.
/// Placeholder shapes, flat top-down, portrait. No shop / ads / art yet.
/// Core rule: thief is safe only inside a pillar shadow polygon (the same
/// polygon that is drawn) or on the start/gem platforms. In light for more
/// than LevelData.exposureLimit seconds = caught.
/// </summary>
public class Game : MonoBehaviour
{
    LevelData level;
    Camera cam;

    // World objects
    Transform thief;
    Transform guard;
    Transform torchCone;
    Transform destMarker;
    LineRenderer warningRing;
    readonly List<Transform> shadowQuads = new List<Transform>();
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
    Vector2 guardPos;
    Vector2 guardFacing = Vector2.right;
    int guardWaypoint;
    float guardWaitTimer;
    bool dragMoving;
    bool dragActive; // true only after finger moved past threshold (taps never move thief)
    Vector2 dragStartPos;
    const float DragThresholdPx = 28f;
    int dragFingerId = -1;

    // UI
    RectTransform moonIcon;
    Image moonGlow;
    Text hudText;
    RectTransform panelRect;
    RectTransform hudRect;
    GameObject overlay;
    Text overlayTitle;
    Text overlaySub;
    Text overlayButtonText;

    static readonly Color FloorColor = new Color(0.24f, 0.22f, 0.40f);
    static readonly Color ShadowColor = new Color(0.03f, 0.02f, 0.09f, 1f);
    static readonly Color PillarColor = new Color(0.62f, 0.60f, 0.72f);
    static readonly Color SafeColor = new Color(0.20f, 0.45f, 0.38f, 0.85f);
    static readonly Color ThiefColor = new Color(0.45f, 0.25f, 0.85f);
    static readonly Color GemColor = new Color(0.15f, 0.95f, 0.85f);
    static readonly Color GoldColor = new Color(0.95f, 0.75f, 0.25f);

    void Awake()
    {
        level = LevelData.CreateTestLevel();
        BuildCamera();
        BuildWorld();
        UpdateShadows();
        SyncThief();
        try { BuildUI(); }
        catch (System.Exception e) { Debug.LogException(e); }
        ResetLevel();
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
        // Fit playfield in middle ~75% of screen (HUD top, slider bottom).
        float halfH = Mathf.Max(6.9f, (level.playfieldHalf.x + 0.35f) / aspect);
        cam.orthographicSize = halfH;
        go.transform.position = new Vector3(0f, -0.09f * halfH, -10f);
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

        Shape("Floor", quadSprite, FloorColor, Vector2.zero,
              level.playfieldHalf * 2f, -10);
        // Safe platforms
        Shape("StartPlatform", circleSprite, SafeColor, level.startPos,
              Vector2.one * level.safeRadius * 2f, -4);
        Shape("GemPlatform", circleSprite, SafeColor, level.gemPos,
              Vector2.one * level.safeRadius * 2f, -4);
        // Gem (diamond = rotated square)
        var gem = Shape("Gem", quadSprite, GemColor, level.gemPos, Vector2.one * 0.62f, 1);
        gem.transform.rotation = Quaternion.Euler(0f, 0f, 45f);

        // Shadows: quad sprites exactly matching the collision polygon
        // (rectangle: width 2*pillarRadius, length shadowLength, rotated to
        // moon direction). SpriteRenderer rendering is guaranteed in builds,
        // unlike a MeshRenderer with Sprites/Default (culled/stripped).
        shadowPolys = new Vector2[level.pillars.Length][];
        for (int i = 0; i < level.pillars.Length; i++)
        {
            var q = Shape("Shadow" + i, quadSprite, ShadowColor, level.pillars[i],
                          new Vector2(level.pillarRadius * 2f, level.shadowLength), -5);
            shadowQuads.Add(q.transform);
        }

        // Pillars on top of their shadows
        for (int i = 0; i < level.pillars.Length; i++)
        {
            Shape("Pillar" + i, circleSprite, PillarColor, level.pillars[i],
                  Vector2.one * level.pillarRadius * 2f, 0);
            Shape("PillarTop" + i, circleSprite, new Color(0.78f, 0.76f, 0.88f),
                  level.pillars[i], Vector2.one * level.pillarRadius * 1.25f, 1);
        }

        destMarker = Shape("Destination", circleSprite,
                           new Color(1f, 1f, 1f, 0.55f), Vector2.zero,
                           Vector2.one * 0.22f, 2).transform;
        destMarker.gameObject.SetActive(false);

        thief = Shape("Thief", circleSprite, ThiefColor, level.startPos,
                      Vector2.one * level.thiefRadius * 2f, 3).transform;
        // Mask stripe so the thief reads as a character, not a dot
        var mask = Shape("ThiefMask", quadSprite, Color.black, Vector2.zero,
                         new Vector2(0.85f, 0.28f), 4);
        mask.transform.SetParent(thief, false);
        mask.transform.localPosition = new Vector3(0f, 0.25f, 0f);

        // Guard (red placeholder) + torch cone fan sprite. The cone sprite
        // is a 60-degree fan (apex at centre, pointing +Y); scaled to
        // 2*range and centred on the guard, rotated to facing.
        coneSprite = MakeConeSprite();
        torchCone = Shape("TorchCone", coneSprite,
                          new Color(1f, 0.85f, 0.35f, 0.30f), Vector2.zero,
                          Vector2.one * level.guardTorchRange * 2f, -3).transform;
        guard = Shape("Guard", circleSprite, new Color(0.85f, 0.20f, 0.20f),
                      level.guardWaypoints[0],
                      Vector2.one * level.guardRadius * 2f, 3).transform;
        var cap = Shape("GuardCap", quadSprite, new Color(0.55f, 0.08f, 0.08f),
                        Vector2.zero, new Vector2(0.95f, 0.32f), 4);
        cap.transform.SetParent(guard, false);
        cap.transform.localPosition = new Vector3(0f, 0.42f, 0f);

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
        hudRect = Rect(hudBar, new Vector2(0f, 1f), new Vector2(1f, 1f),
                       new Vector2(0f, -150f), Vector2.zero);
        var hudImg = hudBar.AddComponent<Image>();
        hudImg.sprite = quadSprite;
        hudImg.color = new Color(0.08f, 0.06f, 0.20f, 0.92f);
        hudImg.raycastTarget = false;
        hudText = MakeText(hudBar.transform, "Moves 0   Time 0.0s   Moon 0 deg", 44, Color.white,
                           new Vector2(0f, 0.5f), new Vector2(1f, 1f),
                           new Vector2(16f, 0f), new Vector2(-16f, 0f));
        MakeText(hudBar.transform, "Drag to move - stay in shadow!", 38,
                 new Color(0.85f, 0.82f, 1f),
                 new Vector2(0f, 0f), new Vector2(1f, 0.5f),
                 new Vector2(16f, 0f), new Vector2(-16f, 0f));

        // Invisible moon-drag zone: no visible slider bar/panel. Only a
        // faint dotted arc, a glowing crescent that travels along it, and
        // a hint. Dragging horizontally anywhere in this bottom zone
        // rotates the moon (handled in HandleDrag, not by a Slider).
        var panel = UIObject("MoonZone", canvasGo.transform);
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

        BuildOverlay(canvasGo.transform);
    }

    static void Stretch(RectTransform rt, float minX, float minY, float maxX, float maxY)
    {
        rt.anchorMin = new Vector2(minX, minY);
        rt.anchorMax = new Vector2(maxX, maxY);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void BuildOverlay(Transform parent)
    {
        overlay = UIObject("Overlay", parent);
        var img = overlay.AddComponent<Image>();
        img.sprite = quadSprite; img.color = new Color(0.05f, 0.04f, 0.14f, 0.88f);
        Stretch(img.rectTransform, 0f, 0f, 1f, 1f);

        overlayTitle = MakeText(overlay.transform, "", 96, GoldColor,
                                new Vector2(0f, 0.55f), new Vector2(1f, 0.75f),
                                Vector2.zero, Vector2.zero);
        overlaySub = MakeText(overlay.transform, "", 44, Color.white,
                              new Vector2(0f, 0.45f), new Vector2(1f, 0.55f),
                              Vector2.zero, Vector2.zero);

        var btnGo = UIObject("RetryButton", overlay.transform);
        var btnImg = btnGo.AddComponent<Image>();
        btnImg.sprite = quadSprite; btnImg.color = GoldColor; btnImg.raycastTarget = true;
        var brt = btnImg.rectTransform;
        brt.anchorMin = new Vector2(0.25f, 0.30f);
        brt.anchorMax = new Vector2(0.75f, 0.40f);
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        var btn = btnGo.AddComponent<Button>();
        btn.targetGraphic = btnImg;
        btn.onClick.AddListener(ResetLevel);
        overlayButtonText = MakeText(btnGo.transform, "RETRY", 56,
                                     new Color(0.15f, 0.10f, 0.02f),
                                     Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        overlay.SetActive(false);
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
        guardPos = level.guardWaypoints[0];
        guardWaypoint = 1 % level.guardWaypoints.Length;
        guardWaitTimer = 0f;
        guardFacing = (level.guardWaypoints[guardWaypoint] - guardPos).normalized;
        SyncGuard();
        if (overlay != null) overlay.SetActive(false);
        UpdateShadows();
        SyncThief();
    }

    void UpdateShadows()
    {
        Vector2 dir = ShadowMath.Direction(moonAngle);
        for (int i = 0; i < level.pillars.Length; i++)
        {
            shadowPolys[i] = ShadowMath.PillarShadowPolygon(
                level.pillars[i], level.pillarRadius, moonAngle, level.shadowLength);
            Vector2 mid = level.pillars[i] + dir * (level.shadowLength * 0.5f);
            shadowQuads[i].position = new Vector3(mid.x, mid.y, 0f);
            shadowQuads[i].rotation = Quaternion.Euler(0f, 0f, -moonAngle);
        }
        UpdateMoonIcon();
    }

    void UpdateMoonIcon()
    {
        if (moonIcon == null) return;
        float t = Mathf.Clamp(moonAngle / 70f, -1f, 1f);
        moonIcon.anchoredPosition = new Vector2(t * 420f, 120f + 70f * (1f - t * t));
    }

    void SyncGuard()
    {
        if (guard == null) return;
        guard.position = new Vector3(guardPos.x, guardPos.y, 0f);
        torchCone.position = new Vector3(guardPos.x, guardPos.y, 0f);
        float ang = Mathf.Atan2(guardFacing.x, guardFacing.y) * Mathf.Rad2Deg;
        torchCone.rotation = Quaternion.Euler(0f, 0f, -ang);
    }

    void UpdateGuard()
    {
        if (guardWaitTimer > 0f)
        {
            guardWaitTimer -= Time.deltaTime;
            SyncGuard();
            return;
        }
        Vector2 target = level.guardWaypoints[guardWaypoint];
        Vector2 to = target - guardPos;
        float step = level.guardSpeed * Time.deltaTime;
        if (to.magnitude <= step)
        {
            guardPos = target;
            guardWaitTimer = level.guardWaitTime;
            guardWaypoint = (guardWaypoint + 1) % level.guardWaypoints.Length;
        }
        else
        {
            guardFacing = to.normalized;
            guardPos += guardFacing * step;
        }
        SyncGuard();
    }

    bool TorchCatchesThief()
    {
        Vector2 to = thiefPos - guardPos;
        if (to.magnitude > level.guardTorchRange || to.magnitude < 0.0001f) return false;
        if (Vector2.Angle(guardFacing, to) > level.guardTorchAngle * 0.5f) return false;
        // Pillar blocks line of sight: segment-circle test.
        foreach (var pillar in level.pillars)
        {
            Vector2 ab = to;
            float t = Mathf.Clamp01(Vector2.Dot(pillar - guardPos, ab) / ab.sqrMagnitude);
            Vector2 closest = guardPos + ab * t;
            if (Vector2.Distance(closest, pillar) < level.pillarRadius) return false;
        }
        return true;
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
        if (!finished)
        {
            elapsed += Time.deltaTime;
            HandleDrag();
            MoveThief();
            UpdateGuard();
            CheckExposureAndWin();
        }
        if (moonGlow != null)
        {
            float pulse = 0.22f + 0.10f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3f));
            moonGlow.color = new Color(1f, 0.85f, 0.40f, pulse);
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
        Vector3 world = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 10f));
        // Offset above the fingertip so the thief is not hidden under it.
        var target = new Vector2(
            Mathf.Clamp(world.x, -level.playfieldHalf.x, level.playfieldHalf.x),
            Mathf.Clamp(world.y + 0.9f, -level.playfieldHalf.y, level.playfieldHalf.y));
        destination = target;
        destMarker.position = new Vector3(target.x, target.y, 0f);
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
        thief.position = new Vector3(thiefPos.x, thiefPos.y, 0f);
    }

    void CheckExposureAndWin()
    {
        if (Vector2.Distance(thiefPos, level.gemPos) <= 0.55f)
        {
            finished = true;
            ShowOverlay("GEM STOLEN!",
                        "Time " + elapsed.ToString("0.0") + "s   Moon moves " + moonMoves,
                        "PLAY AGAIN");
            return;
        }
        if (TorchCatchesThief())
        {
            finished = true;
            ShowOverlay("CAUGHT!",
                        "The guard's torch found you!",
                        "RETRY");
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
                ShowOverlay("CAUGHT!",
                            "You stood in the light too long.",
                            "RETRY");
            }
        }
    }

    void ShowOverlay(string title, string sub, string button)
    {
        if (overlay == null) return;
        overlayTitle.text = title;
        overlaySub.text = sub;
        overlayButtonText.text = button;
        overlay.SetActive(true);
        destMarker.gameObject.SetActive(false);
    }

    void UpdateHud()
    {
        if (hudText == null) return;
        hudText.text = "Moves " + moonMoves +
                       "    Time " + elapsed.ToString("0.0") + "s" +
                       "    Moon " + Mathf.RoundToInt(moonAngle) + " deg";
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
            warningRing.SetPosition(i, new Vector3(
                thiefPos.x + Mathf.Cos(a) * radius,
                thiefPos.y + Mathf.Sin(a) * radius, 0f));
        }
    }
}
