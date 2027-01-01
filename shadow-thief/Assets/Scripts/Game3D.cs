using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Rendering;

/// <summary>
/// Shadow Thief 3D PROTOTYPE (level 1 only, for visual comparison).
/// Real 3D isometric courtyard built from low-poly primitives; gameplay
/// logic is IDENTICAL to the 2D game: same LevelData level 1, same
/// ShadowMath polygons (drawn as dark quads with a bright purple edge on
/// the floor, and used for the safe test), drag-only movement (raycast
/// to the ground plane, 28px threshold so taps do nothing), invisible
/// crescent moon drag rotating shadows -70..+70, 0.5s exposure, win at
/// the gem. The 2D game is untouched and reachable via MENU (2D).
/// World mapping: 2D (x, y) -> 3D (x, 0, y). Pillar collision radius and
/// shadow width match the visible pillar base.
/// </summary>
public class Game3D : MonoBehaviour
{
    public Action onExitToMenu;

    LevelData level;
    Camera cam;
    GameObject root;
    GameObject canvasGo;
    Light moonLight;
    readonly List<Light> lanternLights = new List<Light>();

    // Gameplay state (mirrors Game.cs)
    Vector2 thiefPos;
    Vector2? destination;
    float moonAngle;
    float exposureTimer;
    float elapsed;
    int moonMoves;
    bool finished;
    bool paused;
    Vector2[][] shadowPolys;

    bool dragMoving, dragActive;
    Vector2 dragStartPos;
    int dragFingerId = -1;
    bool moonDragging;
    int moonFingerId = -2;
    float moonDragStartAngle, moonDragStartX;
    const float DragThresholdPx = 28f;

    // 3D objects
    Transform thiefRoot, thiefBody, armL, armR, legL, legR, hoodTip;
    float walkPhase;
    float facingYaw = -160f;   // face toward camera at idle (see MoveThief)
    Transform gemObj;
    readonly List<Mesh> shadowMeshes = new List<Mesh>();
    MeshRenderer warningRing;
    Material warningMat;

    // UI
    Text hudText, hintText, overlayTitle, overlayBody;
    RectTransform moonIcon;
    GameObject overlay;

    static readonly Color Gold = new Color(0.95f, 0.75f, 0.25f);
    Material baseMat;

    public void Init()
    {
        level = LevelData.CreateLevels()[0];
        // Step-1 3D test layout: six pillars in two staggered columns.
        // BFS-verified (grid 0.06, pillar collision included) to have a
        // continuous pure-shadow route start -> gem at moon angle +30
        // with shadowLength 5.5 and shadows starting at the pillar base.
        level.pillars = new Vector2[]
        {
            new Vector2(-0.85f, -3.8f), new Vector2(0.85f, -2.28f),
            new Vector2(-0.85f, -0.76f), new Vector2(0.85f, 0.76f),
            new Vector2(-0.85f, 2.28f), new Vector2(0.85f, 3.8f)
        };
        level.shadowLength = 5.5f;
        var loaded = Resources.Load<Material>("Mat3D");
        baseMat = loaded != null ? new Material(loaded)
                                 : new Material(Shader.Find("Standard"));
        root = new GameObject("ShadowThief3D");
        BuildCameraAndLights();
        BuildCourtyard();
        BuildPillarsAndShadows();
        BuildGemPlatform();
        BuildThief();
        BuildWarningRing();
        try { BuildUI(); }
        catch (Exception e) { Debug.LogException(e); }
        ResetPrototype();
    }

    void OnDestroy()
    {
        RenderSettings.fog = false;
        if (root != null) Destroy(root);
        if (canvasGo != null) Destroy(canvasGo);
    }

    void OnApplicationPause(bool p) { if (p && !finished) SetPaused(true); }
    void OnApplicationFocus(bool f) { if (!f && !finished) SetPaused(true); }

    // ---------- materials / primitives ----------

