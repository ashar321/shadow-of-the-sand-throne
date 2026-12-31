extends Node2D
## Shadow of the Sand Throne — Nova Studio
## Flow: NOVA STUDIO splash -> loading -> main menu -> mission select -> game.
## Responsive landscape: stretch canvas_items + aspect expand + anchored UI.

const PlayerScript := preload("res://scripts/player.gd")
const GuardScript := preload("res://scripts/guard.gd")
const BgScript := preload("res://scripts/background.gd")
const AudioScript := preload("res://scripts/audio.gd")

const GOLD := Color(0.95, 0.76, 0.31)
const INK := Color(0.07, 0.04, 0.16)
const PARCH := Color(0.96, 0.90, 0.78)

var state := "splash"
var state_time := 0.0
var ui: CanvasLayer
var screen_root: Control
var hud: Control
var world: Node2D
var camera: Camera2D
var player: CharacterBody2D
var audio: Node
var guards: Array = []
var mission_index := 0
var coins := 0
var mission_coins := 0
var unlocked := 1
var stars := {}
var settings := {"sound": true, "music": true, "vibration": true}
var hp_bar: ProgressBar
var sand_bar: ProgressBar
var objective_label: Label
var coin_label: Label
var toast_label: Label
var toast_time := 0.0
var boss_guard: Node = null
var goal_x := 0.0
var touch_start := Vector2.ZERO
var touch_id := -1
var touch_time := 0.0
var joystick_base := Vector2.ZERO

const MISSIONS := [
    {"name": "Mission 1 — The Gate Captain",
     "objective": "Slip past the gate guards. Wall-run the tower, then silence the Captain.",
     "length": 3400.0, "boss": "Gate Captain"},
    {"name": "Mission 2 — The Dungeon Warden",
     "objective": "Cross the spike pits, climb the prison wall, defeat the Warden.",
     "length": 3800.0, "boss": "Dungeon Warden"},
    {"name": "Mission 3 — The Vizier",
     "objective": "Scale the palace roofs and end the Vizier's reign tonight.",
     "length": 4200.0, "boss": "The Vizier"},
]

func _ready() -> void:
    randomize()
    load_save()
    audio = AudioScript.new()
    add_child(audio)
    audio.sound_on = settings.sound
    world = Node2D.new()
    add_child(world)
    ui = CanvasLayer.new()
    add_child(ui)
    screen_root = Control.new()
    screen_root.set_anchors_preset(Control.PRESET_FULL_RECT)
    screen_root.mouse_filter = Control.MOUSE_FILTER_IGNORE
    ui.add_child(screen_root)
    show_splash()

# ---------------- save ----------------
func load_save() -> void:
    var cfg := ConfigFile.new()
    if cfg.load("user://save.cfg") == OK:
        unlocked = int(cfg.get_value("progress", "unlocked", 1))
        coins = int(cfg.get_value("progress", "coins", 0))
        stars = cfg.get_value("progress", "stars", {})
        for k in settings.keys():
            settings[k] = bool(cfg.get_value("settings", k, true))

func save_game() -> void:
    var cfg := ConfigFile.new()
    cfg.set_value("progress", "unlocked", unlocked)
    cfg.set_value("progress", "coins", coins)
    cfg.set_value("progress", "stars", stars)
    for k in settings.keys():
        cfg.set_value("settings", k, settings[k])
    cfg.save("user://save.cfg")

func play_sfx(n: String) -> void:
    if audio:
        audio.play(n)

# ---------------- UI helpers ----------------
func clear_screen() -> void:
    for c in screen_root.get_children():
        c.queue_free()
    hud = null

func bg_panel(col: Color) -> ColorRect:
    var r := ColorRect.new()
    r.color = col
    r.set_anchors_preset(Control.PRESET_FULL_RECT)
    screen_root.add_child(r)
    return r

func make_label(text: String, size: int, col: Color = PARCH) -> Label:
    var l := Label.new()
    l.text = text
    l.add_theme_font_size_override("font_size", size)
    l.add_theme_color_override("font_color", col)
    l.add_theme_color_override("font_shadow_color", Color(0, 0, 0, 0.8))
    l.add_theme_constant_override("shadow_offset_x", 2)
    l.add_theme_constant_override("shadow_offset_y", 2)
    l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
    return l

