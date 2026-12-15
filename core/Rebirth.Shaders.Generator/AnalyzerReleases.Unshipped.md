; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
RSH0001 | Shaders | Error | A [ShaderTexts] class, or a type it is in, is not partial
RSH0002 | Shaders | Error | A shader's text is not known when the game is built
RSH0003 | Shaders | Error | A Godot material made in code sets what its shader is from something not known when the game is built
