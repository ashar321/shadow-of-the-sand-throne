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

    [Header("Stars (used from Step 3)")]
    public int starMoonMoves = 3;
    public float starTimeSeconds = 45f;

    /// <summary>Step 1 test level. Verified solvable with a pure-shadow route
    /// (grid BFS over position x moon angle) and with short light dashes.</summary>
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
        return level;
    }
}
