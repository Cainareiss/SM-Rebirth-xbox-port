using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Engine.World.Objects;
using Engine.Tests;
using Game.Filters;
using Game.Settings;

namespace Game.Tests;

/// <summary>
/// Checks of RetroArch filters (#4288): the preprocessor and the reading of GLSL, the shaders written for Godot from
/// RetroArch's two formats, the presets, the folder they are listed from, and the setting that chooses one.
/// </summary>
public sealed class FilterChecks
{
    /// <summary>RetroArch's stock GLSL shader, which draws its source as it is.</summary>
    private const string StockGlsl = """
        #if defined(VERTEX)
        #if __VERSION__ >= 130
        #define COMPAT_VARYING out
        #define COMPAT_ATTRIBUTE in
        #else
        #define COMPAT_VARYING varying
        #define COMPAT_ATTRIBUTE attribute
        #endif
        COMPAT_ATTRIBUTE vec4 VertexCoord;
        COMPAT_ATTRIBUTE vec4 TexCoord;
        COMPAT_VARYING vec4 TEX0;
        uniform mat4 MVPMatrix;
        void main()
        {
            gl_Position = VertexCoord.x * MVPMatrix[0] + VertexCoord.y * MVPMatrix[1] + VertexCoord.z * MVPMatrix[2] + VertexCoord.w * MVPMatrix[3];
            TEX0.xy = TexCoord.xy;
        }
        #elif defined(FRAGMENT)
        #if __VERSION__ >= 130
        #define COMPAT_VARYING in
        #define COMPAT_TEXTURE texture
        out vec4 FragColor;
        #else
        #define COMPAT_VARYING varying
        #define FragColor gl_FragColor
        #define COMPAT_TEXTURE texture2D
        #endif
        uniform vec2 TextureSize;
        uniform sampler2D Texture;
        COMPAT_VARYING vec4 TEX0;
        void main()
        {
            FragColor = COMPAT_TEXTURE(Texture, TEX0.xy);
        }
        #endif
        """;

    /// <summary>RetroArch's stock slang shader, with a parameter of its own.</summary>
    private const string StockSlang = """
        #version 450
        #pragma parameter BRIGHT "Brightness" 1.0 0.0 2.0 0.05
        layout(push_constant) uniform Push
        {
            vec4 SourceSize;
            uint FrameCount;
            float BRIGHT;
        } params;
        layout(std140, set = 0, binding = 0) uniform UBO
        {
            mat4 MVP;
        } global;
        #pragma stage vertex
        layout(location = 0) in vec4 Position;
        layout(location = 1) in vec2 TexCoord;
        layout(location = 0) out vec2 vTexCoord;
        void main()
        {
            gl_Position = global.MVP * Position;
            vTexCoord = TexCoord;
        }
        #pragma stage fragment
        layout(location = 0) in vec2 vTexCoord;
        layout(location = 0) out vec4 FragColor;
        layout(set = 0, binding = 2) uniform sampler2D Source;
        void main()
        {
            FragColor = vec4(texture(Source, vTexCoord).rgb * params.BRIGHT, 1.0);
        }
        """;

    private static readonly SamplerLook Plain = new(false, TextureWrap.ClampToEdge, false);

    private static RetroArchShader ReadShader(string path, string text) =>
        RetroArchShader.Read(path, file => file == Path.GetFullPath(path) || file == path ? text : throw new FileNotFoundException(file));

    private static string Words(string text, IReadOnlyDictionary<string, string>? defined = null) =>
        string.Join(" ", new GlslPreprocessor(defined ?? new Dictionary<string, string>(), (from, _) => throw new FileNotFoundException(from))
            .Run(text, "test.glsl").Select(word => word.Text));

    [Check]
    public void AMacroThatNamesAFunctionLikeMacroIsExpandedWithTheArgumentsAfterIt()
    {
        Expect.Equal("float x = ( ( 2 ) * 2 ) ;", Words("#define TWICE(a) ((a) * 2)\n#define DOUBLE TWICE\nfloat x = DOUBLE(2);\n"));
    }

    [Check]
    public void AMacroIsNotExpandedWithinItself()
    {
        Expect.Equal("y = x + 1 ;", Words("#define x x + 1\ny = x;\n"));
    }

    [Check]
    public void ConditionalsKeepOnlyTheBranchTakenAndUndefinedNamesAreNought()
    {
        string text = "#if defined(A) && B > 1\nkept\n#elif UNDEFINED\nnever\n#else\nother\n#endif\n";
        Expect.Equal("kept", Words(text, new Dictionary<string, string> { ["A"] = "1", ["B"] = "2" }));
        Expect.Equal("other", Words(text, new Dictionary<string, string> { ["A"] = "1", ["B"] = "1" }));
    }

