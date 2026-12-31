using UnityEngine;

/// <summary>
/// Level definition. ScriptableObject so real level assets can be authored
/// in the editor later; Step 1 uses the hardcoded test level below.
/// All tuning values live here so they are editable in the Inspector.
/// </summary>
[CreateAssetMenu(menuName = "Shadow Thief/Level Data")]
public class LevelData : ScriptableObject
{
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

    [Header("Guard (Step 2)")]
    public Vector2[] guardWaypoints = new Vector2[0];
    public float guardSpeed = 1.5f;           // units per second
    public float guardWaitTime = 1f;          // seconds waited at each waypoint
    public float guardRadius = 0.34f;
    public float guardTorchAngle = 60f;       // full cone angle, degrees
    public float guardTorchRange = 3f;        // units

    [Header("Stars (used from Step 3)")]
    public int starMoonMoves = 3;
    public float starTimeSeconds = 45f;

    /// <summary>Test level. Step 1: verified solvable with a pure-shadow
    /// route (grid BFS over position x moon angle). Step 2 adds a guard
    /// patrolling horizontally across the middle; re-verified solvable
    /// with guard timing in the search (wait for the patrol gap / use
    /// pillar line-of-sight blocks).</summary>
    public static LevelData CreateTestLevel()
    {
        var level = CreateInstance<LevelData>();
        level.pillars = new[]
        {
            new Vector2(-0.8f, -4.0f),
            new Vector2(-1.8f, -3.0f),
            new Vector2( 1.6f, -1.8f),
            new Vector2(-1.6f, -0.2f),
            new Vector2( 1.6f,  1.4f),
            new Vector2(-1.2f,  3.0f)
        };
        // Guard patrols across the middle, pausing 1s at each end facing
        // outward, which opens a safe crossing window behind him.
        level.guardWaypoints = new[]
        {
            new Vector2( 1.9f, 0.6f),
            new Vector2(-1.9f, 0.6f)
        };
        return level;
    }
}
