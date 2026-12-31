extends Node
## Procedural audio: synthesized WAV tones for SFX + a looping ambient pad.
## No external audio files needed.

var players: Array = []
var music_player: AudioStreamPlayer
var streams := {}
var sound_on := true
var music_on := true

func _ready() -> void:
    for i in 8:
        var p := AudioStreamPlayer.new()
        add_child(p)
        players.append(p)
    music_player = AudioStreamPlayer.new()
    music_player.volume_db = -16.0
    add_child(music_player)
    streams["slash"] = _tone(880.0, 240.0, 0.14, 0.5, true)
    streams["hit"] = _tone(160.0, 70.0, 0.18, 0.8, true)
    streams["takedown"] = _tone(320.0, 60.0, 0.32, 0.85, true)
    streams["jump"] = _tone(300.0, 620.0, 0.16, 0.35, false)
    streams["wallrun"] = _tone(500.0, 900.0, 0.22, 0.30, true)
    streams["block"] = _tone(1200.0, 900.0, 0.10, 0.5, false)
    streams["spear"] = _tone(700.0, 300.0, 0.12, 0.4, true)
    streams["alert"] = _tone(990.0, 990.0, 0.16, 0.45, false)
    streams["hurt"] = _tone(220.0, 110.0, 0.22, 0.7, false)
    streams["coin"] = _tone(1320.0, 1760.0, 0.16, 0.45, false)
    streams["win"] = _tone(523.0, 1046.0, 0.55, 0.5, false)
    streams["rewind"] = _tone(1400.0, 300.0, 0.4, 0.4, false)
    streams["click"] = _tone(700.0, 700.0, 0.06, 0.35, false)
    music_player.stream = _pad()

func _tone(f0: float, f1: float, dur: float, vol: float, noisy: bool) -> AudioStreamWAV:
    var rate := 22050
    var frames := int(rate * dur)
    var data := PackedByteArray()
    data.resize(frames * 2)
    var rng := RandomNumberGenerator.new()
    rng.seed = 42
    var phase := 0.0
    for i in frames:
        var t := float(i) / rate
        var k := float(i) / float(frames)
        var freq := lerpf(f0, f1, k)
        phase += TAU * freq / rate
        var env := sin(PI * k)
        var s := sin(phase)
        if noisy:
            s = s * 0.55 + rng.randf_range(-1.0, 1.0) * 0.45
        var v := int(clampf(s * env * vol, -1.0, 1.0) * 32767.0)
        data.encode_s16(i * 2, v)
    var wav := AudioStreamWAV.new()
    wav.format = AudioStreamWAV.FORMAT_16_BITS
    wav.mix_rate = rate
    wav.data = data
    return wav

func _pad() -> AudioStreamWAV:
    var rate := 22050
    var dur := 8.0
    var frames := int(rate * dur)
    var data := PackedByteArray()
    data.resize(frames * 2)
    var notes := [110.0, 130.81, 164.81, 220.0] # A minor drone
    for i in frames:
        var t := float(i) / rate
        var s := 0.0
        for n in notes:
            s += sin(TAU * n * t) * 0.16
            s += sin(TAU * n * 2.0 * t + 0.7) * 0.05
        s *= 0.75 + 0.25 * sin(TAU * t / dur)
        data.encode_s16(i * 2, int(clampf(s, -1.0, 1.0) * 32767.0))
    var wav := AudioStreamWAV.new()
    wav.format = AudioStreamWAV.FORMAT_16_BITS
    wav.mix_rate = rate
    wav.data = data
    wav.loop_mode = AudioStreamWAV.LOOP_FORWARD
    wav.loop_begin = 0
    wav.loop_end = frames
    return wav

func play(name: String) -> void:
    if not sound_on or not streams.has(name):
        return
    for p in players:
        if not p.playing:
            p.stream = streams[name]
            p.play()
            return

func set_music(on: bool) -> void:
    music_on = on
    if on and not music_player.playing:
        music_player.play()
    elif not on:
        music_player.stop()
