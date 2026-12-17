namespace LocalGPT.BusinessObjects;

/// <summary>A component and reaction identify a short, editable hint. The client treats all copy as plain text.</summary>
public sealed class CompanionExplanation
{
    public string Component { get; set; } = "";
    public string Reaction { get; set; } = "help";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Guide { get; set; } = "";
}

/// <summary>First-run copy and the list of components the shell can explain.</summary>
internal sealed class CompanionDefaults
{
    internal const string OriginalGreeting = "Hi, I’m Peanut! Start in Install to connect a model. Click the LocalGPT logo for help, or turn on the paw and scratch a card to hear what it does.";
    internal const string Greeting = "I’m Weaponized Taco. My pool noodle is strictly for technical support. Start in Install to connect a model. Click my logo for help, or turn on the paw and scratch a card.";

    internal IReadOnlyList<CompanionExplanation> Entries { get; } =
    [
        .. new ChatCompanionCatalog().Entries,
        .. new SetupCompanionCatalog().Entries,
        new() { Component = "media-runs", Title = "How did this render turn out?", Guide = "chat-and-council",
            Message = "Pick a model, check its settings and request approval. Follow the run from the request to its result. Open Engine benchmarks for local test outputs and timings." },
        new() { Component = "meeting-ready", Title = "A calendar result is ready", Guide = "chat-and-council",
            Message = "The meeting wrapped up! Open the preview to see what the team made, or find it later in Scheduled activities." },
        new() { Component = "meeting-attention", Title = "Check your calendar", Guide = "chat-and-council",
            Message = "I’ve flagged a calendar entry for you. Check the outcome before you decide what to do next." },
        new() { Component = "home", Reaction = "welcome", Title = "Welcome to LocalGPT", Guide = "getting-started",
            Message = Greeting },
        new() { Component = "home", Title = "Where should I start?", Guide = "getting-started",
            Message = "Choose Install for a first connection, Chat for a conversation or Test Lab to teach your models. Try the paw on a card, or focus the card and press F1." },
        new() { Component = "install", Title = "Connect a model", Guide = "getting-started",
            Message = "Choose a provider and check the connection to its host. Pick an installed model before opening Chat. A second host can serve a model with the same name." },
        new() { Component = "install", Reaction = "connected", Title = "The host answered", Guide = "getting-started",
            Message = "My noodle can stand down. Choose a model on this host and try a short message in Chat. A connection check alone doesn’t test a model." },
        new() { Component = "model", Title = "Which model fits?", Guide = "learning-exchange",
            Message = "Benchmark this model on the host that will run it. Compare the hardware profile and context size before trying a training pack. Check its base model and version first." },
        new() { Component = "chat", Title = "One model or a Council?", Guide = "chat-and-council",
            Message = "Choose one model for a quick answer. For a second opinion, open Chat configuration and choose a Council team. Each member can use a different model and role." },
        new() { Component = "configuration", Title = "Chat configuration", Guide = "chat-and-council",
            Message = "Choose your model and context first. Open the Council section to choose a team. For a solo session, set MCP access here and apply it to this chat." },
        new() { Component = "council-teams", Title = "Build a team", Guide = "chat-and-council",
            Message = "Give the team a goal, assign a model to each role and save. Try a writer and a reviewer. You can limit which paired servers each participant sees." },
        new() { Component = "council-team-binding-model", Title = "Reachable provider model for team binding", Guide = "chat-and-council",
            Message = "Choose a model from a provider LocalGPT can reach now. Refresh the list if a host or model just came online. Use Bind this live model to all AI roles to update the draft, then review and save the team." },
        new() { Component = "council-team-binding-apply", Title = "Bind this live model to all AI roles", Guide = "chat-and-council",
            Message = "Apply the selected provider and model to every AI role in the team editor. Review each role before saving the team." },
        new() { Component = "council-runtime-class", Title = "Runtime class", Guide = "embedded-and-games",
            Message = "A runtime class groups named fields used by this Council role. Inspect its properties to see which values the AI or a person can supply and which inputs can pause execution." },
        new() { Component = "council-runtime-property", Title = "Runtime class property", Guide = "embedded-and-games",
            Message = "This property defines one value in the runtime class. Its type and default describe the initial value. Input mode and ownership determine who can set it." },
        new() { Component = "mcp", Title = "Who can see my tools?", Guide = "mcp-clients",
            Message = "Pair a server in Install. Allow all, selected servers or none for a team. Roles, models and this chat can narrow that list. Calls still need approval." },
        new() { Component = "approval", Title = "Review a request", Guide = "code-generation-and-dxfunctions",
            Message = "Read the proposed action and its target. If either looks wrong, decline and ask for a smaller step. Scratching a request never approves it." },
        new() { Component = "test-lab", Title = "Test before training", Guide = "learning-exchange",
            Message = "Run a small baseline with one model and host. Keep a few examples aside. After training, repeat those cases with the same settings to see what changed." },
        new() { Component = "knowledge", Title = "Teach from documentation", Guide = "features",
            Message = "In Test Lab choose a trusted documentation source and inspect the import. After indexing, open Database and review matching passages before relying on them in Chat." },
        new() { Component = "database", Title = "Find a passage", Guide = "features",
            Message = "Open Knowledge and relationships. Enter a distinctive phrase and choose Review passages. Compare the matching passages with their sources before using them." },
        new() { Component = "sql", Title = "Inspect the database", Guide = "features",
            Message = "Start with a read-only query on a few rows. Check the source and table before making any change. Never share a result containing private chats or credentials." },
        new() { Component = "training", Title = "Try a learning pack", Guide = "learning-exchange",
            Message = "Compare the pack’s base model, hardware and scenario with yours. Preview what it contains before importing. Keep the original result for comparison." },
        new() { Component = "projects", Title = "Keep work together", Guide = "projects-and-workspaces",
            Message = "Choose a project and check its workspace before asking your Council to edit files. Keep separate projects for unrelated tasks so the right context follows each one." },
        new() { Component = "project-maintenance", Title = "Review project changes", Guide = "projects-and-workspaces",
            Message = "Check the selected project, revision and affected paths before starting maintenance. Keep a backup of important work." },
        new() { Component = "data-management", Title = "Manage local data", Guide = "documentation",
            Message = "Check which data is selected and where it is stored. Export a copy before clearing anything you might need again." },
        new() { Component = "theme", Title = "Make it yours", Guide = "documentation",
            Message = "The base theme paints the sky. Pick a star color or use the base color. Raise Glass for translucent cards, or set it to zero for solid panels." },
        new() { Component = "terminal", Title = "ASCII terminal", Guide = "embedded-and-games",
            Message = "Use the terminal for text-based output. Check which session is active before sending input, especially when several tools are running." },
        new() { Component = "remote-control", Title = "Remote control", Guide = "documentation",
            Message = "Check which host and connection you selected. Review the requested operation on the receiving machine before allowing a change." },
        new() { Component = "onewire-security", Title = "Check a paired application", Guide = "documentation",
            Message = "Review the application identity, pairing and allowed capabilities. If a partner no longer needs access, review its permissions before reconnecting." },
        new() { Component = "game-studio", Title = "Start a game", Guide = "embedded-and-games",
            Message = "Start with a small scene and test movement before adding more assets. Keep a working revision so you can return to it." },
        new() { Component = "minecraft-mod-builder", Title = "Plan a mod", Guide = "embedded-and-games",
            Message = "Choose your target version and describe one behavior. Test a small change in a separate workspace before adding more features." },
        new() { Component = "dx-functions", Title = "Tool permissions", Guide = "code-generation-and-dxfunctions",
            Message = "Inspect what a function can read or change. Enable only the tools you need for this task and review proposed actions before approval." },
        new() { Component = "publisher", Title = "PublisherStudio with LocalGPT", Guide = "publisher",
            Message = "Connect PublisherStudio to LocalGPT. Try translating a short paragraph, then preview it in the page layout. For image creation choose a compatible image model." },
        new() { Component = "help", Title = "Find a worked example", Guide = "documentation",
            Message = "Open a guide for step-by-step help. Want a website example? Choose PublisherStudio here to see how to translate text and create images with LocalGPT." }
    ];
}
