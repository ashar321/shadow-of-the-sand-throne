extends CharacterBody2D
## The assassin: run / jump / crouch / slide / WALL RUN / attack combo /
## block / stealth takedown / sand rewind. Drawn procedurally (hooded cloak,
## red sash, dagger) with animated limbs — no stick figure.

signal health_changed(hp: float, max_hp: float)
signal sand_changed(sand: float, max_sand: float)
signal died

const SPEED := 360.0
const JUMP_VELOCITY := -760.0
const GRAVITY := 1400.0
const MAX_HP := 100.0
const MAX_SAND := 100.0

var hp := MAX_HP
var sand := MAX_SAND
var facing := 1
var touch_dir := 0.0 # set by gesture joystick in main
var crouching := false
var blocking := false
var wall_running := false
var wall_dir := 0
var wall_time := 0.0
var attack_timer := 0.0
var combo := 0
var combo_timer := 0.0
var hurt_timer := 0.0
var walk_phase := 0.0
var dead := false
var rewinding := false
var history: Array = [] # [pos, hp, sand]
var history_timer := 0.0
var game: Node = null # main, for guard queries / sfx

func _ready() -> void:
    add_to_group("player")
    var shape := CollisionShape2D.new()
    var rect := RectangleShape2D.new()
    rect.size = Vector2(34, 84)
    shape.shape = rect
    shape.position = Vector2(0, -42)
    add_child(shape)
    floor_snap_length = 12.0

func input_dir() -> float:
    var d := Input.get_axis("ui_left", "ui_right")
    if absf(touch_dir) > 0.15:
        d = touch_dir
    return clampf(d, -1.0, 1.0)

func _physics_process(delta: float) -> void:
    if dead:
        return
    attack_timer = maxf(0.0, attack_timer - delta)
    combo_timer = maxf(0.0, combo_timer - delta)
    if combo_timer == 0.0:
        combo = 0
    hurt_timer = maxf(0.0, hurt_timer - delta)
    sand = minf(MAX_SAND, sand + delta * 4.0)
    sand_changed.emit(sand, MAX_SAND)
    var dir := input_dir()
    if dir != 0.0:
        facing = 1 if dir > 0.0 else -1

    # --- rewind (hold) ---
    rewinding = false
    if Input.is_key_pressed(KEY_R) or rewind_held:
        if sand > 1.0 and history.size() > 2:
            rewinding = true
            sand = maxf(0.0, sand - delta * 38.0)
            var steps := int(delta * 30.0) + 1
            for i in steps:
                if history.size() > 1:
                    history.pop_back()
            var snap: Array = history[history.size() - 1]
            global_position = snap[0]
            hp = maxf(hp, snap[1])
            velocity = Vector2.ZERO
            health_changed.emit(hp, MAX_HP)
            queue_redraw()
            return
    history_timer += delta
    if history_timer >= 0.08:
        history_timer = 0.0
        history.append([global_position, hp, sand])
        if history.size() > 90:
            history.pop_front()

    # --- wall run ---
    var on_wall := is_on_wall()
    if wall_running:
        wall_time += delta
        velocity.x = wall_dir * SPEED * 0.55
        velocity.y = -330.0 + wall_time * 260.0 # climbs, then gravity wins
        if wall_time > 1.15 or is_on_floor() or not on_wall:
            wall_running = false
        if jump_queued:
            jump_queued = false
            wall_running = false
            velocity = Vector2(-wall_dir * 430.0, JUMP_VELOCITY * 0.92)
            facing = -wall_dir
            if game:
                game.play_sfx("jump")
    elif not is_on_floor() and on_wall and dir != 0.0 and signf(dir) == -signf(get_wall_normal().x):
        # running into a tall wall in mid-air starts the wall run
        wall_running = true
        wall_dir = int(signf(dir))
        wall_time = 0.0
        velocity.y = -360.0
        if game:
            game.play_sfx("wallrun")
            game.spawn_dust(global_position + Vector2(wall_dir * 18, -10))
    else:
        if not is_on_floor():
            velocity.y += GRAVITY * delta
        var target := dir * SPEED * (0.45 if crouching else 1.0)
        velocity.x = move_toward(velocity.x, target, SPEED * delta * 6.0)
        if jump_queued:
            jump_queued = false
            if is_on_floor():
                velocity.y = JUMP_VELOCITY
                crouching = false
                if game:
                    game.play_sfx("jump")
    if is_on_floor() and absf(velocity.x) > 30.0:
        walk_phase += delta * absf(velocity.x) * 0.045
    move_and_slide()
    queue_redraw()

var jump_queued := false
var rewind_held := false

func queue_jump() -> void:
    jump_queued = true

func set_crouch(v: bool) -> void:
    crouching = v
    queue_redraw()

func attack() -> void:
    if dead or attack_timer > 0.0:
        return
    attack_timer = 0.34
    combo = (combo + 1) % 3
    combo_timer = 0.9
    if game:
        game.play_sfx("slash")
        game.player_attack(self, combo)
    queue_redraw()

func take_damage(amount: float, from_x: float) -> void:
    if dead or rewinding:
        return
    if blocking:
        amount *= 0.25
        if game:
            game.play_sfx("block")
    hp -= amount
    hurt_timer = 0.35
    velocity.x = signf(global_position.x - from_x) * 260.0
    velocity.y = -240.0
    health_changed.emit(hp, MAX_HP)
    if game:
        game.on_player_hurt()
    if hp <= 0.0:
        dead = true
        died.emit()
    queue_redraw()

