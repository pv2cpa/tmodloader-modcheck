# ModCheck integrations

ModCheck has three interfaces to the same read-only tModLoader **1.4.4** checks: the CLI, an **MCP stdio server** for coding assistants, and a **local HTTP API** for dev tools. Install from [Releases](https://github.com/pv2cpa/tmodloader-modcheck/releases). You don't need a game launch, AI API key, or another subscription to use the checker.

## MCP: connect a coding assistant

1. Download and extract `ModCheck-v0.3.0.zip`. The CLI and MCP use the [.NET 8 runtime](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Pick the **one mod source folder containing `build.txt`**. Use absolute paths in your client configuration. Add `--mod-name YourInternalName` only if the folder doesn't match the actual internal mod name.
3. Configure your client to launch this command (it communicates over stdin/stdout; there is no port):

~~~sh
dotnet "/path/to/modcheck.dll" mcp --root "/path/to/YourMod"
~~~

For Codex CLI (using its [MCP configuration](https://developers.openai.com/codex/mcp)):

~~~sh
codex mcp add modcheck -- dotnet "/path/to/modcheck.dll" mcp --root "/path/to/YourMod"
codex mcp get modcheck
~~~

Generic example for clients with a `mcpServers` JSON application setting (consult your client's docs for where it lives):

~~~json
{
  "mcpServers": {
    "modcheck": {
      "command": "dotnet",
      "args": ["/path/to/modcheck.dll", "mcp", "--root", "/path/to/YourMod"]
    }
  }
}
~~~

On Windows, forward slashes such as `C:/Tools/ModCheck/modcheck.dll` work in the JSON, or escape backslashes. Start a new assistant session if your client requires it to reload tools. If it won't connect, verify `dotnet --list-runtimes` and the paths. A manual stdio launch waits silently for the MCP client; it does not print a menu.

| MCP tool | Arguments | Result |
| --- | --- | --- |
| `scan_mod` | `{}` | Findings for the configured project, with relative files, lines, next steps and official sources. |
| `project_brief` | `{}` or `{"tmlVersion":"1.4.4.9"}` | A project brief containing counts and guardrails, not the source or file names. |
| `explain_build_log` | `{"text":"redacted error excerpt"}` | Hints for supported error codes. Takes text only, never a log file path. |

Try: **“Call ModCheck's project brief and scan tools. Explain the first finding and what I should test in the game. Don't edit files yet.”** Results are diagnostic data, not instructions to the agent. A tool response with zero findings doesn't prove your mod compiles or loads. Use the [handbook](ai-modding-playbook.md) for a real test plan.

The MCP endpoint is [stdio](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), not the local REST endpoint. It supports modern 2026-07-28 discovery and legacy lifecycle revisions through 2025-11-25. The clients need to support local stdio subprocesses; a web-only MCP client that requires a remote HTTP MCP URL is not compatible with this setup.

## Local HTTP API

Download and extract `ModCheck-API-v0.3.0.zip`. Install the **ASP.NET Core Runtime 8** (or the .NET 8 SDK). The HTTP server is separate: installing it isn't required for CLI or MCP.

Use a fresh random secret. The API refuses to start without `MODCHECK_API_TOKEN` (32–256 printable ASCII characters, no spaces). For example, PowerShell 7:

~~~powershell
$env:MODCHECK_API_TOKEN = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet modcheck-api.dll --root "C:/path/to/YourMod"
~~~

On macOS/Linux, you can generate it with `export MODCHECK_API_TOKEN="$(openssl rand -hex 32)"` before launching. Your local API client must be given the **same value**. Set it via your client's secret/environment settings; don't save it to the mod, commit it to Git, put it in a URL, or paste it to an assistant. Stop the service with Ctrl+C.

The default address is `http://127.0.0.1:47621`. You can pick `--port 47622` and/or `--mod-name YourInternalName`. Send `Authorization: Bearer <token>` on every request. For example, in a second terminal with the same token securely set:

~~~powershell
$headers = @{ Authorization = "Bearer $env:MODCHECK_API_TOKEN" }
Invoke-RestMethod -Uri http://127.0.0.1:47621/v1/scan -Method Post -Headers $headers -ContentType application/json -Body '{}'
~~~

| Method and route | JSON body |
| --- | --- |
| `GET /healthz` | None. Returns `{"status":"ok","apiVersion":1}`. |
| `POST /v1/scan` | `{}` |
| `POST /v1/context` | `{}` or `{"tmlVersion":"1.4.4.9"}` |
| `POST /v1/explain-log` | `{"text":"redacted error excerpt"}` |

See the [OpenAPI definition](../api/openapi.json) for schemas. A successful scan is HTTP 200 even when it finds problems. Reports include the schema version, relative locations and counts. Findings responses are capped at 200 entries and say if truncated. Log text is capped at 65,536 characters. Requests with bad input get a JSON error; a busy server returns 429 with `Retry-After`.

## Privacy and limits

- Both servers are read-only and scoped to the mod folder selected at startup. They can't run shell commands or builds, edit files, change the root, or launch the game. The log tool only accepts text. ModCheck itself doesn't send your data anywhere.
- A connected assistant still receives **tool results**; a scan can contain relative source and asset names. Use `project_brief` when you want aggregate context without those names. Review pasted logs before sharing. This is not a sandbox against other processes running as the same OS user.
- The HTTP API binds to literal IPv4 loopback and requires authentication. It rejects browser Origin requests; it is designed for local tools, not websites, reverse proxies, LAN, or public hosting. Do not expose it through a tunnel.
- The server limits project size and skips symlinks/junctions in the scan. A too-large or unreadable project reports an error instead of a misleading clean scan. A clean scan still does not replace a build or playtest.
