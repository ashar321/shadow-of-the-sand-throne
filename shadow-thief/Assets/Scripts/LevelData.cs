using UnityEngine;

/// <summary>One guard's patrol. Serializable so it shows in the Inspector.</summary>
[System.Serializable]
public class GuardPatrol
{
    public Vector2[] waypoints = new Vector2[0];
    public float speed = 1.5f;
    public float waitTime = 1f;
    public float torchRange = 3f;
    public float torchAngle = 60f;          // full cone angle, degrees

    public GuardPatrol() { }
    public GuardPatrol(Vector2[] wps, float spd = 1.5f, float wait = 1f,
                       float range = 3f, float angle = 60f)
    {
        waypoints = wps; speed = spd; waitTime = wait;
        torchRange = range; torchAngle = angle;
    }
}

/// <summary>
/// Level definition. ScriptableObject so real level assets can be authored
/// in the editor later; Step 4 defines the 10 handmade levels in code below.
/// All tuning values live here so they are editable in the Inspector.
/// </summary>
[CreateAssetMenu(menuName = "Shadow Thief/Level Data")]
public class LevelData : ScriptableObject
{
    [Header("Identity")]
    public string levelTitle = "";
    public string hintText = "Drag to move - stay in shadow!";

    [Header("Layout")]
    public Vector2 startPos = new Vector2(0f, -4.35f);
    public Vector2 gemPos = new Vector2(0f, 4.35f);
    public float safeRadius = 0.8f;          // start & gem platforms are always safe
    public Vector2[] pillars = new Vector2[0];
    public float pillarRadius = 0.45f;
    public Vector2 playfieldHalf = new Vector2(2.8f, 5.6f);

    [Header("Moon / shadows")]
    public float moonMinAngle = -70f;
    public float moonMaxAngle = 70f;
    public float moonStartAngle = 0f;
    public float shadowLength = 4.2f;

    [Header("Thief")]
    public float moveSpeed = 3f;              // units per second
    public float thiefRadius = 0.28f;
    public float exposureLimit = 0.5f;        // seconds in light before caught

    [Header("Guards")]
    public GuardPatrol[] guards = new GuardPatrol[0];
    public float guardRadius = 0.34f;

    [Header("Stars")]
    public int starMoonMoves = 3;
    public float starTimeSeconds = 45f;

    static Vector2 V(float x, float y) { return new Vector2(x, y); }

    static LevelData Make(string title, string hint, Vector2[] pillars,
                          GuardPatrol[] guards, int starMoves, float starTime,
                          float shadowLength = 4.2f, float pillarRadius = 0.45f,
                          float moonStart = 0f,
                          Vector2? start = null, Vector2? gem = null)
    {
        var l = CreateInstance<LevelData>();
        l.levelTitle = title;
        l.hintText = hint;
        l.pillars = pillars;
        l.guards = guards ?? new GuardPatrol[0];
        l.starMoonMoves = starMoves;
        l.starTimeSeconds = starTime;
        l.shadowLength = shadowLength;
        l.pillarRadius = pillarRadius;
        l.moonStartAngle = moonStart;
        if (start.HasValue) l.startPos = start.Value;
        if (gem.HasValue) l.gemPos = gem.Value;
        return l;
    }

