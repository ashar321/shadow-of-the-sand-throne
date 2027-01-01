using System.Collections.Generic;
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

    /// <summary>Clip a polygon to an axis-aligned rectangle (the courtyard
    /// inner wall faces) with Sutherland-Hodgman. The clipped polygon is
    /// BOTH drawn and used for the safe test, so shadows never spill over
    /// walls visually or count as safe outside them, at any moon angle.</summary>
    public static Vector2[] ClipToRect(Vector2[] poly, Vector2 min, Vector2 max)
    {
        var output = new List<Vector2>(poly);
        // Clip against x >= min.x, x <= max.x, y >= min.y, y <= max.y.
        for (int edge = 0; edge < 4 && output.Count > 0; edge++)
        {
            var input = output;
            output = new List<Vector2>();
            for (int i = 0; i < input.Count; i++)
            {
                Vector2 cur = input[i];
                Vector2 prev = input[(i + input.Count - 1) % input.Count];
                bool curIn = Inside(cur, edge, min, max);
                bool prevIn = Inside(prev, edge, min, max);
                if (curIn)
                {
                    if (!prevIn) output.Add(Intersect(prev, cur, edge, min, max));
                    output.Add(cur);
                }
                else if (prevIn)
                {
                    output.Add(Intersect(prev, cur, edge, min, max));
                }
            }
        }
        return output.ToArray();
    }

    static bool Inside(Vector2 p, int edge, Vector2 min, Vector2 max)
    {
        if (edge == 0) return p.x >= min.x;
        if (edge == 1) return p.x <= max.x;
        if (edge == 2) return p.y >= min.y;
        return p.y <= max.y;
    }

    static Vector2 Intersect(Vector2 a, Vector2 b, int edge, Vector2 min, Vector2 max)
    {
        float t;
        if (edge == 0) t = (min.x - a.x) / (b.x - a.x);
        else if (edge == 1) t = (max.x - a.x) / (b.x - a.x);
        else if (edge == 2) t = (min.y - a.y) / (b.y - a.y);
        else t = (max.y - a.y) / (b.y - a.y);
        return a + (b - a) * Mathf.Clamp01(t);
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