func heal_full() -> void:
    hp = MAX_HP
    sand = MAX_SAND
    dead = false
    history.clear()
    health_changed.emit(hp, MAX_HP)
    sand_changed.emit(sand, MAX_SAND)

# ---------------- drawing ----------------
func _draw() -> void:
    var f := float(facing)
    var hurt := hurt_timer > 0.0
    var cloak := Color(0.13, 0.10, 0.30) if not hurt else Color(0.55, 0.16, 0.20)
    var cloak_dark := Color(0.07, 0.05, 0.18)
    var skin := Color(0.85, 0.62, 0.45)
    var sash := Color(0.75, 0.16, 0.18)
    var gold := Color(0.95, 0.76, 0.31)
    # shadow
    _ellipse(Vector2(0, 2), Vector2(30, 7), Color(0, 0, 0, 0.35))
    var crouch_off := 22.0 if crouching else 0.0
    var air := not is_on_floor() and not wall_running
    var tilt := 0.0
    if wall_running:
        tilt = -f * 0.5
    draw_set_transform(Vector2(0, crouch_off), tilt, Vector2.ONE)
    var run := clampf(absf(velocity.x) / SPEED, 0.0, 1.0)
    var leg_swing := sin(walk_phase) * 20.0 * run
    if air:
        leg_swing = 14.0
    if wall_running:
        leg_swing = sin(walk_phase * 3.0 + Time.get_ticks_msec() * 0.02) * 22.0
    # back leg / front leg (dark trousers + boots)
    draw_line(Vector2(-4, -42), Vector2(-4 - leg_swing * f, -4), cloak_dark, 11.0)
    draw_line(Vector2(5, -42), Vector2(5 + leg_swing * f, -4), Color(0.16, 0.13, 0.34), 11.0)
    draw_circle(Vector2(-4 - leg_swing * f, -3), 6.0, Color(0.25, 0.16, 0.09))
    draw_circle(Vector2(5 + leg_swing * f, -3), 6.0, Color(0.32, 0.20, 0.11))
    # flowing cloak behind
    var flutter := sin(Time.get_ticks_msec() * 0.008) * 6.0 - velocity.x * 0.05
    draw_colored_polygon(PackedVector2Array([
        Vector2(-6 * f, -88), Vector2(-34 * f + flutter, -30),
        Vector2(-22 * f + flutter * 0.5, -6), Vector2(2 * f, -44)]), cloak_dark)
    # torso tunic
    draw_colored_polygon(PackedVector2Array([
        Vector2(-13, -90), Vector2(14, -90), Vector2(11, -40), Vector2(-11, -40)]), cloak)
    # red sash diagonal + belt
    draw_line(Vector2(-12, -86), Vector2(12, -58), sash, 9.0)
    draw_rect(Rect2(-12, -50, 24, 8), Color(0.35, 0.22, 0.10))
    draw_rect(Rect2(-4, -50, 8, 8), gold)
    # back arm
    draw_line(Vector2(-8 * f, -84), Vector2(-20 * f, -56 + leg_swing * 0.4), cloak, 9.0)
    # front arm + dagger (slash arc while attacking)
    var hand := Vector2(22 * f, -62)
    if attack_timer > 0.12:
        hand = Vector2(34 * f, -78)
        draw_arc(Vector2(10 * f, -70), 44.0, -1.2 if f > 0 else PI - 0.6,
            0.7 if f > 0 else PI + 1.2, 16, Color(1, 1, 1, 0.55), 5.0)
    elif blocking:
        hand = Vector2(18 * f, -74)
        draw_arc(Vector2(16 * f, -70), 30.0, -1.1 if f > 0 else PI - 0.5,
            1.1 if f > 0 else PI + 1.1, 16, Color(0.55, 0.80, 1.0, 0.8), 4.0)
    draw_line(Vector2(9 * f, -84), hand, cloak, 9.0)
    draw_circle(hand, 5.5, skin)
    draw_line(hand, hand + Vector2(20 * f, -6), Color(0.88, 0.90, 0.94), 4.0) # dagger blade
    draw_line(hand - Vector2(3 * f, 2), hand + Vector2(3 * f, -4), gold, 4.0)
    # hood + face
    draw_circle(Vector2(2 * f, -102), 17.0, cloak)
    draw_colored_polygon(PackedVector2Array([
        Vector2(-14, -108), Vector2(2 * f, -126), Vector2(18 * f, -104),
        Vector2(8 * f, -92), Vector2(-10, -94)]), cloak)
    draw_circle(Vector2(7 * f, -100), 10.0, skin)
    draw_rect(Rect2(0, -104, 16 * f, 7), Color(0.10, 0.08, 0.22)) # mask band
    draw_circle(Vector2(11 * f, -101), 2.2, Color(0.05, 0.05, 0.08)) # eye
    draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
    if rewinding:
        draw_arc(Vector2(0, -55), 52.0, 0, TAU, 32, Color(0.45, 0.85, 1.0, 0.7), 3.0)

func _ellipse(center: Vector2, radius: Vector2, color: Color) -> void:
    var pts := PackedVector2Array()
    for i in 24:
        var a := TAU * float(i) / 24.0
        pts.append(center + Vector2(cos(a) * radius.x, sin(a) * radius.y))
    draw_colored_polygon(pts, color)
