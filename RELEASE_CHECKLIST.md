# SB Audio Buff 1.0.0 — portable release procedure

The source version is 1.0.0.0. The publisher approved GPL-2.0-or-later, tested the 0.9.35 candidate and posted its privacy policy. This is release preparation, not a compiled, signed or publicly released Windows binary.

## 1. Build an unsigned test package

- On Windows 10/11 x64, extract the entire source ZIP to a short writable path (for example, C:\SBAB-Release). Close older SB Audio Buff instances.
- Use either Zig (reference build version 0.14.1) or Visual Studio 2022 C++ x64 build tools with Desktop development with C++ and a Windows SDK. The builder tries Zig on PATH first, then automatically discovers Visual Studio with vswhere or uses an existing x64 Native Tools environment. The native plug-ins are x64. The main EXE uses the Windows .NET Framework C# compiler; no additional runtime is bundled.
- From the extracted source root, open a Command Prompt or PowerShell and run:

```powershell
.\Build_Release.cmd
```

If you want to use Visual Studio explicitly (even if Zig is installed):

```powershell
.\Build_Release.cmd -NativeCompiler MSVC
```

If you instead want to use a specific Zig installation:

```powershell
.\Build_Release.cmd -ZigPath "C:\path\to\zig.exe"
```

The cmd wrapper invokes Windows PowerShell with a process-scoped execution policy; it does not change the machine/user execution policy. There is no requirement to run elevated. It does not install dependencies, edit firewall rules or install APO.

Each successful build creates a new `dist\SBAB_1.0.0_<timestamp>_<id>` folder with:

- SBAB_1.0.0_Source.zip (complete, allowlisted source snapshot, exact build inputs)
- SBAB_1.0.0_Portable_Unsigned_Test.zip (extract-and-run test package)
- SHA256SUMS.txt (hashes of the two ZIPs)

The script rebuilds all three native DLLs from that snapshot before invoking Source\Build.cmd, then verifies the x64 DLL PE outputs and application version, stages only the documented runtime files, and verifies ZIP inventories. It never reuses DLLs from the developer's existing APO installation or older source folder. BUILD_INFO.txt in the portable ZIP records the compiler versions and matching source archive hash. A failed build stops without producing a finished output folder. Existing dist releases are not overwritten. Main-only development builds with Source\Build.cmd remain possible; they are not full portable packages.

The 1.0 source omits two older precompiled DLLs and optional test WAVs; use the built-in diagnostics or your own appropriate test material. These exclusions do not affect the application engine. Do not distribute binary files of uncertain provenance.

## 2. Validate before publishing

- Extract the test portable ZIP into a fresh folder. Run SBAB.exe; verify About, version 1.0.0, all 19 Help topics, all skins and the posted privacy URL.
- Run the Windows test commands and real-device checks in FINAL_AUDIT.md. Test on a second clean Windows 10/11 system initially without Equalizer APO. Verify standard-user launch and phone streaming/mixer/diagnostics. Test settings upgrade from 0.9.35 and stop/disconnect behavior.
- With compatible x64 Equalizer APO installed separately, copy the three bundled add-on DLLs according to the README files. Windows may request permission for Program Files. Test desktop and phone EQ, limiter, and all seven effects at a comfortable volume.
- Confirm the public policy is accessible without a forum login:
  https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy
- Verify copyright/provenance and applicable distribution obligations, including for resources and third-party headers. Store requirements are a separate review; cleartext local HTTP may be an obstacle.
- Do not publish the test ZIP as a signed release.

## 3. Sign and package the release (after tests)

Use your actual code-signing certificate in the CurrentUser\My certificate store and Windows SDK SignTool. The signing key never enters the project, source archive or build arguments. Use a certificate thumbprint you have verified; do not select a certificate automatically. This script supports trusted timestamped Authenticode signing; if your certificate uses a different signing provider, follow its authorized workflow instead.

Repeat the same build from the unchanged release source with signing explicitly requested:

```powershell
.\Build_Release.cmd -CertificateThumbprint "YOUR_40_HEX_DIGIT_THUMBPRINT" -SignToolPath "C:\path\to\signtool.exe"
```

If SignTool is on PATH, omit its path argument. Native compiler discovery is the same as the unsigned build; use -NativeCompiler MSVC to force Visual Studio. The default RFC 3161 timestamp URL is http://timestamp.digicert.com; override with -TimestampUrl if your provider requires another trusted timestamp endpoint. The signing process requires its normal access to the certificate/key and the timestamp service. The script refuses failed/warning signing operations, invalid signature status, wrong signer or missing timestamp. Only after verification does it name the portable ZIP SBAB_1.0.0_Portable.zip. A self-signed/untrusted certificate is not represented as a trusted public release.

Follow the certificate provider's normal handling; never place a PFX, key or password into the source directory. For more details see Microsoft SignTool documentation:
https://learn.microsoft.com/en-us/windows/win32/SecCrypto/using-signtool-to-sign-a-file

The signed ZIP contains SBAB.exe, the three DLLs, portable README, BUILD_INFO.txt and all applicable legal texts/notices. No Equalizer APO installer or Windows framework is bundled. Extract the newly signed package and repeat the final smoke/device checks on those exact files. Check signatures and compare the SHA-256 checksums without repacking or modifying the ZIPs.

## 4. Publish when ready

Tag v1.0.0, attach the signed portable ZIP, the matching source ZIP and SHA256SUMS.txt to the same GitHub release, and use RELEASE_NOTES.md as the starting description. Keep corresponding source equally accessible to binary recipients under the GPL. If the build changes, rebuild and retest; update all version and source information for a later release. The automated build does not upload anything or claim that Windows/device acceptance has passed.

If planning Microsoft Store distribution, separately review current privacy/encryption, driver/dependency, signing and deployment requirements. Do not claim Store certification. No additional restrictive EULA or mandatory acceptance screen is imposed on GPL recipients.