func center_box() -> VBoxContainer:
    var box := VBoxContainer.new()
    box.set_anchors_preset(Control.PRESET_CENTER)
    box.alignment = BoxContainer.ALIGNMENT_CENTER
    box.add_theme_constant_override("separation", 18)
    screen_root.add_child(box)
    return box

func make_button(text: String, min_w: float = 380.0) -> Button:
    var b := Button.new()
    b.text = text
    b.custom_minimum_size = Vector2(min_w, 64)
    b.add_theme_font_size_override("font_size", 30)
    b.add_theme_color_override("font_color", PARCH)
    b.add_theme_color_override("font_hover_color", Color.WHITE)
    var normal := StyleBoxFlat.new()
    normal.bg_color = Color(0.16, 0.10, 0.34, 0.92)
    normal.border_color = GOLD
    normal.set_border_width_all(2)
    normal.set_corner_radius_all(14)
    normal.content_margin_top = 10
    normal.content_margin_bottom = 10
    var hover := normal.duplicate() as StyleBoxFlat
    hover.bg_color = Color(0.32, 0.18, 0.52, 0.98)
    b.add_theme_stylebox_override("normal", normal)
    b.add_theme_stylebox_override("hover", hover)
    b.add_theme_stylebox_override("pressed", hover)
    b.pressed.connect(func() -> void: play_sfx("click"))
    return b

# ---------------- screens ----------------
func show_splash() -> void:
    state = "splash"
    state_time = 0.0
    clear_screen()
    clear_world()
    bg_panel(INK)
    var box := center_box()
    box.add_child(make_label("✦", 90, GOLD))
    box.add_child(make_label("NOVA STUDIO", 76, GOLD))
    box.add_child(make_label("presents", 28, Color(0.80, 0.74, 0.62)))

func show_loading() -> void:
    state = "loading"
    state_time = 0.0
    clear_screen()
    bg_panel(INK)
    var box := center_box()
    box.add_child(make_label("SHADOW OF THE SAND THRONE", 44, GOLD))
    var bar := ProgressBar.new()
    bar.name = "LoadBar"
    bar.custom_minimum_size = Vector2(620, 26)
    bar.max_value = 100
    bar.show_percentage = false
    box.add_child(bar)
    box.add_child(make_label("Tip: run at a gold-chevron wall to WALL RUN up it.", 24))

func show_menu() -> void:
    state = "menu"
    clear_screen()
    clear_world()
    build_backdrop()
    var box := center_box()
    box.add_child(make_label("SHADOW OF THE\nSAND THRONE", 72, GOLD))
    box.add_child(make_label("Princess Zoya's assassin. One night. One throne.", 26))
    var play := make_button("▶  PLAY")
    play.pressed.connect(func() -> void: start_mission(mini(unlocked - 1, 2)))
    box.add_child(play)
    var missions := make_button("MISSIONS")
    missions.pressed.connect(show_missions)
    box.add_child(missions)
    var how := make_button("HOW TO PLAY")
    how.pressed.connect(show_how)
    box.add_child(how)
    var setb := make_button("SETTINGS")
    setb.pressed.connect(show_settings)
    box.add_child(setb)
    box.add_child(make_label("🪙 %d    A Nova Studio game" % coins, 24, GOLD))
    if settings.music:
        audio.set_music(true)

func show_missions() -> void:
    state = "missions"
    clear_screen()
    build_backdrop()
    var box := center_box()
    box.add_child(make_label("MISSIONS", 52, GOLD))
    for i in MISSIONS.size():
        var star_txt := ""
        var got := int(stars.get(str(i), 0))
        for s in 3:
            star_txt += "★" if s < got else "☆"
        var locked := i >= unlocked
        var b := make_button(("🔒 " if locked else "") + MISSIONS[i].name + "   " + star_txt, 640)
        b.disabled = locked
        var idx := i
        b.pressed.connect(func() -> void: start_mission(idx))
        box.add_child(b)
    var back := make_button("← BACK")
    back.pressed.connect(show_menu)
    box.add_child(back)