    [Check]
    public void TheStockGlslShaderIsWrittenWithItsSamplerAndMatrixAsUniforms()
    {
        RetroArchShader shader = ReadShader("stock.glsl", StockGlsl);
        GodotPassShader written = shader.Write(_ => Plain);
        Expect.True(written.Code.StartsWith("shader_type canvas_item;", StringComparison.Ordinal));
        Expect.Equal(GlslShape.Sampler, written.Uniforms.Single(uniform => uniform.Name == "Texture").Type.Shape);
        Expect.Equal("mat4", written.Uniforms.Single(uniform => uniform.Name == "MVPMatrix").Type.Name);
        Expect.True(written.Code.Contains("COLOR = ", StringComparison.Ordinal));
    }

    [Check]
    public void TheStockSlangShadersBlocksAreReadAsUniformsOfWhatItReadsAndItsParameterIsKnown()
    {
        RetroArchShader shader = ReadShader("stock.slang", StockSlang);
        GodotPassShader written = shader.Write(_ => Plain);
        Expect.True(shader.Slang);
        Expect.Equal("BRIGHT", shader.Parameters.Single().Name);
        Expect.Equal(1f, shader.Parameters.Single().Initial);
        string[] names = [.. written.Uniforms.Select(uniform => uniform.Name).Order(StringComparer.Ordinal)];
        Expect.Equal("BRIGHT MVP Source", string.Join(" ", names));
    }

    [Check]
    public void AWholeNumberGivenWhereAFractionIsTakenIsWrittenAsAFraction()
    {
        // Godot's shaders turn no whole number into a fraction by themselves, as GLSL does.
        const string text = "#if defined(FRAGMENT)\nuniform sampler2D Texture;\nvoid main() { float share = 1 / 2.0; gl_FragColor = vec4(share, 1, 0, 1); }\n#else\nattribute vec4 VertexCoord;\nvoid main() { gl_Position = VertexCoord; }\n#endif\n";
        string code = ReadShader("whole.glsl", text).Write(_ => Plain).Code;
        Expect.True(code.Contains("1.0 / 2.0", StringComparison.Ordinal), code);
        Expect.True(code.Contains("float(1), float(0), float(1))", StringComparison.Ordinal), code);
    }

    [Check]
    public void AnArraySizedAfterItsTypeIsCountedFromWhatItStartsAs()
    {
        // #4733: vhs_font's way.
        string code = WrittenFragment("int[] font = int[](1, 2, 3);\nvoid main() { int[] local = int[](4, 5); gl_FragColor = vec4(float(font[2] + local[1])); }").Code;
        Expect.True(code.Contains("int[3](", StringComparison.Ordinal) && code.Contains("int[2](", StringComparison.Ordinal), code);
        Expect.True(new Godot.Shader { Code = code }.GetShaderUniformList().Count > 0, code);
    }

    [Check]
    public void APresetLineWithNoEqualsSignIsPassedOver()
    {
        // #4734: patchy-blastem's way, read as RetroArch's config reader reads it.
        string path = Path.GetFullPath("unequal.slangp");
        const string text = "shaders = 1\nshader0 = first.slang\nBRIGHT \"2.7\"\nDARK = 0.5\n";
        RetroArchPreset preset = RetroArchPreset.Read(path, _ => text);
        Expect.Equal(null, preset.Parameter("BRIGHT"));
        Expect.Equal(0.5f, preset.Parameter("DARK"));
        Expect.Equal(1, preset.Passes.Count);
    }

    [Check]
    public void AWrapModeRetroArchDoesNotKnowIsItsDefault()
    {
        // #4736: shutter-to-side-by-side's "edge", read as RetroArch's video_shader_wrap_str_to_mode reads it.
        string path = Path.GetFullPath("edge.slangp");
        const string text = "shaders = 2\nshader0 = first.slang\nwrap_mode0 = \"edge\"\nshader1 = second.slang\nwrap_mode1 = clamp_to_edge\n";
        RetroArchPreset preset = RetroArchPreset.Read(path, _ => text);
        Expect.Equal(TextureWrap.ClampToBorder, preset.Passes[0].Wrap);
        Expect.Equal(TextureWrap.ClampToEdge, preset.Passes[1].Wrap);
    }

