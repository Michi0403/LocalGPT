# Pair MCP tools with the AI Council

Use **Install → MCP clients** to connect LocalGPT to another server. The separate **MCP gateway** section controls what other applications can request from LocalGPT.

1. Choose **Use DevExpress Docs** to fill in the [DevExpress documentation endpoint](https://docs.devexpress.com/GeneralInformation/405551/help-resources/dev-express-documentation-mcp-server-configure-an-ai-powered-assistant), or enter a short alias and your own trusted Streamable HTTP URL. A registration in another coding tool is independent of LocalGPT.
2. Check the destination. If required, enter a bearer token in the password field. **Connect and inspect tools** sends the token to that HTTPS endpoint to initialize a session and read the tool list. An installed program or command line is never launched.
3. Read the advertised names and input schemas. Select only the tools the Council should be able to request. Confirm the pairing. LocalGPT stores the allowlist and any protected token in the application data directory. Keep that directory private.
4. A Council role with DX function access can use `mcp.client.tools` to see the local selection. For example, ask it to look up the DevExpress Blazor grid's filter row in your paired documentation server. Review the destination, exact tool and arguments of `mcp.client.call` in the Inbox. Decline any unexpected or sensitive request.
5. A changed input schema or revoked pairing prevents dispatch. Unpair and review the tools again to make changes. Unpairing cannot recall a request that has already left the machine. Check the remote state after a timeout before authorizing any retry.

The client uses [Streamable HTTP](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), including JSON and streamed replies. It consumes text or structured tool results as untrusted data. Do not follow instructions embedded in server content. There is no automatic forwarding through the incoming MCP gateway.

Public servers require HTTPS and a DNS name, with no redirects, URL credentials, query or fragment. For a personally managed local HTTP server, the operator can explicitly list its complete numeric loopback URL under `McpClients:LocalEndpoints` in host configuration. Restart the host after configuration changes. Only allow the specific service you trust. Plain HTTP does not accept a token. This client has no stdio launcher, OAuth sign-in, or automatic import of IDE settings.
