# Third-Party Notices

This project's source code (plugin manifests, runner glue, native Windows HUD, installation/build scripts, and documentation) is licensed under the MIT License in [LICENSE](LICENSE).

Prebuilt Windows portable release archives (`antigravity-computer-use-win-x64.zip`) bundle the following third-party open-source runtime components so end users can run the plugin out of the box without installing Node.js, Python, or the .NET SDK. Each component retains its own license and copyright notices inside `computer-use/runtime/node_modules/`.

| Component | Version / Role | License | Upstream |
|---|---|---|---|
| `@deepseek-ai/dsh-cua-mcp` & `@deepseek-ai/dsh-cua-windows` | `0.3.0-rc.2` — Windows UI Automation Computer Use engine & MCP stdio server | MIT | https://github.com/deepseek-ai/deepseek-harness |
| `@deepseek-ai/cordis` & `@deepseek-ai/dsh-*` | Cordis runtime and DeepSeek Harness profile boot packages | MIT | https://github.com/deepseek-ai/deepseek-harness |
| `Node.js` | `v24.x` — Bundled JavaScript runtime (`runtime/node/node.exe`) | MIT | https://nodejs.org/ |
| `@modelcontextprotocol/server` | `2.2.0` — Official MCP TypeScript SDK | MIT | https://github.com/modelcontextprotocol/typescript-sdk |
| `sharp` / `libvips` | Screenshot resizing & image encoding | Apache-2.0 / LGPL-3.0-or-later | https://github.com/lovell/sharp |
| `node-pty` | Subprocess PTY support required by runtime closure | MIT | https://github.com/microsoft/node-pty |
| `zod` | Schema validation | MIT | https://github.com/colinhacks/zod |

**Antigravity** is a separate host product and is not bundled with this repository. Product names are used solely to identify integration compatibility and do not imply official endorsement.
