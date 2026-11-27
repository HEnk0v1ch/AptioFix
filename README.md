<p align="center">
  <img src="docs/images/aptiofix-logo.png" width="280" alt="AptioFix logo with a black hammer and violet glow">
</p>

# AptioFix

AptioFix is a Windows x64 console utility for diagnosing access to AMI Aptio UEFI
variables and saving a private copy of the AMI Setup variable. Developed in part
by henkov1ch.

Version 1.0.0 performs read-only firmware operations. Recovery and restore are
blocked because no firmware layout has been verified for writing.

## 🖥️ Requirements

- Windows 11 x64 with .NET Framework 4.8 or later. The distribution contains one
  executable and uses the Windows .NET Framework installation.
- Windows booted in UEFI mode for diagnostics and backup.
- An elevated Windows terminal and access to the
  `SeSystemEnvironmentPrivilege` privilege for diagnostics and backup.

## ⌨️ Usage

Launch `AptioFix.exe` in an interactive terminal for the command menu, or invoke
an operation directly:

| Command | Purpose |
| --- | --- |
| `AptioFix.exe info` | Show Windows boot mode, elevation status, and selected board and BIOS fields. |
| `AptioFix.exe diagnostics` | Read Secure Boot status and report the AMI Setup variable's size and attributes. |
| `AptioFix.exe backup Setup.afbackup` | Save the AMI Setup variable and its attributes to a new file. |
| `AptioFix.exe verify-backup Setup.afbackup` | Validate backup format, length and SHA-256 offline. |
| `AptioFix.exe compatibility` | Report whether the release has a verified write profile. |
| `AptioFix.exe dry-run` | Preview the write eligibility decision without accessing firmware. |
| `AptioFix.exe recover` | Report the recovery block. |
| `AptioFix.exe restore` | Report the restore block. |
| `AptioFix.exe exit` | Leave the interactive console. |

Exit codes are 0 for success, 1 for an operation failure, 2 for invalid usage,
and 4 for a blocked firmware operation or compatibility check.

## 🔍 Confirmed compatibility

| Board identifier | Firmware | Evidence | Write support in v1.0.0 |
| --- | --- | --- | --- |
| INTEL Corporation H61 | American Megatrends Inc. 4.6.5, ALASKA - 1072009, 2022-08-17 | AMI Setup read verified on one unit with the predecessor utility; 691 bytes, attributes 0x00000007. | Blocked |

Board labels and firmware version strings can be shared by different devices.
The observed size and attributes describe that one system. They provide
insufficient evidence for a firmware-specific setting offset or allowed values.
Diagnostics may work on other systems with UEFI runtime access.

## 💾 Backup and recovery

1. Run `diagnostics` in an elevated terminal to check whether Setup is readable.
2. Run `backup` with a new `.afbackup` filename in a private local directory.
3. Run `verify-backup` and keep the file private. It contains raw firmware data.
   The embedded checksum detects accidental corruption and provides no proof of
   authenticity or hardware compatibility.

The backup covers a single variable. For recovery, use the motherboard vendor's
documented procedure for the exact board and firmware. AptioFix v1.0.0 cannot
apply a backup to firmware.

Writing an incorrect UEFI variable, changing the wrong offset, or applying
incompatible data can prevent startup or access to BIOS Setup. Verified write
support would require an exact firmware identity, varstore and attributes,
buffer size, field location and width, and valid values.

## 🛠️ Build and verify

Run these commands in PowerShell from the repository root. The build uses the
x64 C# compiler included with .NET Framework 4.x on Windows.

```powershell
.\build.ps1
.\test.ps1
Get-FileHash .\artifacts\AptioFix.exe -Algorithm SHA256
```

Compare the digest with `artifacts/SHA256SUMS.txt`. GitHub Actions runs the same
build and offline smoke tests and uploads the executable and checksum.

The source uses Windows APIs and .NET Framework libraries. The executable
distribution does not bundle third-party libraries or the Microsoft runtime.
AptioFix source is provided under the [MIT License](LICENSE).

## Contributing

Run the offline smoke tests before submitting a change. Use synthetic fixtures
and keep raw firmware data and device identifiers private. Compatibility reports
should include the board and firmware identifiers and the exact read operation
tested. See [Security policy](SECURITY.md) for vulnerability reports.

## Version 1.0.0

The initial release includes read-only AMI Setup diagnostics, private backups,
offline integrity checks, and a Windows x64 build with SHA-256 checksums.

## Console preview

**Command overview**

![AptioFix help output showing diagnostics, backup, compatibility, recovery, and other commands](docs/images/command-overview.png)

**Offline verification and dry run**

![AptioFix validates a synthetic backup and reports that firmware writes are blocked](docs/images/backup-verification.png)
