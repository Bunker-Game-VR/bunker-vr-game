# BunkerVR ("67 Seconds! VR Atom Shelter") — Agent Workspace Guide

This repository contains the Unity VR university project **67 Seconds! VR Atom Shelter**. Both Antigravity (`agy`) and Codex read this file.

## 1. Project Context & Stack

- **Engine & Packages**: Unity `6000.7.0b9` (URP `17.7.0`, Input System `6.7.0`, XR Interaction Toolkit `3.7.0`, XR Hands `1.10.0`, OpenXR `1.19.0`, Meta OpenXR `2.7.0`, Pipeline `1.0.0`).
- **Game Loop (from GDD)**:
  - **Phase 1 — Szabrowanie (60s)**: Move through a single-story house under an alarm siren, physically grab supplies, and drop them over the shoulder into a capacity-limited backpack.
  - **Phase 2 — Przetrwanie w schronie**: Stationary survival in an underground bunker. Items sit on physical shelves; eat canned food by bringing to mouth, tune radio with a physical knob (`XRKnob`), make decisions in a paper diary using physical YES/NO stamps, manage hunger/thirst/stress on a left-wrist watch, pet dog/cat, swat cockroaches, end day via bed/light switch.
- **Visual Style**: Simple, stylized / low-poly (non-high-poly) with atmospheric lighting.
- **Input & Testing**: VR controllers primary, optional hand tracking (`XR Hands`) preserved. Team tests weekly on Meta Quest 2/3 headsets at university (`.apk` or Link `.exe`); home testing uses Unity Editor Play Mode / XR Device Simulator / Android Cardboard fallback.

## 2. Folder & Scene Ownership (Team of 4)

Team: **Quba** (lead/admin), **Miłosz**, **Mikołaj**, **Dominika**.

- **All project work lives under `Assets/BunkerVR/`**:
  - `Scenes/Prototype.unity` — shared starter test scene (teleport + grabbable primitives).
  - `Scenes/Sandbox/{Quba,Milosz,Mikolaj,Dominika}.unity` — personal sandbox scenes. Experiment freely in your own sandbox scene!
  - `Prefabs/{XR,Interactables,Environment,UI}/` — build mechanics and props as **Prefabs** so multiple people can work in parallel without scene merge conflicts.
  - `Scripts/{XR,Player,Bunker,Scavenging,UI}/` — C# gameplay scripts.
  - `Art/{Models,Materials,Textures}/`, `Audio/`, `Data/`.
- **Scene Rules**:
  - Never edit another teammate's sandbox scene without asking.
  - Shared/main scenes (`Prototype.unity` and future `House.unity` / `Bunker.unity`) must only be edited by one person at a time on a short-lived branch.
  - Always preserve `.meta` files and GUIDs. Move, rename, or delete Unity assets through the Unity Editor / `AssetDatabase` (`unity command`), never via raw filesystem moves that orphan `.meta` files.
- **Documentation**: Lives in `/Docs/` (Polish, beginner-friendly). Do not use GitHub Wiki.

## 3. Token-Efficient Investigation & Quality Rules

Save context tokens without cutting corners on correctness:

1. **Locate before reading**: Use `rg -n` / `rg --files` to find exact symbols and files first. Read only relevant line ranges (`<= 150` lines at a time). Never dump entire large files.
2. **Never read generated/cache folders**: Never read or grep inside `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `.utmp/`, or `.agent-work/tmp/`.
3. **Never dump `.unity` / `.prefab` / `.asset` YAML blindly**: Use the live Unity Editor via `unity` MCP or `unity command` (`scene get_hierarchy`, `asset find`, `script eval`, `script run`) to inspect and edit scenes/prefabs safely.
4. **Bound tool output at the source**: Filter CLI queries and parse JSON (`--json`) instead of printing raw catalogs or long logs.
5. **Scratch files go in `.agent-work/`**: Put temporary C# runner scripts (`.agent-work/scripts/`), reports (`.agent-work/reports/`), and screenshots (`.agent-work/screenshots/`) there. `.agent-work/` is git-ignored — never leave scratch MonoBehaviours, test wizards, or debug dumps inside `Assets/`.
6. **Verify thoroughly after edits**:
   - After any C# or asset/scene edit, check compilation (`script recompile_status`) and live Editor console (`console get` -> `groundTruth` errors/warnings = 0).
   - Use **Context7 MCP** (`resolve-library-id` -> `query-docs`) or `unity docs` to verify Unity 6 / XR Interaction Toolkit 3.x / OpenXR / URP APIs instead of guessing from memory.

## 4. Git, LFS & Build Rules

- **Never commit, push, amend, or rewrite history** unless the user explicitly asks you to.
- **Never build `.exe` or `.apk` players** unless explicitly requested (normal verification uses the Unity Editor).
- **Branching & PRs**: `main` is protected by a GitHub ruleset. Only Quba (admin) can bypass to push small hotfixes; all other teammates work on feature branches (`feature/<name>-<topic>`) and open Pull Requests (head branches auto-delete on merge).
- **LFS & Text Assets**: Scenes, prefabs, `.asset`, `.mat`, `.meta`, `.cs` stay text (normalized via `.gitattributes` + `UnityYAMLMerge`). Binary art, 3D models, audio, fonts, and videos are tracked by **Git LFS**. Run `git lfs install --local` on every new clone.
