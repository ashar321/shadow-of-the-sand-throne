extends SceneTree
## Headless smoke test: splash -> menu -> mission, move/jump/attack/wall-run.
func _init() -> void:
    var scene: PackedScene = load("res://scenes/main.tscn")
    var main = scene.instantiate()
    root.add_child(main)
    await create_timer(0.2).timeout
    main.show_menu()
    await create_timer(0.2).timeout
    main.start_mission(0)
    await create_timer(0.5).timeout
    assert(main.player != null)
    main.player.touch_dir = 1.0
    await create_timer(1.0).timeout
    print("player x after run: ", main.player.global_position.x)
    main.player.queue_jump()
    await create_timer(0.4).timeout
    main.player.attack()
    # teleport next to wall-run tower, airborne, holding right
    main.player.global_position = Vector2(930, 430)
    main.player.velocity = Vector2(300, -100)
    main.player.touch_dir = 1.0
    await create_timer(0.8).timeout
    print("wall_running or climbed, y=", main.player.global_position.y, " wall=", main.player.wall_running)
    main.player.take_damage(10.0, 0.0)
    print("hp=", main.player.hp, " guards=", main.guards.size())
    print("SIM TEST OK")
    quit()