func show_how() -> void:
    state = "how"
    clear_screen()
    build_backdrop()
    var box := center_box()
    box.add_child(make_label("HOW TO PLAY", 48, GOLD))
    box.add_child(make_label(
        "Swipe / hold left side — run        Swipe ▲ — jump\n" +
        "Swipe ▼ — crouch        Tap — attack\n" +
        "Run at a gold wall in mid-air — WALL RUN, swipe ▲ to leap off\n" +
        "Attack a guard from behind unseen — silent takedown\n" +
        "Hold BLOCK to guard · Hold REWIND to spend sand and undo time\n" +
        "Keyboard: A/D move · Space jump · S crouch · J attack · K block · R rewind", 27))
    var back := make_button("← BACK")
    back.pressed.connect(show_menu)
    box.add_child(back)

func show_settings() -> void:
    state = "settings"
    clear_screen()
    build_backdrop()
    var box := center_box()
    box.add_child(make_label("SETTINGS", 48, GOLD))
    for key in ["sound", "music", "vibration"]:
        var b := make_button("%s: %s" % [key.capitalize(), "ON" if settings[key] else "OFF"])
        var k: String = key
        b.pressed.connect(func() -> void:
            settings[k] = not settings[k]
            audio.sound_on = settings.sound
            audio.set_music(settings.music)
            save_game()
            show_settings())
        box.add_child(b)
    var back := make_button("← BACK")
    back.pressed.connect(show_menu)
    box.add_child(back)

func build_backdrop() -> void:
    clear_world()
    var parallax := ParallaxBackground.new()
    world.add_child(parallax)
    add_bg_layer(parallax, 0.05, Color(0, 0, 0, 0), true)
    add_bg_layer(parallax, 0.25, Color(0.23, 0.13, 0.42), false)
    add_bg_layer(parallax, 0.5, Color(0.13, 0.07, 0.28), false)

func add_bg_layer(parallax: ParallaxBackground, scale_f: float, tint: Color, sky: bool) -> void:
    var layer := ParallaxLayer.new()
    layer.motion_scale = Vector2(scale_f, scale_f * 0.4)
    layer.motion_mirroring = Vector2(1900, 0)
    var bg := BgScript.new()
    bg.sky = sky
    bg.tint = tint
    bg.seed_offset = scale_f * 1000.0
    layer.add_child(bg)
    parallax.add_child(layer)

func clear_world() -> void:
    for c in world.get_children():
        c.queue_free()
    guards.clear()
    player = null
    boss_guard = null

# ---------------- gameplay ----------------
func start_mission(idx: int) -> void:
    mission_index = idx
    mission_coins = 0
    state = "playing"
    clear_screen()
    build_backdrop()
    var m: Dictionary = MISSIONS[idx]
    goal_x = m.length
    build_level(idx)
    player = PlayerScript.new()
    player.game = self
    player.global_position = Vector2(140, 560)
    world.add_child(player)
    player.health_changed.connect(_on_hp)
    player.sand_changed.connect(_on_sand)
    player.died.connect(_on_player_died)
    camera = Camera2D.new()
    camera.position = Vector2(640, 360)
    camera.limit_left = 0
    camera.limit_top = -200
    camera.limit_bottom = 760
    camera.limit_right = int(goal_x + 700.0)
    camera.position_smoothing_enabled = true
    camera.position_smoothing_speed = 6.0
    world.add_child(camera)
    camera.make_current()
    build_hud(m)
    toast(m.objective)
    if idx == 0:
        toast("Swipe to run · swipe ▲ jump · run at the gold wall to WALL RUN")

