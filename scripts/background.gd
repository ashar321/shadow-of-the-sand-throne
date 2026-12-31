extends Node2D
## Parallax palace skyline drawn procedurally: dusk gradient, moon, domes,
## minarets, lit windows. One instance per ParallaxLayer with a depth tint.

var tint := Color(0.16, 0.10, 0.34)
var seed_offset := 0.0
var sky := false

func _draw() -> void:
    if sky:
        # dusk gradient bands + stars + moon (screen-size, mirrored by layer)
        var bands := [
            Color(0.10, 0.05, 0.28), Color(0.20, 0.09, 0.38),
            Color(0.38, 0.14, 0.42), Color(0.62, 0.24, 0.36),
            Color(0.85, 0.42, 0.30)]
        for i in bands.size():
            draw_rect(Rect2(-200, i * 150 - 100, 2200, 152), bands[i])
        var rng := RandomNumberGenerator.new()
        rng.seed = 1518
        for i in 110:
            var p := Vector2(rng.randf_range(-100, 1900), rng.randf_range(-60, 330))
            draw_circle(p, rng.randf_range(1.0, 2.4), Color(1, 1, 1, rng.randf_range(0.25, 0.8)))
        draw_circle(Vector2(1420, 120), 92.0, Color(1.0, 0.92, 0.72, 0.25))
        draw_circle(Vector2(1420, 120), 64.0, Color(1.0, 0.93, 0.76))
        draw_circle(Vector2(1396, 104), 12.0, Color(0.92, 0.84, 0.66))
        draw_circle(Vector2(1446, 140), 9.0, Color(0.92, 0.84, 0.66))
        return
    # skyline silhouette repeated across mirrored width
    var rng := RandomNumberGenerator.new()
    rng.seed = int(seed_offset) + 77
    var x := -300.0
    while x < 2100.0:
        var w := rng.randf_range(150.0, 300.0)
        var h := rng.randf_range(180.0, 380.0)
        var base := 720.0
        draw_rect(Rect2(x, base - h, w, h), tint)
        # dome
        var dome_r := w * rng.randf_range(0.30, 0.46)
        var dome_c := Vector2(x + w * 0.5, base - h)
        var pts := PackedVector2Array()
        for i in 25:
            var a := PI + PI * float(i) / 24.0
            pts.append(dome_c + Vector2(cos(a) * dome_r, sin(a) * dome_r * 0.82))
        pts.append(Vector2(dome_c.x + dome_r, base - h + 4))
        pts.append(Vector2(dome_c.x - dome_r, base - h + 4))
        draw_colored_polygon(pts, tint)
        draw_line(dome_c + Vector2(0, -dome_r * 0.82), dome_c + Vector2(0, -dome_r * 0.82 - 34), tint, 6.0)
        draw_circle(dome_c + Vector2(0, -dome_r * 0.82 - 40), 7.0, tint)
        # minaret sometimes
        if rng.randf() < 0.55:
            var mx := x + w + rng.randf_range(6.0, 40.0)
            var mh := h + rng.randf_range(90.0, 190.0)
            draw_rect(Rect2(mx, base - mh, 30, mh), tint)
            draw_colored_polygon(PackedVector2Array([
                Vector2(mx - 8, base - mh), Vector2(mx + 15, base - mh - 74),
                Vector2(mx + 38, base - mh)]), tint)
            draw_rect(Rect2(mx - 6, base - mh + 60, 42, 10), tint)
        # lit arched windows
        for i in int(w / 46.0):
            for j in int(h / 74.0):
                if rng.randf() < 0.42:
                    var wp := Vector2(x + 24 + i * 46, base - h + 42 + j * 74)
                    draw_rect(Rect2(wp.x, wp.y, 13, 22), Color(1.0, 0.76, 0.38, 0.9))
                    draw_circle(wp + Vector2(6.5, 0), 6.5, Color(1.0, 0.76, 0.38, 0.9))
        x += w + rng.randf_range(24.0, 90.0)
