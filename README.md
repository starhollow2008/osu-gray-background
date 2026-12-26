# Gray osu! backgrounds

**Latest release: [1.1.0](https://github.com/starhollow2008/osu-gray-background/releases/tag/v1.1.0)**

A Windows companion for **osu! Stable**. While the selected `osu!.exe` is running, it replaces the image files referenced as beatmap backgrounds with a solid `#808080` image. When osu! closes, it restores the exact original file bytes.

## Usage

1. Run `Gray osu! backgrounds.exe`.
2. Confirm the osu! Stable folder (the folder containing `osu!.exe` and `Songs`).
3. Click **Start monitoring**.
4. Launch osu! Stable. The app applies the gray backgrounds when it detects the game.
5. Newly added or updated `.osu` files under `Songs` are detected automatically while monitoring is active; their referenced backgrounds are processed without restarting osu!.
6. Close osu! whenever you like; the gray backgrounds remain in place. Stopping monitoring also leaves them gray.

Click **Restore originals** when you want to put the exact original images back. This is the only action that restores them, including after you restart the app.

## Scope and compatibility

- Supports osu! Stable beatmap image backgrounds: PNG, JPG/JPEG, BMP and GIF.
- Keeps the original image dimensions and file extension.
- Only edits files referenced as the background event in `.osu` files.
- Watches the `Songs` folder recursively for newly created, changed or renamed `.osu` files while monitoring is active.
- Does not edit `.osu` files, `.osb` storyboards, videos, audio, skins, replays or osu! process memory.
- osu! lazer is not supported; it stores and manages beatmap assets differently.

## Ranked-play caveat

This tool cannot guarantee ranked score submission. In 2022, osu! developer peppy explicitly described replacing backgrounds in Stable as an unsupported workflow that only worked by chance: https://github.com/ppy/osu/discussions/19799. In June 2025, peppy stated that replacing files in lazer should invalidate ranking regardless of file type: https://github.com/ppy/osu/discussions/31745. This app targets Stable only, but the Stable workflow is still unsupported. The app shows this warning before enabling monitoring.

The app backs up original files under `%LOCALAPPDATA%\osu-gray-background\backups`. These backups are kept across app and Windows restarts until you click **Restore originals**. Keep this folder intact so the originals can be restored.

## Build

Requires the .NET 10 Windows Desktop Runtime to run the published framework-dependent executable.

```powershell
dotnet publish .\osu-gray-background.csproj -c Release -r win-x64 --self-contained false /p:PublishSingleFile=true
```