    [Check]
    public void AUintColourIsDrawnAsItsFourBytesAndAUsamplerReadsThemBack()
    {
        // #4735: RetroArch's test/format, an R32_UINT pass and the pass that reads it.
        string draws = ReadShader("format.slang", StockSlang.Replace("layout(location = 0) out vec4 FragColor;", "layout(location = 0) out uint FragColor;", StringComparison.Ordinal)
            .Replace("FragColor = vec4(texture(Source, vTexCoord).rgb * params.BRIGHT, 1.0);", "FragColor = packUnorm4x8(texture(Source, vTexCoord));", StringComparison.Ordinal)).Write(_ => Plain).Code;
        Expect.True(draws.Contains("COLOR = unpackUnorm4x8(", StringComparison.Ordinal), draws);
        string reads = ReadShader("decode.slang", StockSlang.Replace("uniform sampler2D Source;", "uniform usampler2D Source;", StringComparison.Ordinal)
            .Replace("FragColor = vec4(texture(Source, vTexCoord).rgb * params.BRIGHT, 1.0);", "FragColor = unpackUnorm4x8(texelFetch(Source, ivec2(vTexCoord * params.SourceSize.xy), 0).r);", StringComparison.Ordinal)).Write(_ => Plain).Code;
        Expect.True(reads.Contains("uvec4(packUnorm4x8(texelFetch(", StringComparison.Ordinal), reads);
        Expect.True(new Godot.Shader { Code = draws }.GetShaderUniformList().Count > 0, draws);
        Expect.True(new Godot.Shader { Code = reads }.GetShaderUniformList().Count > 0, reads);
    }

    [Check]
    public void AColourOfFourUintsDrawsTheOneItsWordChoosesAndAUsamplerOfFourReadsAPictureOfEach()
    {
        // #4914: crt-beans' scanline_horizontal draws an R32G32B32A32_UINT pass, which scanline_vertical reads back.
        string slang = StockSlang.Replace("layout(location = 0) out vec4 FragColor;", "layout(location = 0) out uvec4 FragColor;", StringComparison.Ordinal)
            .Replace("FragColor = vec4(texture(Source, vTexCoord).rgb * params.BRIGHT, 1.0);", "FragColor = uvec4(packHalf2x16(texture(Source, vTexCoord).rg), 1u, 2u, 3u);", StringComparison.Ordinal);
        RetroArchShader drawing = ReadShader("draws.slang", slang);
        Expect.Equal(4, drawing.Words);
        string draws = drawing.Write(_ => Plain).Code;
        Expect.True(draws.Contains($"uniform int {GodotShaderWriter.WordUniform};", StringComparison.Ordinal), draws);
        Expect.True(draws.Contains($"COLOR = unpackUnorm4x8({GodotShaderWriter.WordUniform} == 0 ? ", StringComparison.Ordinal), draws);
        GodotPassShader reads = ReadShader("reads.slang", StockSlang.Replace("uniform sampler2D Source;", "uniform usampler2D Source;", StringComparison.Ordinal)
            .Replace("FragColor = vec4(texture(Source, vTexCoord).rgb * params.BRIGHT, 1.0);", "FragColor = vec4(unpackHalf2x16(texelFetch(Source, ivec2(vTexCoord * params.SourceSize.xy), 0).r), 0.0, 1.0);", StringComparison.Ordinal))
            .Write(_ => Plain with { Words = 4 });
        Expect.Equal(4, reads.Uniforms.Count(uniform => uniform.Name == "Source"));
        Expect.Equal(3, reads.Uniforms.Single(uniform => uniform.Name == "Source" && uniform.WrittenAs.EndsWith("_w3", StringComparison.Ordinal)).Word);
        Expect.True(reads.Code.Contains("packUnorm4x8(texelFetch(u_Source_w3, ", StringComparison.Ordinal), reads.Code);
        Expect.True(new Godot.Shader { Code = draws }.GetShaderUniformList().Count > 0, draws);
        Expect.True(new Godot.Shader { Code = reads.Code }.GetShaderUniformList().Count > 0, reads.Code);
    }

    [Check]
    public void AnArrayOfNumbersPassedBetweenTheStagesIsCarriedFourToAVaryingAndGodotCompilesIt()
    {
        // koko-aio's colortools_and_ntsc_pass passes 21 weights of its NTSC filter, which Godot gave 21 of its 32 varyings.
        string code = ReadShader("weights.slang", StockSlang
            .Replace("layout(location = 0) out vec2 vTexCoord;", "layout(location = 0) out vec2 vTexCoord;\nlayout(location = 1) flat out float vWeights[21];", StringComparison.Ordinal)
            .Replace("vTexCoord = TexCoord;", "vTexCoord = TexCoord;\nfor (int i = 0; i < 21; i++) vWeights[i] = float(i);", StringComparison.Ordinal)
            .Replace("layout(location = 0) in vec2 vTexCoord;", "layout(location = 0) in vec2 vTexCoord;\nlayout(location = 1) flat in float vWeights[21];", StringComparison.Ordinal)
            .Replace("* params.BRIGHT", "* vWeights[20]", StringComparison.Ordinal)).Write(_ => Plain).Code;
        Expect.True(code.Contains("varying flat vec4 v_loc1[6];", StringComparison.Ordinal), code);
        Expect.True(code.Contains("v_loc1[5].x", StringComparison.Ordinal), code);
        Expect.True(new Godot.Shader { Code = code }.GetShaderUniformList().Count > 0, code);
    }

