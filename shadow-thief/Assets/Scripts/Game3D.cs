using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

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
    readonly List<Mesh> shadowEdgeMeshes = new List<Mesh>();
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
        var mesh = new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray() };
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
        cam.backgroundColor = new Color(0.05f, 0.05f, 0.14f);
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        cam.fieldOfView = aspect < 0.55f ? 62f : 56f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 80f;
        // Angled isometric like the concept: ~53 degree pitch with a
        // slight yaw so the courtyard reads as a diamond, not top-down.
        // Look target shifted toward the thief end so the courtyard sits
        // between the HUD (top) and the moon panel (bottom), with the
        // gem and thief both clear of them. Drag uses a ground-plane
        // raycast, so mapping stays correct at any camera angle.
        go.transform.position = new Vector3(-4.2f, 16.0f, -11.0f);
        go.transform.LookAt(new Vector3(0.2f, 0f, -0.6f));
        cam.depth = 5f;   // renders over the (disabled) 2D camera

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.07f, 0.07f, 0.18f);
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.32f, 0.34f, 0.48f);

        var moonGo = new GameObject("Moonlight");
        moonGo.transform.SetParent(root.transform, false);
        moonLight = moonGo.AddComponent<Light>();
        moonLight.type = LightType.Directional;
        moonLight.color = new Color(0.75f, 0.82f, 1f);
        moonLight.intensity = 0.85f;
        moonLight.shadows = LightShadows.None;   // gameplay shadows are the polygons
        UpdateMoonLight();

        // Visible moon in the sky behind the building.
        Sph("Moon", root.transform, new Vector3(-4.5f, 9.5f, 16f),
            Vector3.one * 2.2f, Mat(new Color(1f, 0.93f, 0.75f), 1.2f));
    }

    void UpdateMoonLight()
    {
        if (moonLight == null) return;
        // Light comes from opposite the shadow direction.
        moonLight.transform.rotation =
            Quaternion.Euler(55f, 180f + moonAngle, 0f);
    }

    void BuildCourtyard()
    {
        var t = root.transform;
        var slabA = Mat(new Color(0.36f, 0.38f, 0.52f));
        var slabB = Mat(new Color(0.30f, 0.32f, 0.46f));
        var slabC = Mat(new Color(0.40f, 0.40f, 0.55f));
        // Surrounding ground so the courtyard never floats on void.
        Box("OuterGround", t, new Vector3(0f, -0.32f, 0f),
            new Vector3(40f, 0.3f, 40f), Mat(new Color(0.13f, 0.14f, 0.24f)));
        // Large stone slabs, 1.4u each, alternating moonlit slate.
        for (int ix = 0; ix < 5; ix++)
        for (int iz = 0; iz < 9; iz++)
        {
            float x = -2.8f + ix * 1.4f;
            float z = -5.6f + iz * 1.4f;
            var m = ((ix + iz) % 2 == 0) ? slabA : slabB;
            if ((ix * 7 + iz * 3) % 11 == 0) m = slabC;
            Box("Slab", t, new Vector3(x, -0.06f, z),
                new Vector3(1.36f, 0.12f, 1.36f), m);
        }
        // Gold-edged border.
        var goldTrim = Mat(new Color(0.72f, 0.55f, 0.22f), 0.15f);
        Box("BorderL", t, new Vector3(-3.58f, 0.02f, 0f), new Vector3(0.14f, 0.16f, 12.8f), goldTrim);
        Box("BorderR", t, new Vector3(3.58f, 0.02f, 0f), new Vector3(0.14f, 0.16f, 12.8f), goldTrim);
        Box("BorderB", t, new Vector3(0f, 0.02f, -6.38f), new Vector3(7.3f, 0.16f, 0.14f), goldTrim);

        var wallMat = Mat(new Color(0.42f, 0.42f, 0.52f));
        var wallDark = Mat(new Color(0.34f, 0.34f, 0.44f));
        var roofMat = Mat(new Color(0.38f, 0.20f, 0.22f));

        // Side walls with caps and posts (enclosing the courtyard).
        foreach (float sx in new[] { -3.95f, 3.95f })
        {
            Box("SideWall", t, new Vector3(sx, 0.55f, 0f),
                new Vector3(0.45f, 1.1f, 12.9f), wallMat);
            Box("SideWallCap", t, new Vector3(sx, 1.16f, 0f),
                new Vector3(0.6f, 0.14f, 12.9f), wallDark);
            for (int i = 0; i < 5; i++)
            {
                float z = -6f + i * 3f;
                Box("WallPost", t, new Vector3(sx, 0.8f, z),
                    new Vector3(0.62f, 1.6f, 0.62f), wallDark);
                Sph("PostBall", t, new Vector3(sx, 1.72f, z),
                    Vector3.one * 0.34f, wallMat);
            }
        }
        // Front low wall + gate hint at the bottom (behind the thief start).
        Box("FrontWallL", t, new Vector3(-2.6f, 0.45f, -6.7f),
            new Vector3(2.6f, 0.9f, 0.4f), wallMat);
        Box("FrontWallR", t, new Vector3(2.6f, 0.45f, -6.7f),
            new Vector3(2.6f, 0.9f, 0.4f), wallMat);

        // Building facade at the back: wall, pediment roof, columns, windows.
        Box("Facade", t, new Vector3(0f, 1.7f, 7.35f),
            new Vector3(8.6f, 3.4f, 0.7f), Mat(new Color(0.38f, 0.38f, 0.50f)));
        var roof = Box("Roof", t, new Vector3(0f, 3.85f, 7.35f),
                       new Vector3(9.2f, 0.35f, 1.7f), roofMat);
        roof.transform.rotation = Quaternion.Euler(18f, 0f, 0f);
        Box("Pediment", t, new Vector3(0f, 3.55f, 6.95f),
            new Vector3(3.4f, 0.5f, 0.35f), wallDark, new Vector3(0f, 0f, 0f));
        var winMat = Mat(new Color(1f, 0.78f, 0.40f), 1.4f);
        foreach (float wx in new[] { -3.1f, -1.6f, 1.6f, 3.1f })
        {
            Box("Window", t, new Vector3(wx, 2.0f, 6.97f),
                new Vector3(0.62f, 1.15f, 0.06f), winMat);
            Cyl("WindowArch", t, new Vector3(wx, 2.58f, 6.97f), 0.62f, 0.06f,
                winMat, new Vector3(90f, 0f, 0f));
        }
        foreach (float cx in new[] { -2.35f, 2.35f })
            BuildPillarVisual(t, new Vector2(cx, 6.55f), 2.9f, decorative: true);

        // Archway on the back-left.
        Box("ArchPostL", t, new Vector3(-3.55f, 1.1f, 5.2f),
            new Vector3(0.5f, 2.2f, 0.5f), wallDark);
        Box("ArchPostR", t, new Vector3(-2.15f, 1.1f, 5.2f),
            new Vector3(0.5f, 2.2f, 0.5f), wallDark);
        Box("ArchLintel", t, new Vector3(-2.85f, 2.35f, 5.2f),
            new Vector3(1.95f, 0.45f, 0.55f), wallMat);

        // Statues flanking the gem end + mid sides.
        BuildStatue(t, new Vector2(-2.9f, 5.9f));
        BuildStatue(t, new Vector2(2.9f, 5.9f));
        BuildStatue(t, new Vector2(-3.15f, -0.6f));
        BuildStatue(t, new Vector2(3.15f, -0.6f));

        // Lanterns along both sides (4 real point lights, rest emissive).
        float[] lz = { -4.6f, -1.6f, 1.4f, 4.4f };
        for (int i = 0; i < lz.Length; i++)
        {
            BuildLantern(t, new Vector2(-3.45f, lz[i]), i % 2 == 0);
            BuildLantern(t, new Vector2(3.45f, lz[i]), i % 2 == 1);
        }
        // Potted trees in corners / along walls.
        BuildTree(t, new Vector2(-3.1f, -5.7f));
        BuildTree(t, new Vector2(3.1f, -5.7f));
        BuildTree(t, new Vector2(-3.15f, 3.1f));
        BuildTree(t, new Vector2(3.15f, 3.1f));
        // Bushes.
        var bush = Mat(new Color(0.16f, 0.34f, 0.20f));
        foreach (var bp in new[] { new Vector2(-3.2f, -3f), new Vector2(3.2f, -3f),
                                   new Vector2(-3.2f, 0.9f), new Vector2(3.2f, 0.9f) })
            Sph("Bush", t, W(bp, 0.32f), new Vector3(0.85f, 0.62f, 0.85f), bush);
    }

    void BuildStatue(Transform parent, Vector2 pos)
    {
        var stone = Mat(new Color(0.55f, 0.56f, 0.64f));
        var g = new GameObject("Statue");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        Box("Pedestal", g.transform, new Vector3(0f, 0.35f, 0f),
            new Vector3(0.62f, 0.7f, 0.62f), stone);
        Caps("Body", g.transform, new Vector3(0f, 1.25f, 0f), 0.44f, 1.15f, stone);
        Sph("Head", g.transform, new Vector3(0f, 1.98f, 0f),
            Vector3.one * 0.34f, stone);
        Cone("Robe", g.transform, new Vector3(0f, 0.68f, 0f), 0.34f, 0.75f, stone);
    }

    void BuildLantern(Transform parent, Vector2 pos, bool realLight)
    {
        var iron = Mat(new Color(0.16f, 0.15f, 0.20f));
        var glass = Mat(new Color(1f, 0.76f, 0.38f), 1.8f);
        var g = new GameObject("Lantern");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        Cyl("Post", g.transform, new Vector3(0f, 0.55f, 0f), 0.09f, 1.1f, iron);
        Box("Glass", g.transform, new Vector3(0f, 1.28f, 0f),
            new Vector3(0.30f, 0.38f, 0.30f), glass);
        Cone("Cap", g.transform, new Vector3(0f, 1.47f, 0f), 0.30f, 0.26f, iron, 4);
        if (realLight)
        {
            var lgo = new GameObject("LanternLight");
            lgo.transform.SetParent(g.transform, false);
            lgo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.38f);
            l.intensity = 0.85f;
            l.range = 4.2f;
            l.shadows = LightShadows.None;
            lanternLights.Add(l);
        }
    }

    void BuildTree(Transform parent, Vector2 pos)
    {
        var g = new GameObject("Tree");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        Cyl("Pot", g.transform, new Vector3(0f, 0.26f, 0f), 0.62f, 0.52f,
            Mat(new Color(0.55f, 0.32f, 0.20f)));
        Cone("Foliage", g.transform, new Vector3(0f, 0.45f, 0f), 0.46f, 1.55f,
             Mat(new Color(0.15f, 0.36f, 0.19f)), 10);
        Sph("FoliageBall", g.transform, new Vector3(0f, 1.15f, 0f),
            new Vector3(0.72f, 0.95f, 0.72f), Mat(new Color(0.18f, 0.40f, 0.21f)));
    }

    // Tall round pillar: square base (width = collision diameter),
    // cylinder shaft, capital. Decorative ones are taller.
    void BuildPillarVisual(Transform parent, Vector2 pos, float height,
                           bool decorative = false)
    {
        var stone = Mat(new Color(0.62f, 0.62f, 0.70f));
        var stoneDark = Mat(new Color(0.50f, 0.50f, 0.60f));
        var g = new GameObject(decorative ? "FacadeColumn" : "Pillar");
        g.transform.SetParent(parent, false);
        g.transform.position = W(pos);
        float baseW = decorative ? 0.8f : level.pillarRadius * 2f;
        Box("Base", g.transform, new Vector3(0f, 0.14f, 0f),
            new Vector3(baseW, 0.28f, baseW), stoneDark);
        Cyl("BaseRing", g.transform, new Vector3(0f, 0.34f, 0f),
            baseW * 0.88f, 0.12f, stone);
        Cyl("Shaft", g.transform, new Vector3(0f, 0.4f + height / 2f, 0f),
            baseW * 0.72f, height, stone);
        Cyl("CapitalRing", g.transform, new Vector3(0f, 0.46f + height, 0f),
            baseW * 0.9f, 0.12f, stone);
        Box("Capital", g.transform, new Vector3(0f, 0.62f + height, 0f),
            new Vector3(baseW, 0.22f, baseW), stoneDark);
    }

    void BuildPillarsAndShadows()
    {
        foreach (var p in level.pillars)
            BuildPillarVisual(root.transform, p, 1.9f);

        // Shadow quads: purple edge (slightly expanded) under near-black core.
        var edgeMat = new Material(Shader.Find("Sprites/Default"));
        edgeMat.color = new Color(0.78f, 0.28f, 1f, 1f);
        var coreMat = new Material(Shader.Find("Sprites/Default"));
        coreMat.color = new Color(0.01f, 0.0f, 0.04f, 0.97f);
        for (int i = 0; i < level.pillars.Length; i++)
        {
            shadowEdgeMeshes.Add(FlatQuad("ShadowEdge", edgeMat, 0.015f));
            shadowMeshes.Add(FlatQuad("Shadow", coreMat, 0.03f));
        }
        // Subtle safe discs (start / gem), same radius as the safe test.
        var safeMat = new Material(Shader.Find("Sprites/Default"));
        safeMat.color = new Color(0.15f, 0.85f, 0.75f, 0.20f);
        FlatDisc("StartSafe", level.startPos, level.safeRadius, safeMat, 0.012f);
        FlatDisc("GemSafe", level.gemPos, level.safeRadius, safeMat, 0.012f);
    }

    Mesh FlatQuad(string name, Material mat, float y)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.position = new Vector3(0f, y, 0f);
        var mesh = new Mesh();
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>().material = mat;
        return mesh;
    }

    void FlatDisc(string name, Vector2 centre, float radius, Material mat, float y)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        const int seg = 28;
        var verts = new Vector3[seg + 1];
        verts[0] = W(centre, y);
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            verts[i + 1] = W(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, y);
        }
        var tris = new int[seg * 3];
        for (int i = 0; i < seg; i++)
        {
            tris[i * 3] = 0; tris[i * 3 + 1] = 1 + i; tris[i * 3 + 2] = 1 + (i + 1) % seg;
        }
        var mesh = new Mesh { vertices = verts, triangles = tris };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>().material = mat;
    }

    static void SetQuad(Mesh mesh, Vector2[] poly, float expand)
    {
        Vector2 c = Vector2.zero;
        foreach (var p in poly) c += p;
        c /= poly.Length;
        var verts = new Vector3[poly.Length];
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 p = poly[i];
            if (expand > 0f)
            {
                Vector2 d = p - c;
                p += d.normalized * expand;
            }
            verts[i] = new Vector3(p.x, 0f, p.y);
        }
        mesh.Clear();
        mesh.vertices = verts;
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
    }

    void UpdateShadows()
    {
        shadowPolys = new Vector2[level.pillars.Length][];
        for (int i = 0; i < level.pillars.Length; i++)
        {
            shadowPolys[i] = ShadowMath.PillarShadowPolygon(
                level.pillars[i], level.pillarRadius, moonAngle, level.shadowLength);
            SetQuad(shadowEdgeMeshes[i], shadowPolys[i], 0.085f);
            SetQuad(shadowMeshes[i], shadowPolys[i], 0f);
        }
        UpdateMoonLight();
        UpdateMoonIcon();
    }

    void BuildGemPlatform()
    {
        var t = root.transform;
        var stone = Mat(new Color(0.45f, 0.46f, 0.58f));
        var dark = Mat(new Color(0.22f, 0.24f, 0.38f));
        var goldM = Mat(new Color(0.85f, 0.65f, 0.25f), 0.35f);
        var g = new GameObject("GemPlatform");
        g.transform.SetParent(t, false);
        g.transform.position = W(level.gemPos);
        Box("Step1", g.transform, new Vector3(0f, 0.09f, 0f),
            new Vector3(2.3f, 0.18f, 2.3f), stone);
        Box("Step2", g.transform, new Vector3(0f, 0.26f, 0f),
            new Vector3(1.8f, 0.18f, 1.8f), stone);
        Box("Pedestal", g.transform, new Vector3(0f, 0.72f, 0f),
            new Vector3(0.72f, 0.78f, 0.72f), dark);
        Box("PedestalTrim", g.transform, new Vector3(0f, 1.13f, 0f),
            new Vector3(0.86f, 0.10f, 0.86f), goldM);
        // Roped barrier: 4 gold posts + sagging red ropes (two segments each).
        var ropeMat = Mat(new Color(0.62f, 0.12f, 0.18f));
        var posts = new[]
        {
            new Vector3(-1.05f, 0f, -1.05f), new Vector3(1.05f, 0f, -1.05f),
            new Vector3(1.05f, 0f, 1.05f), new Vector3(-1.05f, 0f, 1.05f)
        };
        foreach (var p in posts)
        {
            Cyl("RopePost", g.transform, p + new Vector3(0f, 0.42f, 0f),
                0.09f, 0.84f, goldM);
            Sph("RopeBall", g.transform, p + new Vector3(0f, 0.90f, 0f),
                Vector3.one * 0.17f, goldM);
        }
        for (int i = 0; i < 4; i++)
        {
            var a = posts[i] + new Vector3(0f, 0.82f, 0f);
            var b = posts[(i + 1) % 4] + new Vector3(0f, 0.82f, 0f);
            var mid = (a + b) / 2f - new Vector3(0f, 0.16f, 0f);
            Tube("Rope", g.transform, a, mid, 0.035f, ropeMat);
            Tube("Rope", g.transform, mid, b, 0.035f, ropeMat);
        }
        // Gem: faceted bipyramid, emissive teal, separate object on pedestal.
        gemObj = new GameObject("Gem").transform;
        gemObj.SetParent(g.transform, false);
        gemObj.localPosition = new Vector3(0f, 1.62f, 0f);
        var verts = new[]
        {
            new Vector3(0f, 0.42f, 0f), new Vector3(0f, -0.55f, 0f),
            new Vector3(0.42f, 0.05f, 0f), new Vector3(0f, 0.05f, 0.42f),
            new Vector3(-0.42f, 0.05f, 0f), new Vector3(0f, 0.05f, -0.42f)
        };
        var tris = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            int a = 2 + i, b = 2 + (i + 1) % 4;
            tris.Add(0); tris.Add(b); tris.Add(a);
            tris.Add(1); tris.Add(a); tris.Add(b);
        }
        var gemMesh = new Mesh { vertices = verts, triangles = tris.ToArray() };
        gemMesh.RecalculateNormals();
        gemObj.gameObject.AddComponent<MeshFilter>().mesh = gemMesh;
        gemObj.gameObject.AddComponent<MeshRenderer>().material =
            Mat(new Color(0.15f, 0.95f, 0.85f), 1.1f);
        var gl = new GameObject("GemLight");
        gl.transform.SetParent(g.transform, false);
        gl.transform.localPosition = new Vector3(0f, 1.7f, 0f);
        var light = gl.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.2f, 0.95f, 0.85f);
        light.intensity = 1.1f;
        light.range = 4.5f;
        light.shadows = LightShadows.None;
    }

    void BuildThief()
    {
        var purple = Mat(new Color(0.34f, 0.16f, 0.62f));
        var purpleDark = Mat(new Color(0.24f, 0.11f, 0.45f));
        var black = Mat(new Color(0.05f, 0.04f, 0.09f));
        var eyeMat = Mat(new Color(0.2f, 1f, 0.92f), 2.2f);
        var tan = Mat(new Color(0.72f, 0.52f, 0.28f));

        thiefRoot = new GameObject("Thief3D").transform;
        thiefRoot.SetParent(root.transform, false);
        thiefBody = new GameObject("Body").transform;
        thiefBody.SetParent(thiefRoot, false);

        // Legs (pivot at hip via parent groups).
        legL = Limb(thiefBody, new Vector3(-0.14f, 0.42f, 0f), purpleDark);
        legR = Limb(thiefBody, new Vector3(0.14f, 0.42f, 0f), purpleDark);
        // Cloak body: cone + capsule torso.
        Cone("Cloak", thiefBody, new Vector3(0f, 0.30f, 0f), 0.40f, 0.85f, purple, 14);
        Caps("Torso", thiefBody, new Vector3(0f, 0.82f, 0f), 0.58f, 0.85f, purple);
        Cyl("Belt", thiefBody, new Vector3(0f, 0.66f, 0f), 0.60f, 0.13f, tan);
        // Arms.
        armL = Limb(thiefBody, new Vector3(-0.36f, 1.05f, 0f), purple, 0.42f);
        armR = Limb(thiefBody, new Vector3(0.36f, 1.05f, 0f), purple, 0.42f);
        // Loot bag in right hand area.
        Sph("LootBag", armR, new Vector3(0f, -0.55f, 0.06f),
            new Vector3(0.34f, 0.40f, 0.34f), tan);
        Sph("BagKnot", armR, new Vector3(0f, -0.33f, 0.06f),
            Vector3.one * 0.15f, Mat(new Color(0.95f, 0.78f, 0.30f), 0.4f));
        // Hood: sphere shell + pointed tip + black face + glowing eyes.
        Sph("Hood", thiefBody, new Vector3(0f, 1.42f, -0.03f),
            new Vector3(0.72f, 0.78f, 0.72f), purple);
        hoodTip = Cone("HoodTip", thiefBody, new Vector3(0f, 1.62f, -0.10f),
                       0.30f, 0.55f, purpleDark, 12).transform;
        hoodTip.rotation = Quaternion.Euler(-38f, 0f, 0f);
        Sph("Face", thiefBody, new Vector3(0f, 1.38f, 0.22f),
            new Vector3(0.54f, 0.58f, 0.42f), black);
        Sph("EyeL", thiefBody, new Vector3(-0.14f, 1.43f, 0.41f),
            Vector3.one * 0.17f, eyeMat);
        Sph("EyeR", thiefBody, new Vector3(0.14f, 1.43f, 0.41f),
            Vector3.one * 0.17f, eyeMat);
        // Soft contact disc under thief (thin dark cylinder).
        Cyl("ContactShadow", thiefRoot, new Vector3(0f, 0.045f, 0f),
            0.85f, 0.02f, Mat(new Color(0.05f, 0.04f, 0.12f)));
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

    static RectTransform Rect(GameObject go, Vector2 aMin, Vector2 aMax,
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
        Rect(go, aMin, aMax, oMin, oMax);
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
        Rect(go, aMin, aMax, oMin, oMax);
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
        Rect(go, new Vector2(0.22f, yMin), new Vector2(0.78f, yMax),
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
        if (FindObjectOfType<EventSystem>() == null)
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

        // Gold-framed top bar, inside the safe area.
        MakeImage(c, "HudFrame", quadSprite, Gold,
                  new Vector2(sx0, sy1), new Vector2(sx1, sy1),
                  new Vector2(10f, -166f), new Vector2(-10f, -10f));
        var hudInner = MakeImage(c, "HudInner", quadSprite,
                  new Color(0.10f, 0.08f, 0.26f, 0.97f),
                  new Vector2(sx0, sy1), new Vector2(sx1, sy1),
                  new Vector2(20f, -156f), new Vector2(-20f, -20f));
        hudText = MakeText(hudInner.transform, "LEVEL 1 3D   STEAL THE GEM!", 42,
                  Color.white, new Vector2(0f, 0.5f), new Vector2(1f, 1f),
                  new Vector2(16f, 0f), new Vector2(-150f, 0f));
        // Best-fit + wrap: the long HUD line (level/objective/time/moves)
        // shrinks to fit its rect instead of overflowing and clipping,
        // and the reserved 150px on the right keeps it clear of pause.
        hudText.resizeTextForBestFit = true;
        hudText.resizeTextMinSize = 24;
        hudText.resizeTextMaxSize = 42;
        hudText.horizontalOverflow = HorizontalWrapMode.Wrap;
        hintText = MakeText(hudInner.transform, "Tap to move", 36,
                  new Color(0.85f, 0.82f, 1f),
                  new Vector2(0f, 0f), new Vector2(1f, 0.5f),
                  new Vector2(16f, 0f), new Vector2(-150f, 0f));
        hintText.resizeTextForBestFit = true;
        hintText.resizeTextMinSize = 22;
        hintText.resizeTextMaxSize = 36;
        hintText.horizontalOverflow = HorizontalWrapMode.Wrap;

        // Pause button, clear of the text, inside the safe area.
        var pauseGo = UIObject("PauseButton", c);
        var pImg = pauseGo.AddComponent<Image>();
        pImg.sprite = circleSprite;
        pImg.color = new Color(0.30f, 0.22f, 0.55f, 0.95f);
        pImg.raycastTarget = true;
        var prt = (RectTransform)pauseGo.transform;
        prt.anchorMin = prt.anchorMax = new Vector2(sx1, sy1);
        prt.pivot = new Vector2(1f, 1f);
        prt.anchoredPosition = new Vector2(-30f, -30f);
        prt.sizeDelta = new Vector2(96f, 96f);
        var pBtn = pauseGo.AddComponent<Button>();
        pBtn.targetGraphic = pImg;
        pBtn.onClick.AddListener(() => SetPaused(true));
        MakeText(pauseGo.transform, "II", 54, Gold,
                 Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // Moon zone: gold-framed panel, dotted arc, glowing crescent.
        MakeImage(c, "MoonFrame", quadSprite, Gold,
                  new Vector2(sx0, sy0), new Vector2(sx1, sy0),
                  new Vector2(10f, 10f), new Vector2(-10f, 352f));
        var panel = MakeImage(c, "MoonPanel", quadSprite,
                  new Color(0.10f, 0.08f, 0.26f, 0.95f),
                  new Vector2(sx0, sy0), new Vector2(sx1, sy0),
                  new Vector2(20f, 20f), new Vector2(-20f, 342f));
        MakeText(panel.transform, "MOON SLIDER", 42, Gold,
                 new Vector2(0f, 1f), new Vector2(1f, 1f),
                 new Vector2(0f, -64f), new Vector2(0f, -6f));
        MakeText(panel.transform, "<   drag to move moon   >", 36,
                 new Color(0.95f, 0.85f, 0.55f, 0.9f),
                 new Vector2(0f, 0f), new Vector2(1f, 0f),
                 new Vector2(0f, 8f), new Vector2(0f, 56f));
        for (int i = 0; i <= 14; i++)
        {
            float tt = -1f + i * (2f / 14f);
            var dot = MakeImage(panel.transform, "ArcDot", circleSprite,
                        new Color(1f, 0.90f, 0.60f, 0.4f),
                        new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                        Vector2.zero, Vector2.zero);
            dot.rectTransform.sizeDelta = new Vector2(12f, 12f);
            dot.rectTransform.anchoredPosition =
                new Vector2(tt * 420f, 120f + 70f * (1f - tt * tt));
        }
        var iconGo = UIObject("MoonIcon", panel.transform);
        moonIcon = (RectTransform)iconGo.transform;
        moonIcon.anchorMin = moonIcon.anchorMax = new Vector2(0.5f, 0f);
        moonIcon.pivot = new Vector2(0.5f, 0.5f);
        moonIcon.sizeDelta = new Vector2(180f, 180f);
        MakeImage(iconGo.transform, "MoonGlow", circleSprite,
                  new Color(1f, 0.85f, 0.40f, 0.28f),
                  Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var disc = MakeImage(iconGo.transform, "MoonDisc", circleSprite,
                  new Color(1f, 0.88f, 0.50f, 1f),
                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                  Vector2.zero, Vector2.zero);
        disc.rectTransform.sizeDelta = new Vector2(104f, 104f);
        var cut = MakeImage(iconGo.transform, "MoonCut", circleSprite,
                  new Color(0.10f, 0.08f, 0.26f, 1f),
                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                  Vector2.zero, Vector2.zero);
        cut.rectTransform.sizeDelta = new Vector2(92f, 92f);
        cut.rectTransform.anchoredPosition = new Vector2(30f, 14f);

        // Overlay for pause / win / caught.
        overlay = UIObject("Overlay", c);
        var oImg = overlay.AddComponent<Image>();
        oImg.sprite = quadSprite;
        oImg.color = new Color(0.08f, 0.06f, 0.20f, 0.90f);
        oImg.raycastTarget = true;
        Rect(overlay, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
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
            new Vector2(t * 420f, 120f + 70f * (1f - t * t));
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
        return screenPos.y < Screen.height * 0.19f;
    }

    bool InHudZone(Vector2 screenPos)
    {
        return screenPos.y > Screen.height * 0.91f;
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
                                 : Mathf.Sin(Time.time * 2.2f) * 0.02f;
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
            hudText.text = "LEVEL 1 3D   STEAL THE GEM!   " +
                           elapsed.ToString("0") + "s  Moves " + moonMoves;
        if (hintText != null) hintText.text = "Tap to move";
    }

    void Update()
    {
        // Ambient animation even when paused/finished.
        if (gemObj != null)
        {
            gemObj.Rotate(0f, 55f * Time.deltaTime, 0f);
            var p = gemObj.localPosition;
            p.y = 1.62f + Mathf.Sin(Time.time * 2.4f) * 0.07f;
            gemObj.localPosition = p;
        }
        for (int i = 0; i < lanternLights.Count; i++)
            lanternLights[i].intensity =
                0.85f + Mathf.Sin(Time.time * 9f + i * 1.7f) * 0.10f;

        if (paused || finished) return;
        elapsed += Time.deltaTime;
        HandleInput();
        MoveThief(Time.deltaTime);
        CheckExposureAndWin(Time.deltaTime);
        UpdateHud();
    }
}
