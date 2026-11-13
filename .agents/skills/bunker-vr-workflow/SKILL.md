---
name: bunker-vr-workflow
description: >-
  Project workflow, VR prefab/scene conventions, and verification rules for
  BunkerVR ("67 Seconds! VR Atom Shelter"). Use when implementing VR mechanics,
  creating prefabs/scenes, modifying ProjectSettings, or handing off changes.
---

# BunkerVR Workflow

## 1. Collaboration & Safety

- Communicate in Polish when the user writes in Polish; keep handoffs concise.
- **Never commit or push** without explicit user approval.
- **Never build `.apk` / `.exe`** unless explicitly requested.
- **One person per shared scene**: Build new objects/mechanics as Prefabs in `Assets/BunkerVR/Prefabs/` and test in `Assets/BunkerVR/Scenes/Sandbox/<Member>.unity` before integrating into shared scenes.

## 2. Unity & VR Conventions

- Target Unity `6000.7.0b9`, URP, XR Interaction Toolkit `3.7.0`, XR Hands `1.10.0`.
- Keep player rig consistent: use `XR Origin Hands (XR Rig)` + `Hands Permissions Manager` so both controllers and hand tracking stay compatible.
- Reusable XR scripts live in `Assets/BunkerVR/Scripts/XR/` (including `XRKnob`, `RayAttachModifier`, `BooleanToggleVisualsController`, `XRPokeFollowAffordanceFill`, `AnchorVisuals`).
- For GDD mechanics:
  - Phase 1 (Scavenging): physical `XRGrabInteractable` items, backpack socket/trigger volume behind shoulder, countdown timer.
  - Phase 2 (Bunker): shelves/sockets, wrist-watch Canvas HUD, `XRKnob` radio dial, stampable diary, pet interaction, cockroach swatting, day-end trigger.

## 3. Verification & Docs Handoff

1. Run `unity command script recompile_status` (or MCP equivalent) and `console get` -> verify `consoleErrors == 0`.
2. Update `Docs/CHANGELOG.md` (and architecture/workflow docs in `Docs/` when structure changes).
3. Summarize exact files changed, verification results, and short manual Play Mode checks for the user.