    [Check]
    public void AChoiceStandingAsAStatementThatAssignsInItsBranchesIsWrittenAsAnIf()
    {
        // #4725: crt-pocket's way.
        string code = WrittenFragment("uniform float timer;\nvoid main() { float f = 0.0; float f2 = 1.0; sin(timer) > 0.0 ? f=f : f=f2; gl_FragColor = vec4(f); }").Code;
        string main = code[code.IndexOf("void fs_F_main", StringComparison.Ordinal)..code.IndexOf("void vertex()", StringComparison.Ordinal)];
        Expect.True(main.Contains("if ((sin(", StringComparison.Ordinal) && main.Contains("else {", StringComparison.Ordinal), code);
        Expect.False(main.Contains('?', StringComparison.Ordinal), code);
        Expect.True(new Godot.Shader { Code = code }.GetShaderUniformList().Count > 0, code);
    }

    [Check]
    public void APresetValueThatBeginsWithNoNumberIsNought()
    {
        // #4730: as RetroArch's config_get_float, which is strtod.
        Expect.Equal(0f, RetroArchPreset.Number("resources/dmg-border-square-4x.png"));
        Expect.Equal(0f, RetroArchPreset.Number("0.0.001"));
        Expect.Equal(2.5f, RetroArchPreset.Number(" 2.5x"));
    }

    [Check]
    public void TheIntegerBitFunctionsAreWrittenAndGodotCompilesThem()
    {
        // #4731: fsr's bitfieldInsert and vectorscale's bitCount.
        string code = WrittenFragment("uniform float probe;\nvoid main() { uint u = uint(probe); ivec2 i = ivec2(probe); "
            + "gl_FragColor = vec4(float(bitCount(u) + findLSB(u) + findMSB(i).x + bitCount(i).y), float(bitfieldInsert(u, 3u, 2, 4) + bitfieldReverse(u)), float(bitfieldInsert(i, i, 1, 2).x), 1.0); }").Code;
        Expect.True(new Godot.Shader { Code = code }.GetShaderUniformList().Count > 0, code);
    }

    [Check]
    public void AGlslPassesPositionAndPixelCountUpFromTheBottomWhenDrawnOntoTheWindowAndASlangPassesNever()
    {
        // #4728: RetroArch's GL driver draws a GLSL preset's last pass onto the screen from the bottom up.
        string glsl = ReadShader("stock.glsl", StockGlsl.Replace("TEX0.xy = TexCoord.xy;", "TEX0.xy = VertexCoord.xy;", StringComparison.Ordinal)
            .Replace("FragColor = COMPAT_TEXTURE(Texture, TEX0.xy);", "FragColor = COMPAT_TEXTURE(Texture, TEX0.xy) * gl_FragCoord.y;", StringComparison.Ordinal)).Write(_ => Plain).Code;
        Expect.True(glsl.Contains($"uniform bool {GodotShaderWriter.BottomUpUniform};", StringComparison.Ordinal), glsl);
        Expect.True(glsl.Contains($"vec4(vec2(UV.x, {GodotShaderWriter.BottomUpUniform} ? 1.0 - UV.y : UV.y), 0.0, 1.0)", StringComparison.Ordinal), glsl);
        Expect.True(glsl.Contains($"{GodotShaderWriter.BottomUpUniform} ? 1.0 - ra_place.y : ra_place.y", StringComparison.Ordinal), glsl);
        Expect.True(new Godot.Shader { Code = glsl }.GetShaderUniformList().Count > 0, glsl);
        string slang = ReadShader("stock.slang", StockSlang).Write(_ => Plain).Code;
        Expect.False(slang.Contains(GodotShaderWriter.BottomUpUniform, StringComparison.Ordinal), slang);
    }

    [Check]
    public void AnArrayOfStructuresStartsAsAListInBracesWhichGodotCompiles()
    {
        // #4726: pmalin-waterfalls' way. Godot makes no array of structures by its constructor; it takes braces where one is declared.
        string code = WrittenFragment("struct S { mat3 m; float f; };\nS zeroed[2];\nvoid main() { S made[2] = S[2](S(mat3(1.0), 1.0), S(mat3(0.0), 0.5)); gl_FragColor = vec4(zeroed[0].f + made[1].f); }").Code;
        Expect.True(code.Contains("[2] = { ", StringComparison.Ordinal), code);
        Expect.True(new Godot.Shader { Code = code }.GetShaderUniformList().Count > 0, code);
    }

    [Check]
    public void AnArrayOfStructuresMadeOtherThanWhereItIsDeclaredIsRefused()
    {
        Expect.Throws<GlslException>(() => WrittenFragment("struct S { float f; };\nvoid main() { S made[2]; made = S[2](S(1.0), S(0.5)); gl_FragColor = vec4(made[1].f); }"));
    }

