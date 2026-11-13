# Antigravity (`agy`) — BunkerVR Workspace Rules

- Follow root `AGENTS.md` for architecture, scene ownership, token efficiency, and Git rules.
- Keep `AGENTS.md` and every file in `.agents/rules/*.md` well under Antigravity's `24,000`-byte per-file cap.
- `.agents/plugins.json` mounts `unity` and `context7` plugins from global `~/.gemini/config/plugins`.
- **Unity connection**: Prefer `unity` MCP tools (already configured globally in `~/.gemini/config/mcp_config.json`) or `unity command` CLI targeting the project root (`--caller plugin --skill unity-cli`).
- **Up-to-date docs**: Always use `context7` MCP (`resolve-library-id` + `query-docs`) before writing unfamiliar Unity 6, XR Interaction Toolkit 3.x, XR Hands, OpenXR, or URP code.
- **Scratch runs**: For bulk Editor setup or inspection, place ephemeral C# scripts in `.agent-work/scripts/` and execute via `unity command script run --file .agent-work/scripts/<File>.cs` so no temporary scripts enter `Assets/` or trigger domain reloads.
