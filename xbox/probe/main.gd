extends Node2D

class EffectArea extends Node2D:
    var half := Vector2(240, 180)
    func _draw() -> void:
        draw_rect(Rect2(-half, half * 2.0), Color.WHITE)

var elapsed := 0.0
var report_time := 0.0
var blast_time := -1.0
var frames := 0
var paused := false
var alternate := false
var lighting := true
var status: Label
var action_status: Label
var shell: ShaderMaterial
var core: StandardMaterial3D
var shine: ShaderMaterial
var key_light: DirectionalLight3D
var point_light: PointLight2D
var bend: EffectArea
var blast: EffectArea
var copy: BackBufferCopy
var audio_player: AudioStreamPlayer
var smoke := false

func _exit_tree() -> void:
    if audio_player != null:
        audio_player.stop()

func caption(text: String, at: Vector2, size: int = 20) -> Label:
    var label := Label.new()
    label.text = text
    label.position = at
    label.add_theme_font_size_override("font_size", size)
    label.modulate = Color("d6e5f5")
    add_child(label)
    return label

func shader_material(path: String) -> ShaderMaterial:
    var result := ShaderMaterial.new()
    var shader := Shader.new()
    shader.code = FileAccess.get_file_as_string(path)
    result.shader = shader
    return result

func _ready() -> void:
    smoke = OS.get_cmdline_user_args().has("--smoke-test")
    caption("REBIRTH / GODOT UWP", Vector2(70, 38), 32)
    caption("TESTE DO MOTOR - ainda não é o jogo completo", Vector2(70, 82), 22)
    caption("Morph Ball 3D / shader original", Vector2(95, 145))
    caption("Power Bomb / shaders originais", Vector2(745, 145))
    caption("A: explosão    B: pausar    X: som    Y: alternar cores", Vector2(70, 575))
    caption("LB: iluminação    Menu: testar gravação local", Vector2(70, 605))
    status = caption("Iniciando diagnóstico...", Vector2(70, 642), 17)
    action_status = caption("Animação de demonstração; nenhuma partida é carregada.", Vector2(70, 670), 16)
    make_morph()
    copy = BackBufferCopy.new()
    copy.copy_mode = BackBufferCopy.COPY_MODE_VIEWPORT
    copy.visible = false
    add_child(copy)
    bend = EffectArea.new()
    bend.position = Vector2(930, 355)
    bend.material = shader_material("res://shaders/power_bend.gdshader")
    bend.visible = false
    add_child(bend)
    blast = EffectArea.new()
    blast.position = bend.position
    blast.material = shader_material("res://shaders/power_blast.gdshader")
    blast.visible = false
    add_child(blast)
    audio_player = AudioStreamPlayer.new()
    var stream := AudioStreamWAV.new()
    stream.format = AudioStreamWAV.FORMAT_16_BITS
    stream.mix_rate = 22050
    var pcm := PackedByteArray()
    pcm.resize(6615 * 2)
    for sample in range(6615):
        var envelope := minf(float(sample) / 220.0, minf(float(6614 - sample) / 440.0, 1.0))
        pcm.encode_s16(sample * 2, int(sin(TAU * 440.0 * sample / 22050.0) * envelope * 28000.0))
    stream.data = pcm
    audio_player.stream = stream
    audio_player.volume_db = -14.0
    add_child(audio_player)
    apply_look()
    write_diagnostics()
    print("PROBE_READY: scene, original shaders and input handlers loaded")

