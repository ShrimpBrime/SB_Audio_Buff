# SB Audio Buff 1.0.0

Lightweight Windows audio controls, equalization, per-app mixer, diagnostics and wireless phone speaker. Use up to six browser receivers on a trusted local network without a separate mobile app.

## Running the portable release

Extract the complete portable ZIP and run SBAB.exe on Windows 10/11 x64 with Windows .NET Framework and Core Audio. See README_PORTABLE.txt for setup and removal. Desktop EQ requires a separate installation of Equalizer APO; the optional native plug-ins are included in the full binary package. No driver or Android app is bundled. Phone streaming uses unencrypted local HTTP; do not expose the server to the Internet.

## Building from source

Run Build_Release.cmd on Windows. It uses Zig (reference version 0.14.1) if available, otherwise automatically locates Visual Studio C++ x64 build tools. This produces a freshly built unsigned test portable ZIP, exact corresponding source ZIP and SHA-256 checksums in dist. See RELEASE_CHECKLIST.md for verification and explicit signing instructions. Source/Build.cmd can also build the main EXE for development. No previously compiled plug-ins or optional test WAVs are included in the source tree.

## Licensing and support

GPL-2.0-or-later; see LICENSE and LICENSE_NOTICE.txt. Third-party notices are retained. See PRIVACY.txt and DISCLAIMER.txt.

Public privacy policy: https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy

Support: ShrimpBrime (SB), SB SSD Temps forum. Do not post private audio, local connection links or personal information.
