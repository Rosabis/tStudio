# ALL GAMES LISTED IN THIS FORK ARE NOT MAINTAINED AND MIGHT BREAK AT ANYTIME
## [Download](https://nightly.link/Modder4869/StudioDev/workflows/build/main?preview)
[Download Backup only click if link above doesnt work](https://nightly.link/Xtakuo/StudioDev/workflows/build/main?preview)
# Studio
Check out the [original AssetStudio project](https://github.com/Perfare/AssetStudio) for more information.

Note: Requires Internet connection to fetch asset_index jsons.
_____________________________________________________________________________________________________________________________
How to use:

Check the tutorial [here](https://gist.github.com/Modder4869/0f5371f8879607eb95b8e63badca227e) (Thanks to Modder4869 for the tutorial)
_____________________________________________________________________________________________________________________________
### tStudio desktop additions

- **Options → 简体中文 / Chinese** toggles the main menu and list headers. **Misc. → Open preview window** opens a separate preview for the active image, text, font, WAV-convertible audio or mesh. Drag the wireframe to rotate and use the mouse wheel to zoom.
- Asset search supports regular expressions by default. Use `text:test[1]` for literal text, `-regex:icon|thumbnail` to exclude matches, or `query:type=Texture2D;width=2048;format=ASTC;-name=icon` to combine conditions. Supported fields: `name`, `type`, `source`, `container`, `id`, `format`, `width`, `height`, `minsize` and `maxsize` (bytes). Negative PathIDs such as `-42` remain searchable.
- **Export → Structured + JSON/XML** creates a separate directory with a manifest and one subdirectory per asset under `things/`. The manifest includes source paths, object IDs, relative directories and export status. Review paths before sharing it.
- Switch texture layout conversion is experimental. It requires platform metadata and a supported format; it only converts the base mip for preview and image export. Raw exports retain the original layout.
- **Export → Arknights character art / Spine** follows the Spine skeleton → atlas → material/texture chain, plus battle `Front`/`Back` faces and `illust_` characters, writing atlas/skeleton JSON and combined `_MainTex`/`_AlphaTex` images. **Export → Scene lightmaps** writes renderer metadata (`renderers.json`) and referenced lightmap images. Both are heuristic: the field names come from known Arknights layouts, not a maintained game schema. Unity 6 `SkinnedMeshRenderer` uses a best-effort two-layout detector (root-bone-first vs bones-first) with TypeTree guidance.
- HPF archives are supported on Windows via the bundled closed-source `HpfSys` native DLL (File → Extract HPF / Extract HPF folder, or drag a `.hpf` file onto the window). The DLL is Windows x86-64 only; no HPF algorithm source is distributed. Concatenated UnityFS `.wmv` bundles are handled as multiple bundles. The game-specific file loaders from the lukefz fork, including their bundled game keys, are built in and auto-detected; use them only with assets you are licensed to process. Loading user-selected plugins and installing Lua decompilers remain explicit opt-in operations.

### Working with the C# build

Use **Actions → Build → Run workflow** on the branch containing these changes. Pushes to main and pull requests also start the Windows workflow. Each .NET 7 / .NET 8 matrix job publishes the GUI and CLI together, then checks the published files before uploading its artifact. Install the matching Windows Desktop Runtime to use that artifact. The workflow uses the supplied native libraries; it does not rebuild the Autodesk FBX SDK or run Blender.

- Open a folder or multiple files by passing them to `AssetStudio.GUI.exe`. Select the game before loading. `CODM` adds the Call of Duty: Mobile streaming and shadow layout; `DBLegends` selects the Dragon Ball Legends Unity 6 renderer layout when field definitions are absent. When present, renderer type trees take precedence. File extension alone is insufficient to identify a bundle: automatic WMV handling checks for consecutive UnityFS members, not video streams.
- **Options → Keep original sprite size** restores trimmed sprites to a transparent canvas; separate alpha textures are merged automatically. This affects subsequent previews and exports. The canvas is limited to 64 megapixels. Use PNG for transparency. **Export → Arknights character art / Spine** follows named script references to skeletons, atlases, materials, sprites and front/back views. It requires readable script fields and loaded dependencies. **Scene lightmaps** writes renderer-to-mesh mappings in `renderers.json` and referenced lighting textures when the LightmapSettings type tree is available.
- Check scene roots, then use **Model → Export checked models as OBJ** for a static world-space mesh with MTL materials and numbered textures. Use FBX for animation and skinning. In the model preview, Ctrl+S cycles textured, vertex-color and plain shading; Ctrl+W changes the wireframe and Ctrl+N switches normals. This is a basic material preview, not a Unity shader runtime.
- For **Model → Export to Blender**, install `Resources/assetstudio_bridge.zip` as a Blender 5.3+ extension. Leave the receiving scene in Object Mode. With several active receivers, select the target scene. The bridge sends FBX plus a material manifest for the Facepunch game Rust. Both sides use `ASSETSTUDIO_BLENDER_BRIDGE` or `%LOCALAPPDATA%/AssetStudio/BlenderBridge`. Missing textures are matched only against unique names in loaded files. The extension includes its own license and notices.
- **Misc → Save type trees / Load type trees** uses a JSON catalog keyed by class, type hash and script identity. Load it before opening stripped files. **Load plugin…** accepts a trusted .NET DLL implementing `ITypeTreeProvider` or `AssetStudio.Plugin.IFileLoader`. Plugins execute inside the application; **Disable plugins** stops future use, but restart to unload the assembly. **Save object hashes / Compare object hashes** compares serialized bytes, not external resource streams.
- Select one actual object for **Export → Save serialized file as…** or **Replace raw object and save as…**. These write a new serialized file (versions 9–22), not a rebuilt AssetBundle. A replacement must be the complete raw object in the same schema and byte order. The writer validates ranges but cannot infer whether the replacement is semantically compatible. External resources are not rewritten.
- **Misc → Install Lua tools…** accepts the specific original `AssetStudio-xzonn.zip` identified by the SHA-256 in `AssetStudio/LuaBytecode.cs`. It installs optional third-party tools for the current user, not into the published artifact. Only install a trusted copy. The GUI and CLI use LuaDec for Lua 5.1–5.3 and LJD for LuaJIT. Missing tools, timeouts and failed decoding fall back to original bytecode on export.
- **Misc → Check for updates** reads the source repository and run number from `build-info.json` and queries GitHub for successful main-branch builds. Automatic startup checks are off by default. Private repositories may not be visible to the unauthenticated API.

### CLI examples

```text
AssetStudio.CLI.exe input output --game Normal --structured --map_type JSON --types Texture2D Texture2DArray Sprite --keep_sprite_size
AssetStudio.CLI.exe input output --game DBLegends --model_obj --types GameObject
AssetStudio.CLI.exe input output --game Normal --type_trees catalog.json --structured --map_type XML --types Tilemap VisualEffectAsset
AssetStudio.CLI.exe --help
```

Use `--names` and `--containers` for regex filters. Use `--group_assets` for ordinary exports or `--structured` for an isolated output directory with one JSON/XML manifest across input files. For the added PrefabInstance, Tilemap and VFX types, converted output uses an available type tree or a recognized compact layout. Otherwise the raw object is retained. The CLI loads inputs sequentially; use the GUI with dependencies loaded together for cross-file character exports.

### Scope of the port

This is the Windows C# application. The Rust desktop rewrite and its other operating systems are not part of this build. The Windows checks use generated fixtures; they are not evidence of compatibility with every game update, full localization, native audio playback, GPU rendering, or third-party plugins. The HPF native runtime (`HpfSys.dll`) and the game-specific loaders and keys from the lukefz fork are shipped by this port for Windows; compatibility with every game update is not guaranteed.
_____________________________________________________________________________________________________________________________
NOTES:
```
- in case of any "MeshRenderer/SkinnedMeshRenderer" errors, make sure to enable "Disable Renderer" option in "Export Options" before loading assets.
- in case of need to export models/animators without fetching all animations, make sure to enable "Ignore Controller Anim" option in "Options -> Export Options" before loading assets.
```
_____________________________________________________________________________________________________________________________
Special Thank to:
- Perfare: Original author.
- Khang06: [Project](https://github.com/khang06/genshinblkstuff) for extraction.
- Radioegor146: [Asset-indexes](https://github.com/radioegor146/gi-asset-indexes) for recovered/updated asset_index's.
- Ds5678: [AssetRipper](https://github.com/AssetRipper/AssetRipper)[[discord](https://discord.gg/XqXa53W2Yh)] for information about Asset Formats & Parsing.
- mafaca: [uTinyRipper](https://github.com/mafaca/UtinyRipper) for `YAML` and `AnimationClipConverter`. 
