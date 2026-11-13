# Changelog — BunkerVR ("67 Seconds! VR Atom Shelter")

Wszystkie istotne zmiany w projekcie zapisujemy tutaj chronologicznie.

## [0.1.0-init] — 2026-11-13 — Inicjalizacja i oczyszczenie workspace'u

### Dodane
- Struktura projektu pod grę w `Assets/BunkerVR/` (`Art/`, `Audio/`, `Data/`, `Prefabs/`, `Scenes/`, `Scripts/`).
- Scena startowa `Assets/BunkerVR/Scenes/Prototype.unity` oraz wspólny prefab stanowiska testowego `Assets/BunkerVR/Prefabs/Environment/TestGrabStation.prefab` (stół + `GrabCube`, `GrabSphere`, `GrabCylinder` z `XRGrabInteractable`) dodane także do wszystkich scen `Sandbox/`.
- Prywatne sceny testowe dla całego zespołu: `Assets/BunkerVR/Scenes/Sandbox/{Quba,Milosz,Mikolaj,Dominika}.unity`.
- Przeniesione z zachowaniem GUID przydatne skrypty XR do `Assets/BunkerVR/Scripts/XR/` (`XRKnob`, `BooleanToggleVisualsController`, `RayAttachModifier`, `XRPokeFollowAffordanceFill`, `AnchorVisuals`).
- Zaimportowano `XR Interaction Simulator` (`Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/`) oraz włączono jego automatyczne uruchamianie w trybie Play w Edytorze (`Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset`) do testowania bez gogli VR; zaktualizowano sample `HandVisualizer` do `1.10.0`.
- Konfiguracja Git dla Unity: zaktualizowany `.gitignore`, dodany `.gitattributes` (Git LFS dla zasobów binarnych z `-text -eol` po regule EOL, `UnityYAMLMerge` dla `.unity`/`.prefab`/`.mat`/`.asset`).
- Konfiguracja dla agentów AI i IDE: `AGENTS.md`, `.agents/` (reguły Antigravity + skill `bunker-vr-workflow` + wybrane skille Unity), `.codex/config.toml`, `.vscode/` (`settings.json`, `mcp.json`, `extensions.json`, `launch.json`).
- Dokumentacja zespołowa w `/Docs/` (`README.md` z linkiem do GDD, `PIERWSZY_START.md`, `GIT_WORKFLOW.md`, `ARCHITEKTURA_I_SCENY.md`, `CHANGELOG.md`) oraz `CONTRIBUTING.md`.

### Zmienione / Oczyszczone
- Zmieniono `PlayerSettings.productName` z `_tmp` na `BunkerVR`, `companyName` na `Bunker-Game-VR` oraz `applicationIdentifier` (Android / Standalone / iOS / VisionOS) na `com.BunkerGameVR.BunkerVR`.
- Zaktualizowano `EditorBuildSettings` na `Assets/BunkerVR/Scenes/Prototype.unity`.
- Usunięto zbędne pakiety z `Packages/manifest.json`: `com.unity.learn.iet-framework`, `com.unity.cinemachine`, `com.unity.ide.rider`, `com.unity.xr.androidxr-openxr`.
- Usunięto śmieci z szablonu VR Template (~70 MB): `Assets/VRTemplateAssets/`, `Assets/Scenes/` (`SampleScene` + lightmapy), `HandsDemoScene`, `SampleScene.scenetemplate`, osierocony plik `bunkerVR.slnx`.
