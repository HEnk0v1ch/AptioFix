# Contributing

Build with `./build.ps1` and run `./test.ps1` in PowerShell on Windows x64.
The tests use synthetic data and require no access to firmware.

Keep submissions focused and describe the commands and environments you tested.
Use synthetic fixture data. Exclude raw firmware files, private logs, hardware
serial numbers and locally generated executables.

For compatibility reports, include the exact board and firmware identifiers
alongside the specific read operation tested. A proposed write profile needs
independent evidence for the exact firmware layout, variable name and GUID,
attributes, size, field offset and width, and allowed values. Include offline
tests for rejected profiles and inputs.