    [Check]
    public void AParameterWhoseInitialValueFollowsTheClosingQuoteWithNoSpaceIsKnown()
    {
        // #4727: kaizer's way. RetroArch reads the numbers after the description as strtod does, past any spaces or none.
        RetroArchShader shader = ReadShader("kaizer.slang", StockSlang.Replace("\"Brightness\" 1.0", "\"Brightness \"8.0", StringComparison.Ordinal));
        Expect.Equal("BRIGHT", shader.Parameters.Single().Name);
        Expect.Equal(8f, shader.Parameters.Single().Initial);
    }

    [Check]
    public void AnAssignmentWithinAnExpressionIsWrittenAsAStatementBeforeIt()
    {
        // #4725: MMJ_Cel_Shader's way. Godot writes an assignment within an expression into GLSL without its
        // parentheses, which GLSL cannot compile; it is written on its own first, and what it assigned read in its place.
        string code = WrittenFragment("void main() { vec4 o = vec4(0.0); o.xy = -(o.zw = vec2(1.0, 2.0)); gl_FragColor = o; }").Code;
        int assigned = code.IndexOf(".zw = vec2(1.0, 2.0);", StringComparison.Ordinal);
        int read = code.IndexOf(".xy = (-", StringComparison.Ordinal);
        Expect.True(assigned >= 0 && read > assigned, code);
        Expect.True(code[read..code.IndexOf(';', read)].EndsWith(".zw)", StringComparison.Ordinal), code);
    }

    [Check]
    public void AnAssignmentWithinAnExpressionWorkedOutOnlySometimesIsRefused()
    {
        Expect.Throws<GlslException>(() => WrittenFragment("void main() { float x = 0.0; float y = x > 0.5 ? (x = 1.0) : 0.0; gl_FragColor = vec4(x, y, 0.0, 1.0); }"));
    }

    [Check]
    public void AnAssignmentWithinAnExpressionAfterAReadOfWhatItAssignsIsRefused()
    {
        // Lifted, it would come before the read of x on its left, which GLSL works out first.
        Expect.Throws<GlslException>(() => WrittenFragment("void main() { float x = 0.0; float y = x + (x = 1.0); gl_FragColor = vec4(x, y, 0.0, 1.0); }"));
    }

    [Check]
    public void AFunctionUnknownToGodotsShadersIsRefused()
    {
        const string text = "#if defined(FRAGMENT)\nuniform sampler2D Texture;\nvoid main() { gl_FragColor = noSuchFunction(Texture); }\n#else\nattribute vec4 VertexCoord;\nvoid main() { gl_Position = VertexCoord; }\n#endif\n";
        Expect.Throws<GlslException>(() => ReadShader("unknown.glsl", text));
    }

    [Check]
    public void APresetReadsItsReferencedPresetAndOverridesIt()
    {
        string folder = Path.GetFullPath(Path.Combine("filters", "crt"));
        var files = new Dictionary<string, string>
        {
            [Path.Combine(folder, "mine.slangp")] = "#reference \"base/base.slangp\"\nfilter_linear0 = true\nBRIGHT = 1.5\n",
            [Path.Combine(folder, "base", "base.slangp")] = """
                shaders = 2
                shader0 = "shaders/first.slang"
                shader1 = shaders/second.slang # the last
                scale_type0 = source
                scale0 = 2.0
                wrap_mode1 = repeat
                alias0 = First
                textures = "Mask"
                Mask = mask.png
                Mask_linear = true
                BRIGHT = 0.5
                """,
        };
        RetroArchPreset preset = RetroArchPreset.Read(Path.Combine(folder, "mine.slangp"), file => files[file]);
        Expect.Equal(2, preset.Passes.Count);
        Expect.Equal(Path.Combine(folder, "base", "shaders", "first.slang"), preset.Passes[0].Shader);
        Expect.Equal(Path.Combine(folder, "base", "shaders", "second.slang"), preset.Passes[1].Shader);
        Expect.Equal(true, preset.Passes[0].Linear);
        Expect.Equal(null, preset.Passes[1].Linear);
        Expect.Equal(TextureWrap.ClampToBorder, preset.Passes[0].Wrap);
        Expect.Equal(TextureWrap.Repeat, preset.Passes[1].Wrap);
        Expect.Equal("First", preset.Passes[0].Alias);
        Expect.Equal(new PassScale(ScaleKind.Source, 2, 0), preset.Passes[0].ScaleX);
        Expect.Equal(null, preset.Passes[1].ScaleX);
        Expect.Equal(Path.Combine(folder, "base", "mask.png"), preset.Textures.Single().Path);
        Expect.True(preset.Textures.Single().Linear);
        Expect.Equal(1.5f, preset.Parameter("BRIGHT"));
    }

