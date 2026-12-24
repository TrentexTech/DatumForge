# Security policy

DatumForge is pre-release software. Do not use it as the sole storage location for critical drawings.

The [local MCP server](docs/mcp.md) starts only when enabled in the desktop. Access applies to processes running under your account, including other local clients that connect while access is enabled. Only enable it in a trusted session. Editing can change drawings and undo earlier work. Saving can write a whole project. A client can forward returned data according to its own configuration. Stop access when finished.

Please report suspected vulnerabilities privately through GitHub Security Advisories rather than a public issue. Project files are treated as untrusted input: persistence code rejects references that escape the selected project directory and rejects file-format versions newer than the application supports.
