namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The words of the Godot game's own screens, which the cartridge has none of (#4834): its options menu and the pages it
/// opens, the Mapping page's rows and buttons, the making of a controller's layout, the page of difficulties, the title's
/// choices, the controls laid over play on a touch screen and the debug page's glitch beams; and each language's own name,
/// as the options menu shows it. In braces in them is what the game writes in their place (<c>{seconds}</c>).
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>Each of the game's own words, by the name the Godot game asks for them by.</summary>
    private static readonly IReadOnlyDictionary<string, string> OwnWords = new Dictionary<string, string>
    {
        // The language a file of words is in, as the options menu's LANGUAGE shows it, and which of the cartridge's
        // languages it is built on (#4834).
        // The language's own name, and its country's flag, in Unicode's regional indicator letters (#4870): the owner's
        // words, "I want English to be the american flag with the name "English (simplified)"".
        ["language"] = "ENGLISH (SIMPLIFIED)",
        ["language_flag"] = "\U0001F1FA\U0001F1F8",
        ["cartridge_language"] = "english",

        // The language's locale, as Godot names locales: the game's setup is shown in the language nearest the device's.
        ["locale"] = "en",

        // The options menu's pages, by their headings.
        ["menu_options"] = "OPTIONS",
        ["menu_configuration"] = "CONFIGURATION",
        ["menu_debug"] = "DEBUG",
        ["menu_graphics"] = "GRAPHICS",
        ["menu_controls"] = "CONTROLS",
        ["menu_gameplay"] = "GAMEPLAY",
        ["menu_audio"] = "AUDIO",
        ["menu_text"] = "TEXT",
        ["menu_mapping"] = "MAPPING",
        ["menu_advanced"] = "ADVANCED",
        ["menu_filter"] = "FILTER",
        ["menu_touch_mapping"] = "TOUCH MAPPING",
        ["menu_gamepad"] = "GAMEPAD",
        ["menu_touch"] = "TOUCH",

        // The rows that leave a page, the home warning (#4646), and what a row shows while it waits.
        ["menu_exit"] = "EXIT",
        ["menu_back"] = "BACK",
        ["menu_quit_to_title"] = "QUIT TO TITLE",
        ["menu_waiting"] = "...",

        // The settings' values.
        ["menu_on"] = "ON",
        ["menu_off"] = "OFF",
        ["menu_none"] = "NONE",
        ["menu_control_style_classic"] = "CLASSIC",
        ["menu_control_style_gba"] = "GBA",
        ["menu_control_style_modern"] = "MODERN",
        ["menu_touch_scheme_classic"] = "CLASSIC",
        ["menu_touch_scheme_modern"] = "MODERN",
        ["menu_reveal_public"] = "PUBLIC",
        ["menu_reveal_secret"] = "SECRET",

        // Graphics, and the Filter page under it.
        ["menu_lighting"] = "LIGHTING",
        ["menu_display"] = "DISPLAY",
        ["menu_enable_lights"] = "ENABLE LIGHTS",
        ["menu_darkness"] = "DARKNESS",
        ["menu_visor_light"] = "VISOR LIGHT",
        ["menu_3d_effects"] = "3D EFFECTS",
        ["menu_aspect_ratio"] = "ASPECT RATIO",
        ["menu_resolution"] = "RESOLUTION",
        ["menu_full_screen"] = "FULL SCREEN",
        ["menu_renderer"] = "RENDERER",
        ["menu_renderer_auto"] = "AUTO",
        ["menu_renderer_opengl"] = "OPENGL",
        ["menu_renderer_d3d11"] = "DIRECT3D 11",
        ["menu_renderer_vulkan"] = "VULKAN",
        ["menu_renderer_d3d12"] = "DIRECT3D 12",
        ["menu_in_use"] = "IN USE",
        ["menu_restart"] = "RESTART",
        ["menu_renderer_next_start"] = "THE NEW RENDERER IS USED FROM THE NEXT START.",
        ["menu_search"] = "SEARCH",
        ["menu_cant_use"] = "CAN'T USE",
        ["menu_chooser_failed"] = "THE FILE CHOOSER COULD NOT BE SHOWN: {error}.",

        // Controls, and the Mapping, Advanced and Touch Mapping pages under it.
        ["menu_style"] = "STYLE",
        ["menu_auto_run"] = "AUTO RUN",
        ["menu_haptics"] = "HAPTICS",
        ["menu_deadzone"] = "DEADZONE",
        ["menu_diagonal"] = "DIAGONAL",
        ["menu_background_input"] = "BACKGROUND INPUT",
        ["menu_face_buttons"] = "BUTTONS",
        ["menu_face_buttons_default"] = "DEFAULT",
        ["menu_face_buttons_xbox"] = "XBOX",
        ["menu_face_buttons_xboxcoloured"] = "XBOX+",
        ["menu_face_buttons_nintendo"] = "NINTENDO",
        ["menu_face_buttons_playstation"] = "PLAYSTATION",
        ["menu_touch_controls"] = "TOUCH CONTROLS",
        ["menu_scheme"] = "SCHEME",
        ["menu_reset_to_default"] = "RESET TO DEFAULT",
        ["menu_continue"] = "CONTINUE",
        ["menu_advanced_notice"] = "CONTINUING WILL CREATE A CUSTOM CONTROLLER MAPPING FOR CONTROLLERS THAT REPORT INCORRECTLY.",

        // Gameplay.
        ["menu_icon_cancel"] = "ICON CANCEL",
        ["menu_moonwalk"] = "MOONWALK",
        ["menu_tas_sync"] = "TAS SYNC",
        ["menu_tas_sync_notice"] = "TAS SYNC PLAYS EXACTLY AS THE CARTRIDGE DOES, FRAME FOR FRAME, SO THAT RECORDED TAS MOVIES PLAY BACK AS THEY WERE MADE. WHILE IT IS ON, AUTO RUN, THE CONTROL STYLE, FAST DOORS, FAST ELEVATORS, NO ITEM FANFARE, RESPIN, SPEEDKEEP, INFINITE SPACE JUMP, CHARGE SAW, THE HARD DIFFICULTY AND EVERY MOD THAT CHANGES PLAY DO NOTHING.",
        ["menu_turn_on"] = "TURN ON",
        ["import_heading"] = "IMPORT",
        ["import_file"] = "FILE",
        ["import_from"] = "FROM",
        ["import_to"] = "TO",
        ["import_take"] = "IMPORT",
        ["import_choose"] = "Choose a Super Metroid save file (.srm, .sav)",
        ["import_file_description"] = "CHOOSE THE .SRM OR .SAV FILE\nOF SUPER METROID.",
        ["import_from_description"] = "SAVED GAME {slot} OF THE FILE\n{time} PLAYED, {energy} ENERGY.",
        ["import_to_empty"] = "SAMUS {slot} IS EMPTY.",
        ["import_to_held"] = "SAMUS {slot} HOLDS A GAME,\nWHICH IMPORT REPLACES.",
        ["import_confirm"] = "PRESS IMPORT AGAIN\nTO REPLACE SAMUS {slot}.",
        ["import_unreadable"] = "THE FILE CANNOT BE READ.",
        ["import_not_a_save"] = "THE FILE HOLDS NO SAVED\nGAME OF SUPER METROID.",
        ["import_failed"] = "A SAVED GAME OF THE FILE\nCANNOT BE TAKEN. SEE THE LOG.",
        ["menu_accurate_time"] = "ACCURATE TIME",
        ["menu_fast_doors"] = "FAST DOORS",
        ["menu_fast_elevators"] = "FAST ELEVATORS",
        ["menu_no_item_fanfare"] = "NO ITEM FANFARE",
        ["menu_respin"] = "RESPIN",
        ["menu_speedkeep"] = "SPEEDKEEP",
        ["menu_infinite_space_jump"] = "INFINITE SPACE JUMP",
        ["menu_charge_saw"] = "CHARGE SAW",

        // Audio and text.
        ["menu_bgm"] = "BGM",
        ["menu_sfx"] = "SFX",
        ["menu_stereo"] = "STEREO",
        ["menu_language"] = "LANGUAGE",
        ["menu_item_descriptions"] = "ITEM DESCRIPTIONS",

        // The tester's debug page, and its glitch beams (#4585).
        ["menu_invincibility"] = "INVINCIBILITY",
        ["menu_infinite_ammo"] = "INFINITE AMMO",
        ["menu_all_equipment"] = "ALL EQUIPMENT",
        ["menu_unlock_tourian"] = "UNLOCK TOURIAN",
        ["menu_reset_bosses"] = "RESET BOSSES",
        ["menu_hold_countdown"] = "HOLD COUNTDOWN",
        ["menu_reveal_map"] = "REVEAL MAP",
        ["menu_ending_time"] = "ENDING TIME",
        ["glitch_var_beam"] = "VAR BEAM",
        ["glitch_chainsaw"] = "CHAINSAW",
        ["glitch_spacetime_beam"] = "SPACETIME BEAM",
        ["glitch_murder_beam"] = "MURDER BEAM",

        // The Mapping page's rows, by the actions they bind, and how it names a controller's buttons.
        ["mapping_up"] = "UP",
        ["mapping_down"] = "DOWN",
        ["mapping_left"] = "LEFT",
        ["mapping_right"] = "RIGHT",
        ["mapping_shot"] = "SHOT",
        ["mapping_jump"] = "JUMP",
        ["mapping_dash"] = "DASH",
        ["mapping_item_select"] = "ITEM SELECT",
        ["mapping_item_cancel"] = "ITEM CANCEL",
        ["mapping_angle_up"] = "ANGLE UP",
        ["mapping_angle_down"] = "ANGLE DOWN",
        ["mapping_missile"] = "MISSILE",
        ["mapping_super_missile"] = "SUPER MISSILE",
        ["mapping_power_bomb"] = "POWER BOMB",
        ["mapping_xray"] = "X-RAY",
        ["mapping_grapple"] = "GRAPPLE",
        ["mapping_select_missile"] = "SELECT MISSILE",
        ["mapping_select_super_missile"] = "SELECT SUPER",
        ["mapping_select_power_bomb"] = "SELECT POWER BOMB",
        ["mapping_select_xray"] = "SELECT X-RAY",
        ["mapping_select_grapple"] = "SELECT GRAPPLE",
        ["mapping_arm"] = "ARM",
        ["mapping_none"] = "NONE",
        ["mapping_pad"] = "PAD {number}",
        ["mapping_axis"] = "AXIS {number}",
        ["mapping_cross"] = "CROSS",
        ["mapping_circle"] = "CIRCLE",
        ["mapping_square"] = "SQUARE",
        ["mapping_triangle"] = "TRIANGLE",

        // The making of a controller's layout (#4753): the owner's words while the controller is picked, then each
        // control asked for with the seconds left for it.
        ["setup_picking"] = "PRESS ANY BUTTON ON THE CONTROLLER YOU WANT TO MAP TO BEGIN",
        ["setup_l1"] = "PRESS L1 {seconds}",
        ["setup_l2"] = "PRESS L2 {seconds}",
        ["setup_l3"] = "PRESS L3 {seconds}",
        ["setup_r1"] = "PRESS R1 {seconds}",
        ["setup_r2"] = "PRESS R2 {seconds}",
        ["setup_r3"] = "PRESS R3 {seconds}",
        ["setup_dpad_up"] = "PRESS D-PAD UP {seconds}",
        ["setup_dpad_down"] = "PRESS D-PAD DOWN {seconds}",
        ["setup_dpad_left"] = "PRESS D-PAD LEFT {seconds}",
        ["setup_dpad_right"] = "PRESS D-PAD RIGHT {seconds}",
        ["setup_left_stick_right"] = "PUSH LEFT STICK RIGHT {seconds}",
        ["setup_left_stick_down"] = "PUSH LEFT STICK DOWN {seconds}",
        ["setup_right_stick_right"] = "PUSH RIGHT STICK RIGHT {seconds}",
        ["setup_right_stick_down"] = "PUSH RIGHT STICK DOWN {seconds}",
        ["setup_start"] = "PRESS START {seconds}",
        ["setup_select"] = "PRESS SELECT {seconds}",
        ["setup_bottom_face"] = "PRESS BOTTOM FACE BUTTON {seconds}",
        ["setup_right_face"] = "PRESS RIGHT FACE BUTTON {seconds}",
        ["setup_left_face"] = "PRESS LEFT FACE BUTTON {seconds}",
        ["setup_top_face"] = "PRESS TOP FACE BUTTON {seconds}",

        // The page of difficulties (#3038), and what each is, a line at a time (#4649).
        ["difficulty_heading"] = "DIFFICULTY",
        ["difficulty_normal"] = "NORMAL",
        ["difficulty_hard"] = "HARD",
        ["difficulty_normal_description"] = "THE ORIGINAL DIFFICULTY",
        ["difficulty_hard_description"] = "DOUBLE DAMAGE TO SAMUS\nLAVA AND ACID HURT MORE\nHALF DAMAGE FROM HER WEAPONS\nNO ENERGY DROPS\nHALF MISSILE DROPS\nSAVE STATIONS REFILL ALL",

        // The page of the randomizer's features, which follows the difficulty while the Randomizer mod is switched on,
        // what each feature does, and what it says as it makes a world and when it cannot.
        ["randomizer_heading"] = "RANDOMIZER",
        ["randomizer_items"] = "ITEMS",
        // ROOM RANDOMIZE is one choice of NONE, MAP and AREAS, each saying what it does as it is chosen (#4930).
        ["randomizer_rooms"] = "ROOM RANDOMIZE",
        ["randomizer_areas"] = "AREAS",
        ["randomizer_map"] = "MAP",
        // DIFFICULTY is one choice of three, each saying which of Map Rando's techniques it counts on (#5011).
        ["randomizer_difficulty"] = "DIFFICULTY",
        ["randomizer_easy"] = "EASY",
        ["randomizer_medium"] = "MEDIUM",
        ["randomizer_hard"] = "HARD",
        ["randomizer_easy_description"] = "COUNTS ON MAP RANDO'S\nBASIC TECHNIQUES",
        ["randomizer_medium_description"] = "COUNTS ON MAP RANDO'S\nMEDIUM TECHNIQUES",
        ["randomizer_hard_description"] = "COUNTS ON MAP RANDO'S\nHARD TECHNIQUES",
        ["randomizer_start"] = "START",
        ["randomizer_items_description"] = "THE ITEMS LIE\nIN NEW PLACES",
        ["randomizer_areas_description"] = "THE DOORS BETWEEN AREAS\nLEAD TO NEW PLACES",
        ["randomizer_map_description"] = "THE ROOMS LIE\nON A NEW MAP",
        ["randomizer_rooms_none_description"] = "THE ROOMS AND DOORS\nLIE AS THEY ALWAYS DO",
        ["randomizer_making"] = "MAKING THE GAME...",
        ["randomizer_failed"] = "NO GAME COULD BE MADE\nWITH THESE FEATURES",

        // The title's choices.
        ["title_menu_play"] = "PLAY",
        ["title_menu_options"] = "OPTIONS",
        ["title_menu_update"] = "UPDATE",
        ["title_menu_mods"] = "MODS",
        ["title_menu_quit"] = "QUIT",

        // The page of mods (#4860).
        ["mods_heading"] = "MODS",
        ["mods_import"] = "IMPORT",
        ["mods_installed_list"] = "INSTALLED",
        ["mods_browse"] = "BROWSE",
        ["mods_search"] = "SEARCH",
        ["mods_search_prompt"] = "SEARCH FOR:",
        ["mods_repositories"] = "REPOSITORIES",
        ["mods_add_repository"] = "ADD REPOSITORY",
        ["mods_remove"] = "REMOVE",
        ["mods_install"] = "INSTALL",
        ["mods_game_versions"] = "GAME {versions}",
        ["mods_source"] = "FROM {repository}",
        ["mods_found_none"] = "NO MODS FOUND",
        ["mods_added"] = "ADDED {repository}",
        ["mods_removed"] = "REMOVED {repository}",
        ["mods_default"] = "DEFAULT",
        ["mods_enabled"] = "ENABLED",
        ["mods_move_up"] = "MOVE UP",
        ["mods_move_down"] = "MOVE DOWN",
        ["mods_update"] = "UPDATE",
        ["mods_update_offered"] = "\u2191 {name}",
        ["mods_uninstall"] = "UNINSTALL",
        ["mods_tags"] = "TAGS {tags}",
        ["mods_tag"] = "TAG",
        ["mods_all"] = "ALL",
        ["mods_details"] = "DETAILS",
        ["mods_more"] = "MORE",
        ["mods_previews"] = "PREVIEWS",
        ["mods_preview_count"] = "{at} OF {count}",
        ["mods_version"] = "VERSION {version}",
        ["mods_author"] = "BY {author}",
        ["mods_changes_play"] = "CHANGES PLAY",
        ["mods_none"] = "NO MODS INSTALLED",
        ["mods_choose"] = "Choose a mod or a sprite sheet",
        ["mods_repository"] = "REPOSITORY: OWNER/NAME",
        ["mods_working"] = "WORKING...",
        ["mods_installed"] = "INSTALLED {name} {version}",
        ["mods_up_to_date"] = "UP TO DATE",
        ["mods_uninstalled"] = "UNINSTALLED {name}",
        ["mods_failed"] = "FAILED: {why}",
        ["mods_file_unreadable"] = "THE FILE COULD NOT BE READ: {error}.",

        // The controls laid over play on a touch screen (#4814): the cartridge's buttons in CLASSIC, shoot and jump in MODERN.
        ["touch_a"] = "A",
        ["touch_b"] = "B",
        ["touch_x"] = "X",
        ["touch_y"] = "Y",
        ["touch_l"] = "L",
        ["touch_r"] = "R",
        ["touch_select"] = "SELECT",
        ["touch_start"] = "START",
        ["touch_shot"] = "SHOT",
        ["touch_jump"] = "JUMP",

        // What a diagnostic run shows while the Windows build's diagnostic program records and packs it (#4907), drawn
        // in Godot's own font. In braces, what the game writes in their place.
        ["diagnostic_starting"] = "Starting the CPU recording. The demos play once it has started.",
        ["diagnostic_saving"] = "The demos are over. Saving the CPU recording.",
        ["diagnostic_filtering"] = "Keeping the game's own thread switches in the recording.",
        ["diagnostic_packing"] = "Compressing the report into parts: {percent}%",
        ["diagnostic_done"] = "Done. Send every file in the folder that opened.",
        ["diagnostic_failed"] = "The diagnostic failed: {reason}",
        ["diagnostic_lost"] = "The diagnostic's program closed before it was done.",

        // What the game shows as it draws each of its shaders once, before play, so none is compiled in play, drawn in
        // Godot's own font.
        ["shaders_preparing"] = "Preparing the game's shaders. This is done once, and again when they change.",

        // What the next start shows after one that ended drawing a shader (#4970), in Godot's own font: what is asked of
        // the player, and the facts to picture, each written in its place in braces.
        ["shader_crash"] = "The game closed last time while it was preparing its shaders.\nPlease take a screenshot of this screen, and open a ticket with it or post it on Discord:\ngithub.com/MrJackSpade/SuperMetroidDecomp/issues\ndiscord.gg/N2W9pE7qWM",
        ["shader_crash_facts"] = "Shader {step} of {steps}: {shader}\nGame {version}, shaders {shaders}\nGraphics card: {card}\nDriver: {driver}\nRenderer: {renderer}\nDevice: {device}, {system}\nReason: {reason}",
        ["shader_crash_unknown"] = "unknown",
        ["shader_crash_continue"] = "CONTINUE",
    };

    /// <summary>Gives the game's own words, and the Japanese one's own name.</summary>
    private void GiveOwnWords()
    {
        foreach ((string name, string words) in OwnWords)
            Words(name, words);
        JapaneseWords("language", "JAPANESE");
        JapaneseWords("language_flag", "\U0001F1EF\U0001F1F5");
        JapaneseWords("cartridge_language", "japanese");
    }
}
