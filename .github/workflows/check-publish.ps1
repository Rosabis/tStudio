$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path $env:PUBLISH_DIR).Path
foreach ($name in 'AssetStudio.GUI.exe', 'AssetStudio.CLI.exe', 'Resources/assetstudio_bridge.zip') {
    if (!(Test-Path (Join-Path $publish $name) -PathType Leaf)) { throw "Missing $name" }
}
foreach ($arch in 'x86', 'x64') {
    foreach ($dll in 'AssetStudio.FBXNative', 'fmod', 'acl', 'acldb', 'sracl', 'HLSLDecompiler') {
        $file = Join-Path $publish "$arch/$dll.dll"
        if (!(Test-Path $file -PathType Leaf) -or (Get-Item $file).Length -eq 0) { throw "Missing native dependency: $file" }
    }
}
$cliHelp = & (Join-Path $publish 'AssetStudio.CLI.exe') --help
if ($LASTEXITCODE -ne 0 -or !($cliHelp -match '--model_obj') -or !($cliHelp -match '--keep_sprite_size') -or !($cliHelp -match '--structured') -or !($cliHelp -match '--type_trees')) { throw 'CLI option registration failed' }
[void][Reflection.Assembly]::LoadFrom((Join-Path $publish 'AssetStudio.dll'))
if ([AssetStudio.GameManager]::GetGame([AssetStudio.GameType]::CODM).Type -ne [AssetStudio.GameType]::CODM) { throw 'CODM profile mismatch' }
if ([AssetStudio.LuaBytecode]::Identify([byte[]](27,76,117,97,83)) -ne 'Lua 5.3') { throw 'Lua 5.3 detection failed' }
if ([AssetStudio.LuaBytecode]::Identify([byte[]](27,76,74,2)) -ne 'LuaJIT') { throw 'LuaJIT detection failed' }
if ([AssetStudio.LuaBytecode]::Identify([byte[]](27,76))) { throw 'Truncated Lua accepted' }
$root = [AssetStudio.ImportedFrame]::new(1)
$root.Name = 'YA'
$child = [AssetStudio.ImportedFrame]::new(0)
$child.Name = 'B'
$root.AddChild($child)
if ($root.FindFrameByPath('A/B') -or !$root.FindFrameByPath('YA/B')) { throw 'Bone path boundary mismatch' }
# A 5-pixel RGBA row crosses a 16-byte tile, but not a full 64-byte GOB row.
$inputBytes = [byte[]]::new(512)
$inputBytes[32] = 17
$inputBytes[16] = 23
$inputBytes[48] = 42
$metadata = [byte[]]::new(12)
$linear = [AssetStudio.SwitchTexture]::Unswizzle($inputBytes, 512, 5, 2, [AssetStudio.TextureFormat]::RGBA32, $metadata)
if ($linear.Length -ne 40 -or $linear[16] -ne 17 -or $linear[20] -ne 23 -or $linear[36] -ne 42) { throw 'Switch row padding mismatch' }
$metadata[8] = 1
if ($null -ne [AssetStudio.SwitchTexture]::Unswizzle($inputBytes, 512, 5, 2, [AssetStudio.TextureFormat]::RGBA32, $metadata)) { throw 'Truncated Switch block accepted' }
$schema = [AssetStudio.SerializedType]::new()
$schema.classID = 28
$schema.m_OldTypeHash = [byte[]](1..16)
$schema.m_Type = [AssetStudio.TypeTree]::new()
$schema.m_Type.m_Nodes = [Collections.Generic.List[AssetStudio.TypeTreeNode]]::new()
$schema.m_Type.m_Nodes.Add([AssetStudio.TypeTreeNode]::new('Texture2D','Base',0,$false))
$schema.m_Type.m_Nodes.Add([AssetStudio.TypeTreeNode]::new('int','m_Width',1,$false))
$catalog = Join-Path $env:RUNNER_TEMP 'test-trees.json'
[AssetStudio.TypeTreeCatalog]::Save($catalog, [AssetStudio.SerializedType[]]@($schema))
[AssetStudio.TypeTreeCatalog]::Load($catalog)
if ([AssetStudio.TypeTreeCatalog]::Resolve($schema).m_Nodes.Count -ne 2) { throw 'Schema round-trip failed' }
$schema.m_OldTypeHash[0] = 42
if ([AssetStudio.TypeTreeCatalog]::Resolve($schema)) { throw 'Unrelated schema matched' }