func platform(x: float, y: float, w: float, h: float, wallrun := false) -> void:
    var body := StaticBody2D.new()
    body.position = Vector2(x, y)
    var shape := CollisionShape2D.new()
    var rect := RectangleShape2D.new()
    rect.size = Vector2(w, h)
    shape.shape = rect
    shape.position = Vector2(w / 2.0, h / 2.0)
    body.add_child(shape)
    var poly := Polygon2D.new()
    poly.polygon = PackedVector2Array([Vector2(0, 0), Vector2(w, 0), Vector2(w, h), Vector2(0, h)])
    poly.color = Color(0.36, 0.24, 0.14)
    body.add_child(poly)
    var trim := Polygon2D.new()
    trim.polygon = PackedVector2Array([Vector2(0, 0), Vector2(w, 0), Vector2(w, 14), Vector2(0, 14)])
    trim.color = Color(0.78, 0.58, 0.28)
    body.add_child(trim)
    # stone arches / bricks
    var bx := 30.0
    while bx < w - 20.0:
        var line := Line2D.new()
        line.width = 3.0
        line.default_color = Color(0, 0, 0, 0.28)
        line.points = PackedVector2Array([Vector2(bx, 20), Vector2(bx, h - 8)])
        body.add_child(line)
        bx += 90.0
    if wallrun:
        var cy := 40.0
        while cy < h - 30.0:
            var chev := Polygon2D.new()
            chev.polygon = PackedVector2Array([
                Vector2(w / 2.0 - 26, cy + 22), Vector2(w / 2.0, cy), Vector2(w / 2.0 + 26, cy + 22),
                Vector2(w / 2.0 + 26, cy + 36), Vector2(w / 2.0, cy + 14), Vector2(w / 2.0 - 26, cy + 36)])
            chev.color = GOLD
            body.add_child(chev)
            cy += 84.0
    world.add_child(body)

func torch(x: float, y: float) -> void:
    var t := Node2D.new()
    t.position = Vector2(x, y)
    var pole := Polygon2D.new()
    pole.polygon = PackedVector2Array([Vector2(-4, 0), Vector2(4, 0), Vector2(3, -64), Vector2(-3, -64)])
    pole.color = Color(0.25, 0.16, 0.09)
    t.add_child(pole)
    var flame := Polygon2D.new()
    flame.polygon = PackedVector2Array([
        Vector2(0, -108), Vector2(15, -76), Vector2(7, -60), Vector2(-7, -60), Vector2(-15, -76)])
    flame.color = Color(1.0, 0.62, 0.18, 0.95)
    t.add_child(flame)
    var core := Polygon2D.new()
    core.polygon = PackedVector2Array([Vector2(0, -92), Vector2(8, -72), Vector2(-8, -72)])
    core.color = Color(1.0, 0.88, 0.45)
    t.add_child(core)
    var glow := Polygon2D.new()
    var pts := PackedVector2Array()
    for i in 24:
        var a := TAU * float(i) / 24.0
        pts.append(Vector2(cos(a) * 95.0, -82.0 + sin(a) * 95.0))
    glow.polygon = pts
    glow.color = Color(1.0, 0.62, 0.20, 0.13)
    t.add_child(glow)
    var embers := CPUParticles2D.new()
    embers.position = Vector2(0, -84)
    embers.amount = 14
    embers.lifetime = 1.4
    embers.direction = Vector2(0.2, -1)
    embers.spread = 26.0
    embers.initial_velocity_min = 26.0
    embers.initial_velocity_max = 62.0
    embers.scale_amount_min = 1.6
    embers.scale_amount_max = 3.2
    embers.color = Color(1.0, 0.72, 0.30, 0.85)
    t.add_child(embers)
    world.add_child(t)

func spikes(x: float, y: float, w: float) -> void:
    var area := Area2D.new()
    area.position = Vector2(x, y)
    var shape := CollisionShape2D.new()
    var rect := RectangleShape2D.new()
    rect.size = Vector2(w, 34)
    shape.shape = rect
    shape.position = Vector2(w / 2.0, -12)
    area.add_child(shape)
    var sx := 0.0
    while sx < w:
        var tri := Polygon2D.new()
        tri.polygon = PackedVector2Array([Vector2(sx, 0), Vector2(sx + 11, -38), Vector2(sx + 22, 0)])
        tri.color = Color(0.82, 0.85, 0.90)
        area.add_child(tri)
        sx += 22.0
    area.body_entered.connect(func(body: Node2D) -> void:
        if body.is_in_group("player"):
            body.call("take_damage", 14.0, area.global_position.x + w / 2.0))
    world.add_child(area)

