extends CharacterBody2D
## Palace guard: patrol, vision cone, alert/chase, spear combat.
## Armoured drawing: helmet + plume, breastplate, shield, spear.

signal died(guard: Node)

const GRAVITY := 1400.0
var hp := 60.0
var max_hp := 60.0
var facing := -1
var patrol_min := 0.0
var patrol_max := 0.0
var alert := false
var dead := false
var is_boss := false
var attack_cd := 0.0
var hurt_timer := 0.0
var walk_phase := 0.0
var game: Node = null
var label_name := "Guard"

func setup(p_min: float, p_max: float, boss: bool, gname: String) -> void:
    patrol_min = p_min
    patrol_max = p_max
    is_boss = boss
    label_name = gname
    if boss:
        hp = 160.0
        max_hp = 160.0
        scale = Vector2(1.18, 1.18)

func _ready() -> void:
    add_to_group("guards")
    var shape := CollisionShape2D.new()
    var rect := RectangleShape2D.new()
    rect.size = Vector2(38, 92)
    shape.shape = rect
    shape.position = Vector2(0, -46)
    add_child(shape)

func can_see(player: Node2D) -> bool:
    if dead or player == null:
        return false
    var to := player.global_position - global_position
    var dist := to.length()
    if dist > 430.0:
        return false
    if signf(to.x) != float(facing) and dist > 70.0:
        return false
    if absf(to.y) > 190.0:
        return false
    if player.get("crouching") and dist > 240.0:
        return false
    return true

func _physics_process(delta: float) -> void:
    if dead:
        return
    attack_cd = maxf(0.0, attack_cd - delta)
    hurt_timer = maxf(0.0, hurt_timer - delta)
    if not is_on_floor():
        velocity.y += GRAVITY * delta
    var player: Node2D = get_tree().get_first_node_in_group("player")
    var speed := 85.0
    if player and can_see(player):
        if not alert and game:
            game.play_sfx("alert")
        alert = true
    if alert and player:
        var dx := player.global_position.x - global_position.x
        facing = 1 if dx > 0.0 else -1
        if absf(dx) > 78.0:
            velocity.x = signf(dx) * (215.0 if is_boss else 185.0)
        else:
            velocity.x = 0.0
            if attack_cd == 0.0 and absf(player.global_position.y - global_position.y) < 110.0:
                attack_cd = 1.05
                if game:
                    game.play_sfx("spear")
                player.call("take_damage", 16.0 if is_boss else 11.0, global_position.x)
        if absf(dx) > 900.0:
            alert = false
    else:
        velocity.x = float(facing) * speed
        if global_position.x < patrol_min:
            facing = 1
        elif global_position.x > patrol_max:
            facing = -1
    if absf(velocity.x) > 10.0:
        walk_phase += delta * absf(velocity.x) * 0.04
    move_and_slide()
    queue_redraw()

func take_hit(damage: float, from_x: float, silent: bool) -> void:
    if dead:
        return
    hp -= damage
    hurt_timer = 0.3
    alert = true
    facing = 1 if from_x > global_position.x else -1
    velocity.x = signf(global_position.x - from_x) * 200.0
    if game:
        game.spawn_hit(global_position + Vector2(0, -70), silent)
    if hp <= 0.0:
        dead = true
        velocity = Vector2.ZERO
        died.emit(self)
    queue_redraw()

func _draw() -> void:
    var f := float(facing)
    # vision cone
    if not dead:
        var cone_col := Color(1.0, 0.35, 0.25, 0.16) if alert else Color(1.0, 0.85, 0.35, 0.12)
        draw_colored_polygon(PackedVector2Array([
            Vector2(10 * f, -96), Vector2(430 * f, -190), Vector2(430 * f, -6)]), cone_col)
    var pts := PackedVector2Array()
    for i in 24:
        var a := TAU * float(i) / 24.0
        pts.append(Vector2(cos(a) * 32.0, 2.0 + sin(a) * 7.0))
    draw_colored_polygon(pts, Color(0, 0, 0, 0.35))
    if dead:
        draw_set_transform(Vector2(0, -14), f * 1.35, Vector2.ONE)
    var hurt := hurt_timer > 0.0
    var armour := Color(0.62, 0.20, 0.22) if hurt else Color(0.45, 0.48, 0.58)
    var armour_dark := Color(0.28, 0.30, 0.40)
    var cloth := Color(0.42, 0.12, 0.16) if is_boss else Color(0.30, 0.16, 0.34)
    var gold := Color(0.95, 0.76, 0.31)
    var swing := sin(walk_phase) * 16.0
    draw_line(Vector2(-5, -44), Vector2(-5 - swing * f, -4), armour_dark, 12.0)
    draw_line(Vector2(6, -44), Vector2(6 + swing * f, -4), armour_dark, 12.0)
    # skirt of cloth + breastplate
    draw_colored_polygon(PackedVector2Array([
        Vector2(-16, -58), Vector2(16, -58), Vector2(20, -30), Vector2(-20, -30)]), cloth)
    draw_colored_polygon(PackedVector2Array([
        Vector2(-17, -96), Vector2(17, -96), Vector2(14, -54), Vector2(-14, -54)]), armour)
    draw_line(Vector2(-17, -80), Vector2(17, -80), gold, 3.0)
    draw_circle(Vector2(0, -74), 6.0, gold)
    # shield on front arm
    draw_colored_polygon(PackedVector2Array([
        Vector2(16 * f, -92), Vector2(34 * f, -86), Vector2(32 * f, -44),
        Vector2(22 * f, -32), Vector2(14 * f, -46)]), armour_dark)
    draw_circle(Vector2(23 * f, -64), 6.0, gold)
    # spear arm (thrusts when attacking)
    var thrust := 26.0 if attack_cd > 0.82 else 0.0
    var hand := Vector2((20.0 + thrust) * f, -70)
    draw_line(Vector2(10 * f, -88), hand, armour, 10.0)
    draw_line(hand + Vector2(-34 * f, 26), hand + Vector2(58 * f, -44), Color(0.40, 0.26, 0.13), 5.0)
    draw_colored_polygon(PackedVector2Array([
        hand + Vector2(58 * f, -44), hand + Vector2(76 * f, -58), hand + Vector2(52 * f, -34)]),
        Color(0.88, 0.90, 0.94))
    # helmet, plume, face
    draw_circle(Vector2(2 * f, -106), 15.0, Color(0.85, 0.62, 0.45))
    draw_arc(Vector2(0, -108), 17.0, PI, TAU, 20, armour, 9.0)
    draw_rect(Rect2(-17, -112, 34, 7), armour_dark)
    draw_colored_polygon(PackedVector2Array([
        Vector2(-4, -124), Vector2(10 * f, -142), Vector2(16 * f, -122), Vector2(4, -118)]),
        Color(0.78, 0.16, 0.18))
    draw_circle(Vector2(9 * f, -104), 2.4, Color(0.05, 0.05, 0.08))
    if dead:
        draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
    # hp bar + alert mark
    if not dead and hp < max_hp:
        draw_rect(Rect2(-30, -152, 60, 7), Color(0, 0, 0, 0.55))
        draw_rect(Rect2(-29, -151, 58.0 * hp / max_hp, 5), Color(0.85, 0.25, 0.22))
    if alert and not dead:
        draw_string(ThemeDB.fallback_font, Vector2(-5, -158), "!",
            HORIZONTAL_ALIGNMENT_LEFT, -1, 34, Color(1.0, 0.30, 0.22))
