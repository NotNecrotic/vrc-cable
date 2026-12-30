<img src="src/VrcCable/Assets/icon-256.png" width="96" alt="VRC Cable logo">

# VRC Cable

Play music through your mic in VRChat!

VRC Cable is a small Windows tool that sends music from any app through your VRChat mic, while still allowing you to talk in-game.

## Installation

1. Download and install [VB-Cable](https://vb-audio.com/Cable/). It's free.
2. Restart your PC.
3. Download and run the [VRC Cable installer](https://github.com/NotNecrotic/vrc-cable/releases/latest).

Works on Windows 10, 11

## How to use it

1. Open VRC Cable, then choose your music app and microphone.
2. Press the big button to turn it on.
3. In VRChat's audio settings, set your microphone to **CABLE Output**.
4. Play some music and have a great time!

## Tips

- **Music sounds muffled?** Turn off noise suppression in VRChat.
- **Need to mute quickly?** Click the icon on a volume bar.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

Run the app:

```powershell
dotnet run --project src/VrcCable
```

### Making the installer

You also need [Inno Setup 6](https://jrsoftware.org/isinfo.php).

1. Set the version number in `src/VrcCable/VrcCable.csproj`.

2. Build the app:

   ```powershell
   dotnet publish src/VrcCable -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/app
   ```

3. Build the installer:

   ```powershell
   & "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer\VrcCable.iss
   ```

The installer is saved in `publish/installer`. It doesn't include VB-Cable, which people
download from VB-Audio.

## Disclaimer

VRC Cable is a fan-made tool. It is not affiliated with or endorsed by VRChat, VB-Audio or Spotify.