func coin(x: float, y: float) -> void:
    var area := Area2D.new()
    area.position = Vector2(x, y)
    var shape := CollisionShape2D.new()
    var circle := CircleShape2D.new()
    circle.radius = 30.0
    shape.shape = circle
    area.add_child(shape)
    var disc := Polygon2D.new()
    var pts := PackedVector2Array()
    for i in 24:
        var a := TAU * float(i) / 24.0
        pts.append(Vector2(cos(a) * 17.0, sin(a) * 17.0))
    disc.polygon = pts
    disc.color = GOLD
    area.add_child(disc)
    var inner := Polygon2D.new()
    var pts2 := PackedVector2Array()
    for i in 24:
        var a := TAU * float(i) / 24.0
        pts2.append(Vector2(cos(a) * 10.0, sin(a) * 10.0))
    inner.polygon = pts2
    inner.color = Color(0.85, 0.60, 0.16)
    area.add_child(inner)
    area.body_entered.connect(func(body: Node2D) -> void:
        if body.is_in_group("player") and is_instance_valid(area):
            mission_coins += 1
            coin_label.text = "🪙 %d" % (coins + mission_coins)
            play_sfx("coin")
            area.queue_free())
    world.add_child(area)

func spawn_guard(x: float, p_min: float, p_max: float, boss: bool, gname: String) -> void:
    var g: CharacterBody2D = GuardScript.new()
    g.game = self
    g.setup(p_min, p_max, boss, gname)
    g.global_position = Vector2(x, 560)
    world.add_child(g)
    guards.append(g)
    g.died.connect(_on_guard_died)
    if boss:
        boss_guard = g

func build_level(idx: int) -> void:
    var length: float = MISSIONS[idx].length
    # ground segments with gaps / spike pits
    platform(-200, 620, 1500, 160)
    platform(1450, 620, 900, 160)
    platform(2500, 620, length - 2100.0, 160)
    spikes(1305, 700, 140)
    spikes(2360, 700, 130)
    platform(1290, 716, 170, 60) # pit floors
    platform(2345, 716, 160, 60)
    # rooftops / ledges
    platform(620, 470, 340, 36)
    platform(1080, 380, 300, 36)
    platform(1760, 460, 360, 36)
    platform(2240, 360, 300, 36)
    # WALL RUN towers (gold chevrons) — required to climb
    platform(980, 250, 84, 370, true)
    platform(2140, 230, 84, 390, true)
    platform(980, 214, 420, 36)
    platform(2140, 194, 420, 36)
    for tx in [300.0, 860.0, 1560.0, 2060.0, 2720.0, length - 500.0]:
        torch(tx, 620)
    for cx in [700.0, 1160.0, 1200.0, 1880.0, 2320.0, 2360.0, length - 900.0]:
        coin(cx, 420 if cx < 2000.0 else 310)
    coin(560, 540)
    coin(1660, 540)
    # drifting sand particles across the level
    var sand := CPUParticles2D.new()
    sand.position = Vector2(length / 2.0, 320)
    sand.amount = 90
    sand.lifetime = 6.0
    sand.emission_shape = CPUParticles2D.EMISSION_SHAPE_RECTANGLE
    sand.emission_rect_extents = Vector2(length / 2.0, 320)
    sand.direction = Vector2(1, 0.15)
    sand.spread = 18.0
    sand.initial_velocity_min = 24.0
    sand.initial_velocity_max = 70.0
    sand.scale_amount_min = 1.2
    sand.scale_amount_max = 2.6
    sand.color = Color(0.96, 0.85, 0.60, 0.5)
    world.add_child(sand)
    # guards + boss
    spawn_guard(880, 700, 1080, false, "Gate Guard")
    spawn_guard(1900, 1680, 2080, false, "Palace Guard")
    spawn_guard(2680, 2520, 2920, false, "Royal Guard")
    spawn_guard(length - 260.0, length - 620.0, length - 120.0, true, MISSIONS[idx].boss)
    # goal banner
    var banner := Polygon2D.new()
    banner.position = Vector2(goal_x, 620)
    banner.polygon = PackedVector2Array([
        Vector2(0, 0), Vector2(10, 0), Vector2(10, -300), Vector2(0, -300)])
    banner.color = Color(0.30, 0.20, 0.10)
    world.add_child(banner)
    var flag := Polygon2D.new()
    flag.position = Vector2(goal_x + 10, 330)
    flag.polygon = PackedVector2Array([Vector2(0, 0), Vector2(120, 26), Vector2(0, 58)])
    flag.color = Color(0.75, 0.16, 0.18)
    world.add_child(flag)