    /// <summary>
    /// The 10 handmade levels (Step 4):
    ///  1-2 tutorial (1: drag-move, no guard; 2: moon-drag, no guard)
    ///  3-5 one guard, 6-8 tighter shadow routes (shorter/narrower shadows,
    ///  faster/wider guards), 9-10 two guards.
    /// Every level verified solvable by grid BFS/Dijkstra over
    /// position x moon angle x guard-patrol phase, allowing the game's
    /// 0.5s light-exposure dashes, pillar movement blocking, torch
    /// cone + pillar line-of-sight blocking, and waiting for patrol gaps.
    /// </summary>
    public static LevelData[] CreateLevels()
    {
        return new[]
        {
            // 1 - tutorial: drag to move, no guard, few pillars
            Make("First Shadow",
                 "Drag to move - stay in shadow!",
                 new[] { V(-0.9f,-3.0f), V(0.9f,-1.2f), V(-0.9f,0.6f), V(0.9f,2.4f) },
                 null, starMoves: 2, starTime: 25f),
            // 2 - tutorial: drag the moon to swing shadows, no guard
            Make("Move the Moon",
                 "Drag the moon below to swing the shadows!",
                 new[] { V(-1.6f,-3.2f), V(1.6f,-1.6f), V(-1.6f,0.0f),
                         V(1.6f,1.6f), V(-0.8f,3.2f) },
                 null, starMoves: 4, starTime: 35f, shadowLength: 3.6f),
            // 3 - first guard (the verified Step 2/3 test layout)
            Make("First Guard",
                 "Avoid the torch - pillars block his sight!",
                 new[] { V(-0.8f,-4.0f), V(-1.8f,-3.0f), V(1.6f,-1.8f),
                         V(-1.6f,-0.2f), V(1.6f,1.4f), V(-1.2f,3.0f) },
                 new[] { new GuardPatrol(new[] { V(1.9f,0.6f), V(-1.9f,0.6f) }) },
                 starMoves: 3, starTime: 40f),
            // 4 - vertical patrol
            Make("Crossing Guard",
                 "Cross behind him while he waits.",
                 new[] { V(-1.7f,-3.2f), V(1.2f,-2.0f), V(-1.2f,-0.6f),
                         V(1.7f,0.8f), V(-1.7f,2.2f), V(0.8f,3.4f) },
                 new[] { new GuardPatrol(new[] { V(0f,-1.2f), V(0f,1.8f) }) },
                 starMoves: 4, starTime: 45f),
            // 5 - low horizontal patrol, denser pillars
            Make("Low Patrol",
                 "Short dashes through light are okay - 0.5s!",
                 new[] { V(-1.9f,-3.4f), V(0.2f,-2.6f), V(1.9f,-1.2f),
                         V(-0.9f,-0.2f), V(-1.9f,1.2f), V(1.2f,2.0f), V(-0.4f,3.4f) },
                 new[] { new GuardPatrol(new[] { V(-2.0f,-0.9f), V(2.0f,-0.9f) }) },
                 starMoves: 5, starTime: 45f),
            // 6 - tighter: shorter, narrower shadows; faster guard
            Make("Thin Shadows",
                 "Shadows are shorter here. Plan your moon moves.",
                 new[] { V(-1.6f,-3.6f), V(1.4f,-2.8f), V(-1.4f,-1.4f),
                         V(1.6f,0.0f), V(-1.6f,1.4f), V(1.2f,2.8f) },
                 new[] { new GuardPatrol(new[] { V(2.0f,1.2f), V(-2.0f,1.2f) },
                                         spd: 1.6f, wait: 0.8f) },
                 starMoves: 5, starTime: 50f,
                 shadowLength: 3.6f, pillarRadius: 0.42f),
            // 7 - offset start/gem, diagonal patrol
            Make("Diagonal Watch",
                 "He cuts across the room. Time your crossing.",
                 new[] { V(1.6f,-3.4f), V(-1.5f,-2.2f), V(1.5f,-0.8f),
                         V(-1.5f,0.6f), V(1.4f,2.0f), V(-0.8f,3.2f) },
                 new[] { new GuardPatrol(new[] { V(-1.8f,-1.8f), V(1.8f,1.6f) }) },
                 starMoves: 5, starTime: 50f, shadowLength: 3.8f,
                 start: V(-1.4f,-4.35f), gem: V(1.4f,4.35f)),
            // 8 - tighter still, moon starts tilted, long torch
            Make("Tilted Moon",
                 "The moon starts tilted. Straighten your path.",
                 new[] { V(-1.8f,-3.2f), V(0.4f,-2.8f), V(1.9f,-1.4f),
                         V(-1.0f,-0.4f), V(1.2f,0.8f), V(-1.8f,1.9f),
                         V(0.8f,2.7f), V(-0.8f,3.7f) },
                 new[] { new GuardPatrol(new[] { V(0f,0.2f), V(0f,3.0f) },
                                         spd: 1.7f, wait: 0.7f, range: 3.2f) },
                 starMoves: 6, starTime: 55f,
                 shadowLength: 3.4f, pillarRadius: 0.42f, moonStart: 40f),
            // 9 - two guards, opposite horizontal patrols
            Make("Double Watch",
                 "Two torches. Wait for both gaps.",
                 new[] { V(-1.7f,-3.4f), V(1.6f,-2.4f), V(-1.6f,-1.0f),
                         V(1.7f,0.4f), V(-1.7f,1.8f), V(1.2f,3.0f) },
                 new[]
                 {
                     new GuardPatrol(new[] { V(-2.0f,-1.7f), V(2.0f,-1.7f) }),
                     new GuardPatrol(new[] { V(2.0f,1.4f), V(-2.0f,1.4f) })
                 },
                 starMoves: 6, starTime: 60f, shadowLength: 3.8f),
            // 10 - finale: two faster guards, tightest shadows
            Make("The Vault",
                 "The last gem. Two guards, thin shadows. Go.",
                 new[] { V(-0.9f,-3.6f), V(1.6f,-2.7f), V(-1.7f,-1.6f),
                         V(1.3f,-0.4f), V(-1.4f,0.8f), V(1.7f,1.9f),
                         V(-0.8f,3.0f), V(0.9f,3.8f) },
                 new[]
                 {
                     new GuardPatrol(new[] { V(-2.0f,-0.2f), V(2.0f,-0.2f) },
                                     spd: 1.7f, wait: 0.7f, range: 3.1f),
                     new GuardPatrol(new[] { V(1.8f,3.2f), V(-1.8f,0.8f) },
                                     spd: 1.6f, wait: 0.8f, range: 3.1f)
                 },
                 starMoves: 7, starTime: 70f,
                 shadowLength: 3.4f, pillarRadius: 0.42f, moonStart: -30f),
        };
    }

    /// <summary>Back-compat: the old Step 1-3 test level = level 3.</summary>
    public static LevelData CreateTestLevel() { return CreateLevels()[2]; }
}
