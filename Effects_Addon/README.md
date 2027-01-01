# SBAB Effects Add-on

Two optional x64 Equalizer APO plug-ins:

- **SBABSpace.dll** (original effects): Echo, Hallway, Amphitheater. Complete corresponding source is in **Legacy_Source**.
- **SBABSpace19.dll** (expanded effects): Concert Hall, Studio Room, Cathedral and Stereo Width, with matching managed algorithms in the phone sender. It also supports the three original mode IDs, but SBAB routes those to the legacy DLL to preserve existing configurations.

Run **Build.cmd** on Windows with Visual Studio C++ x64 tools (the script locates them with vswhere) or Zig available on PATH. Copy the generated **SBABSpace19.dll** alongside **SBABSpace.dll** in Equalizer APO's **VSTPlugins** directory. Recheck in Audio setup. The full portable release contains both freshly built DLLs; the corresponding source archive contains their source and build instructions, not precompiled DLLs. Build_Release.cmd at the source root builds all three optional plug-ins and the app using Zig or automatically detected Visual Studio C++ x64 tools. Keep both filenames intact.

Amount blends dry and wet for the room effects. Stereo Width attenuates the mid while keeping the side; its maximum side/mid ratio increase is 2×, and its output remains peak-bounded. Studio Room uses a deliberately subtler mix. Select Off before removing a plug-in and update any remembered output using that effect. Processing runs after EQ and before the channel and limiter stages; delay buffers are allocated during initialization. No recording or transmission.

## Source and license

Both add-ons and their complete source are provided under GPL-2.0-or-later. **Source/aeffectx.h** is the VeSTige compatibility header by Javier Serrano Polo as distributed in the Equalizer APO project. Its original license notice is retained in the header. The GPLv2 license copy is in **COPYING**.

Alternatively, build the expanded DLL from **Source** with Zig 0.14.1.

```sh
zig c++ -target x86_64-windows-gnu -std=c++17 -O3 -shared -s Plugin.cpp -o ../SBABSpace19.dll
```