func build_hud(m: Dictionary) -> void:
    hud = Control.new()
    hud.set_anchors_preset(Control.PRESET_FULL_RECT)
    hud.mouse_filter = Control.MOUSE_FILTER_IGNORE
    screen_root.add_child(hud)
    var top := HBoxContainer.new()
    top.set_anchors_preset(Control.PRESET_TOP_WIDE)
    top.offset_left = 24
    top.offset_right = -24
    top.offset_top = 16
    top.add_theme_constant_override("separation", 18)
    hud.add_child(top)
    var bars := VBoxContainer.new()
    bars.custom_minimum_size = Vector2(340, 0)
    hp_bar = ProgressBar.new()
    hp_bar.max_value = 100
    hp_bar.value = 100
    hp_bar.show_percentage = false
    hp_bar.custom_minimum_size = Vector2(340, 24)
    sand_bar = ProgressBar.new()
    sand_bar.max_value = 100
    sand_bar.value = 100
    sand_bar.show_percentage = false
    sand_bar.custom_minimum_size = Vector2(340, 16)
    bars.add_child(make_label("❤", 20))
    bars.add_child(hp_bar)
    bars.add_child(sand_bar)
    top.add_child(bars)
    objective_label = make_label(m.name + "\n" + m.objective, 24)
    objective_label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    top.add_child(objective_label)
    coin_label = make_label("🪙 %d" % coins, 28, GOLD)
    top.add_child(coin_label)
    var pause := make_button("❚❚", 72)
    pause.custom_minimum_size = Vector2(72, 64)
    pause.pressed.connect(show_pause)
    top.add_child(pause)
    toast_label = make_label("", 30, GOLD)
    toast_label.set_anchors_preset(Control.PRESET_CENTER_TOP)
    toast_label.position = Vector2(-500, 130)
    toast_label.size = Vector2(1000, 60)
    hud.add_child(toast_label)
    # touch buttons bottom-right (big, translucent)
    add_touch_button("⚔\nATTACK", Vector2(-210, -230), 170, Color(0.65, 0.16, 0.16, 0.75),
        func() -> void: if player: player.attack())
    add_touch_button("▲\nJUMP", Vector2(-400, -190), 130, Color(0.16, 0.12, 0.38, 0.65),
        func() -> void: if player: player.queue_jump())
    var block := add_touch_button("🛡", Vector2(-400, -340), 110, Color(0.16, 0.30, 0.55, 0.65), func() -> void: pass)
    block.button_down.connect(func() -> void: if player: player.blocking = true)
    block.button_up.connect(func() -> void: if player: player.blocking = false)
    var rew := add_touch_button("⏪", Vector2(-250, -420), 110, Color(0.20, 0.45, 0.60, 0.65), func() -> void: pass)
    rew.button_down.connect(func() -> void: if player: player.rewind_held = true; play_sfx("rewind"))
    rew.button_up.connect(func() -> void: if player: player.rewind_held = false)

func add_touch_button(text: String, offset: Vector2, size_px: float, col: Color, action: Callable) -> Button:
    var b := Button.new()
    b.text = text
    b.add_theme_font_size_override("font_size", 26)
    b.add_theme_color_override("font_color", Color.WHITE)
    var style := StyleBoxFlat.new()
    style.bg_color = col
    style.border_color = GOLD
    style.set_border_width_all(2)
    style.set_corner_radius_all(int(size_px / 2.0))
    b.add_theme_stylebox_override("normal", style)
    b.add_theme_stylebox_override("hover", style)
    b.add_theme_stylebox_override("pressed", style)
    b.set_anchors_preset(Control.PRESET_BOTTOM_RIGHT)
    b.position = offset
    b.size = Vector2(size_px, size_px)
    b.pressed.connect(action)
    hud.add_child(b)
    return b

func toast(text: String) -> void:
    if toast_label:
        toast_label.text = text
        toast_time = 4.0