    [Check]
    public void APassSizeIsRoundedToTheNearestPixelAndNeverNone()
    {
        Expect.Equal(3, new PassScale(ScaleKind.Source, 1.5f, 0).Of(source: 2, viewport: 100, original: 50));
        Expect.Equal(150, new PassScale(ScaleKind.Viewport, 1.5f, 0).Of(source: 2, viewport: 100, original: 50));
        Expect.Equal(25, new PassScale(ScaleKind.Original, 0.5f, 0).Of(source: 2, viewport: 100, original: 50));
        Expect.Equal(64, new PassScale(ScaleKind.Absolute, 1, 64).Of(source: 2, viewport: 100, original: 50));
        Expect.Equal(1, new PassScale(ScaleKind.Source, 0.1f, 0).Of(source: 2, viewport: 100, original: 50));
    }

    /// <summary>
    /// The presets are those the mods laid over the assets give in their filters folders, every folder within them
    /// searched, each by its place there (#4860); a preset's file is found in the mod that gives it.
    /// </summary>
    [Check]
    public void PresetsAreListedFromTheModsByTheirPlaceInTheirFolders()
    {
        using var assets = new Engine.Tests.Content.TempAssets();
        string first = assets.Folder + ".zfast", second = assets.Folder + ".royale";
        try
        {
            Directory.CreateDirectory(Path.Combine(first, "filters"));
            File.WriteAllText(Path.Combine(first, "filters", "zfast.glslp"), "");
            File.WriteAllText(Path.Combine(first, "filters", "notes.txt"), "");
            Directory.CreateDirectory(Path.Combine(second, "filters", "crt", "shaders"));
            File.WriteAllText(Path.Combine(second, "filters", "crt", "royale.slangp"), "");
            File.WriteAllText(Path.Combine(second, "filters", "crt", "shaders", "royale.slang"), "");
            assets.Library.LayOver([first, second]);
            Expect.Equal("zfast.glslp crt/royale.slangp", string.Join(" ", FilterPresets.All(assets.Library)));
            Expect.Equal(Path.GetFullPath(Path.Combine(second, "filters", "crt", "royale.slangp")), FilterPresets.PathOf(assets.Library, "crt/royale.slangp"));
            Expect.Equal("crt", FilterPresets.FolderOf("crt/royale.slangp"));
            Expect.Equal("", FilterPresets.FolderOf("zfast.glslp"));
            Expect.Equal("royale", FilterPresets.NameOf("crt/royale.slangp"));
        }
        finally
        {
            Directory.Delete(first, recursive: true);
            Directory.Delete(second, recursive: true);
        }
    }

    /// <summary>
    /// A RetroArch shader pack's zip as it is downloaded, presets and no manifest, is made into a mod of its own (#4884): a
    /// zip of one folder laid as it is in the mod's filters folder, any other in a folder named for the zip; its presets are
    /// listed from it, each with its shaders beside it; the same pack imported again takes its place; and a zip of no preset
    /// is refused.
    /// </summary>
    [Check]
    public void AShaderPacksZipIsMadeIntoAModOfItsPresets()
    {
        using var assets = new Engine.Tests.Content.TempAssets();
        string store = assets.Folder + ".mods";
        try
        {
            var mods = new InstalledMods(store, _ => true);
            System.IO.Compression.ZipArchive slang = Zip("shaders_slang/crt/royale.slangp", "shaders_slang/crt/shaders/royale.slang", "shaders_slang/include/common.inc");
            mods.Install(folder => ShaderImport.MakeOfPack(slang, "download", folder));
            mods.Install(folder => ShaderImport.MakeOfPack(Zip("crt/zfast.glslp", "crt/zfast.glsl", "README.md"), "shaders_glsl", folder));
            mods.Install(folder => ShaderImport.MakeOfPack(slang, "download (1)", folder));
            Expect.Throws<InvalidDataException>(() => mods.Install(folder => ShaderImport.MakeOfPack(Zip("notes/readme.txt"), "notes", folder)));
            Expect.Equal("filters-shaders_slang filters-shaders_glsl", string.Join(" ", mods.All.Select(mod => mod.Id)));
            assets.Library.LayOver(mods.Layers(playHeld: false));
            Expect.Equal("shaders_glsl/crt/zfast.glslp shaders_slang/crt/royale.slangp", string.Join(" ", FilterPresets.All(assets.Library)));
            string royale = FilterPresets.PathOf(assets.Library, "shaders_slang/crt/royale.slangp");
            Expect.True(File.Exists(Path.Combine(Path.GetDirectoryName(royale)!, "shaders", "royale.slang")));
            Expect.True(File.Exists(Path.Combine(Path.GetDirectoryName(royale)!, "..", "include", "common.inc")));
        }
        finally
        {
            if (Directory.Exists(store))
                Directory.Delete(store, recursive: true);
        }
    }

