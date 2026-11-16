# Facepunch.Steamworks 2.5.2

[Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks) 2.5.2 and Steam's native libraries for Windows, Linux and macOS, for FishPunch.

Import this only if your project does not already have Facepunch.Steamworks. Two copies fail the compile with duplicate assemblies. FishPunch works with any copy of 2.5.2 or later, wherever it lives in the project.

After the import, scripts recompile twice: once for the new assemblies, and once when FishPunch adds the `FISHPUNCH_FACEPUNCH` define that turns its Steam code on.

Facepunch.Steamworks is MIT licensed, see [LICENSE.txt](LICENSE.txt). Steam's native libraries are Valve's, distributed under the Steamworks SDK terms.