func make_morph() -> void:
    var viewport := SubViewport.new()
    viewport.size = Vector2i(400, 400)
    viewport.own_world_3d = true
    viewport.transparent_bg = true
    viewport.msaa_3d = Viewport.MSAA_4X
    viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
    add_child(viewport)
    var camera := Camera3D.new()
    camera.projection = Camera3D.PROJECTION_ORTHOGONAL
    camera.size = 19.0
    camera.near = 1.0
    camera.far = 100.0
    camera.position = Vector3(0, 0, 50)
    camera.environment = Environment.new()
    camera.environment.background_mode = Environment.BG_CLEAR_COLOR
    camera.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    camera.environment.ambient_light_color = Color.WHITE
    camera.environment.ambient_light_energy = 0.55
    viewport.add_child(camera)
    camera.current = true
    key_light = DirectionalLight3D.new()
    key_light.rotation_degrees = Vector3(-35, -40, 0)
    key_light.light_energy = 1.1
    viewport.add_child(key_light)
    core = StandardMaterial3D.new()
    core.roughness = 0.2
    core.metallic_specular = 1.0
    shell = shader_material("res://shaders/morph_shell.gdshader")
    for radius: float in [4.6, 7.5]:
        var mesh := MeshInstance3D.new()
        var sphere := SphereMesh.new()
        sphere.radius = radius
        sphere.height = radius * 2.0
        sphere.radial_segments = 32
        sphere.rings = 16
        mesh.mesh = sphere
        mesh.material_override = core if radius < 5.0 else shell
        viewport.add_child(mesh)
    var sprite := Sprite2D.new()
    sprite.texture = viewport.get_texture()
    sprite.position = Vector2(340, 355)
    add_child(sprite)
    var shine_sprite := Sprite2D.new()
    shine_sprite.texture = viewport.get_texture()
    shine_sprite.position = sprite.position
    shine = shader_material("res://shaders/morph_shine.gdshader")
    shine.set_shader_parameter("shining", 1.6)
    shine_sprite.material = shine
    add_child(shine_sprite)
    var gradient := Gradient.new()
    gradient.set_color(0, Color.WHITE)
    gradient.set_color(1, Color(0, 0, 0, 0))
    var light_texture := GradientTexture2D.new()
    light_texture.gradient = gradient
    light_texture.width = 256
    light_texture.height = 256
    light_texture.fill = GradientTexture2D.FILL_RADIAL
    light_texture.fill_from = Vector2(0.5, 0.5)
    light_texture.fill_to = Vector2(1.0, 0.5)
    point_light = PointLight2D.new()
    point_light.texture = light_texture
    point_light.position = sprite.position
    point_light.texture_scale = 2.8
    point_light.energy = 1.6
    add_child(point_light)

func apply_look() -> void:
    var color := Color8(255, 181, 0) if alternate else Color8(222, 57, 148)
    shell.set_shader_parameter("band", Color8(41, 57, 140))
    shell.set_shader_parameter("rim", Color8(255, 181, 0) if alternate else Color.WHITE)
    core.albedo_color = color
    point_light.color = color

func _draw() -> void:
    for x in range(70, 1230, 32):
        draw_line(Vector2(x, 188), Vector2(x, 535), Color("162b3b"), 1.0)
    for y in range(188, 536, 32):
        draw_line(Vector2(70, y), Vector2(1210, y), Color("162b3b"), 1.0)
    draw_line(Vector2(650, 182), Vector2(650, 540), Color("4c788d"), 2.0)

func _input(event: InputEvent) -> void:
    if event is InputEventJoypadButton and event.pressed:
        handle_button(event.button_index)
    elif event is InputEventKey and event.pressed and not event.echo:
        var keys := {KEY_A: JOY_BUTTON_A, KEY_B: JOY_BUTTON_B, KEY_X: JOY_BUTTON_X,
            KEY_Y: JOY_BUTTON_Y, KEY_L: JOY_BUTTON_LEFT_SHOULDER, KEY_S: JOY_BUTTON_START}
        if keys.has(event.keycode):
            handle_button(keys[event.keycode])

func handle_button(button: int) -> void:
    match button:
        JOY_BUTTON_A:
            blast_time = 0.0
            action_status.text = "Power Bomb: shaders originais, sequência sintética de teste."
        JOY_BUTTON_B:
            paused = not paused
            action_status.text = "Animação pausada." if paused else "Animação retomada."
        JOY_BUTTON_X:
            audio_player.play()
            action_status.text = "Teste de áudio: tom curto de 440 Hz."
        JOY_BUTTON_Y:
            alternate = not alternate
            apply_look()
        JOY_BUTTON_LEFT_SHOULDER:
            lighting = not lighting
            point_light.enabled = lighting
            key_light.visible = lighting
        JOY_BUTTON_START:
            test_save()