    Material Mat(Color c, float emission = 0f)
    {
        var m = new Material(baseMat);
        m.color = c;
        m.SetFloat("_Glossiness", 0.15f);
        if (emission > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emission);
        }
        return m;
    }

    GameObject Prim(PrimitiveType type, string name, Transform parent,
                    Vector3 pos, Vector3 scale, Material mat,
                    Vector3 euler = default(Vector3))
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.GetComponent<MeshRenderer>().material = mat;
        return go;
    }

    GameObject Box(string n, Transform p, Vector3 pos, Vector3 scale, Material m,
                   Vector3 e = default(Vector3))
    { return Prim(PrimitiveType.Cube, n, p, pos, scale, m, e); }

    // Cylinder primitive: radius 0.5, height 2 -> scale = (diameter, h/2, diameter)
    GameObject Cyl(string n, Transform p, Vector3 pos, float diameter, float height,
                   Material m, Vector3 e = default(Vector3))
    { return Prim(PrimitiveType.Cylinder, n, p, pos,
                  new Vector3(diameter, height / 2f, diameter), m, e); }

    GameObject Sph(string n, Transform p, Vector3 pos, Vector3 scale, Material m)
    { return Prim(PrimitiveType.Sphere, n, p, pos, scale, m); }

    GameObject Caps(string n, Transform p, Vector3 pos, float diameter, float height,
                    Material m, Vector3 e = default(Vector3))
    { return Prim(PrimitiveType.Capsule, n, p, pos,
                  new Vector3(diameter, height / 2f, diameter), m, e); }

    GameObject Cone(string n, Transform p, Vector3 pos, float radius, float height,
                    Material m, int seg = 12)
    {
        var go = new GameObject(n);
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        var verts = new List<Vector3> { new Vector3(0f, height, 0f) };
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            verts.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            tris.Add(0); tris.Add(1 + (i + 1) % seg); tris.Add(1 + i);
        }
        Mesh mesh = new Mesh(); mesh.vertices = verts.ToArray(); mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>().material = m;
        return go;
    }

    void Tube(string n, Transform p, Vector3 a, Vector3 b, float radius, Material m)
    {
        var dir = b - a;
        var go = Cyl(n, p, (a + b) / 2f, radius * 2f, dir.magnitude, m);
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
    }

    static Vector3 W(Vector2 v, float y = 0f) { return new Vector3(v.x, y, v.y); }

    // ---------- scene ----------

    void BuildCameraAndLights()
    {
        var go = new GameObject("Camera3D");
        go.transform.SetParent(root.transform, false);
        cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.09f, 0.22f);
        cam.orthographic = true;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 90f;
        // Slight-yaw isometric. FitCamera() below sizes the orthographic
        // frustum from the actual courtyard bounds and the panel heights,
        // so the whole courtyard sits between the top and bottom panels
        // on any aspect / safe area.
        go.transform.position = new Vector3(-2.4f, 17.5f, -12.5f);
        go.transform.LookAt(new Vector3(0f, 0f, 0.1f));
        cam.depth = 5f;
        FitCamera();

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.10f, 0.13f, 0.28f);
        RenderSettings.fogDensity = 0.0035f;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.58f, 0.64f, 0.92f);

        var moonGo = new GameObject("Moonlight");
        moonGo.transform.SetParent(root.transform, false);
        moonLight = moonGo.AddComponent<Light>();
        moonLight.type = LightType.Directional;
        moonLight.color = new Color(0.78f, 0.84f, 1f);
        moonLight.intensity = 1.45f;
        moonLight.shadows = LightShadows.None;
        UpdateMoonLight();
    }

    // Orthographic fit: project the courtyard bounds (walls + facade top)
    // into camera space; size so width fits the screen and height fits
    // between the top panel (~150/1920) and moon panel (~300/1920),
    // then shift the view so the courtyard centres in that free band.
    void FitCamera()
    {
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        var safe = Screen.safeArea;
        float topFrac = 150f / 1920f + (1f - safe.yMax / Mathf.Max(1, Screen.height));
        float botFrac = 300f / 1920f + safe.yMin / Mathf.Max(1, Screen.height);
        float availH = Mathf.Max(0.4f, 1f - topFrac - botFrac);
        float ex = 0f, ey = 0f;
        foreach (float x in new float[] { -3.9f, 3.9f })
        foreach (float y in new[] { 0f, 4.3f })
        foreach (float z in new float[] { -6.7f, 7.3f })
        {
            var local = cam.transform.InverseTransformPoint(new Vector3(x, y, z));
            ex = Mathf.Max(ex, Mathf.Abs(local.x));
            ey = Mathf.Max(ey, Mathf.Abs(local.y));
        }
        float size = Mathf.Max(ex / Mathf.Max(0.3f, aspect), ey / availH) * 1.04f;
        cam.orthographicSize = size;
        // Centre of the free band is above screen centre; shift camera and
        // target down the camera-up axis so the courtyard moves up into it.
        float bandCentre = botFrac + availH / 2f;          // fraction from bottom
        float shift = (bandCentre - 0.5f) * 2f * size;
        cam.transform.position -= cam.transform.up * shift;
    }

    void UpdateMoonLight()
    {
        if (moonLight == null) return;
        moonLight.transform.rotation =
            Quaternion.Euler(55f, 180f + moonAngle, 0f);
    }

    void BuildCourtyard()
    {
        var t = root.transform;
        var stone = Mat(new Color(0.42f, 0.44f, 0.56f));
        var stoneDark = Mat(new Color(0.32f, 0.33f, 0.45f));
        var goldTrim = Mat(new Color(0.72f, 0.55f, 0.22f), 0.15f);
        // Surrounding ground.
        Box("OuterGround", t, new Vector3(0f, -0.34f, 0f),
            new Vector3(42f, 0.3f, 42f), Mat(new Color(0.11f, 0.12f, 0.22f)));
        // Large stone slabs (real 3D tiles with grout gaps, alternating tone).
        Material[] slabMats = new Material[]
        {
            Mat(new Color(0.52f, 0.55f, 0.72f)),
            Mat(new Color(0.46f, 0.49f, 0.67f)),
            Mat(new Color(0.57f, 0.58f, 0.75f))
        };
        for (int ix = 0; ix < 6; ix++)
        for (int iz = 0; iz < 12; iz++)
        {
            float x = -2.75f + ix * 1.1f;
            float z = -5.775f + iz * 1.05f;
            Box("Slab", t, new Vector3(x, -0.05f, z),
                new Vector3(1.04f, 0.1f, 0.99f), slabMats[(ix + iz) % 3]);
        }
        Box("BorderL", t, new Vector3(-3.36f, 0.02f, 0f), new Vector3(0.12f, 0.14f, 12.7f), goldTrim);
        Box("BorderR", t, new Vector3(3.36f, 0.02f, 0f), new Vector3(0.12f, 0.14f, 12.7f), goldTrim);
        Box("BorderB", t, new Vector3(0f, 0.02f, -6.36f), new Vector3(6.85f, 0.14f, 0.12f), goldTrim);
        Box("BorderT", t, new Vector3(0f, 0.02f, 6.36f), new Vector3(6.85f, 0.14f, 0.12f), goldTrim);

        // Continuous boundary walls, no gaps: sides, back, front (gate
        // closes the front-centre opening). Brick courses = thin inset
        // strips; caps and pyramid-capped posts at intervals.
        BuildWall(t, new Vector3(-3.62f, 0f, 0f), 13.1f, true);
        BuildWall(t, new Vector3(3.62f, 0f, 0f), 13.1f, true);
        BuildWall(t, new Vector3(0f, 0f, 6.62f), 7.7f, false);
        BuildWall(t, new Vector3(-2.42f, 0f, -6.62f), 2.85f, false);
        BuildWall(t, new Vector3(2.42f, 0f, -6.62f), 2.85f, false);
        BuildGate(t, new Vector2(0f, -6.62f));

        // Museum facade behind the back wall: body, pediment, roof,
        // arched lit windows, fluted columns.
        var facade = new GameObject("MuseumFacade");
        facade.transform.SetParent(t, false);
        facade.transform.position = new Vector3(0f, 0f, 7.25f);
        Box("FacadeBody", facade.transform, new Vector3(0f, 1.8f, 0f),
            new Vector3(8.4f, 3.6f, 0.7f), Mat(new Color(0.36f, 0.37f, 0.50f)));
        Box("FacadeTrim", facade.transform, new Vector3(0f, 3.28f, -0.38f),
            new Vector3(8.5f, 0.18f, 0.12f), goldTrim);
        // One unified building: entablature across the full width, a
        // single centred triangular pediment and one continuous roof
        // slab behind it (no split / floating roof pieces).
        Box("Entablature", facade.transform, new Vector3(0f, 3.62f, -0.1f),
            new Vector3(8.7f, 0.34f, 1.05f), stone);
        Box("RoofSlab", facade.transform, new Vector3(0f, 3.92f, 0.28f),
            new Vector3(8.7f, 0.24f, 1.7f), Mat(new Color(0.42f, 0.24f, 0.30f)));
        var ped = Cone("Pediment", facade.transform, new Vector3(0f, 3.79f, -0.55f),
             1.35f, 0.85f, stone, 4);
        ped.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        ped.transform.localScale = new Vector3(2.15f, 1f, 0.30f);
        Sph("PedimentMedallion", facade.transform, new Vector3(0f, 3.98f, -0.78f),
            new Vector3(0.42f, 0.42f, 0.12f), goldTrim);
        var winMat = Mat(new Color(1f, 0.78f, 0.40f), 1.5f);
        foreach (float wx in new float[] { -3.2f, -1.7f, 1.7f, 3.2f })
        {
            Box("Window", facade.transform, new Vector3(wx, 1.95f, -0.38f),
                new Vector3(0.62f, 1.2f, 0.08f), winMat);
            Cyl("WindowArch", facade.transform, new Vector3(wx, 2.55f, -0.38f),
                0.62f, 0.08f, winMat, new Vector3(90f, 0f, 0f));
            Box("WindowSill", facade.transform, new Vector3(wx, 1.3f, -0.42f),
                new Vector3(0.8f, 0.1f, 0.16f), stoneDark);
        }
        foreach (float cx in new float[] { -2.45f, 2.45f })
            BuildPillarVisual(t, new Vector2(cx, 6.0f), 2.75f, decorative: true);

        // Archway in the back-left, built from posts + lintel + arch trim.
        var arch = new GameObject("Archway");
        arch.transform.SetParent(t, false);
        arch.transform.position = new Vector3(-2.35f, 0f, 6.05f);
        foreach (float ax in new float[] { -0.62f, 0.62f })
        {
            Box("ArchPost", arch.transform, new Vector3(ax, 1.05f, 0f),
                new Vector3(0.42f, 2.1f, 0.42f), stone);
            Box("ArchPostCap", arch.transform, new Vector3(ax, 2.18f, 0f),
                new Vector3(0.56f, 0.16f, 0.56f), stoneDark);
        }
        Box("ArchLintel", arch.transform, new Vector3(0f, 2.42f, 0f),
            new Vector3(1.85f, 0.34f, 0.5f), stone);
        for (int i = 0; i <= 8; i++)
        {
            float a = i * Mathf.PI / 8f;
            Box("ArchTrim", arch.transform,
                new Vector3(Mathf.Cos(a) * 0.62f, 1.62f + Mathf.Sin(a) * 0.62f, -0.24f),
                new Vector3(0.2f, 0.2f, 0.1f), goldTrim,
                new Vector3(0f, 0f, a * Mathf.Rad2Deg));
        }

        // Statues flanking the gem end; cypresses in corners.
        BuildStatue(t, new Vector2(-2.62f, 5.35f));
        BuildStatue(t, new Vector2(2.62f, 5.35f));
        BuildTree(t, new Vector2(-2.78f, -5.55f));
        BuildTree(t, new Vector2(2.78f, -5.55f));
        BuildTree(t, new Vector2(-2.82f, 3.4f));
        BuildTree(t, new Vector2(2.82f, 3.4f));

        // Lanterns MOUNTED on the inner side walls (bracket into the wall).
        float[] lz = { -4.4f, -1.5f, 1.4f, 4.3f };
        for (int i = 0; i < lz.Length; i++)
        {
            BuildWallLantern(t, -1f, lz[i], true);
            BuildWallLantern(t, 1f, lz[i], true);
        }
    }

    void BuildWall(Transform parent, Vector3 centre, float length, bool alongZ)
    {
        var wallMat = Mat(new Color(0.40f, 0.41f, 0.53f));
        var capMat = Mat(new Color(0.30f, 0.31f, 0.43f));
        var g = new GameObject("Wall");
        g.transform.SetParent(parent, false);
        g.transform.position = centre;
        var size = alongZ ? new Vector3(0.42f, 1.15f, length)
                          : new Vector3(length, 1.15f, 0.42f);
        Box("WallBody", g.transform, new Vector3(0f, 0.575f, 0f), size, wallMat);
        var capSize = alongZ ? new Vector3(0.58f, 0.15f, length)
                             : new Vector3(length, 0.15f, 0.58f);
        Box("WallCap", g.transform, new Vector3(0f, 1.22f, 0f), capSize, capMat);
        // Brick course lines.
        for (int i = 1; i <= 3; i++)
        {
            var cs = alongZ ? new Vector3(0.44f, 0.045f, length)
                            : new Vector3(length, 0.045f, 0.44f);
            Box("BrickCourse", g.transform, new Vector3(0f, i * 0.29f, 0f), cs, capMat);
        }
        int posts = Mathf.Max(2, Mathf.RoundToInt(length / 3.1f) + 1);
        for (int i = 0; i < posts; i++)
        {
            float off = -length / 2f + length * i / (posts - 1);
            var pp = alongZ ? new Vector3(0f, 0f, off) : new Vector3(off, 0f, 0f);
            Box("WallPost", g.transform, pp + new Vector3(0f, 0.78f, 0f),
                new Vector3(0.6f, 1.56f, 0.6f), capMat);
            Cone("PostCap", g.transform, pp + new Vector3(0f, 1.56f, 0f),
                 0.46f, 0.34f, wallMat, 4).transform.rotation =
                 Quaternion.Euler(0f, 45f, 0f);
        }
    }

    void BuildGate(Transform parent, Vector2 pos)
    {
        var stone = Mat(new Color(0.46f, 0.47f, 0.58f));
        var iron = Mat(new Color(0.13f, 0.13f, 0.18f));
        var g = new GameObject("IronGate");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        foreach (float px in new float[] { -1.02f, 1.02f })
        {
            Box("GatePost", g.transform, new Vector3(px, 0.95f, 0f),
                new Vector3(0.46f, 1.9f, 0.46f), stone);
            Box("GatePostCap", g.transform, new Vector3(px, 1.98f, 0f),
                new Vector3(0.6f, 0.16f, 0.6f), Mat(new Color(0.32f, 0.33f, 0.45f)));
            Cone("GateFinial", g.transform, new Vector3(px, 2.06f, 0f),
                 0.3f, 0.34f, stone, 4).transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        }
        // Two leaves: vertical bars with spike tips, rails, scroll circles.
        for (int leaf = -1; leaf <= 1; leaf += 2)
        {
            float x0 = leaf < 0 ? -0.79f : 0.04f;
            for (int i = 0; i < 6; i++)
            {
                float x = x0 + i * 0.15f;
                float h = 1.45f + 0.28f * Mathf.Sin(i / 5f * Mathf.PI * 0.5f +
                        (leaf < 0 ? 0f : Mathf.PI * 0.5f));
                Cyl("GateBar", g.transform, new Vector3(x, h / 2f + 0.12f, 0f),
                    0.045f, h, iron);
                Cone("GateSpike", g.transform, new Vector3(x, h + 0.12f, 0f),
                     0.055f, 0.2f, iron, 6);
            }
            foreach (float ry in new float[] { 0.35f, 1.05f })
                Box("GateRail", g.transform,
                    new Vector3(x0 + 0.375f, ry, 0f),
                    new Vector3(0.82f, 0.07f, 0.06f), iron);
            // Scroll ring.
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                Sph("GateScroll", g.transform,
                    new Vector3(x0 + 0.375f + Mathf.Cos(a) * 0.17f,
                                0.72f + Mathf.Sin(a) * 0.17f, 0f),
                    Vector3.one * 0.055f, iron);
            }
        }
        Box("GateLock", g.transform, new Vector3(0f, 0.95f, -0.05f),
            new Vector3(0.2f, 0.28f, 0.1f), Mat(new Color(0.72f, 0.55f, 0.22f), 0.3f));
    }

    void BuildStatue(Transform parent, Vector2 pos)
    {
        var stone = Mat(new Color(0.56f, 0.57f, 0.65f));
        var stoneDark = Mat(new Color(0.44f, 0.45f, 0.55f));
        var g = new GameObject("Statue");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        g.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // face camera
        Box("StatueBase", g.transform, new Vector3(0f, 0.09f, 0f),
            new Vector3(0.78f, 0.18f, 0.78f), stoneDark);
        Box("StatuePedestal", g.transform, new Vector3(0f, 0.48f, 0f),
            new Vector3(0.58f, 0.6f, 0.58f), stone);
        Box("StatuePlinth", g.transform, new Vector3(0f, 0.83f, 0f),
            new Vector3(0.7f, 0.12f, 0.7f), stoneDark);
        // Classical robed figure: ONE long tapered robe (lathe-like cone,
        // wide hem to narrow waist), chest, shoulders, drape folds, sash,
        // arms holding a scroll, small head with hair - no stacked balls.
        Cone("Robe", g.transform, new Vector3(0f, 0.88f, 0f), 0.37f, 1.28f, stone, 16);
        Cyl("Waist", g.transform, new Vector3(0f, 2.02f, 0f), 0.34f, 0.18f, stoneDark);
        Sph("Chest", g.transform, new Vector3(0f, 2.22f, 0f),
            new Vector3(0.46f, 0.52f, 0.34f), stone);
        Sph("Shoulders", g.transform, new Vector3(0f, 2.42f, 0f),
            new Vector3(0.58f, 0.26f, 0.32f), stone);
        // Vertical drape folds on the robe front.
        for (int i = -2; i <= 2; i++)
        {
            var fold = Box("DrapeFold", g.transform,
                new Vector3(i * 0.13f, 1.42f, 0.24f - Mathf.Abs(i) * 0.045f),
                new Vector3(0.045f, 1.05f, 0.05f), stoneDark);
            fold.transform.rotation = Quaternion.Euler(6f, 0f, i * 5f);
        }
        var sash = Box("Sash", g.transform, new Vector3(0f, 2.26f, 0.19f),
                       new Vector3(0.5f, 0.13f, 0.07f), stoneDark);
        sash.transform.rotation = Quaternion.Euler(0f, 0f, 30f);
        Tube("ArmL", g.transform, new Vector3(-0.27f, 2.42f, 0.04f),
             new Vector3(-0.12f, 2.02f, 0.30f), 0.07f, stone);
        Tube("ArmR", g.transform, new Vector3(0.27f, 2.42f, 0.04f),
             new Vector3(0.12f, 2.02f, 0.30f), 0.07f, stone);
        Sph("HandL", g.transform, new Vector3(-0.12f, 2.02f, 0.31f), Vector3.one * 0.11f, stone);
        Sph("HandR", g.transform, new Vector3(0.12f, 2.02f, 0.31f), Vector3.one * 0.11f, stone);
        Cyl("Scroll", g.transform, new Vector3(0f, 2.04f, 0.32f),
            0.10f, 0.36f, stoneDark, new Vector3(0f, 0f, 90f));
        Cyl("Neck", g.transform, new Vector3(0f, 2.56f, 0f), 0.14f, 0.16f, stone);
        Sph("Head", g.transform, new Vector3(0f, 2.78f, 0.02f),
            new Vector3(0.27f, 0.34f, 0.29f), stone);
        Sph("Hair", g.transform, new Vector3(0f, 2.90f, -0.05f),
            new Vector3(0.30f, 0.24f, 0.30f), stoneDark);
        Sph("HairBun", g.transform, new Vector3(0f, 2.98f, -0.14f),
            Vector3.one * 0.15f, stoneDark);
        Box("Feet", g.transform, new Vector3(0f, 0.92f, 0.30f),
            new Vector3(0.34f, 0.08f, 0.22f), stoneDark);
    }

    // Lantern mounted on a side wall: wall plate + bracket arm into the
    // courtyard, framed glass box, pyramid cap, warm point light.
    void BuildWallLantern(Transform parent, float side, float z, bool realLight)
    {
        var iron = Mat(new Color(0.15f, 0.14f, 0.19f));
        var glass = Mat(new Color(1f, 0.72f, 0.30f), 3.4f);
        var g = new GameObject("WallLantern");
        g.transform.SetParent(parent, false);
        float wallX = side * 3.41f;                 // inner wall face
        float lampX = side * 3.02f;
        Box("WallPlate", g.transform, new Vector3(wallX, 1.62f, z),
            new Vector3(0.08f, 0.62f, 0.3f), iron);
        Tube("Bracket", g.transform, new Vector3(wallX, 1.92f, z),
             new Vector3(lampX, 1.92f, z), 0.035f, iron);
        Tube("Brace", g.transform, new Vector3(wallX, 1.5f, z),
             new Vector3(lampX, 1.88f, z), 0.025f, iron);
        Cyl("Hanger", g.transform, new Vector3(lampX, 1.86f, z), 0.04f, 0.14f, iron);
        Cone("LampCap", g.transform, new Vector3(lampX, 1.66f, z),
             0.3f, 0.24f, iron, 4).transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        Box("LampGlass", g.transform, new Vector3(lampX, 1.42f, z),
            new Vector3(0.34f, 0.46f, 0.34f), glass);
        foreach (float dx in new float[] { -0.17f, 0.17f })
        foreach (float dz in new float[] { -0.17f, 0.17f })
            Box("LampFrame", g.transform, new Vector3(lampX + dx, 1.42f, z + dz),
                new Vector3(0.05f, 0.5f, 0.05f), iron);
        Box("LampBase", g.transform, new Vector3(lampX, 1.16f, z),
            new Vector3(0.4f, 0.07f, 0.4f), iron);
        if (realLight)
        {
            var lgo = new GameObject("LanternLight");
            lgo.transform.SetParent(g.transform, false);
            lgo.transform.localPosition = new Vector3(lampX, 1.45f, z);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.38f);
            l.intensity = 1.7f;
            l.range = 5.5f;
            l.shadows = LightShadows.None;
            lanternLights.Add(l);
        }
    }

    void BuildTree(Transform parent, Vector2 pos)
    {
        var g = new GameObject("Cypress");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        var pot = Mat(new Color(0.56f, 0.32f, 0.20f));
        Cyl("PotRim", g.transform, new Vector3(0f, 0.5f, 0f), 0.66f, 0.14f, pot);
        Cone("PotBody", g.transform, new Vector3(0f, 0.52f, 0f), 0.3f, 0.5f, pot, 12)
            .transform.rotation = Quaternion.Euler(180f, 0f, 0f);
        Cyl("Soil", g.transform, new Vector3(0f, 0.55f, 0f), 0.56f, 0.06f,
            Mat(new Color(0.16f, 0.12f, 0.09f)));
        Cyl("Trunk", g.transform, new Vector3(0f, 0.68f, 0f), 0.1f, 0.3f,
            Mat(new Color(0.32f, 0.22f, 0.14f)));
        // Layered cypress foliage: stacked cones, widest at the bottom.
        Material[] greens = new Material[]
        {
            Mat(new Color(0.14f, 0.33f, 0.17f)),
            Mat(new Color(0.17f, 0.38f, 0.19f)),
            Mat(new Color(0.20f, 0.43f, 0.21f))
        };
        Cone("Foliage1", g.transform, new Vector3(0f, 0.72f, 0f), 0.42f, 0.95f, greens[0], 10);
        Cone("Foliage2", g.transform, new Vector3(0f, 1.28f, 0f), 0.34f, 0.9f, greens[1], 10);
        Cone("Foliage3", g.transform, new Vector3(0f, 1.82f, 0f), 0.24f, 0.85f, greens[2], 10);
        Cone("FoliageTip", g.transform, new Vector3(0f, 2.32f, 0f), 0.13f, 0.55f, greens[2], 8);
    }

    // Fluted pillar, real 3D: stepped square base (width = collision
    // diameter, so collision/shadow match the visible base), torus-like
    // rings, shaft with 12 flute ribs, echinus + abacus capital, gold trim.
    void BuildPillarVisual(Transform parent, Vector2 pos, float height,
                           bool decorative = false)
    {
        var stone = Mat(new Color(0.63f, 0.63f, 0.71f));
        var stoneDark = Mat(new Color(0.48f, 0.49f, 0.60f));
        var goldM = Mat(new Color(0.78f, 0.60f, 0.26f), 0.25f);
        var g = new GameObject(decorative ? "FacadeColumn" : "Pillar");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        float baseW = decorative ? 0.8f : level.pillarRadius * 2f;
        Box("BaseStep", g.transform, new Vector3(0f, 0.07f, 0f),
            new Vector3(baseW, 0.14f, baseW), stoneDark);
        Box("BaseBlock", g.transform, new Vector3(0f, 0.25f, 0f),
            new Vector3(baseW * 0.86f, 0.24f, baseW * 0.86f), stone);
        Box("BaseTrim", g.transform, new Vector3(0f, 0.39f, 0f),
            new Vector3(baseW * 0.9f, 0.05f, baseW * 0.9f), goldM);
        Cyl("BaseRing", g.transform, new Vector3(0f, 0.47f, 0f),
            baseW * 0.8f, 0.12f, stoneDark);
        float shaftBottom = 0.53f;
        float shaftTop = shaftBottom + height;
        Cyl("Shaft", g.transform,
            new Vector3(0f, (shaftBottom + shaftTop) / 2f, 0f),
            baseW * 0.62f, height, stone);
        // Flutes: thin ribs around the shaft.
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2f / 12f;
            float rr = baseW * 0.315f;
            Cyl("Flute", g.transform,
                new Vector3(Mathf.Cos(a) * rr, (shaftBottom + shaftTop) / 2f,
                            Mathf.Sin(a) * rr),
                baseW * 0.075f, height, stoneDark);
        }
        Cyl("NeckRing", g.transform, new Vector3(0f, shaftTop + 0.05f, 0f),
            baseW * 0.78f, 0.1f, goldM);
        Cone("Echinus", g.transform, new Vector3(0f, shaftTop + 0.1f, 0f),
             baseW * 0.46f, 0.22f, stone, 16);
        Box("Abacus", g.transform, new Vector3(0f, shaftTop + 0.4f, 0f),
            new Vector3(baseW, 0.18f, baseW), stoneDark);
    }

    void BuildPillarsAndShadows()
    {
        foreach (var p in level.pillars)
            BuildPillarVisual(root.transform, p, 1.22f);

        // One soft-edged shadow mesh per pillar (vertex-colour gradient:
        // translucent purple at the exact safe boundary, near-black core
        // inset). The outer boundary IS the safe polygon - softness is
        // drawn inside it, so visible shadow and safe area match exactly.
        var shadowMat = new Material(Shader.Find("Sprites/Default"));
        shadowMat.color = Color.white;
        for (int i = 0; i < level.pillars.Length; i++)
            shadowMeshes.Add(FlatQuad("Shadow", shadowMat, 0.03f));
        // Safe discs centred exactly under start and gem/platform, soft edge.
        FlatDisc("StartSafe", level.startPos, level.safeRadius, 0.018f);
        FlatDisc("GemSafe", level.gemPos, level.safeRadius, 0.018f);
    }

    Mesh FlatQuad(string name, Material mat, float y)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.position = new Vector3(0f, y, 0f);
        var mesh = new Mesh();
        go.AddComponent<MeshFilter>().mesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.material = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mesh;
    }

    // Soft radial disc: teal centre fading to transparent edge + gold rim.
    void FlatDisc(string name, Vector2 centre, float radius, float y)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        const int seg = 36;
        var verts = new Vector3[seg * 2 + 1];
        var cols = new Color[seg * 2 + 1];
        verts[0] = W(centre, y);
        cols[0] = new Color(0.15f, 0.85f, 0.75f, 0.30f);
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            verts[1 + i] = W(centre + dir * radius * 0.82f, y);
            cols[1 + i] = new Color(0.15f, 0.85f, 0.75f, 0.22f);
            verts[1 + seg + i] = W(centre + dir * radius, y);
            cols[1 + seg + i] = new Color(0.95f, 0.78f, 0.35f, 0.55f);
        }
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            tris.Add(0); tris.Add(1 + i); tris.Add(1 + n);
            tris.Add(1 + i); tris.Add(1 + seg + i); tris.Add(1 + seg + n);
            tris.Add(1 + i); tris.Add(1 + seg + n); tris.Add(1 + n);
        }
        Mesh mesh = new Mesh(); mesh.vertices = verts; mesh.triangles = tris.ToArray(); mesh.colors = cols;
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().mesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.material = new Material(Shader.Find("Sprites/Default"));
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // Courtyard inner wall faces: side walls at x=+-3.62 (0.42 thick),
    // front/back walls at z=+-6.62 (0.42 thick). Shadows are clipped to
    // this rectangle so they never spill over the walls.
    static readonly Vector2 CourtMin = new Vector2(-3.41f, -6.41f);
    static readonly Vector2 CourtMax = new Vector2(3.41f, 6.41f);

    // Soft-edged shadow polygon (N-gon after wall clipping): outer ring =
    // exact safe polygon (translucent purple), inner polygon inset toward
    // centroid (near-black, opaque).
    static void SetSoftQuad(Mesh mesh, Vector2[] poly)
    {
        mesh.Clear();
        if (poly == null || poly.Length < 3) return;
        int count = poly.Length;
        Vector2 c = Vector2.zero;
        foreach (var p in poly) c += p;
        c /= count;
        var verts = new Vector3[count * 2];
        var cols = new Color[count * 2];
        for (int i = 0; i < count; i++)
        {
            verts[i] = new Vector3(poly[i].x, 0f, poly[i].y);
            cols[i] = new Color(0.62f, 0.20f, 1f, 0.90f);
            Vector2 inset = poly[i] + (c - poly[i]).normalized * 0.09f;
            verts[count + i] = new Vector3(inset.x, 0f, inset.y);
            cols[count + i] = new Color(0.0f, 0.0f, 0.02f, 1f);
        }
        var tris = new List<int>();
        for (int i = 0; i < count; i++)
        {
            int n = (i + 1) % count;
            tris.Add(i); tris.Add(n); tris.Add(count + n);
            tris.Add(i); tris.Add(count + n); tris.Add(count + i);
        }
        for (int i = 1; i < count - 1; i++)
        {
            tris.Add(count); tris.Add(count + i); tris.Add(count + i + 1);
        }
        mesh.vertices = verts;
        mesh.triangles = tris.ToArray();
        mesh.colors = cols;
        mesh.RecalculateBounds();
    }

    void UpdateShadows()
    {
        shadowPolys = new Vector2[level.pillars.Length][];
        var dir = ShadowMath.Direction(moonAngle);
        for (int i = 0; i < level.pillars.Length; i++)
        {
            // Shadow starts at the back edge of the pillar base footprint
            // and extends shadowLength past the pillar centre, so it
            // visibly starts at the base and joins neighbouring shadows.
            // Shadow width = capital width (pillarRadius + 0.20): wider
            // than the base so the thief can pass a pillar inside its
            // shadow. Visible polygon == safe polygon, as always.
            // Clip at the courtyard walls: the SAME clipped polygon is
            // drawn below and tested in IsSafe(), across the full
            // -70..+70 slider range.
            shadowPolys[i] = ShadowMath.ClipToRect(
                ShadowMath.PillarShadowPolygon(
                    level.pillars[i] - dir * level.pillarRadius,
                    level.pillarRadius + 0.20f, moonAngle,
                    level.shadowLength + level.pillarRadius),
                CourtMin, CourtMax);
            SetSoftQuad(shadowMeshes[i], shadowPolys[i]);
        }
        UpdateMoonLight();
        UpdateMoonIcon();
    }

    void BuildGemPlatform()
    {
        var t = root.transform;
        var stone = Mat(new Color(0.45f, 0.46f, 0.58f));
        var stoneDark = Mat(new Color(0.32f, 0.33f, 0.46f));
        var dark = Mat(new Color(0.20f, 0.22f, 0.38f));
        var goldM = Mat(new Color(0.85f, 0.65f, 0.25f), 0.35f);
        var g = new GameObject("GemPlatform");
        g.transform.SetParent(t, false);
        g.transform.position = W(level.gemPos);   // centred on the safe circle
        Box("Step1", g.transform, new Vector3(0f, 0.08f, 0f),
            new Vector3(1.55f, 0.16f, 1.55f), stoneDark);
        Box("Step2", g.transform, new Vector3(0f, 0.23f, 0f),
            new Vector3(1.28f, 0.15f, 1.28f), stone);
        Box("StepTrim", g.transform, new Vector3(0f, 0.32f, 0f),
            new Vector3(1.34f, 0.05f, 1.34f), goldM);
        // Pedestal the gem sits on.
        Box("PedestalBase", g.transform, new Vector3(0f, 0.42f, 0f),
            new Vector3(0.72f, 0.16f, 0.72f), stoneDark);
        Box("Pedestal", g.transform, new Vector3(0f, 0.78f, 0f),
            new Vector3(0.56f, 0.58f, 0.56f), dark);
        Box("PedestalPanel", g.transform, new Vector3(0f, 0.78f, -0.29f),
            new Vector3(0.36f, 0.4f, 0.04f), goldM);
        Box("PedestalCap", g.transform, new Vector3(0f, 1.12f, 0f),
            new Vector3(0.72f, 0.12f, 0.72f), goldM);
        Cyl("GemCup", g.transform, new Vector3(0f, 1.22f, 0f), 0.42f, 0.1f, stoneDark);
        // Roped barrier around the platform.
        var ropeMat = Mat(new Color(0.62f, 0.12f, 0.18f));
        Vector3[] posts = new Vector3[]
        {
            new Vector3(-0.68f, 0f, -0.68f), new Vector3(0.68f, 0f, -0.68f),
            new Vector3(0.68f, 0f, 0.68f), new Vector3(-0.68f, 0f, 0.68f)
        };
        foreach (var p in posts)
        {
            Cyl("RopePost", g.transform, p + new Vector3(0f, 0.55f, 0f),
                0.08f, 0.78f, goldM);
            Sph("RopeBall", g.transform, p + new Vector3(0f, 0.99f, 0f),
                Vector3.one * 0.15f, goldM);
            Cyl("RopeFoot", g.transform, p + new Vector3(0f, 0.34f, 0f),
                0.2f, 0.06f, goldM);
        }
        for (int i = 0; i < 4; i++)
        {
            var a = posts[i] + new Vector3(0f, 0.92f, 0f);
            var b = posts[(i + 1) % 4] + new Vector3(0f, 0.92f, 0f);
            var mid = (a + b) / 2f - new Vector3(0f, 0.15f, 0f);
            Tube("Rope", g.transform, a, mid, 0.032f, ropeMat);
            Tube("Rope", g.transform, mid, b, 0.032f, ropeMat);
        }
        // Gem: faceted bipyramid, emissive teal, separate object hovering
        // just above the pedestal cup.
        gemObj = new GameObject("Gem").transform;
        gemObj.SetParent(g.transform, false);
        gemObj.localPosition = new Vector3(0f, 1.86f, 0f);
        // Large faceted gem: 8-sided crown table + girdle + pointed
        // pavilion, flat-shaded facets (non-indexed triangles).
        var vertsList = new List<Vector3>();
        var tris = new List<int>();
        const int facets = 8;
        for (int i = 0; i < facets; i++)
        {
            float a0 = i * Mathf.PI * 2f / facets;
            float a1 = (i + 1) * Mathf.PI * 2f / facets;
            var g0 = new Vector3(Mathf.Cos(a0) * 0.58f, 0.05f, Mathf.Sin(a0) * 0.58f);
            var g1 = new Vector3(Mathf.Cos(a1) * 0.58f, 0.05f, Mathf.Sin(a1) * 0.58f);
            var t0 = new Vector3(Mathf.Cos(a0) * 0.34f, 0.42f, Mathf.Sin(a0) * 0.34f);
            var t1 = new Vector3(Mathf.Cos(a1) * 0.34f, 0.42f, Mathf.Sin(a1) * 0.34f);
            var tip = new Vector3(0f, -0.78f, 0f);
            var top = new Vector3(0f, 0.46f, 0f);
            int b0 = vertsList.Count;
            vertsList.Add(g0); vertsList.Add(g1); vertsList.Add(t1); vertsList.Add(t0);
            tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
            tris.Add(b0); tris.Add(b0 + 2); tris.Add(b0 + 3);
            b0 = vertsList.Count;
            vertsList.Add(t0); vertsList.Add(t1); vertsList.Add(top);
            tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
            b0 = vertsList.Count;
            vertsList.Add(g1); vertsList.Add(g0); vertsList.Add(tip);
            tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
        }
        Vector3[] verts = vertsList.ToArray();
        Mesh gemMesh = new Mesh(); gemMesh.vertices = verts; gemMesh.triangles = tris.ToArray();
        gemMesh.RecalculateNormals();
        gemObj.gameObject.AddComponent<MeshFilter>().mesh = gemMesh;
        gemObj.gameObject.AddComponent<MeshRenderer>().material =
            Mat(new Color(0.10f, 1f, 0.88f), 2.6f);
        var gl = new GameObject("GemLight");
        gl.transform.SetParent(g.transform, false);
        gl.transform.localPosition = new Vector3(0f, 1.75f, 0f);
        Light gemLight = gl.AddComponent<Light>();
        gemLight.type = LightType.Point;
        gemLight.color = new Color(0.2f, 0.95f, 0.85f);
        gemLight.intensity = 2.2f;
        gemLight.range = 6.5f;
        gemLight.shadows = LightShadows.None;
        var sparkMat = Mat(new Color(0.65f, 1f, 0.95f), 3f);
        foreach (var sp in new Vector3[] {
            new Vector3(0.72f, 2.25f, 0.2f), new Vector3(-0.68f, 2.0f, -0.15f),
            new Vector3(0.25f, 2.62f, -0.4f), new Vector3(-0.35f, 2.45f, 0.45f) })
            Sph("GemSparkle", g.transform, sp, Vector3.one * 0.09f, sparkMat);
    }

    // (sparkles added in BuildGemPlatform above via GemSparkle objects)

    // Chibi thief, real 3D: shoes on the ground, legs, cloak + cape,
    // torso, belt, arms, loot bag, hood with tip, black mask face,
    // glowing teal eyes, small soft contact shadow disc.
    void BuildThief()
    {
        var purple = Mat(new Color(0.34f, 0.16f, 0.62f));
        var purpleDark = Mat(new Color(0.23f, 0.10f, 0.44f));
        var black = Mat(new Color(0.05f, 0.04f, 0.09f));
        var eyeMat = Mat(new Color(0.2f, 1f, 0.92f), 2.4f);
        var tan = Mat(new Color(0.72f, 0.52f, 0.28f));
        var goldM = Mat(new Color(0.95f, 0.78f, 0.30f), 0.4f);

        thiefRoot = new GameObject("Thief3D").transform;
        thiefRoot.SetParent(root.transform, false);
        thiefBody = new GameObject("Body").transform;
        thiefBody.SetParent(thiefRoot, false);
        thiefBody.localScale = Vector3.one * 1.3f;   // 30% bigger, feet stay at y=0

        legL = Limb(thiefBody, new Vector3(-0.14f, 0.46f, 0f), purpleDark);
        legR = Limb(thiefBody, new Vector3(0.14f, 0.46f, 0f), purpleDark);
        // Shoes parented to legs, soles at y=0 when standing.
        foreach (var leg in new[] { legL, legR })
            Box("Shoe", leg, new Vector3(0f, -0.42f, 0.07f),
                new Vector3(0.2f, 0.09f, 0.34f), black);
        // Cape behind, cloak cone, torso, belt + buckle.
        var cape = Cone("Cape", thiefBody, new Vector3(0f, 0.30f, -0.30f),
                        0.54f, 1.30f, purpleDark, 14);
        cape.transform.localScale = new Vector3(1.15f, 1f, 0.42f);
        Cone("Cloak", thiefBody, new Vector3(0f, 0.36f, 0f), 0.4f, 0.8f, purple, 14);
        Caps("Torso", thiefBody, new Vector3(0f, 0.88f, 0f), 0.56f, 0.8f, purple);
        Cyl("Belt", thiefBody, new Vector3(0f, 0.7f, 0f), 0.58f, 0.13f, tan);
        Box("Buckle", thiefBody, new Vector3(0f, 0.7f, 0.29f),
            new Vector3(0.18f, 0.14f, 0.05f), goldM);
        armL = Limb(thiefBody, new Vector3(-0.35f, 1.08f, 0f), purple, 0.42f);
        armR = Limb(thiefBody, new Vector3(0.35f, 1.08f, 0f), purple, 0.42f);
        foreach (var arm in new[] { armL, armR })
            Sph("Hand", arm, new Vector3(0f, -0.46f, 0f),
                Vector3.one * 0.15f, black);
        Sph("LootBag", armR, new Vector3(0f, -0.62f, 0.08f),
            new Vector3(0.36f, 0.42f, 0.36f), tan);
        Sph("BagKnot", armR, new Vector3(0f, -0.4f, 0.08f),
            Vector3.one * 0.16f, goldM);
        // Hood shell + tip + mask face + eyes + mask strap.
        Sph("Hood", thiefBody, new Vector3(0f, 1.46f, -0.04f),
            new Vector3(0.74f, 0.8f, 0.74f), purple);
        hoodTip = Cone("HoodTip", thiefBody, new Vector3(0f, 1.66f, -0.12f),
                       0.3f, 0.58f, purpleDark, 12).transform;
        hoodTip.rotation = Quaternion.Euler(-40f, 0f, 0f);
        Sph("Face", thiefBody, new Vector3(0f, 1.42f, 0.24f),
            new Vector3(0.62f, 0.66f, 0.48f), black);
        // Hood rim framing the mask face + mask strap.
        Sph("HoodRim", thiefBody, new Vector3(0f, 1.50f, 0.30f),
            new Vector3(0.70f, 0.72f, 0.30f), purpleDark);
        Sph("MaskFace", thiefBody, new Vector3(0f, 1.42f, 0.38f),
            new Vector3(0.52f, 0.56f, 0.34f), black);
        Sph("EyeL", thiefBody, new Vector3(-0.15f, 1.48f, 0.52f),
            Vector3.one * 0.23f, eyeMat);
        Sph("EyeR", thiefBody, new Vector3(0.15f, 1.48f, 0.52f),
            Vector3.one * 0.23f, eyeMat);
        // Small soft contact shadow (gradient disc, feet stay grounded).
        var cs = new GameObject("ContactShadow");
        cs.transform.SetParent(thiefRoot, false);
        const int seg = 28;
        var verts = new Vector3[seg + 1];
        var cols = new Color[seg + 1];
        verts[0] = new Vector3(0f, 0.04f, 0f);
        cols[0] = new Color(0.02f, 0.01f, 0.06f, 0.55f);
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            verts[1 + i] = new Vector3(Mathf.Cos(a) * 0.42f, 0.04f,
                                       Mathf.Sin(a) * 0.42f);
            cols[1 + i] = new Color(0.02f, 0.01f, 0.06f, 0f);
        }
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            tris.Add(0); tris.Add(1 + i); tris.Add(1 + (i + 1) % seg);
        }
        Mesh mesh = new Mesh(); mesh.vertices = verts; mesh.triangles = tris.ToArray(); mesh.colors = cols;
        mesh.RecalculateBounds();
        cs.AddComponent<MeshFilter>().mesh = mesh;
        var mr = cs.AddComponent<MeshRenderer>();
        mr.material = new Material(Shader.Find("Sprites/Default"));
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    Transform Limb(Transform parent, Vector3 hip, Material mat, float len = 0.42f)
    {
        var g = new GameObject("Limb");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = hip;
        Caps("LimbMesh", g.transform, new Vector3(0f, -len / 2f, 0f),
             0.20f, len + 0.18f, mat);
        return g.transform;
    }

    void BuildWarningRing()
    {
        var go = new GameObject("WarningRing");
        go.transform.SetParent(root.transform, false);
        const int seg = 36;
        var verts = new Vector3[seg * 2];
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            verts[i * 2] = new Vector3(Mathf.Cos(a) * 0.42f, 0f, Mathf.Sin(a) * 0.42f);
            verts[i * 2 + 1] = new Vector3(Mathf.Cos(a) * 0.52f, 0f, Mathf.Sin(a) * 0.52f);
        }
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            int a = i * 2, b = ((i + 1) % seg) * 2;
            tris.Add(a); tris.Add(b); tris.Add(a + 1);
            tris.Add(b); tris.Add(b + 1); tris.Add(a + 1);
        }
        var mesh = new Mesh { vertices = verts, triangles = tris.ToArray() };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().mesh = mesh;
        warningMat = new Material(Shader.Find("Sprites/Default"));
        warningMat.color = Color.yellow;
        warningRing = go.AddComponent<MeshRenderer>();
        warningRing.material = warningMat;
        warningRing.enabled = false;
    }

    // ---------- UI ----------

    Sprite circleSprite, quadSprite;

    Sprite MakeSprite(bool circle)
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f);
            float dy = (y - size / 2f) / (size / 2f);
            bool inside = !circle || dx * dx + dy * dy <= 1f;
            px[y * size + x] = inside ? new Color32(255, 255, 255, 255)
                                      : new Color32(0, 0, 0, 0);
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static RectTransform SetRect(GameObject go, Vector2 aMin, Vector2 aMax,
                              Vector2 oMin, Vector2 oMax)
    {
        var rt = (RectTransform)go.transform;
        rt.anchorMin = aMin; rt.anchorMax = aMax;
        rt.offsetMin = oMin; rt.offsetMax = oMax;
        rt.localScale = Vector3.one;
        return rt;
    }

    GameObject UIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    Image MakeImage(Transform parent, string name, Sprite sprite, Color color,
                    Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
    {
        var go = UIObject(name, parent);
        SetRect(go, aMin, aMax, oMin, oMax);
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    Text MakeText(Transform parent, string text, int size, Color color,
                  Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
    {
        var go = UIObject("Text", parent);
        SetRect(go, aMin, aMax, oMin, oMax);
        var t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    Button MakeButton(Transform parent, string label, float yMin, float yMax,
                      UnityEngine.Events.UnityAction onClick, bool gold = true)
    {
        var go = UIObject("Button_" + label, parent);
        var img = go.AddComponent<Image>();
        img.sprite = quadSprite;
        img.color = gold ? Gold : new Color(0.30f, 0.22f, 0.55f, 1f);
        img.raycastTarget = true;
        SetRect(go, new Vector2(0.22f, yMin), new Vector2(0.78f, yMax),
             Vector2.zero, Vector2.zero);
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(onClick);
        MakeText(go.transform, label, 50,
                 gold ? new Color(0.15f, 0.10f, 0.02f) : Color.white,
                 Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return btn;
    }

    void BuildUI()
    {
        circleSprite = MakeSprite(true);
        quadSprite = MakeSprite(false);
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
        canvasGo = new GameObject("Canvas3D", typeof(RectTransform));
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        var c = canvasGo.transform;

        // Safe-area fractions so the gold frames never clip at the edges
        // or under a notch / gesture bar.
        var safe = Screen.safeArea;
        float sx0 = safe.xMin / Mathf.Max(1, Screen.width);
        float sx1 = safe.xMax / Mathf.Max(1, Screen.width);
        float sy0 = safe.yMin / Mathf.Max(1, Screen.height);
        float sy1 = safe.yMax / Mathf.Max(1, Screen.height);

        // Top panel: dark navy with a thin gold border (4px), 150 tall.
        var navy = new Color(0.015f, 0.035f, 0.20f, 0.98f);
        MakeImage(c, "HudBorder", quadSprite, Gold,
                  new Vector2(sx0, sy1), new Vector2(sx1, sy1),
                  new Vector2(8f, -150f), new Vector2(-8f, -8f));
        var hudInner = MakeImage(c, "HudInner", quadSprite, navy,
                  new Vector2(sx0, sy1), new Vector2(sx1, sy1),
                  new Vector2(12f, -146f), new Vector2(-12f, -12f));
        hudText = MakeText(hudInner.transform, "LEVEL 1 3D  STEAL THE GEM!", 38,
                  Color.white, new Vector2(0f, 0.55f), new Vector2(1f, 1f),
                  new Vector2(20f, 0f), new Vector2(-128f, -6f));
        hudText.resizeTextForBestFit = true;
        hudText.resizeTextMinSize = 24;
        hudText.resizeTextMaxSize = 40;
        hudText.horizontalOverflow = HorizontalWrapMode.Overflow;
        hintText = MakeText(hudInner.transform, "Tap to move", 34,
                  new Color(0.85f, 0.82f, 1f),
                  new Vector2(0f, 0f), new Vector2(1f, 0.50f),
                  new Vector2(20f, 6f), new Vector2(-128f, 0f));
        hintText.resizeTextForBestFit = true;
        hintText.resizeTextMinSize = 22;
        hintText.resizeTextMaxSize = 34;
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // Pause button, clear of the text, inside the safe area.
        var pauseGo = UIObject("PauseButton", c);
        var pImg = pauseGo.AddComponent<Image>();
        pImg.sprite = circleSprite;
        pImg.color = new Color(0.30f, 0.22f, 0.55f, 0.95f);
        pImg.raycastTarget = true;
        var prt = (RectTransform)pauseGo.transform;
        prt.anchorMin = prt.anchorMax = new Vector2(sx1, sy1);
        prt.pivot = new Vector2(1f, 1f);
        prt.anchoredPosition = new Vector2(-28f, -28f);
        prt.sizeDelta = new Vector2(92f, 92f);
        var pBtn = pauseGo.AddComponent<Button>();
        pBtn.targetGraphic = pImg;
        pBtn.onClick.AddListener(() => SetPaused(true));
        MakeText(pauseGo.transform, "II", 54, Gold,
                 Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // Moon panel: dark navy, thin gold border, 300 tall.
        MakeImage(c, "MoonBorder", quadSprite, Gold,
                  new Vector2(sx0, sy0), new Vector2(sx1, sy0),
                  new Vector2(8f, 8f), new Vector2(-8f, 300f));
        var panel = MakeImage(c, "MoonPanel", quadSprite, navy,
                  new Vector2(sx0, sy0), new Vector2(sx1, sy0),
                  new Vector2(12f, 12f), new Vector2(-12f, 296f));
        MakeText(panel.transform, "MOON SLIDER", 40, Gold,
                 new Vector2(0f, 1f), new Vector2(1f, 1f),
                 new Vector2(0f, -58f), new Vector2(0f, -10f));
        MakeText(panel.transform, "<   drag to move moon   >", 34,
                 new Color(0.95f, 0.85f, 0.55f, 0.9f),
                 new Vector2(0f, 0f), new Vector2(1f, 0f),
                 new Vector2(0f, 10f), new Vector2(0f, 54f));
        for (int i = 0; i <= 14; i++)
        {
            float tt = -1f + i * (2f / 14f);
            var dot = MakeImage(panel.transform, "ArcDot", circleSprite,
                        new Color(1f, 0.90f, 0.60f, 0.4f),
                        new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                        Vector2.zero, Vector2.zero);
            dot.rectTransform.sizeDelta = new Vector2(11f, 11f);
            dot.rectTransform.anchoredPosition =
                new Vector2(tt * 400f, 104f + 58f * (1f - tt * tt));
        }
        var iconGo = UIObject("MoonIcon", panel.transform);
        moonIcon = (RectTransform)iconGo.transform;
        moonIcon.anchorMin = moonIcon.anchorMax = new Vector2(0.5f, 0f);
        moonIcon.pivot = new Vector2(0.5f, 0.5f);
        moonIcon.sizeDelta = new Vector2(150f, 150f);
        MakeImage(iconGo.transform, "MoonGlow", circleSprite,
                  new Color(1f, 0.85f, 0.40f, 0.22f),
                  Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var disc = MakeImage(iconGo.transform, "MoonDisc", circleSprite,
                  new Color(1f, 0.88f, 0.50f, 1f),
                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                  Vector2.zero, Vector2.zero);
        disc.rectTransform.sizeDelta = new Vector2(92f, 92f);
        var cut = MakeImage(iconGo.transform, "MoonCut", circleSprite, navy,
                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                  Vector2.zero, Vector2.zero);
        cut.rectTransform.sizeDelta = new Vector2(82f, 82f);
        cut.rectTransform.anchoredPosition = new Vector2(27f, 12f);

        // Overlay for pause / win / caught.
        overlay = UIObject("Overlay", c);
        var oImg = overlay.AddComponent<Image>();
        oImg.sprite = quadSprite;
        oImg.color = new Color(0.015f, 0.035f, 0.20f, 0.92f);
        oImg.raycastTarget = true;
        SetRect(overlay, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        overlayTitle = MakeText(overlay.transform, "", 84, Gold,
                       new Vector2(0f, 0.66f), new Vector2(1f, 0.78f),
                       Vector2.zero, Vector2.zero);
        overlayBody = MakeText(overlay.transform, "", 44, Color.white,
                       new Vector2(0f, 0.56f), new Vector2(1f, 0.66f),
                       Vector2.zero, Vector2.zero);
        MakeButton(overlay.transform, "RESUME", 0.44f, 0.53f,
                   () => SetPaused(false));
        MakeButton(overlay.transform, "RETRY", 0.33f, 0.42f,
                   () => { ResetPrototype(); }, gold: false);
        MakeButton(overlay.transform, "MENU (2D)", 0.22f, 0.31f,
                   ExitToMenu, gold: false);
        overlay.SetActive(false);
        UpdateMoonIcon();
    }

    void UpdateMoonIcon()
    {
        if (moonIcon == null) return;
        float t = Mathf.Clamp(moonAngle / 70f, -1f, 1f);
        moonIcon.anchoredPosition =
            new Vector2(t * 400f, 104f + 58f * (1f - t * t));
    }

    void ShowOverlay(string title, string body)
    {
        if (overlay == null) return;
        overlayTitle.text = title;
        overlayBody.text = body;
        overlay.SetActive(true);
    }

    void SetPaused(bool p)
    {
        if (finished) return;
        paused = p;
        if (overlay != null)
        {
            if (p) ShowOverlay("PAUSED", "3D prototype - level 1");
            else overlay.SetActive(false);
        }
    }

    void ExitToMenu()
    {
        var cb = onExitToMenu;
        Destroy(gameObject);          // OnDestroy cleans root + canvas
        if (cb != null) cb();
    }

    // ---------- gameplay (same rules as 2D) ----------

    void ResetPrototype()
    {
        thiefPos = level.startPos;
        destination = null;
        moonAngle = level.moonStartAngle;
        exposureTimer = 0f;
        elapsed = 0f;
        moonMoves = 0;
        finished = false;
        paused = false;
        facingYaw = -160f;   // idle: face/eyes toward the camera
        dragMoving = dragActive = moonDragging = false;
        if (overlay != null) overlay.SetActive(false);
        UpdateShadows();
        SyncThief(0f);
        UpdateHud();
    }

    bool InMoonZone(Vector2 screenPos)
    {
        return screenPos.y < Screen.height * 0.165f;
    }

    bool InHudZone(Vector2 screenPos)
    {
        return screenPos.y > Screen.height * 0.915f;
    }

    Vector2 GroundPoint(Vector2 screenPos)
    {
        var ray = cam.ScreenPointToRay(screenPos);
        float t = -ray.origin.y / ray.direction.y;
        var p = ray.origin + ray.direction * t;
        // Offset target up-screen so the thief stays visible above the finger.
        return new Vector2(p.x, p.z + 0.55f);
    }

    void HandleInput()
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
                    if (!moonDragging)
                    {
                        moonDragging = true;
                        moonFingerId = touch.fingerId;
                        moonDragStartAngle = moonAngle;
                        moonDragStartX = touch.position.x;
                    }
                    continue;
                }
                if (!dragMoving && touch.phase == TouchPhase.Began)
                {
                    if (InHudZone(touch.position)) continue;
                    dragMoving = true;
                    dragActive = false;
                    dragStartPos = touch.position;
                    dragFingerId = touch.fingerId;
                }
                else if (dragMoving && touch.fingerId == dragFingerId)
                {
                    if (touch.phase == TouchPhase.Moved ||
                        touch.phase == TouchPhase.Stationary)
                    {
                        if (!dragActive &&
                            Vector2.Distance(touch.position, dragStartPos) >= DragThresholdPx)
                            dragActive = true;
                        if (dragActive) destination = GroundPoint(touch.position);
                    }
                    else if (touch.phase == TouchPhase.Ended ||
                             touch.phase == TouchPhase.Canceled)
                    {
                        dragMoving = dragActive = false;
                        destination = null;
                    }
                }
            }
        }
        else
        {
            // Mouse fallback (editor / desktop testing).
            if (Input.GetMouseButtonDown(0))
            {
                var pos = (Vector2)Input.mousePosition;
                if (InMoonZone(pos))
                {
                    moonDragging = true;
                    moonFingerId = -3;
                    moonDragStartAngle = moonAngle;
                    moonDragStartX = pos.x;
                }
                else if (!InHudZone(pos))
                {
                    dragMoving = true;
                    dragActive = false;
                    dragStartPos = pos;
                    dragFingerId = -3;
                }
            }
            if (Input.GetMouseButton(0))
            {
                var pos = (Vector2)Input.mousePosition;
                if (moonDragging) DragMoon(pos.x);
                else if (dragMoving)
                {
                    if (!dragActive &&
                        Vector2.Distance(pos, dragStartPos) >= DragThresholdPx)
                        dragActive = true;
                    if (dragActive) destination = GroundPoint(pos);
                }
            }
            if (Input.GetMouseButtonUp(0))
            {
                if (moonDragging) EndMoonDrag();
                dragMoving = dragActive = false;
                destination = null;
            }
        }
    }

    void DragMoon(float screenX)
    {
        float delta = (screenX - moonDragStartX) / Mathf.Max(1, Screen.width);
        moonAngle = Mathf.Clamp(moonDragStartAngle + delta * 140f,
                                level.moonMinAngle, level.moonMaxAngle);
        UpdateShadows();
    }

    void EndMoonDrag()
    {
        if (Mathf.Abs(moonAngle - moonDragStartAngle) > 0.5f) moonMoves++;
        moonDragging = false;
        UpdateHud();
    }

    void MoveThief(float dt)
    {
        bool moving = false;
        if (destination.HasValue)
        {
            var to = destination.Value - thiefPos;
            float dist = to.magnitude;
            if (dist > 0.05f)
            {
                float step = Mathf.Min(dist, level.moveSpeed * dt);
                thiefPos += to.normalized * step;
                moving = true;
                float moveYaw = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                // Stylised facing like the concept: the model only turns
                // part-way toward the movement direction, biased toward
                // the camera (yaw -160), so hood/face/eyes stay readable
                // even when sneaking up-screen away from the camera.
                const float camYaw = -160f;
                float displayYaw = camYaw + Mathf.Clamp(
                    Mathf.DeltaAngle(camYaw, moveYaw) * 0.35f, -60f, 60f);
                facingYaw = Mathf.LerpAngle(facingYaw, displayYaw,
                                            1f - Mathf.Exp(-12f * dt));
            }
        }
        // Pillar push-out (collision matches the visible base).
        foreach (var p in level.pillars)
        {
            var d = thiefPos - p;
            float min = level.pillarRadius + level.thiefRadius;
            if (d.magnitude < min && d.magnitude > 0.0001f)
                thiefPos = p + d.normalized * min;
        }
        if (!moving)
            facingYaw = Mathf.LerpAngle(facingYaw, -160f,
                                        1f - Mathf.Exp(-6f * dt));
        thiefPos.x = Mathf.Clamp(thiefPos.x,
                                 -level.playfieldHalf.x, level.playfieldHalf.x);
        thiefPos.y = Mathf.Clamp(thiefPos.y,
                                 -level.playfieldHalf.y, level.playfieldHalf.y);
        SyncThief(moving ? dt : 0f);
    }

    void SyncThief(float moveDt)
    {
        if (thiefRoot == null) return;
        thiefRoot.position = W(thiefPos);
        thiefRoot.rotation = Quaternion.Euler(0f, facingYaw, 0f);
        if (moveDt > 0f) walkPhase += moveDt * 11f;
        float swing = moveDt > 0f ? Mathf.Sin(walkPhase) * 38f : 0f;
        float bob = moveDt > 0f ? Mathf.Abs(Mathf.Sin(walkPhase)) * 0.09f
                                 : Mathf.Abs(Mathf.Sin(Time.time * 2.2f)) * 0.015f;
        thiefBody.localPosition = new Vector3(0f, bob, 0f);
        legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
        legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        armL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 8f);
        armR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, -8f);
        if (hoodTip != null)
            hoodTip.localRotation = Quaternion.Euler(
                -38f + Mathf.Sin(walkPhase * 0.5f) * 5f, 0f, 0f);
        if (warningRing != null)
            warningRing.transform.position = W(thiefPos, 0.05f);
    }

    bool IsSafe()
    {
        if (Vector2.Distance(thiefPos, level.startPos) <= level.safeRadius) return true;
        if (Vector2.Distance(thiefPos, level.gemPos) <= level.safeRadius) return true;
        if (shadowPolys != null)
            foreach (var poly in shadowPolys)
                if (ShadowMath.PointInPolygon(thiefPos, poly)) return true;
        return false;
    }

    void CheckExposureAndWin(float dt)
    {
        if (Vector2.Distance(thiefPos, level.gemPos) <= level.safeRadius)
        {
            finished = true;
            int stars = 1 + (moonMoves <= level.starMoonMoves ? 1 : 0)
                          + (elapsed <= level.starTimeSeconds ? 1 : 0);
            ShowOverlay("GEM STOLEN!",
                new string('\u2605', stars) + new string('\u2606', 3 - stars) +
                "\nTime " + elapsed.ToString("0.0") + "s   Moon moves " + moonMoves +
                "\n3D prototype complete");
            return;
        }
        if (IsSafe())
        {
            exposureTimer = 0f;
            if (warningRing != null) warningRing.enabled = false;
        }
        else
        {
            exposureTimer += dt;
            if (warningRing != null)
            {
                warningRing.enabled = true;
                float t = Mathf.Clamp01(exposureTimer / level.exposureLimit);
                warningMat.color = Color.Lerp(Color.yellow, Color.red, t);
            }
            if (exposureTimer > level.exposureLimit)
            {
                finished = true;
                ShowOverlay("CAUGHT!",
                    "The moonlight found you.\nStay inside the dark shadows.");
            }
        }
    }

    void UpdateHud()
    {
        if (hudText != null)
            hudText.text = "LEVEL 1 3D   STEAL THE GEM!";
        if (hintText != null)
            hintText.text = "Tap to move    " + elapsed.ToString("0") +
                            "s    Moves " + moonMoves;
    }

    void Update()
    {
        // Ambient animation even when paused/finished.
        if (gemObj != null)
        {
            gemObj.Rotate(0f, 55f * Time.deltaTime, 0f);
            var p = gemObj.localPosition;
            p.y = 1.86f + Mathf.Sin(Time.time * 2.4f) * 0.07f;
            gemObj.localPosition = p;
        }
        for (int i = 0; i < lanternLights.Count; i++)
            lanternLights[i].intensity =
                1.7f + Mathf.Sin(Time.time * 9f + i * 1.7f) * 0.10f;

        if (paused || finished) return;
        elapsed += Time.deltaTime;
        HandleInput();
        MoveThief(Time.deltaTime);
        CheckExposureAndWin(Time.deltaTime);
        UpdateHud();
    }
}