func show_pause() -> void:
    if state != "playing":
        return
    state = "paused"
    get_tree().paused = true
    var panel := PanelContainer.new()
    panel.name = "PausePanel"
    panel.set_anchors_preset(Control.PRESET_CENTER)
    screen_root.add_child(panel)
    var box := VBoxContainer.new()
    box.add_theme_constant_override("separation", 16)
    panel.add_child(box)
    box.add_child(make_label("PAUSED", 44, GOLD))
    var resume := make_button("RESUME")
    resume.pressed.connect(func() -> void:
        panel.queue_free()
        get_tree().paused = false
        state = "playing")
    box.add_child(resume)
    var restart := make_button("RESTART MISSION")
    restart.pressed.connect(func() -> void:
        get_tree().paused = false
        start_mission(mission_index))
    box.add_child(restart)
    var menu := make_button("MAIN MENU")
    menu.pressed.connect(func() -> void:
        get_tree().paused = false
        show_menu())
    box.add_child(menu)
    panel.process_mode = Node.PROCESS_MODE_ALWAYS

func _on_hp(hp: float, _max_hp: float) -> void:
    if hp_bar:
        hp_bar.value = hp

func _on_sand(sand: float, _max_sand: float) -> void:
    if sand_bar:
        sand_bar.value = sand

func on_player_hurt() -> void:
    play_sfx("hurt")
    if settings.vibration:
        Input.vibrate_handheld(90)

func _on_player_died() -> void:
    state = "gameover"
    var box := center_box()
    box.add_child(make_label("THE SHADOW FALLS", 56, Color(0.90, 0.30, 0.26)))
    box.add_child(make_label("Hold REWIND next time to undo a fatal mistake.", 26))
    var retry := make_button("↻ RETRY MISSION")
    retry.pressed.connect(func() -> void: start_mission(mission_index))
    box.add_child(retry)
    var menu := make_button("MAIN MENU")
    menu.pressed.connect(show_menu)
    box.add_child(menu)

func player_attack(p: Node2D, combo: int) -> void:
    var best: Node = null
    var best_dist := 130.0
    for g in guards:
        if not is_instance_valid(g) or g.dead:
            continue
        var d: float = g.global_position.distance_to(p.global_position)
        var in_front: bool = signf(g.global_position.x - p.global_position.x) == float(p.facing) or d < 55.0
        if d < best_dist and in_front and absf(g.global_position.y - p.global_position.y) < 130.0:
            best = g
            best_dist = d
    if best:
        var behind: bool = signf(p.global_position.x - best.global_position.x) == -float(best.facing)
        if behind and not best.alert:
            best.take_hit(999.0, p.global_position.x, true)
            play_sfx("takedown")
            toast("Silent takedown")
        else:
            best.take_hit(22.0 + combo * 7.0, p.global_position.x, false)
            play_sfx("hit")

func _on_guard_died(g: Node) -> void:
    if g == boss_guard:
        toast(g.label_name + " defeated — reach the banner!")
    else:
        toast("Guard down")

func spawn_hit(pos: Vector2, silent: bool) -> void:
    var p := CPUParticles2D.new()
    p.position = pos
    p.amount = 22
    p.one_shot = true
    p.explosiveness = 0.9
    p.lifetime = 0.55
    p.direction = Vector2(0, -1)
    p.spread = 70.0
    p.initial_velocity_min = 90.0
    p.initial_velocity_max = 240.0
    p.gravity = Vector2(0, 500)
    p.scale_amount_min = 2.0
    p.scale_amount_max = 4.0
    p.color = Color(0.85, 0.20, 0.20) if not silent else Color(0.95, 0.85, 0.55)
    world.add_child(p)
    p.emitting = true
    get_tree().create_timer(1.0).timeout.connect(p.queue_free)

func spawn_dust(pos: Vector2) -> void:
    var p := CPUParticles2D.new()
    p.position = pos
    p.amount = 16
    p.one_shot = true
    p.explosiveness = 0.85
    p.lifetime = 0.6
    p.direction = Vector2(0, 1)
    p.spread = 50.0
    p.initial_velocity_min = 40.0
    p.initial_velocity_max = 120.0
    p.scale_amount_min = 2.0
    p.scale_amount_max = 4.5
    p.color = Color(0.92, 0.82, 0.62, 0.8)
    world.add_child(p)
    p.emitting = true
    get_tree().create_timer(1.0).timeout.connect(p.queue_free)

