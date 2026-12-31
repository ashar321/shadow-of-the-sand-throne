using UnityEngine;

/// <summary>
/// Single source of truth for shadows: the polygon computed here is BOTH
/// drawn (mesh) and used for the "is the thief in shadow?" test.
/// No URP / visual shadows are involved.
/// </summary>
public static class ShadowMath
{
    /// <summary>Shadow direction for a moon angle in degrees (-70..+70).
    /// 0 degrees = shadow falls straight up (+Y); positive tilts right.</summary>
    public static Vector2 Direction(float moonAngleDeg)
    {
        float a = moonAngleDeg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(a), Mathf.Cos(a));
    }

    /// <summary>Quad polygon of a round pillar's shadow: base edge across the
    /// pillar, extruded by the fixed shadow length along the moon direction.</summary>
    public static Vector2[] PillarShadowPolygon(Vector2 pillarPos, float pillarRadius,
                                                float moonAngleDeg, float shadowLength)
    {
        Vector2 dir = Direction(moonAngleDeg);
        Vector2 perp = new Vector2(dir.y, -dir.x);
        Vector2 tip = pillarPos + dir * shadowLength;
        return new[]
        {
            pillarPos + perp * pillarRadius,
            pillarPos - perp * pillarRadius,
            tip - perp * pillarRadius,
            tip + perp * pillarRadius
        };
    }

    /// <summary>Even-odd point-in-polygon test (works for the convex shadow quad).</summary>
    public static bool PointInPolygon(Vector2 point, Vector2[] poly)
    {
        bool inside = false;
        int n = poly.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector2 a = poly[i];
            Vector2 b = poly[j];
            if ((a.y > point.y) != (b.y > point.y))
            {
                float xAtY = (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x;
                if (point.x < xAtY) inside = !inside;
            }
        }
        return inside;
    }
}
