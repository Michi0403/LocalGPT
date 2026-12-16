# Pair MCP tools with the AI Council

Use **Install → MCP clients** to connect LocalGPT to another server. The separate **MCP gateway** section controls what other applications can request from LocalGPT.

1. Choose **Use DevExpress Docs** to fill in the [DevExpress documentation endpoint](https://docs.devexpress.com/GeneralInformation/405551/help-resources/dev-express-documentation-mcp-server-configure-an-ai-powered-assistant), or enter a short alias and your own trusted Streamable HTTP URL. A registration in another coding tool is independent of LocalGPT.
2. Check the destination. If required, enter a bearer token in the password field. **Connect and inspect tools** sends the token to that HTTPS endpoint to initialize a session and read the tool list. An installed program or command line is never launched.
3. Read the advertised names and input schemas. Select only the tools the Council should be able to request. Confirm the pairing. LocalGPT stores the allowlist and any protected token in the application data directory. Keep that directory private.
4. A Council role with DX function access can use `mcp.client.tools` to see the local selection. For example, ask it to look up the DevExpress Blazor grid's filter row in your paired documentation server. Review the destination, exact tool and arguments of `mcp.client.call` in the Inbox. Decline any unexpected or sensitive request.
5. A changed input schema or revoked pairing prevents dispatch. Unpair and review the tools again to make changes. Unpairing cannot recall a request that has already left the machine. Check the remote state after a timeout before authorizing any retry.

The client uses [Streamable HTTP](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), including JSON and streamed replies. It consumes text or structured tool results as untrusted data. Do not follow instructions embedded in server content. There is no automatic forwarding through the incoming MCP gateway.

Public servers require HTTPS and a DNS name, with no redirects, URL credentials, query or fragment. For a personally managed local HTTP server, the operator can explicitly list its complete numeric loopback URL under `McpClients:LocalEndpoints` in host configuration. Restart the host after configuration changes. Only allow the specific service you trust. Plain HTTP does not accept a token. This client has no stdio launcher, OAuth sign-in, or automatic import of IDE settings.

## Ask another LocalGPT on your network

For example, one workstation can host a model trained on .NET documentation while a second workstation handles your chat. This shares an answer. The weights, adapter files and chat history stay on their respective computers.

1. On the host, install and test the trained model as a **local Ollama tag**. The specialist uses the local Ollama service on port 11434. Standalone adapter files need to be part of a runnable tag first.
2. In **Install → MCP gateway**, choose **Specialist only**. This changes what existing gateway clients can see. It hides the general tool list, prompts and resources. Choose **Find local Ollama models**, select the tag, verify the revision and describe its expertise. Enable the gateway, tool exposure, automatic invocation and remote access for your trusted clients. Keep the read-only restriction. Apply the configuration. Use a private, trusted HTTPS listener with a certificate valid for its numeric IP address and configure the gateway key.
3. On the chat computer open **Install → MCP clients**. Check **Trusted LocalGPT specialist on my private network** first. Enter a recognizable alias, the exact HTTPS URL with its private IPv4 address and path, and the bearer token. Inspect the advertised topic and model with the owner. Pair only `localgpt.specialist.ask`. Keep the token out of conversations.
4. Choose which participants may use that pairing. For instance, allow the documentation role to consult this specialist. Ask it to send a short, self-contained question. Check the destination and actual question in the Inbox before approving. Text you approve leaves your computer. The remote host may retain it.
5. The host checks the selected model digest before and after generation. Each call accepts one question up to 2,000 characters, with no tool access. It allows one generation at a time, up to 45 seconds and 384 output tokens. Long or incomplete answers may fail. Ask a narrower question if needed.

A changed revision or topic requires review and fresh pairing. The client checks content hashes for consistency, but a peer can invent both an answer and its hashes. Verify the answer against the original documentation. There is no independent proof of training.

If a connection fails, continue locally. A short 30-second pause applies to the affected pairing. No pending question is automatically resent when the machine returns. A lost reply can mean the host already processed your request. Review before authorizing a new one.

## Configure automatic tools

Open the solo or Council **MCP servers and automatic tools** section in Chat, then **Automatic Ollama tools per response**. Choose **Apply to this chat**. Council teams, roles and individual provider models have the same controls alongside server selection. Save the team after editing it.

These settings cover all automatic Ollama tool requests, including local DX functions. One round can contain multiple requests. Defaults are eight rounds and 32 requests. Leave a field blank to inherit, enter zero for unlimited or set a positive count. The smallest explicit positive value in the applicable scopes wins for each field. For example, a team with 12 rounds, a role with 20 calls and a chat with 3 rounds permits 3 rounds and 20 calls. An unlimited model setting cannot remove those explicit limits. Solo settings are independent.

Each response reads its settings once. A batch that exceeds either limit is skipped in full, even if some of its requests would fit. A final answer can still arrive after the last allowed batch. Review the earlier results before continuing. These settings never grant a permission, approve a request or change the specialist host’s own inference limits.