func mission_complete() -> void:
    state = "complete"
    play_sfx("win")
    coins += mission_coins
    var got := 1
    if player and player.hp > 55.0:
        got += 1
    if mission_coins >= 5:
        got += 1
    if got > int(stars.get(str(mission_index), 0)):
        stars[str(mission_index)] = got
    unlocked = maxi(unlocked, mini(mission_index + 2, 3))
    save_game()
    var box := center_box()
    var star_txt := ""
    for s in 3:
        star_txt += "★" if s < got else "☆"
    box.add_child(make_label("MISSION COMPLETE", 56, GOLD))
    box.add_child(make_label(star_txt, 64, GOLD))
    box.add_child(make_label("Coins collected: %d" % mission_coins, 28))
    if mission_index < 2:
        var nxt := make_button("NEXT MISSION ▶")
        nxt.pressed.connect(func() -> void: start_mission(mission_index + 1))
        box.add_child(nxt)
    var menu := make_button("MAIN MENU")
    menu.pressed.connect(show_menu)
    box.add_child(menu)

# ---------------- input: gestures + keyboard ----------------
func _unhandled_input(event: InputEvent) -> void:
    if state != "playing" or player == null:
        return
    if event is InputEventScreenTouch:
        var t := event as InputEventScreenTouch
        if t.pressed:
            touch_id = t.index
            touch_start = t.position
            joystick_base = t.position
            touch_time = 0.0
        else:
            var delta := t.position - touch_start
            if touch_time < 0.28 and delta.length() < 26.0:
                player.attack() # tap = attack
            elif delta.y < -70.0 and absf(delta.y) > absf(delta.x):
                player.queue_jump() # swipe up
            elif delta.y > 70.0 and absf(delta.y) > absf(delta.x):
                player.set_crouch(true) # swipe down
                get_tree().create_timer(0.55).timeout.connect(
                    func() -> void: if is_instance_valid(player): player.set_crouch(false))
            player.touch_dir = 0.0
            touch_id = -1
    elif event is InputEventScreenDrag:
        var d := event as InputEventScreenDrag
        if d.index == touch_id:
            var dx := d.position.x - joystick_base.x
            player.touch_dir = clampf(dx / 90.0, -1.0, 1.0) # hold-drag joystick
    elif event is InputEventKey and event.pressed and not event.echo:
        match event.keycode:
            KEY_SPACE, KEY_W, KEY_UP:
                player.queue_jump()
            KEY_J, KEY_X:
                player.attack()
            KEY_S, KEY_DOWN:
                player.set_crouch(true)
            KEY_K:
                player.blocking = true
            KEY_ESCAPE, KEY_P:
                show_pause()
    elif event is InputEventKey and not event.pressed:
        match event.keycode:
            KEY_S, KEY_DOWN:
                player.set_crouch(false)
            KEY_K:
                player.blocking = false

func _process(delta: float) -> void:
    state_time += delta
    if toast_time > 0.0:
        toast_time -= delta
        if toast_time <= 0.0 and toast_label:
            toast_label.text = ""
    match state:
        "splash":
            if state_time > 2.1:
                show_loading()
        "loading":
            var bar := screen_root.find_child("LoadBar", true, false) as ProgressBar
            if bar:
                bar.value = minf(100.0, state_time / 1.4 * 100.0)
            if state_time > 1.5:
                show_menu()
        "playing":
            touch_time += delta
            if player and camera:
                var target := player.global_position + Vector2(120.0 * player.facing, -190.0)
                camera.global_position = target
                if player.global_position.y > 980.0:
                    player.take_damage(18.0, player.global_position.x)
                    player.global_position = Vector2(maxf(140.0, player.global_position.x - 260.0), 520)
                    player.velocity = Vector2.ZERO
                if player.global_position.x >= goal_x:
                    if boss_guard and is_instance_valid(boss_guard) and not boss_guard.dead:
                        toast("Defeat " + boss_guard.label_name + " first!")
                        player.global_position.x = goal_x - 60.0
                    else:
                        mission_complete()