    /// <summary>
    /// A single shader file is made into a mod of its own (#4885): the shader in the mod's filters folder with a preset of
    /// one pass beside it that names it, listed under the filters folder itself by the shader's name and read as one pass
    /// drawn to the window; the same shader imported again takes its place; a file that is no shader is refused.
    /// </summary>
    [Check]
    public void ASingleShaderIsMadeIntoAModWithAPresetOfOnePass()
    {
        using var assets = new Engine.Tests.Content.TempAssets();
        string store = assets.Folder + ".mods";
        try
        {
            var mods = new InstalledMods(store, _ => true);
            byte[] shader = System.Text.Encoding.UTF8.GetBytes(StockGlsl);
            mods.Install(folder => ShaderImport.MakeOfShader(shader, "crt-pi.glsl", folder));
            mods.Install(folder => ShaderImport.MakeOfShader(shader, "crt-pi.glsl", folder));
            mods.Install(folder => ShaderImport.MakeOfShader(shader, "Scanline.SLANG", folder));
            Expect.Throws<InvalidDataException>(() => mods.Install(folder => ShaderImport.MakeOfShader(shader, "crt-pi.glslp", folder)));
            Expect.Equal("shader-crt-pi shader-scanline", string.Join(" ", mods.All.Select(mod => mod.Id)));
            assets.Library.LayOver(mods.Layers(playHeld: false));
            Expect.Equal("crt-pi.glslp Scanline.slangp", string.Join(" ", FilterPresets.All(assets.Library)));
            string path = FilterPresets.PathOf(assets.Library, "crt-pi.glslp");
            RetroArchPreset preset = RetroArchPreset.Read(path, File.ReadAllText);
            Expect.Equal(Path.Combine(Path.GetDirectoryName(path)!, "crt-pi.glsl"), preset.Passes.Single().Shader);
            Expect.Equal(StockGlsl, File.ReadAllText(preset.Passes.Single().Shader));
        }
        finally
        {
            if (Directory.Exists(store))
                Directory.Delete(store, recursive: true);
        }
    }

