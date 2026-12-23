param([string]$ReferenceDirectory,[string]$OutputDirectory)
$ErrorActionPreference="Stop";$upstream=(Resolve-Path $ReferenceDirectory).Path;$data=(New-Item -ItemType Directory -Force $OutputDirectory).FullName
Add-Type -Path "$PSHOME\Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME\Microsoft.CodeAnalysis.CSharp.dll"
$refs = foreach ($lib in (Get-ChildItem $upstream -File -Filter '*.dll')) {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($lib.FullName); [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($lib.FullName) } catch [System.BadImageFormatException] { }
}
$tree = foreach($source in (Get-ChildItem $PSScriptRoot -Filter '*.cs')){ [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Content $source.FullName -Raw)) }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$assembly = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('LocalCompanion', [Microsoft.CodeAnalysis.SyntaxTree[]]$tree, [Microsoft.CodeAnalysis.MetadataReference[]]$refs, $options)
$stream = [IO.MemoryStream]::new()
$result = $assembly.Emit($stream)
if (!$result.Success) { throw ($result.Diagnostics -join [Environment]::NewLine) }
[IO.File]::WriteAllBytes("$data\LocalCompanion.dll", $stream.ToArray())
$stream.Dispose()