func test_save() -> void:
    var path := "user://motor-save-test.json"
    var value := {"probe": "Rebirth UWP motor v2", "frames": frames, "unix": Time.get_unix_time_from_system()}
    var file := FileAccess.open(path, FileAccess.WRITE)
    if file == null:
        action_status.text = "Falha ao gravar: " + str(FileAccess.get_open_error())
        push_error(action_status.text)
        return
    file.store_string(JSON.stringify(value))
    file.close()
    var readback: Variant = JSON.parse_string(FileAccess.get_file_as_string(path))
    if readback is Dictionary and readback.get("frames") == frames:
        action_status.text = "Gravação e leitura local confirmadas."
        print("SAVE_READBACK_OK")
    else:
        push_error("SAVE_READBACK_FAILED")

func write_diagnostics() -> void:
    var memory := OS.get_memory_info()
    var data := {"engine": Engine.get_version_info(), "os": OS.get_name(),
        "display": DisplayServer.get_name(), "driver": RenderingServer.get_current_rendering_driver_name(),
        "renderer": RenderingServer.get_current_rendering_method(), "frames": frames,
        "fps": Engine.get_frames_per_second(), "memory": memory,
        "controller": Input.get_connected_joypads(), "window": str(DisplayServer.window_get_size()),
        "scope": "Engine test only; Rebirth NativeAOT game not included"}
    var file := FileAccess.open("user://motor-test.json", FileAccess.WRITE)
    if file != null:
        file.store_string(JSON.stringify(data, "  "))
        file.close()
    var memory_text := "memória UWP indisponível"
    if memory.has("app_usage") and memory.has("app_limit"):
        memory_text = "RAM %.0f / %.0f MiB" % [memory.app_usage / 1048576.0, memory.app_limit / 1048576.0]
    status.text = "%s / %s | %d FPS | %s | controles: %d" % [data.driver, data.renderer,
        data.fps, memory_text, Input.get_connected_joypads().size()]

func _process(delta: float) -> void:
    frames += 1
    report_time += delta
    if not paused:
        elapsed += delta
        if blast_time >= 0.0:
            blast_time += delta
            var pull := clampf(blast_time / 0.4, 0.0, 1.0)
            var wave := clampf((blast_time - 0.4) / 0.333, 0.0, 1.0)
            bend.visible = blast_time < 0.733
            copy.visible = bend.visible
            var bend_material := bend.material as ShaderMaterial
            bend_material.set_shader_parameter("radii", Vector2(180, 130))
            bend_material.set_shader_parameter("pull", pull * pull)
            bend_material.set_shader_parameter("wave_at", 1.4 * (1.0 - pow(1.0 - wave, 2.0)) if blast_time >= 0.4 else -1.0)
            bend_material.set_shader_parameter("wave_push", 9.0 * (1.0 - wave) if blast_time >= 0.4 else 0.0)
            blast.visible = blast_time >= 0.733 and blast_time < 2.8
            var phase := clampf((blast_time - 0.733) / 2.067, 0.0, 1.0)
            var bright := sin(phase * PI)
            var blast_material := blast.material as ShaderMaterial
            blast_material.set_shader_parameter("radii", Vector2(190, 140) * (0.2 + 0.8 * phase))
            blast_material.set_shader_parameter("glow", 1.3 * bright)
            blast_material.set_shader_parameter("heat", 0.35 + 0.65 * bright)
            blast_material.set_shader_parameter("seed", 1.0)
            if blast_time >= 2.8:
                blast_time = -1.0
    if smoke and frames == 3:
        handle_button(JOY_BUTTON_A)
        handle_button(JOY_BUTTON_X)
        handle_button(JOY_BUTTON_Y)
        handle_button(JOY_BUTTON_LEFT_SHOULDER)
        handle_button(JOY_BUTTON_B)
        handle_button(JOY_BUTTON_B)
        test_save()
        write_diagnostics()
        print("PROBE_SMOKE_COMPLETE: handlers exercised; GPU/audio hardware not certified")
    if report_time >= 2.0:
        report_time = 0.0
        write_diagnostics()