    /// <summary>A zip of empty files at <paramref name="paths"/>, open to be read.</summary>
    private static System.IO.Compression.ZipArchive Zip(params string[] paths)
    {
        var bytes = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string path in paths)
                zip.CreateEntry(path);
        }

        return new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Read);
    }

    /// <summary>A shader whose fragment stage is <paramref name="fragment"/>, its vertex stage drawing the source as it is.</summary>
    private static GodotPassShader WrittenFragment(string fragment) =>
        ReadShader("pass.glsl", $"#if defined(FRAGMENT)\nuniform sampler2D Texture;\n{fragment}\n#else\nattribute vec4 VertexCoord;\nvoid main() {{ gl_Position = VertexCoord; }}\n#endif\n").Write(_ => Plain);

    [Check]
    public void AFunctionLikeMacroNamedAfterWhatAnotherMacroGivesIsExpandedOnce()
    {
        // zfast_crt's way: texture(c, d) is made COMPAT_TEXTURE(c, d), which is texture again, left as it is.
        Expect.Equal("x = texture ( a , b ) ;", Words("#define COMPAT_TEXTURE texture\n#define texture(c, d) COMPAT_TEXTURE(c, d)\nx = texture(a, b);\n"));
    }

    [Check]
    public void AnArrayOfArraysOfArraysIsHeldAsOneArrayRowAfterRow()
    {
        string code = WrittenFragment("""
            const float k[2][2][2] = float[2][2][2](float[2][2](float[2](1.0, 2.0), float[2](3.0, 4.0)), float[2][2](float[2](5.0, 6.0), float[2](7.0, 8.0)));
            void main() { gl_FragColor = vec4(k[1][0][1]); }
            """).Code;
        Expect.True(code.Contains("float[8](1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0)", StringComparison.Ordinal), code);
        Expect.True(code.Contains("[(((1) * 2 + (0)) * 2 + (1))]", StringComparison.Ordinal), code);
    }

    [Check]
    public void AMatrixOfFewerRowsThanColumnsIsHeldInASquareAndItsProductCutBack()
    {
        string code = WrittenFragment("void main() { mat3x2 m = mat3x2(1.0); vec2 r = m * vec3(1.0); gl_FragColor = vec4(r, 0.0, 1.0); }").Code;
        Expect.True(code.Contains("mat3 ", StringComparison.Ordinal), code);
        Expect.True(code.Contains(").xy", StringComparison.Ordinal), code);
    }

    [Check]
    public void ALoopSteppingByTwoExpressionsDoesTheSecondAtTheEndOfItsBody()
    {
        string code = WrittenFragment("void main() { float s = 0.0; int j = 0; for (int i = 0; i < 2; i++, j++) { s += float(j); } gl_FragColor = vec4(s); }").Code;
        int loop = code.IndexOf("for (", StringComparison.Ordinal);
        Expect.True(loop >= 0, code);
        Expect.True(code.IndexOf("j++);", loop, StringComparison.Ordinal) > code.IndexOf("s += ", loop, StringComparison.Ordinal), code);
    }

    [Check]
    public void ACommaAfterAnExpressionThatChangesNothingIsWorthItsLast()
    {
        string code = WrittenFragment("void main() { float a = (1.0, 2.0); gl_FragColor = vec4(a); }").Code;
        Expect.True(code.Contains("= 2.0;", StringComparison.Ordinal), code);
        Expect.Throws<GlslException>(() => WrittenFragment("void main() { float b = 0.0; float a = (b = 1.0, 2.0); gl_FragColor = vec4(a + b); }"));
    }

    [Check]
    public void AUniformTheShaderNeverReadsIsNotGiven()
    {
        GodotPassShader written = WrittenFragment("uniform vec2 Unused;\nuniform vec2 TextureSize;\nvoid main() { gl_FragColor = vec4(TextureSize, 0.0, 1.0); }");
        Expect.True(written.Uniforms.Any(uniform => uniform.Name == "TextureSize"));
        Expect.False(written.Uniforms.Any(uniform => uniform.Name == "Unused"));
    }

    [Check]
    public void APresetsCommentsAreSkippedAndItsNumbersReadAsFarAsTheyGo()
    {
        string path = Path.GetFullPath("commented.slangp");
        const string text = """
            /* A comment
               over lines */
            shaders = 1 /* one pass */
            shader0 = first.slang // the only one
            scale_type0 = source
            scale0 = 2.0.5
            BRIGHT = 0.75f
            """;
        RetroArchPreset preset = RetroArchPreset.Read(path, _ => text);
        Expect.Equal(Path.Combine(Path.GetDirectoryName(path)!, "first.slang"), preset.Passes.Single().Shader);
        Expect.Equal(new PassScale(ScaleKind.Source, 2, 0), preset.Passes.Single().ScaleX);
        Expect.Equal(0.75f, preset.Parameter("BRIGHT"));
    }

    /// <summary>
    /// A preset whose filter was drawn as Godot's rendering context was lost (#4934) is kept, and is not made again: the
    /// game started again shows the picture unfiltered, and says why. No filter drawn lays nothing to a preset.
    /// </summary>
    [Check]
    public void APresetWhoseFilterWasDrawnAsTheContextWasLostIsNotMadeAgain()
    {
        string mod = Path.Combine(Path.GetTempPath(), "lost-context-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(mod, FilterPresets.Folder));
            File.WriteAllText(Path.Combine(mod, FilterPresets.Folder, "stock.slangp"), "shaders = 1\nshader0 = stock.slang\n");
            File.WriteAllText(Path.Combine(mod, FilterPresets.Folder, "stock.slang"), StockSlang);
            using var play = new Glitches.GlitchPlay("res://game/rooms/norfair/main_hall.tscn", PixelPosition.FromWhole(8, 648), Facing.Right);
            GameSession session = play.Session;
            session.Content.LayOver([mod]);
            var undrawable = new UndrawablePresets(Path.Combine(mod, UndrawablePresets.FileName));

            // Nothing drawn: the context lost lays nothing to a preset.
            var off = new ShownSettings(undrawable);
            Expect.Equal(null, off.Filter(session));
            off.ContextLost();
            Expect.False(File.Exists(undrawable.File));

            PlayerSettings.Filter.Set(session.Options.Settings, "stock.slangp");
            var shown = new ShownSettings(undrawable);
            Expect.True(shown.Filter(session) is RetroArchFilter, shown.FilterFailure ?? "no filter made");
            shown.ContextLost();
            Expect.True(undrawable.Has("stock.slangp"));
            Expect.Equal("stock.slangp", File.ReadAllText(undrawable.File).Trim());

            var again = new ShownSettings(undrawable);
            Expect.Equal(null, again.Filter(session));
            Expect.True(again.FilterFailure?.Contains("context was lost", StringComparison.Ordinal) == true, again.FilterFailure ?? "no failure");

            PlayerSettings.Filter.Set(session.Options.Settings, null);
            Expect.Equal(null, shown.Filter(session));
        }
        finally
        {
            Directory.Delete(mod, recursive: true);
        }
    }

    [Check]
    public void TheFilterIsOffByDefaultAndSetToNoneIsOff()
    {
        var values = new Dictionary<string, string>();
        var settings = new SettingValues(values);
        Expect.Equal(null, PlayerSettings.Filter.In(settings));
        PlayerSettings.Filter.Set(values, "crt/royale.slangp");
        Expect.Equal("crt/royale.slangp", PlayerSettings.Filter.In(settings));
        PlayerSettings.Filter.Set(values, null);
        Expect.Equal(null, PlayerSettings.Filter.In(settings));
    }
}
